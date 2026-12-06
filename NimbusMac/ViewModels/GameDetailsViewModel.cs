using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Services;

namespace Nimbus.ViewModels;

/// <summary>The panel that opens when you click a game: Play button, join mode, server list.</summary>
public sealed class GameDetailsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private List<ServerInfo> _allServers = new();
    private bool _serversLoaded;
    private bool _isLoading;
    private string? _serverStatus;

    public GameDetailsViewModel(GameInfo game, AppSettings settings)
    {
        Game = game;
        _settings = settings;
    }

    public GameInfo Game { get; }

    public IReadOnlyList<string> JoinModeLabels => JoinModes.All.Select(m => m.Label).ToList();

    public int JoinModeIndex
    {
        get => Math.Max(0, JoinModes.All.ToList().FindIndex(m => m.Mode == _settings.JoinMode));
        set
        {
            if (value < 0 || value >= JoinModes.All.Count) return;
            _settings.JoinMode = JoinModes.All[value].Mode;
            SettingsStore.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(PlayHint));
            ResortServers();
        }
    }

    public string PlayHint => _settings.JoinMode switch
    {
        JoinMode.Default => "Joins whichever server Roblox picks.",
        JoinMode.LowestPing => "Joins the server with the lowest ping.",
        JoinMode.MostPlayers => "Joins the fullest server that still has room.",
        JoinMode.FewestPlayers => "Joins the emptiest server with people in it.",
        JoinMode.BestPerformance => "Joins the server running at the highest FPS.",
        JoinMode.Random => "Joins a random server.",
        _ => ""
    };

    // ---------- per-game tweaks ----------

    /// <summary>"My tweaks" (your normal ones) or a preset used just for this game.</summary>
    public IReadOnlyList<string> ProfileOptions { get; } =
        new[] { "My tweaks" }.Concat(Nimbus.Tweaks.TweakCatalog.Presets.Keys).ToList();

    public int ProfileIndex
    {
        get
        {
            if (!_settings.GameProfiles.TryGetValue(Game.PlaceId, out var name)) return 0;
            var i = ProfileOptions.ToList().IndexOf(name);
            return i < 0 ? 0 : i;
        }
        set
        {
            if (value <= 0) _settings.GameProfiles.Remove(Game.PlaceId);
            else if (value < ProfileOptions.Count) _settings.GameProfiles[Game.PlaceId] = ProfileOptions[value];
            SettingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    // ---------- play time ----------

    public string PlayTimeText
    {
        get
        {
            var (total, last) = PlaytimeStore.ForPlace(Game.PlaceId);
            return last is null
                ? "Not played with Nimbus yet"
                : $"{PlaytimeStore.Hours(total)} played · last {PlaytimeStore.Ago(last.Value)}";
        }
    }

    public void RefreshPlayTime() => OnPropertyChanged(nameof(PlayTimeText));

    public bool IsFavorite
    {
        get => _settings.Favorites.Any(f => f.PlaceId == Game.PlaceId);
        set
        {
            _settings.Favorites.RemoveAll(f => f.PlaceId == Game.PlaceId);
            if (value) _settings.Favorites.Insert(0, ToSaved());
            SettingsStore.Save(_settings);
            OnPropertyChanged();
            FavoritesChanged?.Invoke();
        }
    }

    public event Action? FavoritesChanged;

    public ObservableCollection<ServerInfo> Servers { get; } = new();

    public bool IsLoading
    {
        get => _isLoading;
        private set { _isLoading = value; OnPropertyChanged(); }
    }

    public string? ServerStatus
    {
        get => _serverStatus;
        private set { _serverStatus = value; OnPropertyChanged(); }
    }

    public SavedGame ToSaved() => new(Game.UniverseId, Game.PlaceId, Game.Name);

    public async Task LoadServersAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        ServerStatus = "Finding servers...";
        try
        {
            _allServers = await RobloxApi.GetServersAsync(Game.PlaceId);
            _serversLoaded = true;

            // A few full servers too, listed last with "Wait for a spot".
            try
            {
                var withFull = await RobloxApi.GetServersAsync(Game.PlaceId, maxPages: 1, excludeFull: false);
                _fullServers = withFull.Where(s => s.IsFull).Take(25).ToList();
            }
            catch (Exception ex)
            {
                Paths.Log($"Full server list failed: {ex.Message}");
                _fullServers = new();
            }
            ResortServers();
        }
        catch (Exception ex)
        {
            Paths.Log($"Server list failed: {ex.Message}");
            ServerStatus = ex is RateLimitedException ? ex.Message : "Couldn't load servers.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ResortServers()
    {
        if (!_serversLoaded) return;
        Servers.Clear();
        foreach (var s in JoinModes.Sort(_allServers, _settings.JoinMode).Take(100)) Servers.Add(s);
        int open = Servers.Count;
        foreach (var s in _fullServers) Servers.Add(s);
        ServerStatus = open == 0
            ? (_fullServers.Count > 0 ? "Every server is full right now - use Wait for a spot." : "No open public servers right now.")
            : $"{_allServers.Count} servers found - sorted by {JoinModes.All[JoinModeIndex].Label.ToLowerInvariant()}"
              + (_fullServers.Count > 0 ? " (full servers at the bottom)" : "");
    }

    private List<ServerInfo> _fullServers = new();

    /// <summary>
    /// Finds the public server whose ID contains a shortened ID like "9460-4c12": first in the
    /// servers already shown, then by paging through the game's server list (full ones included).
    /// Null if it isn't found (it may have shut down, be private, or the game has too many servers).
    /// </summary>
    public async Task<ServerInfo?> FindServerAsync(string shortId)
    {
        var known = _allServers.Concat(_fullServers).FirstOrDefault(s => ServerIds.Matches(s.Id, shortId));
        if (known is not null) return known;

        var previousStatus = ServerStatus;
        IsLoading = true;
        ServerStatus = $"Looking for server {shortId}...";
        try
        {
            var found = await RobloxApi.GetServersAsync(Game.PlaceId, maxPages: SearchPages, excludeFull: false,
                stopWhen: s => ServerIds.Matches(s.Id, shortId));
            return found.FirstOrDefault(s => ServerIds.Matches(s.Id, shortId));
        }
        catch (Exception ex)
        {
            Paths.Log($"Server search failed: {ex.Message}");
            return null;
        }
        finally
        {
            IsLoading = false;
            ServerStatus = previousStatus;
        }
    }

    /// <summary>How deep the short-ID search goes: 100 servers a page.</summary>
    public const int SearchPages = 20;

    /// <summary>The link the Play button launches, using the selected join mode.</summary>
    public async Task<string> GetPlayLinkAsync()
    {
        if (_settings.JoinMode == JoinMode.Default)
            return Format.LaunchLink(Game.PlaceId);

        if (!_serversLoaded) await LoadServersAsync();
        var best = Servers.FirstOrDefault(s => !s.IsFull);
        return Format.LaunchLink(Game.PlaceId, best?.Id); // falls back to a normal join if no servers
    }
}
