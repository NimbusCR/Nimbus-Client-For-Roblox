using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Tweaks;

namespace Nimbus.Services;

/// <summary>The full launch flow: update Roblox -> write FastFlags -> start the game.</summary>
public sealed class GameLauncher
{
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
        ModManager.Apply(RobloxInstaller.VersionFolder(version));

        var exe = RobloxInstaller.PlayerExe(version);
        SystemTweaks.ApplyBeforeLaunch(exe, selections);

        progress.Report(new("Starting Roblox...", 1));
        var startInfo = new ProcessStartInfo(exe)
        {
            WorkingDirectory = RobloxInstaller.VersionFolder(version),
            UseShellExecute = false,
        };

        if (string.IsNullOrWhiteSpace(launchArgs))
            startInfo.ArgumentList.Add("--app");
        else
            startInfo.ArgumentList.Add(launchArgs);

        Paths.Log($"Launching {exe} {(launchArgs is null ? "--app" : "(join link)")}");
        var process = Process.Start(startInfo);
        if (process is not null) SystemTweaks.ApplyAfterLaunch(process, selections);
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
    /// temp cache, then installs a fresh copy. Settings, tweaks and mods are kept.
    /// </summary>
    public async Task RepairAsync(AppSettings settings, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        progress.Report(new("Closing Roblox...", 0));
        foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { /* already gone */ }
            p.Dispose();
        }

        progress.Report(new("Removing the old install and cache...", 0));
        await Task.Run(() =>
        {
            TryDeleteContents(Paths.Versions);
            TryDeleteContents(Paths.Downloads);
            TryDeleteContents(Path.Combine(Path.GetTempPath(), "Roblox"));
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

    /// <summary>Writes ClientSettings\ClientAppSettings.json, which Roblox reads at startup.</summary>
    public static void WriteFlags(string version, Dictionary<string, string> flags)
    {
        var dir = Path.Combine(RobloxInstaller.VersionFolder(version), "ClientSettings");
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(flags, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(dir, "ClientAppSettings.json"), json);
    }
}
