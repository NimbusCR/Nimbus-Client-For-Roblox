using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Nimbus.Services;

namespace Nimbus.Overlay;

/// <summary>
/// Shows/hides the keystroke overlay and decides when Nimbus can quit. When the overlay is on,
/// Nimbus keeps running in the background while Roblox is open, then exits on its own.
/// </summary>
public static class OverlayManager
{
    private static AppSettings _settings = new();
    private static KeystrokeOverlay? _window;
    private static DispatcherTimer? _timer;
    private static DateTime _graceUntil = DateTime.MinValue;
    private static bool _moveMode;
    private static FpsOverlay? _fpsWindow;
    private static bool _fpsMoveMode;

    public static bool IsRobloxRunning { get; private set; }

    /// <summary>Raised (on the UI thread) when Roblox starts or stops.</summary>
    public static event Action<bool>? RobloxStateChanged;

    public static void Initialize(AppSettings settings)
    {
        _settings = settings;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Update();
        _timer.Start();
        Update();
    }

    /// <summary>Call right after starting Roblox: gives it time to appear before we decide it's closed.</summary>
    public static void NotifyLaunched() => _graceUntil = DateTime.Now.AddSeconds(45);

    /// <summary>Re-apply after the user changes overlay settings.</summary>
    public static void Refresh()
    {
        _window?.Apply(_settings.Overlay);
        _fpsWindow?.Apply(_settings.Overlay);
        Update();
    }

    public static void SetFpsMoveMode(bool on)
    {
        _fpsMoveMode = on;
        Update();
        _fpsWindow?.SetMoveMode(on);
    }

    public static void SetMoveMode(bool on)
    {
        _moveMode = on;
        Update();
        _window?.SetMoveMode(on);
    }

    public static void Update()
    {
        var running = CheckRoblox();
        if (running != IsRobloxRunning)
        {
            IsRobloxRunning = running;
            RobloxStateChanged?.Invoke(running);
        }
        var o = _settings.Overlay;
        bool show = _moveMode || (o.Enabled && (!o.OnlyWithRoblox || IsRobloxRunning));

        if (show)
        {
            if (_window is null)
            {
                _window = new KeystrokeOverlay();
                _window.Moved += (left, top) =>
                {
                    _settings.Overlay.Left = left;
                    _settings.Overlay.Top = top;
                    SettingsStore.Save(_settings);
                };
                _window.Apply(o);
            }
            if (!_window.IsVisible) _window.Show();
        }
        else if (_window is { IsVisible: true })
        {
            _window.Hide();
        }

        bool showFps = _fpsMoveMode || (o.ShowFps && (!o.OnlyWithRoblox || IsRobloxRunning));
        if (showFps)
        {
            if (_fpsWindow is null)
            {
                _fpsWindow = new FpsOverlay();
                _fpsWindow.Moved += (left, top) =>
                {
                    _settings.Overlay.FpsLeft = left;
                    _settings.Overlay.FpsTop = top;
                    SettingsStore.Save(_settings);
                };
                _fpsWindow.Apply(o);
            }
            if (!_fpsWindow.IsVisible) _fpsWindow.Show();
        }
        else if (_fpsWindow is { IsVisible: true })
        {
            _fpsWindow.Hide();
        }

        ExitIfIdle();
    }

    /// <summary>Quit once no Nimbus window is open and there's no reason to stay in the background.</summary>
    public static void ExitIfIdle()
    {
        var app = Application.Current;
        if (app is null) return;

        // Living in the tray: never quit on our own (Exit is in the tray menu).
        if (_settings.CloseToTray) return;

        bool anyWindow = app.Windows.OfType<Window>().Any(w => w is not KeystrokeOverlay and not FpsOverlay && w.IsVisible);
        if (anyWindow) return;

        // Multiple Roblox windows only work while Nimbus holds Roblox's singleton lock.
        if (MultiInstance.IsActive && IsRobloxRunning) return;

        bool overlayNeedsUs = (_settings.Overlay.Enabled || _settings.Overlay.ShowFps)
                              && (IsRobloxRunning || DateTime.Now < _graceUntil);
        if (overlayNeedsUs) return;

        _timer?.Stop();
        app.Shutdown();
    }

    private static bool CheckRoblox()
    {
        var processes = Process.GetProcessesByName("RobloxPlayerBeta");
        bool running = processes.Length > 0;
        foreach (var p in processes) p.Dispose();
        return running;
    }
}
