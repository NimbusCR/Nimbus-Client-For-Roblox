using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Games;

public enum PresenceKind { Offline = 0, Online = 1, InGame = 2, InStudio = 3, Invisible = 4 }

/// <summary>Someone on the friends list.</summary>
public sealed class FriendInfo : ObservableObject
{
    private string _name = "";
    private string _displayName = "";
    private string? _headshotUrl;
    private PresenceKind _presence;
    private string? _location;

    public long Id { get; init; }

    /// <summary>Added by username in Nimbus (not from the Roblox friends list), so it can be removed.</summary>
    public bool IsTracked { get; init; }

    public string Name { get => _name; set { _name = value; OnPropertyChanged(); OnPropertyChanged(nameof(Handle)); } }
    public string DisplayName { get => _displayName; set { _displayName = value; OnPropertyChanged(); } }
    public string Handle => $"@{Name}";
    public string? HeadshotUrl { get => _headshotUrl; set { _headshotUrl = value; OnPropertyChanged(); } }

    public PresenceKind Presence
    {
        get => _presence;
        set
        {
            _presence = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(IsInGame));        }
    }

    public string? Location
    {
        get => _location;
        set { _location = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); }
    }

    public bool IsInGame => Presence == PresenceKind.InGame;

    private bool _isFavorite;
    private bool _isFollowing;

    /// <summary>Pinned to the top of friends lists (saved in settings).</summary>
    public bool IsFavorite { get => _isFavorite; set { _isFavorite = value; OnPropertyChanged(); } }

    /// <summary>Nimbus joins them automatically the next time they start playing (until Nimbus closes).</summary>
    public bool IsFollowing
    {
        get => _isFollowing;
        set { _isFollowing = value; OnPropertyChanged(); OnPropertyChanged(nameof(FollowText)); }
    }

    public string FollowText => _isFollowing ? "Following" : "Follow";

    private string? _gameName;
    private string? _gameIconUrl;

    /// <summary>The game they're in, when their privacy settings share it.</summary>
    public long? PlaceId { get; set; }
    public long? UniverseId { get; set; }

    public string? GameName
    {
        get => _gameName;
        set { _gameName = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(GameLine)); }
    }

    public string? GameIconUrl { get => _gameIconUrl; set { _gameIconUrl = value; OnPropertyChanged(); } }
    /// <summary>Short game line for cards: "Blox Fruits" or "In a game".</summary>
    public string GameLine => GameName ?? (string.IsNullOrWhiteSpace(Location) ? "In a game" : Location!);

    public string StatusText => Presence switch
    {
        PresenceKind.InGame => GameName is { } g ? $"Playing {g}"
                             : string.IsNullOrWhiteSpace(Location) ? "In a game" : $"Playing {Location}",
        PresenceKind.Online => "Online",
        PresenceKind.InStudio => "In Studio",
        _ => "Offline"
    };

    /// <summary>In-game first, then online, then everyone else.</summary>
    public int SortRank => Presence switch
    {
        PresenceKind.InGame => 0,
        PresenceKind.Online => 1,
        PresenceKind.InStudio => 2,
        _ => 3
    };
}

public sealed record RobloxUser(long Id, string Name, string DisplayName, string Description);

/// <summary>Roblox only shows this user's friends list to signed-in people (privacy setting).</summary>
public sealed class FriendsListPrivateException : Exception
{
    public FriendsListPrivateException() : base("This Roblox friends list is private.") { }
}

/// <summary>
/// Public Roblox user APIs. Only public profile info is used: no password, no cookie.
/// Joining a friend goes through the Roblox app (deep link with userId), which handles sign-in.
/// </summary>
public static class RobloxUsers
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nimbus/0.4");
        return client;
    }

    private static async Task<JsonDocument> GetAsync(string url, CancellationToken ct = default)
    {
        using var response = await Http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new RateLimitedException();
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    /// <summary>POST JSON; retries once with the CSRF token if Roblox asks for one.</summary>
    private static async Task<JsonDocument> PostAsync(string url, object body, CancellationToken ct = default)
    {
        string? csrf = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            if (csrf is not null) request.Headers.Add("x-csrf-token", csrf);

            using var response = await Http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Forbidden &&
                response.Headers.TryGetValues("x-csrf-token", out var tokens) && csrf is null)
            {
                csrf = tokens.FirstOrDefault();
                continue;
            }
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new RateLimitedException();
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        throw new HttpRequestException("Roblox refused the request.");
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    // ---------------- Profile ----------------

    public static async Task<RobloxUser?> FindByUsernameAsync(string username, CancellationToken ct = default)
    {
        using var doc = await PostAsync("https://users.roblox.com/v1/usernames/users",
            new { usernames = new[] { username.Trim() }, excludeBannedUsers = true }, ct);
        var first = doc.RootElement.GetProperty("data").EnumerateArray().FirstOrDefault();
        if (first.ValueKind != JsonValueKind.Object) return null;
        return new RobloxUser(first.GetProperty("id").GetInt64(), Str(first, "name"), Str(first, "displayName"), "");
    }

    /// <summary>Looks up many usernames at once (unknown names are simply missing from the result).</summary>
    public static async Task<List<RobloxUser>> FindByUsernamesAsync(IEnumerable<string> usernames, CancellationToken ct = default)
    {
        var found = new List<RobloxUser>();
        foreach (var batch in usernames.Select(u => u.Trim()).Where(u => u.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(100))
        {
            using var doc = await PostAsync("https://users.roblox.com/v1/usernames/users",
                new { usernames = batch, excludeBannedUsers = true }, ct);
            foreach (var u in doc.RootElement.GetProperty("data").EnumerateArray())
                found.Add(new RobloxUser(u.GetProperty("id").GetInt64(), Str(u, "name"), Str(u, "displayName"), ""));
        }
        return found;
    }

    public static async Task<RobloxUser> GetUserAsync(long id, CancellationToken ct = default)
    {
        using var doc = await GetAsync($"https://users.roblox.com/v1/users/{id}", ct);
        var r = doc.RootElement;
        return new RobloxUser(id, Str(r, "name"), Str(r, "displayName"), Str(r, "description"));
    }

    public static async Task<long> GetCountAsync(long id, string kind, CancellationToken ct = default)
    {
        // kind: "friends", "followers" or "followings"
        using var doc = await GetAsync($"https://friends.roblox.com/v1/users/{id}/{kind}/count", ct);
        return doc.RootElement.TryGetProperty("count", out var c) ? c.GetInt64() : 0;
    }

    public static async Task<string?> GetAvatarUrlAsync(long id, CancellationToken ct = default)
    {
        using var doc = await GetAsync(
            $"https://thumbnails.roblox.com/v1/users/avatar?userIds={id}&size=420x420&format=Png&isCircular=false", ct);
        var first = doc.RootElement.GetProperty("data").EnumerateArray().FirstOrDefault();
        return first.ValueKind == JsonValueKind.Object ? Str(first, "imageUrl") : null;
    }

    // ---------------- Friends ----------------

    public static async Task<List<long>> GetFriendIdsAsync(long id, int max = 1000, CancellationToken ct = default)
    {
        var ids = new List<long>();
        string? cursor = null;
        do
        {
            var url = $"https://friends.roblox.com/v1/users/{id}/friends/find?limit=50";
            if (cursor is not null) url += $"&cursor={Uri.EscapeDataString(cursor)}";
            JsonDocument doc;
            try
            {
                doc = await GetAsync(url, ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                throw new FriendsListPrivateException();
            }
            using var _ = doc;

            foreach (var item in doc.RootElement.GetProperty("PageItems").EnumerateArray())
                ids.Add(item.GetProperty("id").GetInt64());

            cursor = doc.RootElement.TryGetProperty("NextCursor", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString() : null;
        } while (cursor is not null && ids.Count < max);

        return ids.Distinct().ToList();
    }

    /// <summary>Fills in names for a batch of friends.</summary>
    public static async Task FillNamesAsync(IReadOnlyList<FriendInfo> friends, CancellationToken ct = default)
    {
        foreach (var batch in friends.Chunk(100))
        {
            using var doc = await PostAsync("https://users.roblox.com/v1/users",
                new { userIds = batch.Select(f => f.Id).ToArray(), excludeBannedUsers = false }, ct);
            var byId = batch.ToDictionary(f => f.Id);
            foreach (var u in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                if (!byId.TryGetValue(u.GetProperty("id").GetInt64(), out var f)) continue;
                f.Name = Str(u, "name");
                f.DisplayName = Str(u, "displayName");
            }
        }
    }

    public static async Task FillHeadshotsAsync(IReadOnlyList<FriendInfo> friends, CancellationToken ct = default)
    {
        foreach (var batch in friends.Where(f => f.HeadshotUrl is null).Chunk(100))
        {
            var ids = string.Join(",", batch.Select(f => f.Id));
            using var doc = await GetAsync(
                $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={ids}&size=150x150&format=Png&isCircular=false", ct);
            var byId = batch.ToDictionary(f => f.Id);
            foreach (var d in doc.RootElement.GetProperty("data").EnumerateArray())
                if (byId.TryGetValue(d.GetProperty("targetId").GetInt64(), out var f))
                    f.HeadshotUrl = Str(d, "imageUrl") is { Length: > 0 } url ? url : null;
        }
    }

    /// <summary>
    /// Online / in-game status. Without signing in Roblox only shares what each friend's
    /// privacy settings allow, so some may show as offline even when they aren't.
    /// </summary>
    public static async Task FillPresenceAsync(IReadOnlyList<FriendInfo> friends, CancellationToken ct = default)
    {
        foreach (var batch in friends.Chunk(50))
        {
            using var doc = await PostAsync("https://presence.roblox.com/v1/presence/users",
                new { userIds = batch.Select(f => f.Id).ToArray() }, ct);
            var byId = batch.ToDictionary(f => f.Id);
            foreach (var p in doc.RootElement.GetProperty("userPresences").EnumerateArray())
            {
                if (!byId.TryGetValue(p.GetProperty("userId").GetInt64(), out var f)) continue;
                var type = p.TryGetProperty("userPresenceType", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : 0;
                f.Presence = Enum.IsDefined(typeof(PresenceKind), type) ? (PresenceKind)type : PresenceKind.Offline;
                var loc = Str(p, "lastLocation");
                f.Location = loc is "Website" or "Online" or "Offline" ? null : loc;

                long? Num(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
                f.PlaceId = f.Presence == PresenceKind.InGame ? Num("placeId") ?? Num("rootPlaceId") : null;
                f.UniverseId = f.Presence == PresenceKind.InGame ? Num("universeId") : null;
                if (f.Presence != PresenceKind.InGame) { f.GameName = null; f.GameIconUrl = null; }
            }
        }

        await FillGamesAsync(friends, ct);
    }

    /// <summary>Turns the game ids from presence into names and icons ("Playing Blox Fruits").</summary>
    private static async Task FillGamesAsync(IReadOnlyList<FriendInfo> friends, CancellationToken ct)
    {
        var playing = friends.Where(f => f.Presence == PresenceKind.InGame && (f.UniverseId ?? 0) > 0).ToList();
        if (playing.Count == 0) return;

        var games = playing.Select(f => f.UniverseId!.Value).Distinct()
                           .Select(u => new GameInfo { UniverseId = u }).ToList();
        try
        {
            await RobloxApi.UpdateDetailsAsync(games, ct);
            await RobloxApi.FillIconsAsync(games, ct);
        }
        catch (Exception ex)
        {
            Paths.Log($"Friend game lookup failed: {ex.Message}");
            return;
        }

        foreach (var f in playing)
        {
            var g = games.FirstOrDefault(x => x.UniverseId == f.UniverseId);
            if (g is null) continue;
            if (!string.IsNullOrEmpty(g.Name)) f.GameName = g.Name;
            f.GameIconUrl = g.IconUrl;            if (f.PlaceId is null or 0 && g.PlaceId > 0) f.PlaceId = g.PlaceId;
        }
    }

    // ---------------- Links ----------------

    /// <summary>Joins whatever server this user is in (Roblox shows an error if they've left or joins are off).</summary>
    public static string JoinLink(long userId) => $"roblox://experiences/start?userId={userId}";

    public static string ProfileUrl(long userId) => $"https://www.roblox.com/users/{userId}/profile";

    public const string AvatarEditorUrl = "https://www.roblox.com/my/avatar";
}
