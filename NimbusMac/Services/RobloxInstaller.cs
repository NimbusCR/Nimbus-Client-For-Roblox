using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nimbus.Services;

public readonly record struct InstallProgress(string Status, double Fraction);

/// <summary>
/// Downloads and installs the official, unmodified Roblox player for Mac into Nimbus's own folder
/// (~/Library/Application Support/Nimbus/Versions), straight from Roblox's servers.
/// Apple Silicon Macs get the native arm64 build; Intel Macs get the Intel build.
/// </summary>
public sealed class RobloxInstaller
{
    private const string VersionUrl = "https://clientsettingscdn.roblox.com/v2/client-version/MacPlayer";
    private const string CdnBase = "https://setup.rbxcdn.com/mac/";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nimbus/0.6");
        return client;
    }

    private static bool IsAppleSilicon => RuntimeInformation.OSArchitecture == Architecture.Arm64;

    public static string VersionFolder(string version) => Path.Combine(Paths.Versions, version);

    /// <summary>The installed RobloxPlayer.app bundle.</summary>
    public static string PlayerApp(string version) => Path.Combine(VersionFolder(version), "RobloxPlayer.app");

    /// <summary>The program inside the bundle (exists only once the install finished).</summary>
    public static string PlayerExe(string version) => Path.Combine(PlayerApp(version), "Contents", "MacOS", "RobloxPlayer");

    /// <summary>Roblox's content folder inside the app (textures, sounds...), used by mods.</summary>
    public static string ContentRoot(string version) => Path.Combine(PlayerApp(version), "Contents", "Resources");

    /// <summary>Where Roblox for Mac reads FastFlags from.</summary>
    public static string ClientSettingsFolder(string version) => Path.Combine(PlayerApp(version), "Contents", "MacOS", "ClientSettings");

    public async Task<string> GetLatestVersionAsync(CancellationToken ct)
    {
        using var stream = await Http.GetStreamAsync(VersionUrl, ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.GetProperty("clientVersionUpload").GetString()
               ?? throw new InvalidOperationException("Roblox did not return a version.");
    }

    /// <summary>
    /// Makes sure the latest Roblox is installed. Returns the version string to launch.
    /// If Roblox's servers can't be reached, falls back to whatever is already installed.
    /// </summary>
    public async Task<string> EnsureLatestAsync(AppSettings settings, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        progress.Report(new("Checking for Roblox updates...", 0));

        string latest;
        try
        {
            latest = await GetLatestVersionAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Paths.Log($"Version check failed: {ex.Message}");
            if (settings.InstalledVersion is { } existing && File.Exists(PlayerExe(existing)))
                return existing;
            throw new InvalidOperationException("Couldn't reach Roblox to download the game. Check your internet connection.", ex);
        }

        if (settings.InstalledVersion == latest && File.Exists(PlayerExe(latest)))
            return latest;

        await InstallAsync(latest, progress, ct);

        var previous = settings.InstalledVersion;
        settings.InstalledVersion = latest;
        SettingsStore.Save(settings);

        if (previous is not null && previous != latest) TryDelete(VersionFolder(previous));
        return latest;
    }

    private async Task InstallAsync(string version, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        Paths.Log($"Installing {version} ({(IsAppleSilicon ? "Apple Silicon" : "Intel")})");
        progress.Report(new($"Downloading Roblox ({version})...", 0));

        var url = $"{CdnBase}{(IsAppleSilicon ? "arm64/" : "")}{version}-RobloxPlayer.zip";
        var zip = Path.Combine(Paths.Downloads, $"{version}-RobloxPlayer.zip");
        await DownloadAsync(url, zip, progress, ct);

        progress.Report(new("Installing Roblox...", 1));
        var staging = VersionFolder(version) + ".partial";
        TryDelete(staging);
        Directory.CreateDirectory(staging);
        await Task.Run(() => Extract(zip, staging), ct);
        File.Delete(zip);

        if (!File.Exists(Path.Combine(staging, "RobloxPlayer.app", "Contents", "MacOS", "RobloxPlayer")))
            throw new InvalidDataException("The Roblox download didn't contain RobloxPlayer.app.");

        var final = VersionFolder(version);
        TryDelete(final);
        Directory.Move(staging, final);
        progress.Report(new("Roblox installed", 1));
    }

    private static async Task DownloadAsync(string url, string path, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? 0;

                await using var input = await response.Content.ReadAsStreamAsync(ct);
                await using var file = File.Create(path);
                var buffer = new byte[1 << 16];
                long done = 0;
                var lastReport = DateTime.MinValue;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (total > 0 && DateTime.Now - lastReport > TimeSpan.FromMilliseconds(150))
                    {
                        lastReport = DateTime.Now;
                        progress.Report(new($"Downloading Roblox... {done / 1048576} of {total / 1048576} MB", (double)done / total));
                    }
                }
                return;
            }
            catch (Exception ex) when (attempt < 3 && ex is not OperationCanceledException)
            {
                Paths.Log($"Retrying Roblox download (attempt {attempt}): {ex.Message}");
                await Task.Delay(1500 * attempt, ct);
            }
        }
    }

    /// <summary>
    /// Unzips with macOS's own "ditto" tool, which keeps the app's permissions, symlinks and
    /// code signature intact (a plain unzip can break an app bundle).
    /// </summary>
    private static void Extract(string zip, string target)
    {
        if (OperatingSystem.IsMacOS())
        {
            var psi = new ProcessStartInfo("/usr/bin/ditto") { UseShellExecute = false, RedirectStandardError = true };
            foreach (var a in new[] { "-x", "-k", zip, target }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Couldn't start ditto.");
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidDataException($"Unzipping Roblox failed: {err.Trim()}");
        }
        else
        {
            ZipFile.ExtractToDirectory(zip, target, overwriteFiles: true); // dev testing only
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't delete {folder}: {ex.Message}");
        }
    }
}
