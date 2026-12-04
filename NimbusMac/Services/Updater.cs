using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nimbus.Services;

public sealed record UpdateInfo(Version Version, string DownloadUrl, string PageUrl, string Notes);

/// <summary>
/// Self-updates from GitHub Releases. Each release gets a "Nimbus-mac-arm64.zip" (Apple Silicon)
/// and/or "Nimbus-mac-x64.zip" (Intel) holding Nimbus.app, made by build-mac.sh.
/// </summary>
public static class Updater
{
    /// <summary>"owner/repo" on GitHub. Empty = updates turned off.</summary>
    public const string Repository = "NimbusCR/Nimbus-Client-For-Roblox";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nimbus-Updater");
        return client;
    }

    public static Version CurrentVersion =>
        Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);

    public static string CurrentVersionText => $"v{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static bool IsConfigured => Repository.Contains('/');

    private static string AssetName =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "Nimbus-mac-arm64.zip" : "Nimbus-mac-x64.zip";

    /// <summary>Removes the previous Nimbus.app left behind by an update.</summary>
    public static void CleanupOld()
    {
        try
        {
            if (Paths.AppBundle is { } app && Directory.Exists(app + ".old")) Directory.Delete(app + ".old", recursive: true);
        }
        catch { /* next time */ }
    }

    public static async Task<UpdateInfo?> CheckAsync()
    {
        if (!IsConfigured) return null;

        using var stream = await Http.GetStreamAsync($"https://api.github.com/repos/{Repository}/releases/latest");
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;

        var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
        if (!Version.TryParse(tag, out var latest)) return null;
        if (latest <= CurrentVersion) return null;

        var assets = root.GetProperty("assets").EnumerateArray().ToList();
        var asset = assets.FirstOrDefault(a => a.GetProperty("name").GetString()?.Equals(AssetName, StringComparison.OrdinalIgnoreCase) == true);
        if (asset.ValueKind != JsonValueKind.Object)
            asset = assets.FirstOrDefault(a => a.GetProperty("name").GetString()?.Equals("Nimbus-mac.zip", StringComparison.OrdinalIgnoreCase) == true);
        var download = asset.ValueKind == JsonValueKind.Object ? asset.GetProperty("browser_download_url").GetString() ?? "" : "";

        return new UpdateInfo(latest, download,
            root.GetProperty("html_url").GetString() ?? $"https://github.com/{Repository}/releases",
            root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
    }

    /// <summary>Downloads the new Nimbus.app, swaps it in and restarts Nimbus.</summary>
    public static async Task InstallAsync(UpdateInfo update)
    {
        var app = Paths.AppBundle;
        if (app is null || !OperatingSystem.IsMacOS() || string.IsNullOrEmpty(update.DownloadUrl))
        {
            // Running from source (dotnet run) or no Mac download attached: just open the release page.
            Paths.Open(update.PageUrl);
            return;
        }

        Paths.Ensure();
        var zip = Path.Combine(Paths.Downloads, "Nimbus-update.zip");
        var unpacked = Path.Combine(Paths.Downloads, "Nimbus-update");
        if (Directory.Exists(unpacked)) Directory.Delete(unpacked, recursive: true);

        using (var response = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(zip);
            await response.Content.CopyToAsync(file);
        }

        await Run("/usr/bin/ditto", "-x", "-k", zip, unpacked);
        var newApp = Directory.GetDirectories(unpacked, "*.app").FirstOrDefault()
                     ?? throw new InvalidDataException("The update didn't contain Nimbus.app.");

        // A running app can be moved aside on macOS, so: move old away, move new in, relaunch.
        if (Directory.Exists(app + ".old")) Directory.Delete(app + ".old", recursive: true);
        Directory.Move(app, app + ".old");
        Directory.Move(newApp, app);
        File.Delete(zip);

        Paths.Log($"Updated to v{update.Version}; restarting");
        await Run("/usr/bin/open", "-n", app, "--args", "--updated");
        App.Quit();
    }

    private static async Task Run(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Couldn't start {exe}.");
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException($"{Path.GetFileName(exe)} failed ({p.ExitCode}).");
    }
}
