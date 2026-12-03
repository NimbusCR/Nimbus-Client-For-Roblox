using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Services;

namespace Nimbus.ViewModels;

public sealed class StatRow : ObservableObject
{
    private string? _iconUrl;
    public required GameTotal Total { get; init; }
    public required double Fraction { get; init; }   // 0-1, bar length relative to the top game
    public string Name => Total.Name;
    public string Hours => PlaytimeStore.Hours(Total.Total);
    public string LastPlayed => $"Last played {PlaytimeStore.Ago(Total.LastPlayed)} · {Total.Sessions} session{(Total.Sessions == 1 ? "" : "s")}";
    public string? IconUrl { get => _iconUrl; set { _iconUrl = value; OnPropertyChanged(); } }
}

/// <summary>One line in "Recent sessions": "Pilgrammed · Tuesday 4:44 PM · 47m".</summary>
public sealed class SessionRow
{
    public required string Name { get; init; }
    public required string When { get; init; }
    public required string Length { get; init; }
}

/// <summary>The Stats tab: weekly totals and most-played games.</summary>
public sealed class StatsViewModel : ObservableObject
{
    private int _rangeIndex = 1;

    public StatsViewModel() => PlaytimeStore.Changed += () =>
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(Refresh);

    public IReadOnlyList<string> Ranges { get; } = new[] { "Today", "This week", "This month", "All time" };

    public int RangeIndex
    {
        get => _rangeIndex;
        set { _rangeIndex = value; OnPropertyChanged(); Refresh(); }
    }

    public ObservableCollection<StatRow> Games { get; } = new();

    public string Today => PlaytimeStore.Hours(PlaytimeStore.TotalSince(DateTime.Today));
    public string ThisWeek => PlaytimeStore.Hours(PlaytimeStore.TotalSince(StartOfWeek));
    public string AllTime => PlaytimeStore.Hours(PlaytimeStore.TotalSince(DateTime.MinValue));
    public string SessionCount => PlaytimeStore.All.Count.ToString();
    public bool IsEmpty => PlaytimeStore.All.Count == 0;

    private static DateTime StartOfWeek
    {
        get
        {
            var today = DateTime.Today;
            int diff = ((int)today.DayOfWeek + 6) % 7; // Monday
            return today.AddDays(-diff);
        }
    }

    private DateTime? Since => _rangeIndex switch
    {
        0 => DateTime.Today,
        1 => StartOfWeek,
        2 => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1),
        _ => null
    };

    // ---------- Recent sessions ----------

    public ObservableCollection<SessionRow> RecentSessions { get; } = new();
    public bool HasSessions => RecentSessions.Count > 0;

    private static string WhenText(DateTime start)
    {
        var day = start.Date == DateTime.Today ? "Today"
                : start.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
                : DateTime.Today - start.Date < TimeSpan.FromDays(7) ? start.ToString("dddd")
                : start.ToString("MMM d");
        return $"{day}, {start:h:mm tt}";
    }

    private static string LengthText(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{Math.Max(1, (int)t.TotalMinutes)}m";

    // ---------- Weekly recap ----------

    public string RecapHeadline { get; private set; } = "";
    public string RecapCompare { get; private set; } = "";
    public string RecapTopGame { get; private set; } = "";
    public string RecapDays { get; private set; } = "";
    public string RecapLongest { get; private set; } = "";
    public bool HasRecap { get; private set; }

    private void BuildRecap()
    {
        var weekStart = StartOfWeek;
        var lastWeekStart = weekStart.AddDays(-7);
        var all = PlaytimeStore.All;
        var thisWeek = all.Where(s => s.Start >= weekStart).ToList();
        var lastWeekTotal = all.Where(s => s.Start >= lastWeekStart && s.Start < weekStart)
                               .Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Duration);
        var total = thisWeek.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Duration);

        HasRecap = thisWeek.Count > 0 || lastWeekTotal > TimeSpan.Zero;
        RecapHeadline = $"{LengthText(total)} played this week";

        if (lastWeekTotal <= TimeSpan.Zero) RecapCompare = "Nothing tracked last week to compare with.";
        else
        {
            var change = (total.TotalMinutes - lastWeekTotal.TotalMinutes) / lastWeekTotal.TotalMinutes * 100;
            RecapCompare = Math.Abs(change) < 5 ? $"About the same as last week ({LengthText(lastWeekTotal)})."
                         : change > 0 ? $"Up {change:0}% from last week ({LengthText(lastWeekTotal)})."
                         : $"Down {-change:0}% from last week ({LengthText(lastWeekTotal)}).";
        }

        var top = PlaytimeStore.Totals(weekStart).FirstOrDefault();
        RecapTopGame = top is null ? "No games yet this week." : $"Most played: {top.Name} ({LengthText(top.Total)})";

        int days = thisWeek.Select(s => s.Start.Date).Distinct().Count();
        int daysSoFar = (DateTime.Today - weekStart).Days + 1;
        RecapDays = $"Played on {days} of {daysSoFar} day{(daysSoFar == 1 ? "" : "s")} so far";

        var longest = thisWeek.MaxBy(s => s.Duration);
        RecapLongest = longest is null ? "" : $"Longest session: {LengthText(longest.Duration)} in {longest.Name}";

        foreach (var name in new[] { nameof(RecapHeadline), nameof(RecapCompare), nameof(RecapTopGame), nameof(RecapDays), nameof(RecapLongest), nameof(HasRecap) })
            OnPropertyChanged(name);
    }

    // ---------- Daily goal ----------

    public bool HasGoal => AppState.Settings.DailyLimitMinutes > 0;
    public string GoalText { get; private set; } = "";
    public double GoalFraction { get; private set; }
    public bool GoalReached { get; private set; }

    private void BuildGoal()
    {
        if (HasGoal)
        {
            var limit = TimeSpan.FromMinutes(AppState.Settings.DailyLimitMinutes);
            var played = PlaytimeGoal.PlayedToday(PlaytimeGoal.CurrentSessionStart);
            GoalFraction = Math.Clamp(played.TotalSeconds / limit.TotalSeconds, 0, 1);
            GoalReached = played >= limit;
            GoalText = GoalReached
                ? $"Today: {PlaytimeGoal.Label(played)} - goal of {PlaytimeGoal.Label(limit)} reached"
                : $"Today: {PlaytimeGoal.Label(played)} of {PlaytimeGoal.Label(limit)} ({PlaytimeGoal.Label(limit - played)} left)";
        }
        foreach (var name in new[] { nameof(HasGoal), nameof(GoalText), nameof(GoalFraction), nameof(GoalReached) })
            OnPropertyChanged(name);
    }

    public void Refresh()
    {
        BuildGoal();
        RecentSessions.Clear();
        foreach (var s in PlaytimeStore.All.OrderByDescending(s => s.Start).Take(20))
            RecentSessions.Add(new SessionRow { Name = s.Name, When = WhenText(s.Start), Length = LengthText(s.Duration) });
        OnPropertyChanged(nameof(HasSessions));
        BuildRecap();

        var totals = PlaytimeStore.Totals(Since).Take(15).ToList();
        var max = totals.Count == 0 ? 1 : totals.Max(t => t.Total.TotalSeconds);

        Games.Clear();
        foreach (var t in totals)
            Games.Add(new StatRow { Total = t, Fraction = max <= 0 ? 0 : t.Total.TotalSeconds / max });

        foreach (var name in new[] { nameof(Today), nameof(ThisWeek), nameof(AllTime), nameof(SessionCount), nameof(IsEmpty) })
            OnPropertyChanged(name);

        _ = LoadIconsAsync();
    }

    private async Task LoadIconsAsync()
    {
        try
        {
            var rows = Games.Where(r => r.Total.UniverseId > 0).ToList();
            var games = rows.Select(r => new GameInfo { UniverseId = r.Total.UniverseId, PlaceId = r.Total.PlaceId }).ToList();
            await RobloxApi.FillIconsAsync(games);
            for (int i = 0; i < rows.Count; i++) rows[i].IconUrl = games[i].IconUrl;
        }
        catch (Exception ex)
        {
            Paths.Log($"Stats icons: {ex.Message}");
        }
    }
}
