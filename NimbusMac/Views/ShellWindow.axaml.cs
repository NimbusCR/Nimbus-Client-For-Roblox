using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Nimbus.Games;
using Nimbus.Mac;
using Nimbus.Overlay;
using Nimbus.Services;
using Nimbus.Tweaks;
using Nimbus.ViewModels;

namespace Nimbus.Views;

/// <summary>
/// The main window and the hub for the app's background services (menu bar icon, hotkeys,
/// game activity, friend alerts). It hides instead of closing; the app quits from the menu bar
/// icon or with ⌘Q.
/// </summary>
public partial class ShellWindow : Window
{
    private readonly AppSettings _settings;
    private readonly ShellViewModel _vm;
    private readonly HomeViewModel _home;
    private readonly FriendsViewModel _friends;
    private readonly StatsViewModel _stats;
    private readonly GeneralSettingsViewModel _general;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly MusicPlayer _music;
    private readonly AmbienceViewModel _ambience;
    private readonly Hotkeys _hotkeys;
    private readonly TrayIcon _tray;
    private readonly NativeMenu _trayMenu = new();
    private readonly ActivityHub _activity;
    private bool _homeLoaded;
    private bool _launching;

    public ShellWindow() : this(new AppSettings()) { } // for the XAML previewer

    public ShellWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        _vm = new ShellViewModel(settings);
        _home = new HomeViewModel(settings);
        _friends = new FriendsViewModel(settings);
        _stats = new StatsViewModel();
        VersionLabel.Text = Updater.CurrentVersionText;

        DataContext = _vm;
        HomePage.DataContext = _home;
        TopBar.DataContext = _home;
        ModsPage.DataContext = new ModsViewModel();
        FriendsPage.DataContext = _friends;
        StatsPage.DataContext = _stats;
        OverlayPage.DataContext = new OverlayViewModel(settings);
        OverlayPage.ThemesSection.DataContext = new ThemesViewModel(settings);

        // ---- background picture ----
        ShowBackgroundPicture();
        ThemeManager.BackgroundChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(ShowBackgroundPicture);
        ThemeManager.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(ShowBackgroundPicture); // the dimming uses the theme's colour

        // ---- music + leaves ----
        _music = new MusicPlayer(settings);
        _ambience = new AmbienceViewModel(settings, _music);
        Leaves.DataContext = _ambience;
        MusicButton.DataContext = _ambience;
        AmbienceSettings.DataContext = _ambience;
        OverlayManager.RobloxStateChanged += OnRobloxStateChanged;

        // Rail glow follows the season.
        ApplyRailGlow();
        ThemeManager.Changed += ApplyRailGlow;

        // ---- background services ----
        _hotkeys = new Hotkeys();
        _hotkeys.AddCtrlShift(MacKeys.O, 'O', "Show / hide the keystrokes overlay", ToggleOverlay);
        _hotkeys.AddCtrlShift(MacKeys.B, 'B', "Open the server browser", OpenServerBrowserHotkey);
        _hotkeys.AddCtrlShift(MacKeys.M, 'M', "Mute / unmute music", ToggleMusicHotkey);
        if (!OperatingSystem.IsMacOS())
            HotkeyHint.Text = "Global hotkeys only work in the Mac build. Inside Nimbus, Ctrl + K jumps to search.";

        // The game tracker must exist before the menu bar menu: the menu's "Rejoin last server"
        // item asks it whether you're in a game (building the menu first crashed on startup).
        _activity = new ActivityHub();
        _activity.InGameChanged += inGame => _music.SetInGame(inGame);
        _activity.Start();
        _tray = CreateTrayIcon();

        _general = new GeneralSettingsViewModel(settings, _hotkeys.Bindings, () => _activity.UpdateDiscordAsync());
        GeneralSettings.DataContext = _general;

        // ---- home ----
        _home.CreateDetails = game =>
        {
            var details = new GameDetailsViewModel(game, settings);
            details.FavoritesChanged += _home.RebuildMyGames;
            return details;
        };
        HomePage.GameSelected += game => _home.Selected = _home.CreateDetails(game);
        HomePage.PlayRequested += PlayAsync;
        HomePage.ServersRequested += OpenServers;
        HomePage.AddServerRequested += AddPrivateServer;
        HomePage.JoinServerRequested += JoinPrivateServer;
        HomePage.RemoveServerRequested += RemovePrivateServer;
        _home.Friends = _friends;
        HomePage.JoinFriendRequested += friend => Launch(RobloxUsers.JoinLink(friend.Id), game: null);

        GamePanel.CloseRequested += CloseServers;
        GamePanel.LaunchRequested += (game, link) => Launch(link, game.ToSaved());
        GamePanel.WaitRequested += (game, server) =>
        {
            var saved = game.ToSaved();
            ServerWaiter.Start(game.Game.PlaceId, server.Id, game.Game.Name, link => Launch(link, saved));
            CloseServers();
        };

        // ---- rejoin last server / wait for a spot ----
        HomePage.RejoinRequested += s => Launch(Format.LaunchLink(s.PlaceId, s.JobId), game: null);
        HomePage.WaitForSpotRequested += s =>
        {
            if (ServerWaiter.IsWaiting && ServerWaiter.WaitingJobId == s.JobId) ServerWaiter.Cancel();
            else ServerWaiter.Start(s.PlaceId, s.JobId, s.Name, link => Launch(link, game: null));
        };
        ServerWaiter.Changed += () => _home.RefreshLastServer();
        _activity.LastServerChanged += () => Dispatcher.UIThread.Post(_home.RefreshLastServer);

        // ---- follow a friend ----
        HomePage.FollowFriendRequested += f => _friends.ToggleFollow(f);
        FriendsPage.FollowRequested += f => _friends.ToggleFollow(f);
        FriendsPage.FavoriteRequested += f => _friends.ToggleFavorite(f);

        // ---- friends ----
        FriendsPage.JoinRequested += link => Launch(link, game: null);
        _friends.FriendStartedPlaying += OnFriendStartedPlaying;
        _ = _friends.StartBackgroundAsync();

        // ---- window behaviour ----
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        PropertyChanged += async (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (!IsVisible) { _music.WindowClosed(); return; }
            UpdateStatus();
            _music.SetInGame(_activity.IsInGame);
            _music.WindowOpened();
            if (!_homeLoaded) { _homeLoaded = true; await _home.LoadAsync(); }
        };
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Closing += OnClosing;

        // Quietly look for a Nimbus update shortly after startup.
        DispatcherTimer.RunOnce(async () =>
        {
            await _general.CheckForUpdatesAsync(quiet: true);
            if (_general.UpdateAvailable)
                ToastWindow.Notify("A Nimbus update is ready", "Open Settings to install it.", actionLabel: "Open",
                    action: () => { ShowAndActivate(); NavSettings.IsChecked = true; });
        }, TimeSpan.FromSeconds(10));
    }

    private void ApplyRailGlow()
    {
        var c = ThemeManager.RailGlow;
        RailLine.BoxShadow = new BoxShadows(new BoxShadow
        {
            Blur = 12,
            Spread = 0,
            Color = Color.FromArgb(204, c.R, c.G, c.B),
        });
    }

    // ---------------- Show / hide / quit ----------------

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;  // bring to front even if another app is focused
        Topmost = false;
        Focus();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (App.IsQuitting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;

        // The red close button hides Nimbus. Quit: menu bar icon → Quit Nimbus, or ⌘Q.
        e.Cancel = true;
        Hide();
        if (!_settings.CloseToTray)
        {
            // "Keep Nimbus in the menu bar" is off: closing the window quits (unless Roblox
            // needs the overlay, which ExitIfIdle handles).
            Dispatcher.UIThread.Post(OverlayManager.ExitIfIdle);
            return;
        }
        if (!_settings.HasSeenTrayHint)
        {
            _settings.HasSeenTrayHint = true;
            SettingsStore.Save(_settings);
            ToastWindow.Notify("Nimbus is still running", "Click the Nimbus icon in the menu bar for Quick Play or Quit.");
        }
    }

    /// <summary>After a game was started from the website: update Recently played / Quick Play.</summary>
    public void RefreshMyGames() => _home.RebuildMyGames();

    /// <summary>A game was started from the website (roblox-player: link).</summary>
    public void NotifyExternalLaunch(string link) => _activity.NotifyLaunched(link);

    /// <summary>Called once when the app exits.</summary>
    public void DisposeServices()
    {
        _statusTimer.Stop();
        OverlayManager.RobloxStateChanged -= OnRobloxStateChanged;
        _music.WindowClosed();
        _activity.Dispose();
        _hotkeys.Dispose();
        _tray.IsVisible = false;
        _tray.Dispose();
    }

    // ---------------- Menu bar icon ----------------

    private TrayIcon CreateTrayIcon()
    {
        var tray = new TrayIcon
        {
            ToolTipText = "Nimbus",
            Menu = _trayMenu,
            IsVisible = true,
        };
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://Nimbus/Assets/nimbus.png"));
            tray.Icon = new WindowIcon(stream);
        }
        catch (Exception ex) { Paths.Log($"Tray icon failed: {ex.Message}"); }

        // On a Mac, clicking the icon opens the menu; on Windows (testing) a click opens Nimbus.
        tray.Clicked += (_, _) => { if (!OperatingSystem.IsMacOS()) ShowAndActivate(); };
        _trayMenu.NeedsUpdate += (_, _) => BuildTrayMenu();
        BuildTrayMenu();

        if (Application.Current is { } app)
            TrayIcon.SetIcons(app, new TrayIcons { tray });
        return tray;
    }

    private void BuildTrayMenu()
    {
        _trayMenu.Items.Clear();

        NativeMenuItem Item(string header, Action click, bool enabled = true)
        {
            var item = new NativeMenuItem(header) { IsEnabled = enabled };
            item.Click += (_, _) => Dispatcher.UIThread.Post(click);
            return item;
        }

        _trayMenu.Items.Add(Item("Open Nimbus", ShowAndActivate));
        _trayMenu.Items.Add(Item("Open Roblox", () => Launch(link: null, game: null)));
        _trayMenu.Items.Add(new NativeMenuItemSeparator());

        _trayMenu.Items.Add(new NativeMenuItem("QUICK PLAY") { IsEnabled = false });
        if (_home.QuickPlay.Count == 0)
            _trayMenu.Items.Add(new NativeMenuItem("  (favorite or play a game first)") { IsEnabled = false });
        foreach (var game in _home.QuickPlay.Take(8).ToList())
            _trayMenu.Items.Add(Item("  ▶  " + game.Name, () => QuickPlay(game)));

        _trayMenu.Items.Add(new NativeMenuItemSeparator());
        _trayMenu.Items.Add(Item(_settings.MusicEnabled ? "Pause music" : "Play music", () => { _ambience.ToggleMusic(); BuildTrayMenu(); }));
        _trayMenu.Items.Add(Item(_settings.Overlay.Enabled ? "Hide keystrokes overlay" : "Show keystrokes overlay", () => { ToggleOverlay(); BuildTrayMenu(); }));
        if (_settings.LastServer is { } last && _activity?.IsInGame != true)
            _trayMenu.Items.Add(Item($"Rejoin {last.Name}", () => Launch(Format.LaunchLink(last.PlaceId, last.JobId), game: null)));
        if (ServerWaiter.IsWaiting)
            _trayMenu.Items.Add(Item($"Stop waiting for a spot ({ServerWaiter.WaitingName})", () => { ServerWaiter.Cancel(); BuildTrayMenu(); }));
        if (ServerSearch.IsSearching)
            _trayMenu.Items.Add(Item($"Stop looking for server {ServerSearch.ShortId}", () => { ServerSearch.Cancel(); BuildTrayMenu(); }));
        _trayMenu.Items.Add(new NativeMenuItemSeparator());
        _trayMenu.Items.Add(Item("Settings…", () => { ShowAndActivate(); NavSettings.IsChecked = true; }));
        _trayMenu.Items.Add(Item("Quit Nimbus", App.Quit));
    }

    // ---------------- Navigation + keyboard ----------------

    private void Nav_Changed(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true } button) return;
        // Fires during InitializeComponent, before the pages exist.
        if (HomePage is null || FriendsPage is null || StatsPage is null || TweaksPage is null
            || ModsPage is null || OverlayPage is null || SettingsPage is null) return;

        Control page = button.Name switch
        {
            nameof(NavFriends) => FriendsPage,
            nameof(NavStats) => StatsPage,
            nameof(NavTweaks) => TweaksPage,
            nameof(NavMods) => ModsPage,
            nameof(NavOverlay) => OverlayPage,
            nameof(NavSettings) => SettingsPage,
            _ => HomePage,
        };

        foreach (var p in new Control[] { HomePage, FriendsPage, StatsPage, TweaksPage, ModsPage, OverlayPage, SettingsPage })
            p.IsVisible = p == page;
    }

    /// <summary>⌘ on a Mac, Ctrl elsewhere.</summary>
    private static KeyModifiers CommandKey => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && e.KeyModifiers == CommandKey)
        {
            NavHome.IsChecked = true;
            CloseServers();
            Dispatcher.UIThread.Post(HomePage.FocusSearch, DispatcherPriority.Input);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && GamePanel.IsVisible)
        {
            CloseServers();
            e.Handled = true;
        }
        else if (e.Key == Key.F11
                 || (e.Key == Key.F && e.KeyModifiers == (KeyModifiers.Meta | KeyModifiers.Control))
                 || (e.Key == Key.Escape && WindowState == WindowState.FullScreen))
        {
            ToggleFullscreen();
            e.Handled = true;
        }
    }

    // ---------------- Fullscreen (⌃⌘F / F11 / green button) ----------------

    private WindowState _stateBeforeFullscreen = WindowState.Normal;

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullscreen;
            return;
        }
        _stateBeforeFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
        WindowState = WindowState.FullScreen;
        ToastWindow.Notify("Full screen", OperatingSystem.IsMacOS()
            ? "Press ⌃⌘F or Esc to leave full screen."
            : "Press F11 or Esc to leave full screen.", seconds: 3);
    }

    // ---------------- Hotkeys ----------------

    private void ToggleOverlay()
    {
        _settings.Overlay.Enabled = !_settings.Overlay.Enabled;
        SettingsStore.Save(_settings);
        OverlayManager.Refresh();
        ToastWindow.Notify(_settings.Overlay.Enabled ? "Keystrokes overlay on" : "Keystrokes overlay off", seconds: 2);
    }

    private void ToggleMusicHotkey()
    {
        _ambience.ToggleMusic();
        ToastWindow.Notify(_settings.MusicEnabled ? "Music on" : "Music muted", _music.TrackName, seconds: 2);
    }

    private void OpenServerBrowserHotkey()
    {
        ShowAndActivate();
        NavHome.IsChecked = true;

        // Prefer the game you're in right now, otherwise the one selected on Home.
        if (_activity.CurrentGame is { } playing && _home.CreateDetails is { } create)
            OpenServers(create(playing));
        else if (_home.Selected is { } selected)
            OpenServers(selected);
    }

    // ---------------- Status pill + music ----------------

    private void OnRobloxStateChanged(bool running)
    {
        UpdateStatus();
        _tray.ToolTipText = running ? "Nimbus · Roblox running" : "Nimbus";
    }

    private void Music_Click(object? sender, RoutedEventArgs e) => _ambience.ToggleMusic();

    private void DefaultMusic_Click(object? sender, RoutedEventArgs e) => _ambience.UseDefault();

    private async void ChooseMusic_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose your music",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Audio files")
                {
                    Patterns = new[] { "*.mp3", "*.m4a", "*.aac", "*.wav", "*.aiff", "*.aif", "*.caf" },
                    AppleUniformTypeIdentifiers = new[] { "public.audio" },
                },
            },
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;

        try
        {
            _ambience.UseFile(path);
        }
        catch (Exception ex)
        {
            Paths.Log($"Music file failed: {ex}");
            await PromptWindow.Tell(this, "Nimbus", $"Couldn't use that file: {ex.Message}");
        }
    }

    private void UpdateStatus()
    {
        bool running = OverlayManager.IsRobloxRunning;
        var game = _activity?.CurrentGame;
        StatusText.Text = !running ? "Roblox closed"
                        : game is not null ? $"Playing {game.Name}"
                        : "Roblox running";
        StatusDot.Classes.Set("running", running);
        StatusText.Classes.Set("running", running);
        _home?.RefreshLastServer(); // keeps "Left 5m ago" current
        if (_activity is not null) PlaytimeGoal.Check(_settings, _activity.CurrentSessionStart);
    }

    // ---------------- Games ----------------

    private async void PlayAsync(GameDetailsViewModel game)
    {
        var link = await game.GetPlayLinkAsync();
        Launch(link, game.ToSaved());
    }

    private void QuickPlay(GameInfo game)
    {
        if (_home.CreateDetails is { } create) PlayAsync(create(game));
    }

    private void QuickPlay_Tapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: GameInfo game }) QuickPlay(game);
    }

    private async void OpenServers(GameDetailsViewModel game)
    {
        GamePanel.DataContext = game;
        GamePanel.IsVisible = true;
        await game.LoadServersAsync();
    }

    private void CloseServers()
    {
        GamePanel.IsVisible = false;
        GamePanel.DataContext = null;
    }

    /// <summary>Shows the install/launch window, then updates Recently played etc.</summary>
    private async void Launch(string? link, SavedGame? game)
    {
        if (_launching) return; // one launch at a time
        _launching = true;
        try
        {
            var window = new LaunchWindow(_settings, link);
            await ShowLaunchWindowAsync(window);

            if (window.Succeeded) _activity.NotifyLaunched(link);

            if (game is not null && window.Succeeded)
            {
                _settings.AddRecent(game);
                SettingsStore.Save(_settings);
                _home.RebuildMyGames();
                CloseServers();
            }
            _home.Selected?.RefreshPlayTime();
            _vm.RefreshInstallInfo();
            OverlayManager.Update();
            UpdateStatus();
        }
        catch (Exception ex)
        {
            Paths.Log($"Launch failed: {ex}");
        }
        finally
        {
            _launching = false;
        }
    }

    /// <summary>A dialog over the main window if it's open, otherwise a free window (launched from the menu bar).</summary>
    private Task ShowLaunchWindowAsync(Window window)
    {
        if (IsVisible) return window.ShowDialog(this);

        var done = new TaskCompletionSource();
        window.Closed += (_, _) => done.TrySetResult();
        window.Show();
        return done.Task;
    }

    // ---------------- Friends ----------------

    private void OnFriendStartedPlaying(FriendInfo friend)
    {
        var name = string.IsNullOrEmpty(friend.DisplayName) ? friend.Name : friend.DisplayName;

        // Following: join them automatically (once), unless you're already in a game.
        if (friend.IsFollowing)
        {
            _friends.ToggleFollow(friend); // stop following now that they're in
            if (_activity.IsInGame)
            {
                ToastWindow.Notify($"{name} started playing", "You're already in a game, so Nimbus didn't join.", friend.HeadshotUrl,
                    actionLabel: "Join", action: () => Launch(RobloxUsers.JoinLink(friend.Id), game: null), seconds: 12);
            }
            else
            {
                ToastWindow.Notify($"Joining {name}...", "They just started playing.", friend.HeadshotUrl, seconds: 5);
                Launch(RobloxUsers.JoinLink(friend.Id), game: null);
            }
            return;
        }

        if (!_settings.FriendNotifications) return;
        if (_settings.FriendNotificationsFavoritesOnly && !friend.IsFavorite) return;
        var where = friend.GameName is { } g ? $"Playing {g}"
                  : string.IsNullOrWhiteSpace(friend.Location) ? "Jump in and play together?" : $"Playing {friend.Location}";
        ToastWindow.Notify($"{name} just started playing", where, friend.HeadshotUrl,
            actionLabel: "Join", action: () => Launch(RobloxUsers.JoinLink(friend.Id), game: null), seconds: 10);
    }

    // ---------------- Private servers ----------------

    private async void AddPrivateServer()
    {
        var result = await PromptWindow.Ask(this, "Add a private server",
            "Paste a private server link from Roblox (the \"Copy Link\" button on a server). Nimbus keeps it here for one-click joining.",
            "Name", "Private server link", okText: "Save",
            validate: (name, link) =>
                name.Length == 0 ? "Give it a name, like \"Squad server\"." :
                !PrivateServers.LooksValid(link) ? "That doesn't look like a Roblox private server link." : null);
        if (result is not { } r) return;

        _settings.PrivateServers.Add(new PrivateServer(r.First, r.Second));
        SettingsStore.Save(_settings);
        _home.RefreshPrivateServers();
    }

    private void JoinPrivateServer(PrivateServer server)
    {
        if (PrivateServers.ToDeepLink(server.Link) is { } deepLink)
            Launch(deepLink, game: null);
        else
            // Share links are unlocked by roblox.com (you're signed in there), which then starts the game via Nimbus.
            Paths.Open(server.Link);
    }

    private void RemovePrivateServer(PrivateServer server)
    {
        _settings.PrivateServers.Remove(server);
        SettingsStore.Save(_settings);
        _home.RefreshPrivateServers();
    }

    // ---------------- Tweaks / settings ----------------

    private void Preset_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string name }) _vm.ApplyPreset(name);
    }

    private void Reset_Click(object? sender, RoutedEventArgs e) => _vm.ResetAll();

    private async void ShareCode_Click(object? sender, RoutedEventArgs e)
    {
        var code = PresetCodes.Encode(_settings.Selections);
        try
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(code);
        }
        catch { /* clipboard busy */ }
        ToastWindow.Notify("Tweak code copied", "Send it to a friend; they paste it with Import code.", seconds: 4);
    }

    private async void ImportCode_Click(object? sender, RoutedEventArgs e)
    {
        var result = await PromptWindow.Ask(this, "Import tweaks", "Paste a code that starts with NIMBUS-. It replaces your current tweaks.",
            "Code", okText: "Import",
            validate: (code, _) => PresetCodes.Decode(code) is null ? "That isn't a valid Nimbus code." : null);
        if (result is not { } r || PresetCodes.Decode(r.First) is not { } selections) return;

        _vm.ApplySelections(selections);
        ToastWindow.Notify("Tweaks imported", $"{selections.Count} tweak(s) applied.", seconds: 3);
    }

    private void Launch_Click(object? sender, RoutedEventArgs e) => Launch(link: null, game: null);

    private void OpenFolder_Click(object? sender, RoutedEventArgs e)
    {
        Paths.Ensure();
        Paths.Open(Paths.Root);
    }

    private async void FixRoblox_Click(object? sender, RoutedEventArgs e)
    {
        var ok = await PromptWindow.Confirm(this, "Fix Roblox",
            "This closes Roblox if it's open, deletes Nimbus's copy of Roblox and its cache, and downloads a fresh one.\n\nYour tweaks, mods and settings are kept. Continue?",
            okText: "Fix Roblox");
        if (!ok) return;

        await new LaunchWindow(_settings, launchLink: null, repair: true).ShowDialog(this);
        _vm.RefreshInstallInfo();
    }

    private void RestartTheme_Click(object? sender, RoutedEventArgs e) => App.Restart();

    private string? _shownBackground;

    /// <summary>Shows (or hides) the picture chosen in Customizations, dimmed with the theme's colour.</summary>
    private void ShowBackgroundPicture()
    {
        var path = _settings.BackgroundImage;
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            (BackgroundPicture.Source as IDisposable)?.Dispose();
            BackgroundPicture.Source = null;
            _shownBackground = null;
            BackgroundPicture.IsVisible = BackgroundDim.IsVisible = false;
            return;
        }
        try
        {
            if (_shownBackground != path)
            {
                using var stream = System.IO.File.OpenRead(path);
                // Big photos would otherwise eat memory; 2560 px wide is plenty for a window.
                var bitmap = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 2560);
                (BackgroundPicture.Source as IDisposable)?.Dispose();
                BackgroundPicture.Source = bitmap;
                _shownBackground = path;
            }
            // Brightness 1 = no dimming; lower values lay more of the theme's background colour on top.
            BackgroundDim.Background = new Avalonia.Media.SolidColorBrush(ThemeManager.C(ThemeManager.Info.Palette.Bg));
            BackgroundDim.Opacity = 1 - Math.Clamp(_settings.BackgroundBrightness, 0.1, 1.0);
            BackgroundPicture.IsVisible = BackgroundDim.IsVisible = true;
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't show background picture: {ex.Message}");
            BackgroundPicture.IsVisible = BackgroundDim.IsVisible = false;
        }
    }

    private async void CheckUpdates_Click(object? sender, RoutedEventArgs e) => await _general.CheckForUpdatesAsync();

    private async void InstallUpdate_Click(object? sender, RoutedEventArgs e) => await _general.InstallUpdateAsync();
}
