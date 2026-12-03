using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nimbus.Overlay;

/// <summary>Always-on-top, click-through keystroke + CPS display.</summary>
public partial class KeystrokeOverlay : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    private readonly InputMonitor _input = new();
    private readonly DispatcherTimer _cpsTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Dictionary<int, Border> _keys;
    private Brush _idle = Brushes.Transparent;
    private Brush _pressed = Brushes.White;
    private Brush _pressedText = Brushes.Black;
    private bool _moveMode;

    /// <summary>Raised when the user finishes dragging the overlay.</summary>
    public event Action<double, double>? Moved;

    public KeystrokeOverlay()
    {
        InitializeComponent();

        _keys = new Dictionary<int, Border>
        {
            [InputMonitor.VK_W] = KeyW,
            [InputMonitor.VK_A] = KeyA,
            [InputMonitor.VK_S] = KeyS,
            [InputMonitor.VK_D] = KeyD,
            [InputMonitor.VK_SPACE] = KeySpace,
            [InputMonitor.VK_LBUTTON] = KeyLmb,
            [InputMonitor.VK_RBUTTON] = KeyRmb,
        };

        _input.KeyChanged += (vk, down) => Dispatcher.InvokeAsync(() => SetPressed(vk, down));
        _cpsTimer.Tick += (_, _) =>
        {
            var (left, right) = _input.GetCps();
            LmbCps.Text = $"{left} CPS";
            RmbCps.Text = $"{right} CPS";
        };

        SourceInitialized += (_, _) => SetClickThrough(true);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _input.Start(); _cpsTimer.Start(); }
            else { _input.Stop(); _cpsTimer.Stop(); }
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!_moveMode || e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            Moved?.Invoke(Left, Top);
        };
        Closed += (_, _) => _input.Dispose();
    }

    public void Apply(OverlaySettings s)
    {
        Zoom.ScaleX = Zoom.ScaleY = Math.Clamp(s.Scale, 0.5, 2.0);
        Opacity = Math.Clamp(s.Opacity, 0.2, 1.0);

        MovementRows.Visibility = s.ShowMovement ? Visibility.Visible : Visibility.Collapsed;
        KeySpace.Visibility = s.ShowSpace ? Visibility.Visible : Visibility.Collapsed;
        MouseRow.Visibility = s.ShowMouse ? Visibility.Visible : Visibility.Collapsed;
        LmbCps.Visibility = RmbCps.Visibility = s.ShowCps ? Visibility.Visible : Visibility.Collapsed;

        if (s.Theme == "Classic")
        {
            _pressed = Brushes.White;
            _pressedText = Brushes.Black;
        }
        else
        {
            _pressed = (Brush)Application.Current.Resources["PopGradient"];
            _pressedText = new SolidColorBrush(Color.FromRgb(0x1A, 0x10, 0x05));
        }

        if (s.Left is { } left && s.Top is { } top)
        {
            Left = left;
            Top = top;
        }
        else
        {
            // Default: bottom-left of the primary screen.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 24;
            Top = SystemParameters.WorkArea.Bottom - 320;
        }
    }

    /// <summary>Move mode: the overlay can be dragged and stops being click-through.</summary>
    public void SetMoveMode(bool enabled)
    {
        _moveMode = enabled;
        SetClickThrough(!enabled);
        MoveHint.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        Root.Background = enabled ? new SolidColorBrush(Color.FromArgb(0x66, 0x8B, 0x5C, 0xF6)) : Brushes.Transparent;
        Cursor = enabled ? Cursors.SizeAll : null;
    }

    private void SetPressed(int vk, bool down)
    {
        if (!_keys.TryGetValue(vk, out var key)) return;

        if (_idle == Brushes.Transparent) _idle = key.Background; // remember the style's idle colour
        key.Background = down ? _pressed : _idle;

        foreach (var text in FindTexts(key))
            text.Foreground = down ? _pressedText : Brushes.White;
        if (key.Child is System.Windows.Shapes.Rectangle bar)
            bar.Fill = down ? _pressedText : Brushes.White;
    }

    private static IEnumerable<TextBlock> FindTexts(Border key)
    {
        if (key.Child is TextBlock t) yield return t;
        if (key.Child is Panel p)
            foreach (var child in p.Children)
                if (child is TextBlock tb) yield return tb;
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
