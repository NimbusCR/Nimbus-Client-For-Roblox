using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Nimbus.Overlay;

/// <summary>
/// Watches a handful of keys and mouse buttons by polling their state (like a game's own
/// keystroke HUD). It never reads typed text, hooks other processes or touches Roblox.
/// </summary>
public sealed class InputMonitor : IDisposable
{
    public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_SPACE = 0x20,
                     VK_W = 0x57, VK_A = 0x41, VK_S = 0x53, VK_D = 0x44;

    private static readonly int[] Watched = { VK_W, VK_A, VK_S, VK_D, VK_SPACE, VK_LBUTTON, VK_RBUTTON };

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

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

    private void Loop()
    {
        while (_running)
        {
            foreach (var vk in Watched)
            {
                var state = GetAsyncKeyState(vk);
                bool isDown = (state & 0x8000) != 0;
                bool pressedSinceLastPoll = (state & 0x0001) != 0; // catches very fast taps between polls

                _down.TryGetValue(vk, out var wasDown);

                if (isDown != wasDown)
                {
                    _down[vk] = isDown;
                    if (isDown) RecordClick(vk);
                    KeyChanged?.Invoke(vk, isDown);
                }
                else if (!isDown && pressedSinceLastPoll)
                {
                    // Down and up happened entirely between two polls.
                    RecordClick(vk);
                    KeyChanged?.Invoke(vk, true);
                    KeyChanged?.Invoke(vk, false);
                }
            }
            Thread.Sleep(4);
        }
    }

    private void RecordClick(int vk)
    {
        if (vk != VK_LBUTTON && vk != VK_RBUTTON) return;
        lock (_lock)
        {
            (vk == VK_LBUTTON ? _leftClicks : _rightClicks).Enqueue(_clock.ElapsedMilliseconds);
        }
    }
}
