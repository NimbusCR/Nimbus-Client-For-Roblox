using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Nimbus.Services;

public sealed class PlaySession
{
    public long PlaceId { get; set; }
    public long UniverseId { get; set; }
    public string Name { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public TimeSpan Duration => End - Start;
}

public sealed record GameTotal(long PlaceId, long UniverseId, string Name, TimeSpan Total, DateTime LastPlayed, int Sessions);

/// <summary>Play-time history (stats.json), filled in from the activity watcher.</summary>
public static class PlaytimeStore
{
    private static readonly string FilePath = Path.Combine(Paths.Root, "stats.json");
    private static readonly object Lock = new();
    private static List<PlaySession> _sessions = new();

    public static event Action? Changed;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                _sessions = JsonSerializer.Deserialize<List<PlaySession>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex)
        {
            Paths.Log($"Stats unreadable: {ex.Message}");
        }
    }

    public static void Add(PlaySession session)
    {
        if (session.Duration < TimeSpan.FromSeconds(30)) return; // ignore failed joins / instant leaves
        lock (Lock)
        {
            _sessions.Add(session);
            if (_sessions.Count > 5000) _sessions.RemoveRange(0, _sessions.Count - 5000);
            try
            {
                Paths.Ensure();
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_sessions));
            }
            catch (Exception ex)
            {
                Paths.Log($"Stats save failed: {ex.Message}");
            }
        }
        Changed?.Invoke();
    }

    public static IReadOnlyList<PlaySession> All
    {
        get { lock (Lock) return _sessions.ToList(); }
    }

    public static TimeSpan TotalSince(DateTime since) =>
        All.Where(s => s.End > since)
           .Aggregate(TimeSpan.Zero, (sum, s) => sum + (s.End - (s.Start < since ? since : s.Start)));

    /// <summary>Per-game totals, most played first.</summary>
    public static List<GameTotal> Totals(DateTime? since = null) =>
        All.Where(s => since is null || s.End > since)
           .GroupBy(s => s.UniverseId != 0 ? s.UniverseId : -s.PlaceId)
           .Select(g =>
           {
               var last = g.MaxBy(s => s.End)!;
               var total = g.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Duration);
               return new GameTotal(last.PlaceId, last.UniverseId, last.Name, total, last.End, g.Count());
           })
           .OrderByDescending(t => t.Total)
           .ToList();

    public static (TimeSpan Total, DateTime? LastPlayed) ForPlace(long placeId)
    {
        var mine = All.Where(s => s.PlaceId == placeId).ToList();
        if (mine.Count == 0) return (TimeSpan.Zero, null);
        return (mine.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Duration), mine.Max(s => s.End));
    }

    public static string Ago(DateTime when)
    {
        var d = DateTime.Now - when;
        if (d.TotalMinutes < 1) return "just now";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes}m ago";
        if (d.TotalDays < 1) return $"{(int)d.TotalHours}h ago";
        if (d.TotalDays < 2) return "yesterday";
        return $"{(int)d.TotalDays} days ago";
    }

    public static string Hours(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{t.TotalHours:0.#}h" : $"{Math.Max(1, (int)t.TotalMinutes)}m";
}
