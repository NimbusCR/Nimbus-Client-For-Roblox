using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nimbus.Services;

namespace Nimbus.ViewModels;

/// <summary>Settings page: app behaviour, theme, gameplay extras, hotkeys, updates.</summary>
public sealed class GeneralSettingsViewModel : ObservableObject
{
    private readonly AppSettings _s;
    private readonly Func<Task> _discordChanged;
    private string _updateStatus = "";
    private UpdateInfo? _update;
    private bool _checking;

    public GeneralSettingsViewModel(AppSettings settings, IReadOnlyList<Nimbus.Services.Hotkeys.Binding> hotkeys, Func<Task> discordChanged)
    {
        _s = settings;
        HotkeyList = hotkeys;
        _discordChanged = discordChanged;
        _updateStatus = Updater.IsConfigured ? "" : "Auto-update isn't set up yet (see README).";
        // The theme gallery in Customizations can change the theme too.
        ThemeManager.Changed += () => OnPropertyChanged(nameof(Theme));
    }

    private void Save() => SettingsStore.Save(_s);

    // ---------- app ----------
    public bool CloseToTray
    {
        get => _s.CloseToTray;
        set { _s.CloseToTray = value; Save(); OnPropertyChanged(); }
    }

    public bool StartWithWindows
    {
        get => _s.StartWithWindows;
        set { _s.StartWithWindows = value; Save(); StartupRegistration.Apply(value); OnPropertyChanged(); }
    }

    public IReadOnlyList<string> Themes => ThemeManager.Choices;

    public string Theme
    {
        get => _s.Theme;
        set
        {
            _s.Theme = value;
            Save();
            ThemeNeedsRestart = !ThemeManager.Apply(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeNeedsRestart));
        }
    }

    /// <summary>True when some colours couldn't switch live; a restart finishes it.</summary>
    public bool ThemeNeedsRestart { get; private set; }

    // ---------- gameplay ----------
    public bool MultiInstance
    {
        get => _s.MultiInstance;
        set { _s.MultiInstance = value; Save(); Nimbus.Services.MultiInstance.Apply(value); OnPropertyChanged(); }
    }

    public bool DiscordStatus
    {
        get => _s.DiscordStatus;
        set { _s.DiscordStatus = value; Save(); _ = _discordChanged(); OnPropertyChanged(); }
    }

    public string DiscordClientId
    {
        get => _s.DiscordClientId ?? "";
        set
        {
            var clean = value.Trim();
            _s.DiscordClientId = clean.Length == 0 ? null : clean;
            Save();
            _ = _discordChanged();
            OnPropertyChanged();
            OnPropertyChanged(nameof(DiscordNeedsSetup));
        }
    }

    public bool DiscordNeedsSetup => string.IsNullOrWhiteSpace(_s.DiscordClientId);

    public bool RegionToast
    {
        get => _s.RegionToast;
        set { _s.RegionToast = value; Save(); OnPropertyChanged(); }
    }

    // ---- Daily play-time goal ----
    public IReadOnlyList<string> DailyLimitLabels => PlaytimeGoal.Options.Select(o => o.Label).ToList();

    public int DailyLimitIndex
    {
        get => Math.Max(0, Array.FindIndex(PlaytimeGoal.Options, o => o.Minutes == _s.DailyLimitMinutes));
        set
        {
            if (value < 0 || value >= PlaytimeGoal.Options.Length) return;
            _s.DailyLimitMinutes = PlaytimeGoal.Options[value].Minutes;
            // A new goal gets fresh reminders today.
            _s.DailyLimitShownOn = null;
            _s.DailyLimitHeadsUpShownOn = null;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDailyLimit));
        }
    }

    public bool HasDailyLimit => _s.DailyLimitMinutes > 0;

    public bool DailyLimitHeadsUp
    {
        get => _s.DailyLimitHeadsUp;
        set { _s.DailyLimitHeadsUp = value; Save(); OnPropertyChanged(); }
    }

    public bool FriendNotificationsFavoritesOnly
    {
        get => _s.FriendNotificationsFavoritesOnly;
        set { _s.FriendNotificationsFavoritesOnly = value; Save(); OnPropertyChanged(); }
    }

    // ---- Which server Play joins ----
    public IReadOnlyList<string> JoinModeLabels => Nimbus.Games.JoinModes.All.Select(m => m.Label).ToList();

    public int JoinModeIndex
    {
        get => Math.Max(0, Nimbus.Games.JoinModes.All.ToList().FindIndex(m => m.Mode == _s.JoinMode));
        set
        {
            if (value < 0 || value >= Nimbus.Games.JoinModes.All.Count) return;
            _s.JoinMode = Nimbus.Games.JoinModes.All[value].Mode;
            Save();
            OnPropertyChanged();
        }
    }

    public bool FriendNotifications
    {
        get => _s.FriendNotifications;
        set { _s.FriendNotifications = value; Save(); OnPropertyChanged(); }
    }

    // ---------- hotkeys ----------
    public IReadOnlyList<Nimbus.Services.Hotkeys.Binding> HotkeyList { get; }

    // ---------- updates ----------
    public string VersionText => $"Nimbus {Updater.CurrentVersionText}";

    public string UpdateStatus
    {
        get => _updateStatus;
        private set { _updateStatus = value; OnPropertyChanged(); }
    }

    public bool UpdateAvailable => _update is not null;

    public async Task CheckForUpdatesAsync(bool quiet = false)
    {
        if (_checking || !Updater.IsConfigured) return;
        _checking = true;
        if (!quiet) UpdateStatus = "Checking...";
        try
        {
            _update = await Updater.CheckAsync();
            UpdateStatus = _update is null ? "You're on the latest version." : $"Version v{_update.Version} is available!";
        }
        catch (Exception ex)
        {
            Paths.Log($"Update check failed: {ex.Message}");
            if (!quiet) UpdateStatus = "Couldn't check for updates right now.";
        }
        finally
        {
            _checking = false;
            OnPropertyChanged(nameof(UpdateAvailable));
        }
    }

    public async Task InstallUpdateAsync()
    {
        if (_update is null) return;
        UpdateStatus = "Downloading update...";
        try
        {
            await Updater.InstallAsync(_update);
        }
        catch (Exception ex)
        {
            Paths.Log($"Update install failed: {ex}");
            UpdateStatus = $"Update failed: {ex.Message}";
        }
    }
}
