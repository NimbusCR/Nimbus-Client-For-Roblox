using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Services;

namespace Nimbus.ViewModels;

public sealed class GameSectionViewModel
{
    public required string Title { get; init; }
    public required ObservableCollection<GameInfo> Games { get; init; }
}

public sealed class HomeViewModel : ObservableObject
{
    private const int GamesPerRow = 12;

    private readonly AppSettings _settings;
    private CancellationTokenSource? _searchCts;
    private string _searchText = "";
    private string? _status;
    private bool _isBusy;
    private string? _searchTitle;

    public HomeViewModel(AppSettings settings)
    {
        _settings = settings;
        RefreshPrivateServers();
    }

    public ObservableCollection<GameSectionViewModel> Sections { get; } = new();

    /// <summary>The Friends tab's data, so Home can show "Friends playing now".</summary>
    public FriendsViewModel? Friends
    {
        get => _friends;
        set { _friends = value; OnPropertyChanged(); }
    }

    private FriendsViewModel? _friends;

    // ---------- Rejoin last server ----------

    /// <summary>The server you were last in (shown for 12 hours after leaving).</summary>
    public LastServer? LastServer =>
        _settings.LastServer is { } s && DateTime.Now - s.LeftAt < TimeSpan.FromHours(12) ? s : null;

    public bool HasLastServer => LastServer is not null;

    public string LastServerText => LastServer is { } s ? $"Left {PlaytimeStore.Ago(s.LeftAt)}" : "";

    public bool IsWaitingForServer => ServerWaiter.IsWaiting && LastServer is { } s && ServerWaiter.WaitingJobId == s.JobId;

    public string WaitButtonText => IsWaitingForServer ? "Stop waiting" : "Wait for a spot";

    public void RefreshLastServer()
    {
        foreach (var name in new[] { nameof(LastServer), nameof(HasLastServer), nameof(LastServerText), nameof(IsWaitingForServer), nameof(WaitButtonText) })
            OnPropertyChanged(name);
    }

    /// <summary>Saved private server links.</summary>
    public ObservableCollection<PrivateServer> PrivateServers { get; } = new();

    public void RefreshPrivateServers()
    {
        PrivateServers.Clear();
        foreach (var ps in _settings.PrivateServers) PrivateServers.Add(ps);
    }

    /// <summary>Favorites + recent, shown as icons in the top Quick Play bar.</summary>
    public ObservableCollection<GameInfo> QuickPlay { get; } = new();

    private GameDetailsViewModel? _selected;

    /// <summary>The game shown in the right-hand panel.</summary>
    public GameDetailsViewModel? Selected
    {
        get => _selected;
        set { _selected = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelection)); }
    }

    public bool HasSelection => _selected is not null;

    public bool HasQuickPlay => QuickPlay.Count > 0;

    /// <summary>Set by the window: turns a GameInfo into a details view model.</summary>
    public Func<GameInfo, GameDetailsViewModel>? CreateDetails { get; set; }
    public ObservableCollection<GameInfo> SearchResults { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { _searchText = value; OnPropertyChanged(); }
    }

    /// <summary>Non-null while search results are showing.</summary>
    public string? SearchTitle
    {
        get => _searchTitle;
        private set { _searchTitle = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsSearching)); }
    }

    public bool IsSearching => _searchTitle is not null;

    public string? Status
    {
        get => _status;
        private set { _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasStatus)); }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_status);

    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; OnPropertyChanged(); }
    }

    public string Greeting => DateTime.Now.Hour switch
    {
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening"
    };

    public async Task LoadAsync()
    {
        IsBusy = true;
        Status = null;
        Sections.Clear();

        // Your own games first: they come from local settings, so they show instantly.
        RebuildMyGames();

        try
        {
            var mine = Sections.SelectMany(s => s.Games).ToList();
            if (mine.Count > 0) await RobloxApi.UpdateDetailsAsync(mine);

            foreach (var (title, games) in await RobloxApi.GetHomeSortsAsync(maxSorts: 4))
                Sections.Add(new GameSectionViewModel { Title = title, Games = new(games.Take(GamesPerRow)) });

            await RobloxApi.FillIconsAsync(Sections.SelectMany(s => s.Games).ToList());

            // Pre-select something for the side panel, like Lunar's "last played".
            if (Selected is null && CreateDetails is not null)
            {
                var first = QuickPlay.FirstOrDefault() ?? Sections.SelectMany(s => s.Games).FirstOrDefault();
                if (first is not null) Selected = CreateDetails(first);
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Home load failed: {ex.Message}");
            Status = "Couldn't load games from Roblox. Check your connection and press Refresh.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Re-reads Favorites / Recently played from settings without touching the network rows.</summary>
    public void RebuildMyGames()
    {
        foreach (var old in Sections.Where(s => s.Title is "Favorites" or "Recently played").ToList())
            Sections.Remove(old);

        int insertAt = 0;
        AddSaved("Favorites", _settings.Favorites);
        AddSaved("Recently played", _settings.Recent);

        void AddSaved(string title, List<SavedGame> saved)
        {
            if (saved.Count == 0) return;
            var games = saved.Select(s => new GameInfo { UniverseId = s.UniverseId, PlaceId = s.PlaceId, Name = s.Name });
            Sections.Insert(insertAt++, new GameSectionViewModel { Title = title, Games = new(games) });
        }

        QuickPlay.Clear();
        foreach (var g in Sections.Take(insertAt).SelectMany(s => s.Games).DistinctBy(g => g.PlaceId).Take(8))
            QuickPlay.Add(g);
        OnPropertyChanged(nameof(HasQuickPlay));

        _ = RobloxApi.FillIconsAsync(Sections.Take(insertAt).SelectMany(s => s.Games).ToList())
            .ContinueWith(t => Paths.Log($"Icon load failed: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);
    }

    public async Task SearchAsync()
    {
        var query = SearchText.Trim();
        if (query.Length == 0) { ClearSearch(); return; }

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;

        SearchTitle = $"Results for \"{query}\"";
        SearchResults.Clear();
        IsBusy = true;
        Status = null;

        try
        {
            var results = await RobloxApi.SearchAsync(query, ct);
            if (ct.IsCancellationRequested) return;

            foreach (var g in results.Take(30)) SearchResults.Add(g);
            if (SearchResults.Count == 0) Status = "No games found.";
            await RobloxApi.FillIconsAsync(SearchResults.ToList(), ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Paths.Log($"Search failed: {ex.Message}");
            Status = "Search failed. Try again in a moment.";
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsBusy = false;
        }
    }

    public void ClearSearch()
    {
        _searchCts?.Cancel();
        SearchText = "";
        SearchTitle = null;
        SearchResults.Clear();
        Status = null;
        IsBusy = false;
    }
}
