using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace Nimbus.Services;

/// <summary>
/// The Nimbus icon in the Windows system tray (bottom-right). Double-click opens Nimbus;
/// right-click shows a menu built fresh each time (so Quick Play is always current).
/// Plain Win32 (Shell_NotifyIcon), so no WinForms dependency.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const int NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4;
    private const int WM_APP = 0x8000, CallbackMessage = WM_APP + 1;
    private const int WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203, WM_RBUTTONUP = 0x205;
    private const int IMAGE_ICON = 1, LR_LOADFROMFILE = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(IntPtr hInst, string name, int type, int cx, int cy, int load);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private readonly NativeHost _host;
    private readonly Func<ContextMenu> _buildMenu;
    private readonly Action _open;
    private NOTIFYICONDATA _data;
    private bool _added;

    public TrayIcon(NativeHost host, Func<ContextMenu> buildMenu, Action open)
    {
        _host = host;
        _buildMenu = buildMenu;
        _open = open;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "nimbus.ico");
        _data = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = host.Handle,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = CallbackMessage,
            hIcon = File.Exists(iconPath) ? LoadImage(IntPtr.Zero, iconPath, IMAGE_ICON, 16, 16, LR_LOADFROMFILE) : IntPtr.Zero,
            szTip = "Nimbus",
            szInfo = "",
            szInfoTitle = "",
        };

        _added = Shell_NotifyIcon(NIM_ADD, ref _data);
        if (!_added) Paths.Log("Tray icon could not be added");

        host.Handlers.Add(OnMessage);
    }

    public void SetTooltip(string text)
    {
        _data.szTip = text.Length > 120 ? text[..120] : text;
        if (_added) Shell_NotifyIcon(NIM_MODIFY, ref _data);
    }

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != CallbackMessage) return false;

        switch ((int)(lParam.ToInt64() & 0xFFFF))
        {
            case WM_LBUTTONDBLCLK:
            case WM_LBUTTONUP:
                _open();
                break;
            case WM_RBUTTONUP:
                ShowMenu();
                break;
        }
        return true;
    }

    private void ShowMenu()
    {
        GetCursorPos(out var cursor);

        // Convert screen pixels to WPF units for the current DPI.
        var point = new Point(cursor.X, cursor.Y);
        if (_host.Source.CompositionTarget is { } target)
            point = target.TransformFromDevice.Transform(point);

        var menu = _buildMenu();
        menu.Placement = PlacementMode.AbsolutePoint;
        menu.HorizontalOffset = point.X;
        menu.VerticalOffset = point.Y;
        menu.Opened += (_, _) =>
        {
            // Lets the menu close normally when you click somewhere else.
            if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
        };
        menu.IsOpen = true;
    }

    public void Dispose()
    {
        _host.Handlers.Remove(OnMessage);
        if (_added) Shell_NotifyIcon(NIM_DELETE, ref _data);
        _added = false;
        if (_data.hIcon != IntPtr.Zero) DestroyIcon(_data.hIcon);
    }
}
