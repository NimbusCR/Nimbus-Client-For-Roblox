using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Views;

namespace Nimbus.Services;

/// <summary>
/// Reacts to joining / leaving games: Discord status, "Connected to Toronto, CA" popup,
/// and play-time tracking.
/// </summary>
public sealed class ActivityHub : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly ConcurrentDictionary<string, string?> RegionCache = new();

    private readonly ActivityWatcher _watcher = new();
    private readonly DiscordRpc _discord = new();
    private GameInfo? _game;
    private string? _region;

    private static AppSettings S => AppState.Settings;

    /// <summary>True when you enter a game, false when you leave (the Roblox home screen doesn't count).</summary>
    public event Action<bool>? InGameChanged;

    public bool IsInGame => _watcher.Current is not null;

    /// <summary>When the game you're in right now started (null when not in a game).</summary>
    public DateTime? CurrentSessionStart => _watcher.Current?.Started;

    /// <summary>Raised after leaving a server, once it's saved as the "Rejoin" target.</summary>
    public event Action? LastServerChanged;

    public ActivityHub()
    {
        _watcher.Joined += OnJoined;
        _watcher.ServerKnown += OnServerKnown;
        _watcher.Left += OnLeft;
    }

    /// <summary>The game you're currently in (name/icon filled in shortly after joining).</summary>
    public GameInfo? CurrentGame => _watcher.Current is null ? null : _game;

    public void Start() => _watcher.Start();

    /// <summary>Nimbus launched a game: treat it as joined straight away.</summary>
    public void NotifyLaunched(string? link)
    {
        if (GameLauncher.PlaceIdFromLink(link) is { } placeId) _watcher.NotifyLaunched(placeId);
    }

    private async void OnJoined(GameSession session)
    {
        InGameChanged?.Invoke(true);
        _region = null;
        _game = new GameInfo { PlaceId = session.PlaceId, Name = "a Roblox game" };
        try
        {
            if (await RobloxApi.GetUniverseIdAsync(session.PlaceId) is { } universe)
            {
                var game = new GameInfo { UniverseId = universe, PlaceId = session.PlaceId, Name = "a Roblox game" };
                await RobloxApi.UpdateDetailsAsync(new[] { game });
                await RobloxApi.FillIconsAsync(new[] { game });
                if (_watcher.Current?.JobId == session.JobId) _game = game;
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't look up game {session.PlaceId}: {ex.Message}");
        }
        await UpdateDiscordAsync();
    }

    private async void OnServerKnown(GameSession session)
    {
        if (session.ServerIp is null) return;
        _region = await LookupRegionAsync(session.ServerIp);
        await UpdateDiscordAsync();

        if (S.RegionToast && _region is not null)
            ToastWindow.Notify($"Connected to {_region}", _game?.Name ?? "", _game?.IconUrl, seconds: 5);
    }

    private async void OnLeft(GameSession session, TimeSpan duration)
    {
        InGameChanged?.Invoke(false);
        var game = _game;
        PlaytimeStore.Add(new PlaySession
        {
            PlaceId = session.PlaceId,
            UniverseId = game?.UniverseId ?? 0,
            Name = game?.Name ?? $"Place {session.PlaceId}",
            Start = session.Started,
            End = session.Started + duration,
        });

        // Remember the exact server for "Rejoin last server" (only when the log gave us a real server id).
        if (Guid.TryParse(session.JobId, out _))
        {
            S.LastServer = new LastServer(session.PlaceId, session.JobId, game?.Name ?? $"Place {session.PlaceId}",
                                          game?.IconUrl, DateTime.Now);
            try { SettingsStore.Save(S); } catch (Exception ex) { Paths.Log($"Saving last server failed: {ex.Message}"); }
            LastServerChanged?.Invoke();
        }

        _game = null;
        _region = null;
        if (!string.IsNullOrWhiteSpace(S.DiscordClientId))
            await _discord.ClearAsync(S.DiscordClientId!);
    }

    /// <summary>Re-sends (or clears) the Discord status, e.g. after the setting changes.</summary>
    public async Task UpdateDiscordAsync()
    {
        var clientId = S.DiscordClientId;
        if (string.IsNullOrWhiteSpace(clientId)) return;

        if (!S.DiscordStatus || _watcher.Current is null || _game is null)
        {
            await _discord.ClearAsync(clientId);
            return;
        }

        var session = _watcher.Current;
        await _discord.SetAsync(clientId, new DiscordRpc.Activity(
            Details: $"Playing {_game.Name}",
            State: _region is null ? "via Nimbus" : $"Server: {_region}",
            Started: session.Started,
            ImageUrl: _game.IconUrl,
            ImageText: _game.Name,
            ButtonLabel: "View game",
            ButtonUrl: $"https://www.roblox.com/games/{session.PlaceId}"));
    }

    /// <summary>City, region and country for a server IP (via ipinfo.io), or null.</summary>
    public static async Task<string?> LookupRegionAsync(string ip)
    {
        if (RegionCache.TryGetValue(ip, out var cached)) return cached;
        string? result = null;
        try
        {
            using var stream = await Http.GetStreamAsync($"https://ipinfo.io/{ip}/json");
            using var doc = await JsonDocument.ParseAsync(stream);
            string Get(string name) => doc.RootElement.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
            var parts = new[] { Get("city"), Get("region"), Get("country") };
            result = string.Join(", ", Array.FindAll(parts, p => p.Length > 0));
            if (result.Length == 0) result = null;
        }
        catch (Exception ex)
        {
            Paths.Log($"Region lookup failed: {ex.Message}");
        }
        RegionCache[ip] = result;
        return result;
    }

    /// <summary>Called on exit so an in-progress game still counts toward play time.</summary>
    public void Dispose()
    {
        if (_watcher.Current is { } current)
            OnLeft(current, DateTime.Now - current.Started);
        _watcher.Stop();
        _discord.Dispose();
    }
}
