using Microsoft.Win32;

namespace Nimbus.Services;

/// <summary>
/// Makes "Play" buttons on roblox.com open Nimbus instead of the stock Roblox launcher.
/// Written per-user under HKCU, so no admin rights are needed.
/// </summary>
public static class ProtocolRegistrar
{
    private static readonly string[] Protocols = { "roblox-player", "roblox" };

    private static string CommandFor(string exe) => $"\"{exe}\" \"%1\"";

    public static bool IsRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\roblox-player\shell\open\command");
        var current = key?.GetValue("") as string;
        return current is not null && current.Contains(Paths.Executable, StringComparison.OrdinalIgnoreCase);
    }

    public static void Register(AppSettings settings)
    {
        // Remember what was there before (usually the official Roblox launcher) so we can restore it.
        if (!IsRegistered())
        {
            using var existing = Registry.CurrentUser.OpenSubKey(@"Software\Classes\roblox-player\shell\open\command");
            settings.PreviousProtocolCommand = existing?.GetValue("") as string;
            SettingsStore.Save(settings);
        }

        foreach (var protocol in Protocols)
            Write(protocol, CommandFor(Paths.Executable));

        Paths.Log("Registered as Roblox protocol handler");
    }

    public static void Unregister(AppSettings settings)
    {
        foreach (var protocol in Protocols)
        {
            if (settings.PreviousProtocolCommand is { } previous)
                Write(protocol, previous);
            else
                Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{protocol}", throwOnMissingSubKey: false);
        }

        settings.PreviousProtocolCommand = null;
        SettingsStore.Save(settings);
        Paths.Log("Unregistered Roblox protocol handler");
    }

    private static void Write(string protocol, string command)
    {
        using var root = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{protocol}");
        root.SetValue("", $"URL: {protocol} Protocol");
        root.SetValue("URL Protocol", "");

        using var cmd = root.CreateSubKey(@"shell\open\command");
        cmd.SetValue("", command);
    }
}
