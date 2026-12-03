using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace Nimbus.Services;

/// <summary>
/// An invisible message-only window. The tray icon and global hotkeys need a window handle
/// to receive their Windows messages, even while Nimbus's real window is hidden.
/// </summary>
public sealed class NativeHost : IDisposable
{
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    /// <summary>Handlers get (msg, wParam, lParam) and return true if they handled it.</summary>
    public List<Func<int, IntPtr, IntPtr, bool>> Handlers { get; } = new();

    public HwndSource Source { get; }

    public IntPtr Handle => Source.Handle;

    public NativeHost()
    {
        var parameters = new HwndSourceParameters("NimbusHost")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = HWND_MESSAGE,
        };
        Source = new HwndSource(parameters);
        Source.AddHook(Hook);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        foreach (var handler in Handlers)
        {
            if (handler(msg, wParam, lParam))
            {
                handled = true;
                break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose() => Source.Dispose();
}
