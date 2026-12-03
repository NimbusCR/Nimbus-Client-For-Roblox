using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nimbus.Services;

public readonly record struct InstallProgress(string Status, double Fraction);

/// <summary>
/// Downloads and installs the official, unmodified Roblox player into Nimbus's own folder
/// (%LOCALAPPDATA%\Nimbus\Versions), straight from Roblox's CDN.
/// </summary>
public sealed class RobloxInstaller
{
    private const string VersionUrl = "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer";
    private const string CdnBase = "https://setup.rbxcdn.com/";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Which folder (relative to the version folder) each package extracts into.</summary>
    private static readonly Dictionary<string, string> PackageMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RobloxApp.zip"] = @"",
        ["redist.zip"] = @"",
        ["shaders.zip"] = @"shaders\",
        ["ssl.zip"] = @"ssl\",
        ["WebView2.zip"] = @"",
        ["WebView2RuntimeInstaller.zip"] = @"WebView2RuntimeInstaller\",
        ["content-avatar.zip"] = @"content\avatar\",
        ["content-configs.zip"] = @"content\configs\",
        ["content-fonts.zip"] = @"content\fonts\",
        ["content-sky.zip"] = @"content\sky\",
        ["content-sounds.zip"] = @"content\sounds\",
        ["content-textures2.zip"] = @"content\textures\",
        ["content-models.zip"] = @"content\models\",
        ["content-platform-fonts.zip"] = @"PlatformContent\pc\fonts\",
        ["content-platform-dictionaries.zip"] = @"PlatformContent\pc\shared_compression_dictionaries\",
        ["content-terrain.zip"] = @"PlatformContent\pc\terrain\",
        ["content-textures3.zip"] = @"PlatformContent\pc\textures\",
        ["extracontent-luapackages.zip"] = @"ExtraContent\LuaPackages\",
        ["extracontent-translations.zip"] = @"ExtraContent\translations\",
        ["extracontent-models.zip"] = @"ExtraContent\models\",
        ["extracontent-textures.zip"] = @"ExtraContent\textures\",
        ["extracontent-places.zip"] = @"ExtraContent\places\",
    };

    private const string AppSettingsXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n" +
        "<Settings>\r\n" +
        "\t<ContentFolder>content</ContentFolder>\r\n" +
        "\t<BaseUrl>http://www.roblox.com</BaseUrl>\r\n" +
        "</Settings>\r\n";

    private sealed record Package(string Name, string Md5, long PackedSize);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nimbus/0.1");
        return client;
    }

    public static string VersionFolder(string version) => Path.Combine(Paths.Versions, version);

    public static string PlayerExe(string version) => Path.Combine(VersionFolder(version), "RobloxPlayerBeta.exe");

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

        if (previous is not null && previous != latest)
        {
            SystemTweaks.Cleanup(PlayerExe(previous));
            TryDelete(VersionFolder(previous));
        }

        return latest;
    }

    private async Task InstallAsync(string version, IProgress<InstallProgress> progress, CancellationToken ct)
    {
        Paths.Log($"Installing {version}");
        progress.Report(new($"Downloading Roblox ({version})...", 0));

        var packages = await GetManifestAsync(version, ct);
        var staging = VersionFolder(version) + ".partial";
        TryDelete(staging);
        Directory.CreateDirectory(staging);

        long total = packages.Sum(p => p.PackedSize);
        long done = 0;

        await Parallel.ForEachAsync(packages, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            async (pkg, token) =>
            {
                if (!PackageMap.TryGetValue(pkg.Name, out var subfolder))
                {
                    // Roblox added a package we don't know about; skipping is safer than guessing where it goes.
                    Paths.Log($"Unknown package skipped: {pkg.Name}");
                    Interlocked.Add(ref done, pkg.PackedSize);
                    return;
                }

                var zipPath = await DownloadPackageAsync(version, pkg, token);
                var target = Path.Combine(staging, subfolder);
                Directory.CreateDirectory(target);
                ExtractZip(zipPath, target);
                File.Delete(zipPath);

                var now = Interlocked.Add(ref done, pkg.PackedSize);
                progress.Report(new("Installing Roblox...", total == 0 ? 1 : (double)now / total));
            });

        File.WriteAllText(Path.Combine(staging, "AppSettings.xml"), AppSettingsXml);

        var final = VersionFolder(version);
        TryDelete(final);
        Directory.Move(staging, final);
        progress.Report(new("Roblox installed", 1));
    }

    private static async Task<List<Package>> GetManifestAsync(string version, CancellationToken ct)
    {
        var text = await Http.GetStringAsync($"{CdnBase}{version}-rbxPkgManifest.txt", ct);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToArray();

        if (lines.Length == 0 || lines[0] != "v0")
            throw new InvalidOperationException("Unexpected Roblox package manifest format.");

        // After the "v0" header, each package takes 4 lines: name, md5, packed size, unpacked size.
        var packages = new List<Package>();
        for (int i = 1; i + 3 < lines.Length; i += 4)
            packages.Add(new Package(lines[i], lines[i + 1], long.Parse(lines[i + 2])));
        return packages;
    }

    private static async Task<string> DownloadPackageAsync(string version, Package pkg, CancellationToken ct)
    {
        var path = Path.Combine(Paths.Downloads, $"{version}-{pkg.Name}");

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using (var response = await Http.GetAsync($"{CdnBase}{version}-{pkg.Name}", HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    response.EnsureSuccessStatusCode();
                    await using var file = File.Create(path);
                    await response.Content.CopyToAsync(file, ct);
                }

                if (!string.Equals(Md5Of(path), pkg.Md5, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{pkg.Name} failed its checksum.");

                return path;
            }
            catch (Exception ex) when (attempt < 3 && ex is not OperationCanceledException)
            {
                Paths.Log($"Retrying {pkg.Name} (attempt {attempt}): {ex.Message}");
                await Task.Delay(1000 * attempt, ct);
            }
        }
    }

    /// <summary>
    /// Roblox's zips store paths with backslashes and sometimes a leading "\", which makes
    /// ZipFile.ExtractToDirectory think the file escapes the folder. Normalise each path first.
    /// </summary>
    private static void ExtractZip(string zipPath, string targetDir)
    {
        var root = Path.GetFullPath(targetDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            var relative = entry.FullName.Replace('/', '\\').TrimStart('\\');
            if (relative.Length == 0 || relative.EndsWith('\\')) continue; // directory entry

            var destination = Path.GetFullPath(Path.Combine(root, relative));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                Paths.Log($"Skipped suspicious zip entry: {entry.FullName}");
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static string Md5Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(MD5.HashData(stream));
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
