using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

namespace Nimbus.Services;

/// <summary>
/// "Use Nimbus when I click Play on roblox.com": makes Nimbus the Mac's default app for
/// roblox:// and roblox-player: links (Nimbus.app declares those in its Info.plist).
/// </summary>
public static class ProtocolRegistrar
{
    public const string NimbusBundleId = "com.nimbuscr.nimbus";
    private const string RobloxBundleId = "com.roblox.RobloxPlayer";
    private static readonly string[] Schemes = { "roblox-player", "roblox" };

    private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;

    [DllImport(CoreServices)] private static extern int LSSetDefaultHandlerForURLScheme(IntPtr scheme, IntPtr bundleId);
    [DllImport(CoreServices)] private static extern IntPtr LSCopyDefaultHandlerForURLScheme(IntPtr scheme);
    [DllImport(CoreFoundation)] private static extern IntPtr CFStringCreateWithCString(IntPtr alloc, [MarshalAs(UnmanagedType.LPUTF8Str)] string s, uint encoding);
    [DllImport(CoreFoundation)] private static extern long CFStringGetLength(IntPtr s);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFStringGetCString(IntPtr s, byte[] buffer, long size, uint encoding);
    [DllImport(CoreFoundation)] private static extern void CFRelease(IntPtr cf);

    public static bool IsRegistered()
    {
        if (!OperatingSystem.IsMacOS()) return false;
        return string.Equals(CurrentHandler("roblox-player"), NimbusBundleId, StringComparison.OrdinalIgnoreCase);
    }

    public static void Register(AppSettings settings)
    {
        if (!OperatingSystem.IsMacOS()) return;
        if (Paths.AppBundle is null)
        {
            Paths.Log("Can't become the Roblox link handler when running outside Nimbus.app");
            return;
        }

        if (!IsRegistered())
        {
            settings.PreviousProtocolCommand = CurrentHandler("roblox-player");
            SettingsStore.Save(settings);
        }
        foreach (var scheme in Schemes) SetHandler(scheme, NimbusBundleId);
        Paths.Log("Registered as Roblox link handler");
    }

    public static void Unregister(AppSettings settings)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var previous = settings.PreviousProtocolCommand;
        if (string.IsNullOrEmpty(previous) || previous.Equals(NimbusBundleId, StringComparison.OrdinalIgnoreCase))
            previous = RobloxBundleId;
        foreach (var scheme in Schemes) SetHandler(scheme, previous);
        settings.PreviousProtocolCommand = null;
        SettingsStore.Save(settings);
        Paths.Log("Unregistered Roblox link handler");
    }

    private static string? CurrentHandler(string scheme)
    {
        var s = CF(scheme);
        try
        {
            var handler = LSCopyDefaultHandlerForURLScheme(s);
            if (handler == IntPtr.Zero) return null;
            try { return FromCF(handler); }
            finally { CFRelease(handler); }
        }
        finally { CFRelease(s); }
    }

    private static void SetHandler(string scheme, string bundleId)
    {
        var s = CF(scheme);
        var b = CF(bundleId);
        try
        {
            var result = LSSetDefaultHandlerForURLScheme(s, b);
            if (result != 0) Paths.Log($"Setting {scheme}: handler failed ({result})");
        }
        finally { CFRelease(s); CFRelease(b); }
    }

    private static IntPtr CF(string text) => CFStringCreateWithCString(IntPtr.Zero, text, Utf8);

    private static string? FromCF(IntPtr s)
    {
        var buffer = new byte[CFStringGetLength(s) * 4 + 1];
        return CFStringGetCString(s, buffer, buffer.Length, Utf8)
            ? System.Text.Encoding.UTF8.GetString(buffer).TrimEnd('\0')
            : null;
    }
}

/// <summary>"Open at login": a small LaunchAgent that starts Nimbus quietly in the menu bar.</summary>
public static class StartupRegistration
{
    private static readonly string AgentFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", ProtocolRegistrar.NimbusBundleId + ".plist");

    public static void Apply(bool enabled)
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            if (!enabled)
            {
                if (File.Exists(AgentFile)) File.Delete(AgentFile);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(AgentFile)!);
            var exe = SecurityElement.Escape(Paths.Executable);
            File.WriteAllText(AgentFile, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key><string>{ProtocolRegistrar.NimbusBundleId}</string>
                    <key>ProgramArguments</key>
                    <array><string>{exe}</string><string>--minimized</string></array>
                    <key>RunAtLoad</key><true/>
                    <key>ProcessType</key><string>Interactive</string>
                </dict>
                </plist>
                """);
        }
        catch (Exception ex)
        {
            Paths.Log($"Open at login failed: {ex.Message}");
        }
    }
}

/// <summary>
/// Several Roblox windows at once (alts). On a Mac, Nimbus asks macOS for a brand-new copy of
/// Roblox ("open -n") instead of switching to the one already open. Roblox could block this.
/// </summary>
public static class MultiInstance
{
    public static bool IsActive => AppState.Settings.MultiInstance;

    public static void Apply(bool enabled) { /* read at launch time by GameLauncher */ }
}
