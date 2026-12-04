using System;
using Nimbus.Views;

namespace Nimbus.Services;

/// <summary>
/// Daily play-time limit: a friendly reminder when you reach it (and optionally 10 minutes before).
/// It only reminds you; Roblox is never closed.
/// </summary>
public static class PlaytimeGoal
{
    private static readonly TimeSpan HeadsUpBefore = TimeSpan.FromMinutes(10);

    /// <summary>Choices shown in Settings: (minutes, label).</summary>
    public static readonly (int Minutes, string Label)[] Options =
    {
        (0, "Off"), (30, "30 minutes"), (60, "1 hour"), (90, "1.5 hours"), (120, "2 hours"),
        (180, "3 hours"), (240, "4 hours"), (300, "5 hours"), (360, "6 hours"),
    };

    /// <summary>Time played today: finished sessions plus the game you're in right now.</summary>
    public static TimeSpan PlayedToday(DateTime? currentSessionStart)
    {
        var total = PlaytimeStore.TotalSince(DateTime.Today);
        if (currentSessionStart is { } start)
            total += DateTime.Now - (start < DateTime.Today ? DateTime.Today : start);
        return total;
    }

    /// <summary>Called every few seconds; shows each reminder at most once per day.</summary>
    /// <summary>Start of the game in progress, as of the last check (for the Play time tab's progress bar).</summary>
    public static DateTime? CurrentSessionStart { get; private set; }

    public static void Check(AppSettings s, DateTime? currentSessionStart)
    {
        CurrentSessionStart = currentSessionStart;
        if (s.DailyLimitMinutes <= 0) return;

        var limit = TimeSpan.FromMinutes(s.DailyLimitMinutes);
        var played = PlayedToday(currentSessionStart);
        var today = DateTime.Today;

        if (played >= limit && s.DailyLimitShownOn != today)
        {
            s.DailyLimitShownOn = today;
            s.DailyLimitHeadsUpShownOn = today; // no late heads-up after the real one
            Save(s);
            ToastWindow.Notify($"You've played {Label(limit)} today",
                "That's your daily goal. Maybe time for a break?", seconds: 15);
        }
        else if (s.DailyLimitHeadsUp && limit > HeadsUpBefore && played >= limit - HeadsUpBefore
                 && played < limit && s.DailyLimitHeadsUpShownOn != today)
        {
            s.DailyLimitHeadsUpShownOn = today;
            Save(s);
            ToastWindow.Notify("10 minutes left", $"You're close to your {Label(limit)} goal for today.", seconds: 10);
        }
    }

    public static string Label(TimeSpan t) =>
        t.TotalHours >= 1
            ? (t.Minutes == 0 ? $"{(int)t.TotalHours}h" : $"{(int)t.TotalHours}h {t.Minutes}m")
            : $"{Math.Max(0, (int)t.TotalMinutes)}m";

    private static void Save(AppSettings s)
    {
        try { SettingsStore.Save(s); }
        catch (Exception ex) { Paths.Log($"Saving play-time goal failed: {ex.Message}"); }
    }
}
