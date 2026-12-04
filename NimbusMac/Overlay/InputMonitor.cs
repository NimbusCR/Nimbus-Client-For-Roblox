using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Nimbus.Mac;

namespace Nimbus.Overlay;

/// <summary>
/// Watches a handful of keys and mouse buttons by polling their state (like a game's own
/// keystroke HUD). It never reads typed text, hooks other apps or touches Roblox.
/// </summary>
public sealed class InputMonitor : IDisposable
{
    /// <summary>Ids for the things we watch (keyboard ones are macOS key codes).</summary>
    public const int W = MacKeys.W, A = MacKeys.A, S = MacKeys.S, D = MacKeys.D, Space = MacKeys.Space,
                     LeftButton = 1000, RightButton = 1001;

    private static readonly int[] Watched = { W, A, S, D, Space, LeftButton, RightButton };

    private readonly Dictionary<int, bool> _down = new();
    private readonly Queue<long> _leftClicks = new();
    private readonly Queue<long> _rightClicks = new();
    private readonly object _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Thread? _thread;
    private volatile bool _running;

    /// <summary>Raised on the polling thread when a watched key goes down or up.</summary>
    public event Action<int, bool>? KeyChanged;

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Nimbus input monitor" };
        _thread.Start();
    }

    public void Stop() => _running = false;

    public void Dispose() => Stop();

    /// <summary>Clicks per second over the last second.</summary>
    public (int Left, int Right) GetCps()
    {
        lock (_lock)
        {
            Trim(_leftClicks);
            Trim(_rightClicks);
            return (_leftClicks.Count, _rightClicks.Count);
        }
    }

    private void Trim(Queue<long> clicks)
    {
        var cutoff = _clock.ElapsedMilliseconds - 1000;
        while (clicks.Count > 0 && clicks.Peek() < cutoff) clicks.Dequeue();
    }

    private static bool IsDown(int id) => id switch
    {
        LeftButton => MacKeys.IsButtonDown(0),
        RightButton => MacKeys.IsButtonDown(1),
        _ => MacKeys.IsKeyDown((ushort)id),
    };

    private void Loop()
    {
        while (_running)
        {
            try
            {
                foreach (var id in Watched)
                {
                    bool isDown = IsDown(id);
                    _down.TryGetValue(id, out var wasDown);
                    if (isDown == wasDown) continue;

                    _down[id] = isDown;
                    if (isDown) RecordClick(id);
                    KeyChanged?.Invoke(id, isDown);
                }
            }
            catch (Exception ex)
            {
                Services.Paths.Log($"Input monitor stopped: {ex.Message}");
                _running = false;
                return;
            }
            Thread.Sleep(4);
        }
    }

    private void RecordClick(int id)
    {
        if (id != LeftButton && id != RightButton) return;
        lock (_lock)
        {
            (id == LeftButton ? _leftClicks : _rightClicks).Enqueue(_clock.ElapsedMilliseconds);
        }
    }
}
