using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Services;
using Nimbus.Views;

namespace Nimbus.ViewModels;

/// <summary>The Friends tab: your profile + avatar, and your friends with online status and Join.</summary>
public sealed class FriendsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private List<FriendInfo> _all = new();
    private bool _isBusy;
    private string? _status;
    private string _usernameInput = "";
    private string _filter = "";
    private string? _avatarUrl;
    private RobloxUser? _me;
    private long _friendsCount, _followersCount, _followingCount;
    private DateTime _lastPresence = DateTime.MinValue;
    private readonly Dictionary<long, PresenceKind> _previous = new();
    private bool _haveBaseline;
    private readonly System.Windows.Threading.DispatcherTimer _background = new() { Interval = TimeSpan.FromSeconds(60) };

    public FriendsViewModel(AppSettings settings)
    {
        _settings = settings;
        _background.Tick += async (_, _) => await RefreshPresenceAsync(force: true);
    }

    /// <summary>Raised when a friend goes from not-playing to in-game (for notifications).</summary>
    public event Action<FriendInfo>? FriendStartedPlaying;

    public bool HasLoaded { get; private set; }

    /// <summary>Loads friends in the background and keeps checking who's playing, even with the tab closed.</summary>
    public async Task StartBackgroundAsync()
    {
        if (!IsSignedIn) return;
        if (!HasLoaded) await LoadAsync();
        _background.Start();
    }

    public ObservableCollection<FriendInfo> Friends { get; } = new();

    /// <summary>Friends in a game right now (ignores the search box). Shown on Home too.</summary>
    public ObservableCollection<FriendInfo> PlayingNow { get; } = new();

    public bool HasPlayingNow => PlayingNow.Count > 0;

    /// <summary>Friends who are online but not in a game (on the Roblox app/website, or in Studio). Shown on Home.</summary>
    public ObservableCollection<FriendInfo> OnlineNow { get; } = new();

    public bool HasOnlineNow => OnlineNow.Count > 0;

    // ---------- state ----------
    public bool IsSignedIn => _settings.RobloxUserId is not null;
    public bool IsBusy { get => _isBusy; private set { _isBusy = value; OnPropertyChanged(); } }
    public string? Status { get => _status; private set { _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasStatus)); } }
    public bool HasStatus => !string.IsNullOrEmpty(_status);

    public string UsernameInput { get => _usernameInput; set { _usernameInput = value; OnPropertyChanged(); } }

    public string Filter
    {
        get => _filter;
        set { _filter = value; OnPropertyChanged(); ApplyFilter(); }
    }

    // ---------- profile ----------
    public string DisplayName => _me?.DisplayName ?? "";
    public string Handle => _me is null ? "" : $"@{_me.Name}";
    public string? Bio => string.IsNullOrWhiteSpace(_me?.Description) ? null : _me!.Description;
    public string? AvatarUrl { get => _avatarUrl; private set { _avatarUrl = value; OnPropertyChanged(); } }
    public string FriendsCount => Format.Compact(_friendsCount);
    public string FollowersCount => Format.Compact(_followersCount);
    public string FollowingCount => Format.Compact(_followingCount);
    public long? UserId => _settings.RobloxUserId;

    public string Summary
    {
        get
        {
            int inGame = _all.Count(f => f.Presence == PresenceKind.InGame);
            int online = _all.Count(f => f.Presence is PresenceKind.Online or PresenceKind.InStudio);
            return $"{inGame} in game · {online} online · {_all.Count} friends";
        }
    }

    // ---------- actions ----------

    public async Task SignInAsync()
    {
        var name = UsernameInput.Trim();
        if (name.Length < 3) { Status = "Enter your Roblox username."; return; }

        IsBusy = true;
        Status = null;
        try
        {
            var user = await RobloxUsers.FindByUsernameAsync(name);
            if (user is null) { Status = $"No Roblox user called \"{name}\"."; return; }

            _settings.RobloxUserId = user.Id;
            SettingsStore.Save(_settings);
            _haveBaseline = false;
            _previous.Clear();
            OnPropertyChanged(nameof(IsSignedIn));
            OnPropertyChanged(nameof(UserId));
        }
        catch (Exception ex)
        {
            Paths.Log($"Username lookup failed: {ex.Message}");
            Status = "Couldn't reach Roblox. Try again in a moment.";
            return;
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
    }

    public void SignOut()
    {
        _settings.RobloxUserId = null;
        SettingsStore.Save(_settings);
        _background.Stop();
        HasLoaded = false;
        _haveBaseline = false;
        _previous.Clear();
        _me = null;
        _all = new();
        Friends.Clear();
        AvatarUrl = null;
        UsernameInput = "";
        Status = null;
        RaiseProfile();
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(UserId));
    }

    public async Task LoadAsync()
    {
        if (_settings.RobloxUserId is not { } id || IsBusy) return;
        IsBusy = true;
        Status = null;

        try
        {
            // Profile first so the top of the page fills in quickly.
            _me = await RobloxUsers.GetUserAsync(id);
            AvatarUrl = await RobloxUsers.GetAvatarUrlAsync(id);
            _friendsCount = await RobloxUsers.GetCountAsync(id, "friends");
            _followersCount = await RobloxUsers.GetCountAsync(id, "followers");
            _followingCount = await RobloxUsers.GetCountAsync(id, "followings");
            RaiseProfile();
        }
        catch (Exception ex)
        {
            Paths.Log($"Profile load failed: {ex.Message}");
            Status = ex is RateLimitedException ? ex.Message : "Couldn't load your profile. Press Refresh to try again.";
            IsBusy = false;
            return;
        }

        try
        {
            List<long> ids;
            bool isPrivate = false;
            try
            {
                ids = await RobloxUsers.GetFriendIdsAsync(id);
            }
            catch (FriendsListPrivateException)
            {
                ids = new();
                isPrivate = true;
            }

            var tracked = _settings.TrackedFriends.Where(t => !ids.Contains(t));
            _all = ids.Select(i => new FriendInfo { Id = i })
                      .Concat(tracked.Select(i => new FriendInfo { Id = i, IsTracked = true }))
                      .ToList();

            if (_all.Count > 0)
            {
                await RobloxUsers.FillNamesAsync(_all);
                await RefreshPresenceAsync(force: true);
            }
            else ApplyFilter();

            Status = isPrivate && _settings.TrackedFriends.Count == 0
                ? "Your Roblox friends list is set to private, so Roblox only shows it to signed-in people, and Nimbus never asks for your login. Use \"Add friend\" to add friends by username: you'll still see when they're online, get alerts and be able to join them."
                : isPrivate
                    ? "Your Roblox friends list is private, so only friends you've added here are shown."
                    : _all.Count == 0 ? "No friends to show yet." : null;

            if (_all.Count > 0) await RobloxUsers.FillHeadshotsAsync(_all);
            HasLoaded = true;
            _background.Start();
        }
        catch (Exception ex)
        {
            Paths.Log($"Friends load failed: {ex.Message}");
            Status = ex is RateLimitedException ? ex.Message : "Couldn't load your friends. Press Refresh to try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Adds friends by username (works even when your friends list is private). Accepts one name
    /// or many separated by commas, spaces or new lines. Returns a message for the user, or null.
    /// </summary>
    public async Task<string?> AddFriendsAsync(string input)
    {
        var names = input.Split(new[] { ',', ' ', '\n', '\r', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                         .Select(n => n.Trim().TrimStart('@'))
                         .Where(n => n.Length >= 3)
                         .ToList();
        if (names.Count == 0) return "Type at least one username.";

        try
        {
            var users = await RobloxUsers.FindByUsernamesAsync(names);
            var added = new List<FriendInfo>();
            foreach (var user in users)
            {
                if (user.Id == _settings.RobloxUserId || _all.Any(f => f.Id == user.Id)) continue;
                _settings.TrackedFriends.Add(user.Id);
                var friend = new FriendInfo { Id = user.Id, IsTracked = true, Name = user.Name, DisplayName = user.DisplayName };
                _all.Add(friend);
                _previous[friend.Id] = PresenceKind.InGame; // don't pop an alert for someone you just added
                added.Add(friend);
            }
            SettingsStore.Save(_settings);

            if (added.Count > 0)
            {
                await RobloxUsers.FillHeadshotsAsync(added);
                await RefreshPresenceAsync(force: true);
                if (Status is not null && Status.StartsWith("Your Roblox friends list is set to private", StringComparison.Ordinal))
                    Status = "Your Roblox friends list is private, so only friends you've added here are shown.";
            }

            var missing = names.Where(n => !users.Any(u => u.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            return missing.Count == 0 ? null
                : $"Added {added.Count}. Couldn't find: {string.Join(", ", missing)}. Use usernames, not display names.";
        }
        catch (Exception ex)
        {
            Paths.Log($"Add friends failed: {ex.Message}");
            return "Couldn't reach Roblox. Try again in a moment.";
        }
    }

    public void RemoveTracked(FriendInfo friend)
    {
        if (!friend.IsTracked) return;
        _settings.TrackedFriends.Remove(friend.Id);
        SettingsStore.Save(_settings);
        _all.Remove(friend);
        _previous.Remove(friend.Id);
        ApplyFilter();
    }

    /// <summary>Updates who's online. Throttled so leaving the tab open doesn't hammer Roblox.</summary>
    public async Task RefreshPresenceAsync(bool force = false)
    {
        if (_all.Count == 0) return;
        if (!force && DateTime.Now - _lastPresence < TimeSpan.FromSeconds(30)) return;
        _lastPresence = DateTime.Now;

        try
        {
            await RobloxUsers.FillPresenceAsync(_all);
        }
        catch (Exception ex)
        {
            Paths.Log($"Presence failed: {ex.Message}");
            return;
        }

        // Who just started playing? (Skip the very first check, or everyone online would pop up.)
        foreach (var f in _all)
        {
            _previous.TryGetValue(f.Id, out var before);
            if (_haveBaseline && f.Presence == PresenceKind.InGame && before != PresenceKind.InGame)
                FriendStartedPlaying?.Invoke(f);
            _previous[f.Id] = f.Presence;
        }
        _haveBaseline = true;
        ApplyFilter();
    }

    // ---------- favourites + follow ----------

    /// <summary>Star / un-star a friend (favourites are pinned to the top).</summary>
    public void ToggleFavorite(FriendInfo f)
    {
        f.IsFavorite = !f.IsFavorite;
        _settings.FavoriteFriends.Remove(f.Id);
        if (f.IsFavorite) _settings.FavoriteFriends.Add(f.Id);
        SettingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Follow: join this friend automatically as soon as they start playing.</summary>
    public void ToggleFollow(FriendInfo f)
    {
        f.IsFollowing = !f.IsFollowing;
        if (f.IsFollowing)
        {
            var name = string.IsNullOrEmpty(f.DisplayName) ? f.Name : f.DisplayName;
            ToastWindow.Notify($"Following {name}", "Nimbus will join them as soon as they start playing.", f.HeadshotUrl, seconds: 5);
        }
        // Check more often while following someone, so you join them quickly.
        _background.Interval = _all.Any(x => x.IsFollowing) ? TimeSpan.FromSeconds(15) : TimeSpan.FromSeconds(60);
        if (!_background.IsEnabled && _all.Count > 0) _background.Start();
    }

    private void ApplyFilter()
    {
        var q = _filter.Trim();
        foreach (var f in _all) f.IsFavorite = _settings.FavoriteFriends.Contains(f.Id);
        var shown = _all
            .Where(f => q.Length == 0
                        || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || f.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.IsFavorite)
            .ThenBy(f => f.SortRank)
            .ThenBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase);

        Friends.Clear();
        foreach (var f in shown) Friends.Add(f);

        PlayingNow.Clear();
        foreach (var f in _all.Where(f => f.IsInGame).OrderByDescending(f => f.IsFavorite).ThenBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase))
            PlayingNow.Add(f);
        OnPropertyChanged(nameof(HasPlayingNow));

        OnlineNow.Clear();
        foreach (var f in _all.Where(f => f.Presence is PresenceKind.Online or PresenceKind.InStudio)
                              .OrderByDescending(f => f.IsFavorite).ThenBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase))
            OnlineNow.Add(f);
        OnPropertyChanged(nameof(HasOnlineNow));
        OnPropertyChanged(nameof(Summary));
    }

    private void RaiseProfile()
    {
        foreach (var name in new[] { nameof(DisplayName), nameof(Handle), nameof(Bio), nameof(FriendsCount),
                                     nameof(FollowersCount), nameof(FollowingCount), nameof(Summary) })
            OnPropertyChanged(name);
    }
}
