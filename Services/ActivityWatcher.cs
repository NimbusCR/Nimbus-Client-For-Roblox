using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Nimbus.Services;

public sealed record GameSession(long PlaceId, string JobId, string? ServerIp, DateTime Started);

/// <summary>
/// Follows Roblox's own log file to see which game you're in. Nothing is injected into Roblox:
/// it just reads the text log Roblox writes to %LOCALAPPDATA%\Roblox\logs.
/// Powers Discord status, the server-region popup and play-time stats.
/// </summary>
public sealed class ActivityWatcher
{
    private static readonly string LogDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");

    private static readonly Regex JoinRegex = new(@"! Joining game '([0-9a-fA-F\-]+)' place (\d+) at ([\d\.]+)", RegexOptions.Compiled);
    private static readonly Regex UdmuxRegex = new(@"UDMUX Address = ([\d\.]+)", RegexOptions.Compiled);
    // Backup join signal used by newer clients: "Report game_join_loadtime: placeid:123, ..."
    private static readonly Regex LoadTimeRegex = new(@"game_join_loadtime:.*?placeid:(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private const string PendingJob = "pending-launch";
    private static readonly string[] LeaveMarkers =
    {
        "Time to disconnect replication data",
        "leaveUGCGameInternal",
        "Client:Disconnect",
    };

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _file;
    private long _position;
    private string _partial = "";
    private bool _busy;
    private DateTime _pendingUntil = DateTime.MinValue;

    /// <summary>The game you're in right now, if any.</summary>
    public GameSession? Current { get; private set; }

    public event Action<GameSession>? Joined;
    /// <summary>Raised a few seconds after joining, once the real server address is known.</summary>
    public event Action<GameSession>? ServerKnown;
    public event Action<GameSession, TimeSpan>? Left;

    public ActivityWatcher() => _timer.Tick += async (_, _) => await TickAsync();

    public void Start() => _timer.Start();

    /// <summary>
    /// Nimbus just launched this game, so we already know where you're going. This counts as
    /// "in game" right away, even if Roblox's log doesn't say so; the log can still refine it.
    /// </summary>
    public void NotifyLaunched(long placeId)
    {
        if (Current is { } now && now.PlaceId == placeId) return;
        EndSession();
        _pendingUntil = DateTime.Now.AddSeconds(90); // give Roblox time to start up
        Current = new GameSession(placeId, PendingJob, null, DateTime.Now);
        AnnounceJoin(Current);
    }
    public void Stop() => _timer.Stop();

    private async Task TickAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (!Nimbus.Overlay.OverlayManager.IsRobloxRunning)
            {
                // A game we just launched may not have a Roblox window yet.
                if (Current?.JobId == PendingJob && DateTime.Now < _pendingUntil) return;
                EndSession();
                return;
            }

            var (lines, catchingUp) = await Task.Run(ReadNewLines);
            if (!catchingUp)
            {
                foreach (var line in lines) Handle(line, silent: false);
                return;
            }

            // First read of an existing log (e.g. Nimbus opened mid-game): replay quietly,
            // then announce only where you are right now.
            // A new log means a new Roblox launch: close any previous session first,
            // unless it's the game Nimbus itself just launched (keep that one going).
            var pending = Current is { JobId: PendingJob } p ? p : null;
            if (pending is null) EndSession();

            foreach (var line in lines) Handle(line, silent: true);

            if (pending is not null && Current is not null && Current.PlaceId == pending.PlaceId)
            {
                if (Current.JobId != PendingJob) ScheduleServerKnown(Current.JobId); // confirmed by the log
            }
            else if (Current is not null)
            {
                Current = Current with { Started = DateTime.Now };
                AnnounceJoin(Current);
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Activity watcher: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private (List<string> Lines, bool CatchingUp) ReadNewLines()
    {
        var result = new List<string>();
        bool catchingUp = false;
        if (!Directory.Exists(LogDir)) return (result, false);

        var newest = new DirectoryInfo(LogDir)
            .EnumerateFiles("*.log")
            // Roblox also writes "..._Player_XXXX_CrashHandler_last.log" next to every game log.
            // It's created a moment later (so it looks newest) but never contains join/leave lines.
            .Where(f => f.Name.Contains("_Player_", StringComparison.OrdinalIgnoreCase)
                     && !f.Name.Contains("CrashHandler", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.CreationTimeUtc)
            .ThenByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault();
        if (newest is null) return (result, false);

        if (newest.FullName != _file)
        {
            // A new Roblox launch started a new log: read it from the beginning.
            _file = newest.FullName;
            _position = 0;
            _partial = "";
            catchingUp = newest.Length > 0;
        }

        using var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length < _position) _position = 0; // log was truncated
        stream.Seek(_position, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = _partial + reader.ReadToEnd();
        _position = stream.Position;

        var parts = text.Split('\n');
        _partial = parts[^1]; // last piece may be an incomplete line
        for (int i = 0; i < parts.Length - 1; i++) result.Add(parts[i].TrimEnd('\r'));
        return (result, catchingUp);
    }

    private void Handle(string line, bool silent)
    {
        var join = JoinRegex.Match(line);
        if (join.Success)
        {
            var placeId = long.Parse(join.Groups[2].Value);

            // The log confirms the game Nimbus launched: fill in the details without a second "joined".
            if (Current is { JobId: PendingJob } pending && pending.PlaceId == placeId)
            {
                Current = pending with { JobId = join.Groups[1].Value, ServerIp = join.Groups[3].Value };
                if (!silent) ScheduleServerKnown(Current.JobId);
                return;
            }

            if (silent) Current = null; else EndSession();
            Current = new GameSession(placeId, join.Groups[1].Value, join.Groups[3].Value, DateTime.Now);
            if (!silent) AnnounceJoin(Current);
            return;
        }

        var loadTime = LoadTimeRegex.Match(line);
        if (loadTime.Success && long.TryParse(loadTime.Groups[1].Value, out var loadedPlace)
            && (Current is null || Current.PlaceId != loadedPlace))
        {
            if (silent) Current = null; else EndSession();
            Current = new GameSession(loadedPlace, $"place-{loadedPlace}", null, DateTime.Now);
            if (!silent) AnnounceJoin(Current);
            return;
        }

        var udmux = UdmuxRegex.Match(line);
        if (udmux.Success && Current is not null)
        {
            Current = Current with { ServerIp = udmux.Groups[1].Value };
            return;
        }

        if (Current is not null && LeaveMarkers.Any(m => line.Contains(m, StringComparison.Ordinal)))
        {
            if (silent) Current = null; else EndSession();
        }
    }

    private void AnnounceJoin(GameSession session)
    {
        Paths.Log($"Joined place {session.PlaceId}");
        Joined?.Invoke(session);
        if (session.JobId != PendingJob) ScheduleServerKnown(session.JobId);
    }

    /// <summary>Give Roblox a moment to log the real (UDMUX) server address before reporting it.</summary>
    private void ScheduleServerKnown(string jobId)
    {
        _ = Task.Delay(4000).ContinueWith(_ =>
        {
            if (Current is { } now && now.JobId == jobId) ServerKnown?.Invoke(now);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void EndSession()
    {
        if (Current is null) return;
        var ended = Current;
        Current = null;
        Paths.Log($"Left place {ended.PlaceId}");
        Left?.Invoke(ended, DateTime.Now - ended.Started);
    }
}
