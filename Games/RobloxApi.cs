using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Services;

namespace Nimbus.Games;

/// <summary>
/// Roblox's public web APIs. None of these need the user's login: games are joined
/// through the Roblox player itself, which handles sign-in.
/// </summary>
public static class RobloxApi
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly string SessionId = Guid.NewGuid().ToString();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nimbus/0.2");
        return client;
    }

    private static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct = default)
    {
        using var response = await Http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new RateLimitedException();
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static GameInfo? ParseGame(JsonElement e)
    {
        if (!e.TryGetProperty("universeId", out var u) || !e.TryGetProperty("rootPlaceId", out var p)) return null;
        return new GameInfo
        {
            UniverseId = u.GetInt64(),
            PlaceId = p.GetInt64(),
            Name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            PlayerCount = e.TryGetProperty("playerCount", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt64() : 0,
        };
    }

    // ---------------- Discovery ----------------

    public static async Task<List<GameInfo>> SearchAsync(string query, CancellationToken ct = default)
    {
        var url = $"https://apis.roblox.com/search-api/omni-search?searchQuery={Uri.EscapeDataString(query)}" +
                  $"&sessionId={SessionId}&pageType=all";
        using var doc = await GetJsonAsync(url, ct);

        var games = new List<GameInfo>();
        if (!doc.RootElement.TryGetProperty("searchResults", out var groups)) return games;

        foreach (var group in groups.EnumerateArray())
        {
            if (!group.TryGetProperty("contents", out var contents) || contents.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in contents.EnumerateArray())
                if (ParseGame(item) is { } g) games.Add(g);
        }
        return games.DistinctBy(g => g.UniverseId).ToList();
    }

    /// <summary>The rows from Roblox's Charts/Discover page ("Top Trending", "Popular" ...).</summary>
    public static async Task<List<(string Title, List<GameInfo> Games)>> GetHomeSortsAsync(int maxSorts, CancellationToken ct = default)
    {
        var url = $"https://apis.roblox.com/explore-api/v1/get-sorts?sessionId={SessionId}&device=computer&country=all";
        using var doc = await GetJsonAsync(url, ct);

        var result = new List<(string, List<GameInfo>)>();
        if (!doc.RootElement.TryGetProperty("sorts", out var sorts)) return result;

        foreach (var sort in sorts.EnumerateArray())
        {
            if (!sort.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array) continue;
            var list = games.EnumerateArray().Select(ParseGame).OfType<GameInfo>().ToList();
            if (list.Count == 0) continue;

            var title = sort.TryGetProperty("sortDisplayName", out var t) ? t.GetString() : null;
            result.Add((string.IsNullOrWhiteSpace(title) ? "Popular" : title!, list));
            if (result.Count >= maxSorts) break;
        }
        return result;
    }

    // ---------------- Details ----------------

    /// <summary>Fresh name + player count for saved games (favorites / recent).</summary>
    public static async Task UpdateDetailsAsync(IReadOnlyCollection<GameInfo> games, CancellationToken ct = default)
    {
        foreach (var batch in games.Where(g => g.UniverseId > 0).Chunk(50))
        {
            var ids = string.Join(",", batch.Select(g => g.UniverseId).Distinct());
            using var doc = await GetJsonAsync($"https://games.roblox.com/v1/games?universeIds={ids}", ct);
            foreach (var d in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var id = d.GetProperty("id").GetInt64();
                foreach (var g in batch.Where(g => g.UniverseId == id))
                {
                    if (d.TryGetProperty("name", out var n)) g.Name = n.GetString() ?? g.Name;
                    if (d.TryGetProperty("playing", out var p) && p.ValueKind == JsonValueKind.Number) g.PlayerCount = p.GetInt64();
                    if (d.TryGetProperty("rootPlaceId", out var r) && g.PlaceId == 0) g.PlaceId = r.GetInt64();                }
            }
        }
    }

    public static async Task FillIconsAsync(IEnumerable<GameInfo> games, CancellationToken ct = default)
    {
        foreach (var batch in games.Where(g => g.IconUrl is null && g.UniverseId > 0).Chunk(50))
        {
            var ids = string.Join(",", batch.Select(g => g.UniverseId).Distinct());
            var url = $"https://thumbnails.roblox.com/v1/games/icons?universeIds={ids}" +
                      "&returnPolicy=PlaceHolder&size=256x256&format=Png&isCircular=false";
            using var doc = await GetJsonAsync(url, ct);
            foreach (var d in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var id = d.GetProperty("targetId").GetInt64();
                var image = d.TryGetProperty("imageUrl", out var i) ? i.GetString() : null;
                if (string.IsNullOrEmpty(image)) continue;
                foreach (var g in batch.Where(g => g.UniverseId == id)) g.IconUrl = image;
            }
        }
    }

    public static async Task<long?> GetUniverseIdAsync(long placeId, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe", ct);
        return doc.RootElement.TryGetProperty("universeId", out var u) && u.ValueKind == JsonValueKind.Number
            ? u.GetInt64() : null;
    }

    // ---------------- Servers ----------------

    /// <summary>
    /// Public servers for a place, fetched a few pages deep (100 per page) so sorting by
    /// ping/FPS has enough to choose from. Stops early if Roblox rate-limits us.
    /// </summary>
    public static async Task<List<ServerInfo>> GetServersAsync(long placeId, int maxPages = 3, CancellationToken ct = default,
        bool excludeFull = true, Func<ServerInfo, bool>? stopWhen = null)
    {
        var servers = new List<ServerInfo>();
        string? cursor = null;

        for (int page = 0; page < maxPages; page++)
        {
            List<ServerInfo> pageServers;
            try
            {
                (pageServers, cursor) = await GetServerPageAsync(placeId, cursor, excludeFull, ct);
            }
            catch (RateLimitedException) when (servers.Count > 0)
            {
                break; // use what we have
            }
            servers.AddRange(pageServers);

            if (cursor is null) break;
            if (stopWhen is not null && servers.Any(stopWhen)) break;
        }

        Paths.Log($"Fetched {servers.Count} servers for place {placeId}");
        return servers;
    }

    /// <summary>
    /// One page (up to 100) of a place's public servers, fullest first, plus the cursor for the
    /// next page (null at the end). Throws RateLimitedException when Roblox says "slow down".
    /// </summary>
    public static async Task<(List<ServerInfo> Servers, string? NextCursor)> GetServerPageAsync(
        long placeId, string? cursor, bool excludeFull, CancellationToken ct = default)
    {
        var url = $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder=Desc&excludeFullGames={(excludeFull ? "true" : "false")}&limit=100";
        if (cursor is not null) url += $"&cursor={Uri.EscapeDataString(cursor)}";

        using var doc = await GetJsonAsync(url, ct);
        var servers = new List<ServerInfo>();
        foreach (var s in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            servers.Add(new ServerInfo(
                s.GetProperty("id").GetString() ?? "",
                s.TryGetProperty("playing", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0,
                s.TryGetProperty("maxPlayers", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt32() : 0,
                s.TryGetProperty("ping", out var pi) && pi.ValueKind == JsonValueKind.Number ? (int)pi.GetDouble() : 0,
                s.TryGetProperty("fps", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetDouble() : 0));
        }

        var next = doc.RootElement.TryGetProperty("nextPageCursor", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString() : null;
        return (servers, next);
    }
}

public sealed class RateLimitedException : Exception
{
    public RateLimitedException() : base("Roblox is rate-limiting requests. Wait a few seconds and try again.") { }
}
