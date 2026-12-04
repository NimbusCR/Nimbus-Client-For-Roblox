using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Nimbus.Games;

namespace Nimbus.Services;

public sealed class AppSettings
{
    /// <summary>Tweak id -> index of the selected option.</summary>
    public Dictionary<string, int> Selections { get; set; } = new();

    /// <summary>Roblox version currently installed by Nimbus, e.g. "version-abc123".</summary>
    public string? InstalledVersion { get; set; }

    /// <summary>The protocol handler that was registered before Nimbus took over (restored on unregister).</summary>
    public string? PreviousProtocolCommand { get; set; }

    public List<SavedGame> Favorites { get; set; } = new();

    /// <summary>Most recent first.</summary>
    public List<SavedGame> Recent { get; set; } = new();

    public Nimbus.Overlay.OverlaySettings Overlay { get; set; } = new();

    // ---- Ambience ----
    public bool LeavesEnabled { get; set; } = true;
    public bool MusicEnabled { get; set; } = true;
    public double MusicVolume { get; set; } = 0.35;

    /// <summary>Custom music file; null means the built-in "Maple Drift".</summary>
    public string? MusicFile { get; set; }
    public bool PauseMusicWhilePlaying { get; set; } = true;

    // ---- Friends tab: public account info only (never a password or cookie) ----
    public long? RobloxUserId { get; set; }

    /// <summary>Friends added by username (for when your Roblox friends list is private).</summary>
    public List<long> TrackedFriends { get; set; } = new();

    // ---- App behaviour ----
    public bool CloseToTray { get; set; } = true;
    public bool HasSeenTrayHint { get; set; }
    public bool StartWithWindows { get; set; }
    /// <summary>"Auto" (by month) or a theme name from ThemeCatalog ("Autumn", "Galaxy", ...).</summary>
    public string Theme { get; set; } = "Auto";
    /// <summary>Nimbus's copy of your background picture (in Backgrounds/), or null for none.</summary>
    public string? BackgroundImage { get; set; }
    /// <summary>How bright the background picture shows, 0.1 (very dim) to 1 (full).</summary>
    public double BackgroundBrightness { get; set; } = 0.45;

    // ---- Gameplay extras ----
    public bool MultiInstance { get; set; }
    public bool DiscordStatus { get; set; } = true;
    /// <summary>Application ID from discord.com/developers (needed for Discord status).</summary>
    public string? DiscordClientId { get; set; }
    public bool RegionToast { get; set; } = true;
    public bool FriendNotifications { get; set; } = true;

    /// <summary>Place id -> preset name ("Max FPS", ...) used instead of your normal tweaks.</summary>
    public Dictionary<long, string> GameProfiles { get; set; } = new();

    public List<PrivateServer> PrivateServers { get; set; } = new();

    /// <summary>How the Play button picks a server.</summary>
    public JoinMode JoinMode { get; set; } = JoinMode.Default;

    /// <summary>The server you were last in, for one-click Rejoin.</summary>
    public LastServer? LastServer { get; set; }

    /// <summary>Friends pinned to the top of every friends list.</summary>
    public List<long> FavoriteFriends { get; set; } = new();

    // ---- Play-time goal ----
    /// <summary>Daily play-time limit in minutes; 0 = off.</summary>
    public int DailyLimitMinutes { get; set; }
    /// <summary>Also remind 10 minutes before the limit.</summary>
    public bool DailyLimitHeadsUp { get; set; } = true;
    /// <summary>Days we've already shown the reminders (so they show once a day, even after a restart).</summary>
    public DateTime? DailyLimitShownOn { get; set; }
    public DateTime? DailyLimitHeadsUpShownOn { get; set; }

    /// <summary>Only show "started playing" alerts for favourite friends.</summary>
    public bool FriendNotificationsFavoritesOnly { get; set; }

    public void AddRecent(SavedGame game)
    {
        Recent.RemoveAll(g => g.PlaceId == game.PlaceId);
        Recent.Insert(0, game);
        if (Recent.Count > 12) Recent.RemoveRange(12, Recent.Count - 12);
    }
}

public sealed record PrivateServer(string Name, string Link);

/// <summary>A server you left: place, server (job) id, and when.</summary>
public sealed record LastServer(long PlaceId, string JobId, string Name, string? IconUrl, DateTime LeftAt);

/// <summary>Shared access to the one settings object for services that aren't handed it.</summary>
public static class AppState
{
    public static AppSettings Settings { get; set; } = new();
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Paths.SettingsFile)) ?? new();
        }
        catch (Exception ex)
        {
            Paths.Log($"Settings file unreadable, starting fresh: {ex.Message}");
        }
        return FirstRunSettings();
    }

    /// <summary>
    /// A brand-new install starts with the "Max FPS" tweaks on: gray sky, lowest textures,
    /// no anti-aliasing, graphics locked to level 1, no grass and low-detail unions.
    /// "None" in the Tweaks tab turns them all off.
    /// </summary>
    private static AppSettings FirstRunSettings() => new()
    {
        Selections = Nimbus.Tweaks.TweakCatalog.SelectionsForPreset("Max FPS") ?? new(),
    };

    private static readonly object SaveLock = new();

    public static void Save(AppSettings settings)
    {
        lock (SaveLock) SaveCore(settings);
    }

    private static void SaveCore(AppSettings settings)
    {
        Paths.Ensure();
        var tmp = Paths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tmp, Paths.SettingsFile, overwrite: true);
    }
}
