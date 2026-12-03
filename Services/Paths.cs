using System;
using System.IO;

namespace Nimbus.Services;

public static class Paths
{
    public static readonly string Root = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nimbus");

    public static readonly string Versions = System.IO.Path.Combine(Root, "Versions");
    public static readonly string Downloads = System.IO.Path.Combine(Root, "Downloads");
    public static readonly string SettingsFile = System.IO.Path.Combine(Root, "settings.json");
    public static readonly string LogFile = System.IO.Path.Combine(Root, "nimbus.log");

    /// <summary>Path of the running Nimbus.exe (used for protocol registration).</summary>
    public static string Executable => Environment.ProcessPath
        ?? throw new InvalidOperationException("Could not find Nimbus.exe path.");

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
}
