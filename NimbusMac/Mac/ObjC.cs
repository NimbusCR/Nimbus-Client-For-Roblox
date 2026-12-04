using System;
using System.Runtime.InteropServices;

namespace Nimbus.Mac;

/// <summary>
/// Tiny bridge to macOS's own (Objective-C) APIs: just enough to talk to windows, play audio
/// and read key states. Every caller checks OperatingSystem.IsMacOS() first, so the app still
/// starts on other systems (handy for testing the UI on Windows).
/// </summary>
internal static class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    [DllImport(Lib)] public static extern IntPtr objc_getClass(string name);
    [DllImport(Lib)] public static extern IntPtr sel_registerName(string name);

    // objc_msgSend has to be declared once per argument shape (required on Apple Silicon).
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr target, IntPtr sel);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr target, IntPtr sel, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr target, IntPtr sel, IntPtr a, IntPtr b);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr target, IntPtr sel, IntPtr a, out IntPtr error);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendBool(IntPtr target, IntPtr sel, [MarshalAs(UnmanagedType.I1)] bool value);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendLong(IntPtr target, IntPtr sel, long value);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendULong(IntPtr target, IntPtr sel, ulong value);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern void SendFloat(IntPtr target, IntPtr sel, float value);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr SendUtf8(IntPtr target, IntPtr sel, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    public static IntPtr Sel(string name) => sel_registerName(name);

    public static IntPtr Class(string name) => objc_getClass(name);

    /// <summary>An autoreleased NSString.</summary>
    public static IntPtr NSString(string text) => SendUtf8(Class("NSString"), Sel("stringWithUTF8String:"), text);

    /// <summary>Loads a system framework so its Objective-C classes become available.</summary>
    public static void LoadFramework(string name)
    {
        try { NativeLibrary.Load($"/System/Library/Frameworks/{name}.framework/{name}"); }
        catch (Exception ex) { Services.Paths.Log($"Couldn't load {name}: {ex.Message}"); }
    }
}

/// <summary>Window tricks the overlays need: click-through, float above full-screen games.</summary>
internal static class MacWindow
{
    // NSWindowCollectionBehavior: show on every Space, and next to full-screen apps (like Roblox).
    private const ulong CanJoinAllSpaces = 1 << 0, Stationary = 1 << 4, IgnoresCycle = 1 << 6, FullScreenAuxiliary = 1 << 8;
    private const long StatusWindowLevel = 25;

    /// <summary>Makes an Avalonia window float over everything, including full-screen Roblox.</summary>
    public static void MakeOverlay(Avalonia.Controls.Window window, bool clickThrough)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var ns = NSWindow(window);
        if (ns == IntPtr.Zero) return;
        try
        {
            ObjC.SendLong(ns, ObjC.Sel("setLevel:"), StatusWindowLevel);
            ObjC.SendULong(ns, ObjC.Sel("setCollectionBehavior:"), CanJoinAllSpaces | Stationary | IgnoresCycle | FullScreenAuxiliary);
            ObjC.SendBool(ns, ObjC.Sel("setHasShadow:"), false);
            SetClickThrough(window, clickThrough);
        }
        catch (Exception ex)
        {
            Services.Paths.Log($"Overlay window setup failed: {ex.Message}");
        }
    }

    public static void SetClickThrough(Avalonia.Controls.Window window, bool on)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var ns = NSWindow(window);
        if (ns != IntPtr.Zero) ObjC.SendBool(ns, ObjC.Sel("setIgnoresMouseEvents:"), on);
    }

    private static IntPtr NSWindow(Avalonia.Controls.Window window)
    {
        var handle = window.TryGetPlatformHandle();
        return handle?.Handle ?? IntPtr.Zero;
    }
}

/// <summary>Reads whether keys / mouse buttons are held right now (CoreGraphics).</summary>
internal static class MacKeys
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const int HidSystemState = 1;

    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGEventSourceKeyState(int stateId, ushort key);

    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGEventSourceButtonState(int stateId, uint button);

    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightListenEventAccess();

    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRequestListenEventAccess();

    // macOS key codes (US layout positions).
    public const ushort W = 13, A = 0, S = 1, D = 2, Space = 49;
    public const ushort O = 31, B = 11, M = 46;

    public static bool IsKeyDown(ushort key) => OperatingSystem.IsMacOS() && CGEventSourceKeyState(HidSystemState, key);

    /// <summary>0 = left, 1 = right.</summary>
    public static bool IsButtonDown(uint button) => OperatingSystem.IsMacOS() && CGEventSourceButtonState(HidSystemState, button);

    /// <summary>
    /// macOS only lets apps see keys pressed in other apps (like Roblox) after you allow it in
    /// System Settings → Privacy &amp; Security → Input Monitoring.
    /// </summary>
    public static bool HasInputMonitoring
    {
        get
        {
            if (!OperatingSystem.IsMacOS()) return true;
            try { return CGPreflightListenEventAccess(); } catch { return true; }
        }
    }

    /// <summary>Shows macOS's "allow Input Monitoring" prompt (only the first time).</summary>
    public static void RequestInputMonitoring()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try { CGRequestListenEventAccess(); } catch { /* older macOS */ }
    }
}
