using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Nimbus.Services;

namespace Nimbus.Overlay;

/// <summary>
/// Measures Roblox's FPS from the outside, the same way Xbox Game Bar / PresentMon do: Windows
/// reports every frame a game "presents" through its event tracing (ETW). Nothing touches Roblox.
/// Windows only lets administrator programs listen to these events.
/// </summary>
public static class FpsMonitor
{
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");   // Direct3D 10/11/12
    private static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");   // Direct3D 9
    private const int DxgiPresentStart = 42, DxgiPresentMpoStart = 55, D3D9PresentStart = 1;
    private const string SessionName = "Nimbus-FPS";

    private static TraceEventSession? _session;
    private static Timer? _timer;
    private static HashSet<int> _robloxPids = new();
    private static int _frames;
    private static int _users;

    /// <summary>Frames per second over the last second, or null when Roblox isn't drawing.</summary>
    public static int? Fps { get; private set; }

    /// <summary>True when Nimbus can measure FPS (it's running as administrator).</summary>
    public static bool CanMeasure => TraceEventSession.IsElevated() == true;

    /// <summary>Start measuring (counted: each Start needs a matching Stop).</summary>
    public static void Start()
    {
        if (Interlocked.Increment(ref _users) > 1 || !CanMeasure) return;
        try
        {
            _session = new TraceEventSession(SessionName) { StopOnDispose = true };
            _session.EnableProvider(DxgiProvider, TraceEventLevel.Informational);
            _session.EnableProvider(D3D9Provider, TraceEventLevel.Informational);
            _session.Source.AllEvents += OnEvent;
            var source = _session.Source;
            Task.Run(() =>
            {
                try { source.Process(); }
                catch (Exception ex) { Paths.Log($"FPS counter stopped: {ex.Message}"); }
            });
            _timer = new Timer(_ => Sample(), null, 1000, 1000);
        }
        catch (Exception ex)
        {
            Paths.Log($"FPS counter failed to start: {ex.Message}");
            StopSession();
        }
    }

    public static void Stop()
    {
        if (Interlocked.Decrement(ref _users) > 0) return;
        _users = 0;
        StopSession();
    }

    private static void StopSession()
    {
        _timer?.Dispose();
        _timer = null;
        try { _session?.Dispose(); } catch { /* already gone */ }
        _session = null;
        Fps = null;
    }

    private static void OnEvent(TraceEvent e)
    {
        var id = (int)e.ID;
        bool present = (e.ProviderGuid == DxgiProvider && id is DxgiPresentStart or DxgiPresentMpoStart)
                    || (e.ProviderGuid == D3D9Provider && id == D3D9PresentStart);
        if (present && _robloxPids.Contains(e.ProcessID)) Interlocked.Increment(ref _frames);
    }

    private static void Sample()
    {
        var frames = Interlocked.Exchange(ref _frames, 0);

        var pids = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
        {
            pids.Add(p.Id);
            p.Dispose();
        }
        _robloxPids = pids;

        Fps = pids.Count == 0 || frames == 0 ? null : frames;
    }
}
