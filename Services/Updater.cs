using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

namespace Nimbus.Services;

public sealed record UpdateInfo(Version Version, string DownloadUrl, string PageUrl, string Notes);

/// <summary>
/// Self-updates from GitHub Releases. To turn it on: put Nimbus on GitHub, set
/// <see cref="Repository"/> to "your-name/Nimbus", and attach a published single-file
/// Nimbus.exe to each release, tagged like "v0.6.0".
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

    /// <summary>True when running as a published single Nimbus.exe (the only form that can replace itself).</summary>
    /// Checks next to the real Nimbus.exe, not AppContext.BaseDirectory: the release build unpacks
    /// its files (including Nimbus.dll) to a temp folder, so BaseDirectory always has a Nimbus.dll.
    private static bool IsSingleFile =>
        Path.GetDirectoryName(Paths.Executable) is { } exeDir && !File.Exists(Path.Combine(exeDir, "Nimbus.dll"));

    private static string OldExe => Paths.Executable + ".old";

    /// <summary>Removes the previous exe left behind by an update.</summary>
    public static void CleanupOld()
    {
        try { if (File.Exists(OldExe)) File.Delete(OldExe); } catch { /* still locked: next time */ }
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

        var asset = root.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("name").GetString()?.Equals("Nimbus.exe", StringComparison.OrdinalIgnoreCase) == true);
        var download = asset.ValueKind == JsonValueKind.Object ? asset.GetProperty("browser_download_url").GetString() ?? "" : "";

        return new UpdateInfo(latest, download,
            root.GetProperty("html_url").GetString() ?? $"https://github.com/{Repository}/releases",
            root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
    }

    /// <summary>Downloads the new exe, swaps it in and restarts Nimbus.</summary>
    public static async Task InstallAsync(UpdateInfo update)
    {
        if (!IsSingleFile || string.IsNullOrEmpty(update.DownloadUrl))
        {
            // Running from source (dotnet run) or no exe attached: just open the release page.
            Process.Start(new ProcessStartInfo(update.PageUrl) { UseShellExecute = true });
            return;
        }

        var exe = Paths.Executable;
        var temp = Path.Combine(Paths.Downloads, "Nimbus.new.exe");
        Paths.Ensure();

        using (var response = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(temp);
            await response.Content.CopyToAsync(file);
        }

        // Windows lets a running exe be renamed (not overwritten), so: rename old, move new in.
        if (File.Exists(OldExe)) File.Delete(OldExe);
        File.Move(exe, OldExe);
        File.Move(temp, exe);

        Paths.Log($"Updated to v{update.Version}; restarting");
        Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false });
        Application.Current.Shutdown();
    }
}
