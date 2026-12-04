using System;
using System.Diagnostics;
using System.IO;

namespace Nimbus.Services;

public static class Paths
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>~/Library/Application Support/Nimbus on a Mac.</summary>
    public static readonly string Root = OperatingSystem.IsMacOS()
        ? Path.Combine(Home, "Library", "Application Support", "Nimbus")
        // Testing the Mac UI on another computer: keep its files apart from the real Windows Nimbus.
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NimbusMac-dev");

    public static readonly string Versions = Path.Combine(Root, "Versions");
    public static readonly string Downloads = Path.Combine(Root, "Downloads");
    public static readonly string SettingsFile = Path.Combine(Root, "settings.json");
    public static readonly string LogFile = Path.Combine(Root, "nimbus.log");

    /// <summary>Where the Roblox player writes its logs (read to see which game you're in).</summary>
    public static readonly string RobloxLogs = Path.Combine(Home, "Library", "Logs", "Roblox");

    /// <summary>The running Nimbus program (inside Nimbus.app/Contents/MacOS).</summary>
    public static string Executable => Environment.ProcessPath
        ?? throw new InvalidOperationException("Could not find the Nimbus program path.");

    /// <summary>The Nimbus.app bundle we're running from, or null when run with "dotnet run".</summary>
    public static string? AppBundle
    {
        get
        {
            var dir = Path.GetDirectoryName(Executable);                      // .../Nimbus.app/Contents/MacOS
            var contents = dir is null ? null : Path.GetDirectoryName(dir);    // .../Nimbus.app/Contents
            var app = contents is null ? null : Path.GetDirectoryName(contents);
            return app is not null && app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? app : null;
        }
    }

    public static void Ensure()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Versions);
        Directory.CreateDirectory(Downloads);
    }

    public static void Log(string message)
    {
        try
        {
            Ensure();
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch { /* logging must never crash the app */ }
    }

    /// <summary>Opens a web page, file or folder with the Mac's default app (like double-clicking it).</summary>
    public static void Open(string target)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
                psi.ArgumentList.Add(target);
                Process.Start(psi);
            }
            else
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Log($"Couldn't open {target}: {ex.Message}");
        }
    }
}
