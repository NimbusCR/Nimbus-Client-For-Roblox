using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nimbus.Overlay;

/// <summary>Small always-on-top, click-through FPS counter.</summary>
public partial class FpsOverlay : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _moveMode;

    /// <summary>Raised when the user finishes dragging the counter.</summary>
    public event Action<double, double>? Moved;

    public FpsOverlay()
    {
        InitializeComponent();

        _refresh.Tick += (_, _) => ShowValue();
        SourceInitialized += (_, _) => SetClickThrough(true);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { FpsMonitor.Start(); _refresh.Start(); ShowValue(); }
            else { _refresh.Stop(); FpsMonitor.Stop(); }
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!_moveMode || e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            Moved?.Invoke(Left, Top);
        };
    }

    private void ShowValue()
    {
        if (!FpsMonitor.CanMeasure)
        {
            FpsValue.Text = "Admin";
            FpsLabel.Text = " needed";
            return;
        }
        FpsLabel.Text = " FPS";
        FpsValue.Text = FpsMonitor.Fps is { } fps ? fps.ToString() : "--";
    }

    public void Apply(OverlaySettings s)
    {
        Zoom.ScaleX = Zoom.ScaleY = Math.Clamp(s.Scale, 0.5, 2.0);
        Opacity = Math.Clamp(s.Opacity, 0.2, 1.0);

        if (s.FpsLeft is { } left && s.FpsTop is { } top)
        {
            Left = left;
            Top = top;
        }
        else
        {
            // Default: top-left corner of the primary screen.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 16;
            Top = 16;
        }
    }

    /// <summary>Move mode: the counter can be dragged and stops being click-through.</summary>
    public void SetMoveMode(bool enabled)
    {
        _moveMode = enabled;
        SetClickThrough(!enabled);
        MoveHint.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        Root.Background = enabled ? new SolidColorBrush(Color.FromArgb(0x66, 0x8B, 0x5C, 0xF6)) : Brushes.Transparent;
        Cursor = enabled ? Cursors.SizeAll : null;
    }

    private void SetClickThrough(bool on)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var style = GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
        style = on ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        SetWindowLong(hwnd, GWL_EXSTYLE, style);
    }
}
