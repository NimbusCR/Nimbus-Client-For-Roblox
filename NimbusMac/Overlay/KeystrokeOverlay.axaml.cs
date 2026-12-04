using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nimbus.Mac;

namespace Nimbus.Overlay;

/// <summary>Always-on-top, click-through keystroke + CPS display.</summary>
public partial class KeystrokeOverlay : Window
{
    private static readonly IBrush Idle = new SolidColorBrush(Color.Parse("#B30A0C12"));

    private readonly InputMonitor _input = new();
    private readonly DispatcherTimer _cpsTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Dictionary<int, Border> _keys;
    private IBrush _pressed = Brushes.White;
    private IBrush _pressedText = Brushes.Black;
    private bool _moveMode;

    /// <summary>Raised when the user finishes dragging the overlay.</summary>
    public event Action<double, double>? Moved;

    public KeystrokeOverlay()
    {
        InitializeComponent();

        _keys = new Dictionary<int, Border>
        {
            [InputMonitor.W] = KeyW,
            [InputMonitor.A] = KeyA,
            [InputMonitor.S] = KeyS,
            [InputMonitor.D] = KeyD,
            [InputMonitor.Space] = KeySpace,
            [InputMonitor.LeftButton] = KeyLmb,
            [InputMonitor.RightButton] = KeyRmb,
        };

        _input.KeyChanged += (id, down) => Dispatcher.UIThread.Post(() => SetPressed(id, down));
        _cpsTimer.Tick += (_, _) =>
        {
            var (left, right) = _input.GetCps();
            LmbCps.Text = $"{left} CPS";
            RmbCps.Text = $"{right} CPS";
        };

        Opened += (_, _) => MacWindow.MakeOverlay(this, clickThrough: !_moveMode);
        PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (IsVisible) { _input.Start(); _cpsTimer.Start(); MacWindow.MakeOverlay(this, clickThrough: !_moveMode); }
            else { _input.Stop(); _cpsTimer.Stop(); }
        };
        PointerPressed += (_, e) =>
        {
            if (!_moveMode || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            BeginMoveDrag(e);
        };
        PointerReleased += (_, _) =>
        {
            if (!_moveMode) return;
            var scale = Screens.ScreenFromWindow(this)?.Scaling ?? 1;
            Moved?.Invoke(Position.X / scale, Position.Y / scale);
        };
        Closed += (_, _) => _input.Dispose();
    }

    public void Apply(OverlaySettings s)
    {
        var zoom = Math.Clamp(s.Scale, 0.5, 2.0);
        Zoom.LayoutTransform = new ScaleTransform(zoom, zoom);
        Opacity = Math.Clamp(s.Opacity, 0.2, 1.0);

        MovementRows.IsVisible = s.ShowMovement;
        KeySpace.IsVisible = s.ShowSpace;
        MouseRow.IsVisible = s.ShowMouse;
        LmbCps.IsVisible = RmbCps.IsVisible = s.ShowCps;

        if (s.Theme == "Classic")
        {
            _pressed = Brushes.White;
            _pressedText = Brushes.Black;
        }
        else
        {
            _pressed = Application.Current?.FindResource("PopGradient") as IBrush ?? Brushes.Orange;
            _pressedText = new SolidColorBrush(Color.FromRgb(0x1A, 0x10, 0x05));
        }

        var screen = Screens.Primary;
        double scale = screen?.Scaling ?? 1;
        if (s.Left is { } left && s.Top is { } top)
        {
            Position = new PixelPoint((int)(left * scale), (int)(top * scale));
        }
        else if (screen is not null)
        {
            // Default: bottom-left of the main screen.
            var area = screen.WorkingArea;
            Position = new PixelPoint(area.X + (int)(24 * scale), area.Bottom - (int)(320 * scale));
        }
    }

    /// <summary>Move mode: the overlay can be dragged and stops being click-through.</summary>
    public void SetMoveMode(bool enabled)
    {
        _moveMode = enabled;
        MacWindow.SetClickThrough(this, !enabled);
        MoveHint.IsVisible = enabled;
        Root.Background = enabled ? new SolidColorBrush(Color.FromArgb(0x66, 0x8B, 0x5C, 0xF6)) : Brushes.Transparent;
        Cursor = enabled ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
    }

    private void SetPressed(int id, bool down)
    {
        if (!_keys.TryGetValue(id, out var key)) return;
        key.Background = down ? _pressed : Idle;

        foreach (var text in FindTexts(key))
            text.Foreground = down ? _pressedText : Brushes.White;
        if (key.Child is Rectangle bar)
            bar.Fill = down ? _pressedText : Brushes.White;
    }

    private static IEnumerable<TextBlock> FindTexts(Border key)
    {
        if (key.Child is TextBlock t) yield return t;
        if (key.Child is Panel p)
            foreach (var child in p.Children)
                if (child is TextBlock tb) yield return tb;
    }
}
