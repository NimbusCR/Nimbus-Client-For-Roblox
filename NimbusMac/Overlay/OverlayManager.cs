using System;
using System.Diagnostics;
using Avalonia.Threading;
using Nimbus.Services;

namespace Nimbus.Overlay;

/// <summary>
/// Shows/hides the keystroke overlay, watches whether Roblox is running, and decides when Nimbus
/// can quit. When the overlay is on, Nimbus keeps running while Roblox is open, then exits on its own.
/// </summary>
public static class OverlayManager
{
    private static AppSettings _settings = new();
    private static KeystrokeOverlay? _window;
    private static DispatcherTimer? _timer;
    private static DateTime _graceUntil = DateTime.MinValue;
    private static bool _moveMode;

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
        Update();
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

        ExitIfIdle();
    }

    /// <summary>Quit once no Nimbus window is open and there's no reason to stay in the background.</summary>
    public static void ExitIfIdle()
    {
        // Living in the menu bar: never quit on our own (Quit is in the menu).
        if (_settings.CloseToTray) return;
        if (App.AnyMainWindowOpen()) return;

        bool overlayNeedsUs = _settings.Overlay.Enabled && (IsRobloxRunning || DateTime.Now < _graceUntil);
        if (overlayNeedsUs) return;

        _timer?.Stop();
        App.Quit();
    }

    private static bool CheckRoblox()
    {
        var processes = Process.GetProcessesByName(GameLauncher.RobloxProcess);
        bool running = processes.Length > 0;
        foreach (var p in processes) p.Dispose();
        return running;
    }
}
