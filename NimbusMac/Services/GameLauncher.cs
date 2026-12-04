using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Tweaks;

namespace Nimbus.Services;

/// <summary>The full launch flow: update Roblox -> write FastFlags -> apply mods -> start the game.</summary>
public sealed class GameLauncher
{
    /// <summary>The Roblox player's process name on a Mac.</summary>
    public const string RobloxProcess = "RobloxPlayer";

    private readonly RobloxInstaller _installer = new();

    /// <param name="launchArgs">
    /// The roblox-player:/roblox: link from the website, or null to just open the Roblox app.
    /// </param>
    public async Task LaunchAsync(AppSettings settings, string? launchArgs,
        IProgress<InstallProgress> progress, CancellationToken ct)
    {
        var version = await _installer.EnsureLatestAsync(settings, progress, ct);

        progress.Report(new("Applying your tweaks...", 1));
        var selections = SelectionsFor(settings, launchArgs, out var profile);
        if (profile is not null) progress.Report(new($"Using your \"{profile}\" tweaks for this game...", 1));
        WriteFlags(version, TweakCatalog.BuildFlags(selections));
        ModManager.Apply(RobloxInstaller.ContentRoot(version));

        progress.Report(new("Starting Roblox...", 1));
        var app = RobloxInstaller.PlayerApp(version);

        // "open -a <app> <link>" starts exactly our copy of Roblox and hands it the link,
        // the same way clicking Play on roblox.com would. -n starts an extra copy (alts).
        var startInfo = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
        if (settings.MultiInstance && Nimbus.Overlay.OverlayManager.IsRobloxRunning) startInfo.ArgumentList.Add("-n");
        // FPS counter: Apple's Metal Performance HUD, switched on with an environment variable
        // for the new Roblox process. Nothing in Roblox is touched. Needs macOS 13+ (open --env).
        if (settings.Overlay.ShowFps && OperatingSystem.IsMacOSVersionAtLeast(13))
        {
            startInfo.ArgumentList.Add("--env");
            startInfo.ArgumentList.Add("MTL_HUD_ENABLED=1");
        }
        startInfo.ArgumentList.Add("-a");
        startInfo.ArgumentList.Add(app);
        if (!string.IsNullOrWhiteSpace(launchArgs)) startInfo.ArgumentList.Add(launchArgs);

        Paths.Log($"Launching {app} {(launchArgs is null ? "(app)" : "(join link)")}");
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Couldn't start Roblox.");
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0) throw new InvalidOperationException("macOS couldn't open Roblox. Try Settings → Fix Roblox.");
    }

    /// <summary>The place id inside a roblox:// or roblox-player: link, if there is one.</summary>
    public static long? PlaceIdFromLink(string? link)
    {
        if (string.IsNullOrEmpty(link)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(Uri.UnescapeDataString(link), @"placeId=(\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success && long.TryParse(m.Groups[1].Value, out var id) ? id : null;
    }

    /// <summary>Your normal tweaks, or the game's own preset if you set one for this game.</summary>
    private static IReadOnlyDictionary<string, int> SelectionsFor(AppSettings settings, string? link, out string? profile)
    {
        profile = null;
        if (PlaceIdFromLink(link) is { } placeId
            && settings.GameProfiles.TryGetValue(placeId, out var preset)
            && TweakCatalog.SelectionsForPreset(preset) is { } fromPreset)
        {
            profile = preset;
            Paths.Log($"Using per-game preset '{preset}' for place {placeId}");
            return fromPreset;
        }
        return settings.Selections;
    }

    /// <summary>
    /// "Fix Roblox": closes Roblox, deletes Nimbus's Roblox install, downloads and Roblox's
    /// cache, then installs a fresh copy. Settings, tweaks and mods are kept.
    /// </summary>
    public async Task RepairAsync(AppSettings settings, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        progress.Report(new("Closing Roblox...", 0));
        foreach (var p in Process.GetProcessesByName(RobloxProcess))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { /* already gone */ }
            p.Dispose();
        }

        progress.Report(new("Removing the old install and cache...", 0));
        await Task.Run(() =>
        {
            TryDeleteContents(Paths.Versions);
            TryDeleteContents(Paths.Downloads);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            TryDeleteContents(Path.Combine(home, "Library", "Caches", "com.roblox.RobloxPlayer"));
        }, ct);

        settings.InstalledVersion = null;
        SettingsStore.Save(settings);

        await _installer.EnsureLatestAsync(settings, progress, ct);
        progress.Report(new("Roblox repaired", 1));
        Paths.Log("Repair finished");
    }

    private static void TryDeleteContents(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            try
            {
                if (entry is DirectoryInfo d) d.Delete(recursive: true);
                else entry.Delete();
            }
            catch (Exception ex)
            {
                Paths.Log($"Repair couldn't delete {entry.FullName}: {ex.Message}");
            }
        }
    }

    /// <summary>Writes ClientSettings/ClientAppSettings.json inside RobloxPlayer.app, which Roblox reads at startup.</summary>
    public static void WriteFlags(string version, Dictionary<string, string> flags)
    {
        var dir = RobloxInstaller.ClientSettingsFolder(version);
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(flags, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(dir, "ClientAppSettings.json"), json);
    }
}
