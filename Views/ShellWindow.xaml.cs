using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nimbus.Games;
using Nimbus.Overlay;
using Nimbus.Services;
using Nimbus.Tweaks;
using Nimbus.ViewModels;

namespace Nimbus.Views;

/// <summary>
/// The main window and the hub for the app's background services (tray, hotkeys, game
/// activity, friend alerts). It hides instead of closing; the app exits from the tray menu.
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
    private readonly NativeHost _host;
    private readonly Hotkeys _hotkeys;
    private readonly TrayIcon _tray;
    private readonly ActivityHub _activity;
    private bool _homeLoaded;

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
        ThemeManager.BackgroundChanged += () => Dispatcher.InvokeAsync(ShowBackgroundPicture);
        ThemeManager.Changed += () => Dispatcher.InvokeAsync(ShowBackgroundPicture); // the dimming uses the theme's colour

        // ---- music + leaves ----
        _music = new MusicPlayer(settings);
        _ambience = new AmbienceViewModel(settings, _music);
        Leaves.DataContext = _ambience;
        MusicButton.DataContext = _ambience;
        AmbienceSettings.DataContext = _ambience;
        OverlayManager.RobloxStateChanged += OnRobloxStateChanged;

        // Rail glow follows the season.
        RailGlow.Color = ThemeManager.RailGlow;
        ThemeManager.Changed += () => RailGlow.Color = ThemeManager.RailGlow;

        // ---- background services ----
        _host = new NativeHost();
        _hotkeys = new Hotkeys(_host);
        _hotkeys.AddCtrlShift('O', "Show / hide the keystrokes overlay", ToggleOverlay);
        _hotkeys.AddCtrlShift('B', "Open the server browser", OpenServerBrowserHotkey);
        _hotkeys.AddCtrlShift('M', "Mute / unmute music", ToggleMusicHotkey);
        _tray = new TrayIcon(_host, BuildTrayMenu, ShowAndActivate);
        _activity = new ActivityHub();
        _activity.InGameChanged += inGame => _music.SetInGame(inGame);
        _activity.Start();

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
        _activity.LastServerChanged += () => Dispatcher.InvokeAsync(_home.RefreshLastServer);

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
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible) { _music.WindowClosed(); return; }
            UpdateStatus();
            _music.SetInGame(_activity.IsInGame);
            _music.WindowOpened();
            if (!_homeLoaded) { _homeLoaded = true; await _home.LoadAsync(); }
        };
        PreviewKeyDown += OnPreviewKeyDown;

        // Quietly look for a Nimbus update shortly after startup.
        _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(async _ =>
        {
            await _general.CheckForUpdatesAsync(quiet: true);
            if (_general.UpdateAvailable)
                ToastWindow.Notify("A Nimbus update is ready", "Open Settings to install it.", actionLabel: "Open",
                    action: () => { ShowAndActivate(); NavSettings.IsChecked = true; });
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    // ---------------- Show / hide / exit ----------------

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;  // bring to front even if another app is focused
        Topmost = false;
        Focus();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // The X button hides Nimbus (to the tray). Real exit: tray menu → Exit.
        e.Cancel = true;
        Hide();
        if (_settings.CloseToTray && !_settings.HasSeenTrayHint)
        {
            _settings.HasSeenTrayHint = true;
            SettingsStore.Save(_settings);
            ToastWindow.Notify("Nimbus is still running", "It's in the tray by the clock. Right-click it for Quick Play or Exit.");
        }
        Dispatcher.InvokeAsync(OverlayManager.ExitIfIdle);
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
        _tray.Dispose();
        _host.Dispose();
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu
        {
            Background = (Brush)FindResource("Panel"),
            BorderBrush = (Brush)FindResource("Border"),
            Padding = new Thickness(4),
        };

        MenuItem Item(string header, Action click, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => click();
            return item;
        }

        menu.Items.Add(Item("Open Nimbus", ShowAndActivate));
        menu.Items.Add(Item("Open Roblox", () => Launch(link: null, game: null)));
        menu.Items.Add(new Separator());

        menu.Items.Add(new MenuItem { Header = "QUICK PLAY", IsEnabled = false, FontWeight = FontWeights.Bold });
        if (_home.QuickPlay.Count == 0)
            menu.Items.Add(new MenuItem { Header = "  (favorite or play a game first)", IsEnabled = false });
        foreach (var game in _home.QuickPlay.Take(8).ToList())
            menu.Items.Add(Item("  ▶  " + game.Name, () => QuickPlay(game)));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item(_settings.MusicEnabled ? "Pause music" : "Play music", _ambience.ToggleMusic));
        menu.Items.Add(Item(_settings.Overlay.Enabled ? "Hide keystrokes overlay" : "Show keystrokes overlay", ToggleOverlay));
        if (_settings.LastServer is { } last && !_activity.IsInGame)
            menu.Items.Add(Item($"Rejoin {last.Name}", () => Launch(Format.LaunchLink(last.PlaceId, last.JobId), game: null)));
        if (ServerWaiter.IsWaiting)
            menu.Items.Add(Item($"Stop waiting for a spot ({ServerWaiter.WaitingName})", ServerWaiter.Cancel));
        if (ServerSearch.IsSearching)
            menu.Items.Add(Item($"Stop looking for server {ServerSearch.ShortId}", ServerSearch.Cancel));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Exit Nimbus", () => Application.Current.Shutdown()));
        return menu;
    }

    // ---------------- Navigation + keyboard ----------------

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        // Checked fires during InitializeComponent, before the pages exist.
        if (HomePage is null || FriendsPage is null || StatsPage is null || TweaksPage is null
            || ModsPage is null || OverlayPage is null || SettingsPage is null) return;

        FrameworkElement page = sender switch
        {
            _ when sender == NavFriends => FriendsPage,
            _ when sender == NavStats => StatsPage,
            _ when sender == NavTweaks => TweaksPage,
            _ when sender == NavMods => ModsPage,
            _ when sender == NavOverlay => OverlayPage,
            _ when sender == NavSettings => SettingsPage,
            _ => HomePage
        };

        foreach (var p in new FrameworkElement[] { HomePage, FriendsPage, StatsPage, TweaksPage, ModsPage, OverlayPage, SettingsPage })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            NavHome.IsChecked = true;
            CloseServers();
            Dispatcher.InvokeAsync(HomePage.FocusSearch, DispatcherPriority.Input);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && GamePanel.Visibility == Visibility.Visible)
        {
            CloseServers();
            e.Handled = true;
        }
        else if (e.Key == Key.F11 || (e.Key == Key.Escape && _isFullscreen))
        {
            SetFullscreen(!_isFullscreen);
            e.Handled = true;
        }
    }

    // ---------------- Fullscreen (F11) ----------------

    private bool _isFullscreen;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;

    /// <summary>Edge-to-edge fullscreen: no title bar, covers the taskbar. F11 or Esc to leave.</summary>
    private void SetFullscreen(bool on)
    {
        if (on == _isFullscreen) return;
        _isFullscreen = on;

        if (on)
        {
            _stateBeforeFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            // Windows only covers the taskbar if the border is removed *before* maximizing.
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            ToastWindow.Notify("Fullscreen", "Press F11 or Esc to leave fullscreen.", seconds: 3);
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = _stateBeforeFullscreen;
        }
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
        _tray.SetTooltip(running ? "Nimbus · Roblox running" : "Nimbus");
    }

    private void Music_Click(object sender, RoutedEventArgs e) => _ambience.ToggleMusic();

    private void DefaultMusic_Click(object sender, RoutedEventArgs e) => _ambience.UseDefault();

    private void ChooseMusic_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose your music",
            Filter = "Audio files|*.mp3;*.wav;*.wma;*.m4a;*.aac|All files|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            _ambience.UseFile(dialog.FileName);
        }
        catch (Exception ex)
        {
            Paths.Log($"Music file failed: {ex}");
            MessageBox.Show($"Couldn't use that file: {ex.Message}", "Nimbus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateStatus()
    {
        bool running = OverlayManager.IsRobloxRunning;
        var game = _activity?.CurrentGame;
        StatusText.Text = !running ? "Roblox closed"
                        : game is not null ? $"Playing {game.Name}"
                        : "Roblox running";
        var brush = (Brush)FindResource(running ? "Good" : "SubText");
        StatusDot.Fill = brush;
        StatusText.Foreground = brush;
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

    private void QuickPlay_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameInfo game }) QuickPlay(game);
    }

    private async void OpenServers(GameDetailsViewModel game)
    {
        GamePanel.DataContext = game;
        GamePanel.Visibility = Visibility.Visible;
        await game.LoadServersAsync();
    }

    private void CloseServers()
    {
        GamePanel.Visibility = Visibility.Collapsed;
        GamePanel.DataContext = null;
    }

    private void Launch(string? link, SavedGame? game)
    {
        var window = new LaunchWindow(_settings, link);
        if (IsVisible) window.Owner = this;
        window.ShowDialog();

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

    private void AddPrivateServer()
    {
        var result = PromptWindow.Ask(this, "Add a private server",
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
            Process.Start(new ProcessStartInfo(server.Link) { UseShellExecute = true });
    }

    private void RemovePrivateServer(PrivateServer server)
    {
        _settings.PrivateServers.Remove(server);
        SettingsStore.Save(_settings);
        _home.RefreshPrivateServers();
    }

    // ---------------- Tweaks / settings ----------------

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string name }) _vm.ApplyPreset(name);
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => _vm.ResetAll();

    private void ShareCode_Click(object sender, RoutedEventArgs e)
    {
        var code = PresetCodes.Encode(_settings.Selections);
        try { Clipboard.SetText(code); } catch { /* clipboard busy */ }
        ToastWindow.Notify("Tweak code copied", "Send it to a friend; they paste it with Import code.", seconds: 4);
    }

    private void ImportCode_Click(object sender, RoutedEventArgs e)
    {
        var result = PromptWindow.Ask(this, "Import tweaks", "Paste a code that starts with NIMBUS-. It replaces your current tweaks.",
            "Code", okText: "Import",
            validate: (code, _) => PresetCodes.Decode(code) is null ? "That isn't a valid Nimbus code." : null);
        if (result is not { } r || PresetCodes.Decode(r.First) is not { } selections) return;

        _vm.ApplySelections(selections);
        ToastWindow.Notify("Tweaks imported", $"{selections.Count} tweak(s) applied.", seconds: 3);
    }

    private void Launch_Click(object sender, RoutedEventArgs e) => Launch(link: null, game: null);

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Paths.Ensure();
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Paths.Root}\"") { UseShellExecute = true });
    }

    private void FixRoblox_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "This closes Roblox if it's open, deletes Nimbus's copy of Roblox and its cache, and downloads a fresh one.\n\nYour tweaks, mods and settings are kept. Continue?",
            "Fix Roblox", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        new LaunchWindow(_settings, launchLink: null, repair: true) { Owner = this }.ShowDialog();
        _vm.RefreshInstallInfo();
    }

    private void RestartTheme_Click(object sender, RoutedEventArgs e) => App.Restart();

    /// <summary>Shows (or hides) the picture chosen in Customizations, dimmed with the theme's colour.</summary>
    private void ShowBackgroundPicture()
    {
        var path = _settings.BackgroundImage;
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            BackgroundPicture.Source = null;
            BackgroundPicture.Visibility = Visibility.Collapsed;
            BackgroundDim.Visibility = Visibility.Collapsed;
            return;
        }
        try
        {
            if (BackgroundPicture.Source is not System.Windows.Media.Imaging.BitmapImage current
                || current.UriSource?.LocalPath != path)
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; // don't lock the file
                bmp.DecodePixelWidth = 2560; // big photos would otherwise eat memory
                bmp.EndInit();
                bmp.Freeze();
                BackgroundPicture.Source = bmp;
            }
            // Brightness 1 = no dimming; lower values lay more of the theme's background colour on top.
            BackgroundDim.Fill = new SolidColorBrush(ThemeManager.C(ThemeManager.Info.Palette.Bg));
            BackgroundDim.Opacity = 1 - Math.Clamp(_settings.BackgroundBrightness, 0.1, 1.0);
            BackgroundPicture.Visibility = Visibility.Visible;
            BackgroundDim.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't show background picture: {ex.Message}");
            BackgroundPicture.Visibility = Visibility.Collapsed;
            BackgroundDim.Visibility = Visibility.Collapsed;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await _general.CheckForUpdatesAsync();

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e) => await _general.InstallUpdateAsync();
}
