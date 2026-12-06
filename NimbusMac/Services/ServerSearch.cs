using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Views;

namespace Nimbus.Services;

/// <summary>
/// "Patient search" for a shortened server ID like "9460-4c12": pages through a game's public
/// server list (100 a page) until it finds the server whose full ID contains it, then joins.
///
/// Without signing in, Roblox only allows about 3 pages a minute; when it says "slow down",
/// this waits and carries on from the same page instead of giving up. A huge game (5,000
/// servers) can take ~15 minutes, so it runs in the background with progress and Cancel.
/// (Same file in the Windows and Mac apps.)
/// </summary>
public static class ServerSearch
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(30);
    /// <summary>Roughly what Roblox allows without signing in (measured Dec 2026).</summary>
    private const int ServersPerMinute = 300;

    private static CancellationTokenSource? _cts;
    private static SynchronizationContext? _ui;

    public static bool IsSearching => _cts is not null;
    public static string? ShortId { get; private set; }
    public static string? GameName { get; private set; }
    public static int Searched { get; private set; }
    /// <summary>About how many servers the game has (players / server size), or null if unknown.</summary>
    public static int? EstimatedTotal { get; private set; }
    /// <summary>Seconds until the next try while Roblox has asked Nimbus to slow down; 0 otherwise.</summary>
    public static int SlowDownSeconds { get; private set; }

    /// <summary>Raised on the UI thread when the search starts, makes progress or stops.</summary>
    public static event Action? Changed;

    /// <summary>One line for the progress banner, e.g. "Searched 900 of about 5,000 servers · about 14 min left at most".</summary>
    public static string ProgressText
    {
        get
        {
            if (!IsSearching) return "";
            var searched = EstimatedTotal is { } total && total > Searched
                ? $"Searched {Searched:N0} of about {total:N0} servers"
                : $"Searched {Searched:N0} servers";
            if (EstimatedTotal is { } t && t > Searched)
            {
                int minutes = (int)Math.Ceiling((t - Searched) / (double)ServersPerMinute);
                searched += minutes <= 1 ? " · about a minute left at most" : $" · about {minutes} min left at most";
            }
            return SlowDownSeconds > 0
                ? $"{searched} · Roblox asked Nimbus to slow down, carrying on in {SlowDownSeconds}s"
                : searched;
        }
    }

    /// <param name="playerCount">The game's current player count, for the progress estimate (0 if unknown).</param>
    /// <param name="found">Called on the UI thread with the server once it's found.</param>
    public static void Start(long placeId, string gameName, long playerCount, string shortId, Action<ServerInfo> found)
    {
        Cancel(quiet: true);
        var cts = new CancellationTokenSource();
        _cts = cts;
        _ui = SynchronizationContext.Current;
        ShortId = shortId;
        GameName = gameName;
        Searched = 0;
        SlowDownSeconds = 0;
        EstimatedTotal = null;
        Changed?.Invoke();

        ToastWindow.Notify($"Looking for server {shortId}",
            $"{gameName}: Nimbus keeps searching in the background and joins as soon as it finds it.",
            actionLabel: "Cancel", action: () => Cancel(), seconds: 8);
        Paths.Log($"Searching place {placeId} for server {shortId}");

        var ui = TaskScheduler.FromCurrentSynchronizationContext();
        _ = Task.Run(() => SearchAsync(placeId, playerCount, shortId, cts), cts.Token).ContinueWith(t =>
        {
            if (_cts != cts) return; // cancelled or replaced
            var searched = Searched;
            Stop();

            if (t.Status == TaskStatus.RanToCompletion && t.Result is { } server)
            {
                Paths.Log($"Found server {shortId}: {server.Id} after {searched} servers");
                ToastWindow.Notify($"Found server {shortId}!",
                    server.IsFull ? $"It's full, so Nimbus will join {gameName} as soon as someone leaves." : $"Joining {gameName}...",
                    seconds: 5);
                found(server);
            }
            else if (t.Status == TaskStatus.RanToCompletion)
            {
                ToastWindow.Notify($"Server {shortId} not found",
                    $"Nimbus checked all {searched:N0} public servers of {gameName}. It may have shut down or be a private server.",
                    seconds: 10);
            }
            else
            {
                Paths.Log($"Server search stopped: {t.Exception?.GetBaseException().Message ?? "timed out"}");
                ToastWindow.Notify("Stopped looking for the server",
                    $"Searched {searched:N0} servers of {gameName} without finding {shortId}. If you can, paste the full server ID instead.",
                    seconds: 10);
            }
        }, CancellationToken.None, TaskContinuationOptions.None, ui);
    }

    public static void Cancel() => Cancel(quiet: false);

    private static void Cancel(bool quiet)
    {
        if (_cts is null) return;
        _cts.Cancel();
        Stop();
        if (!quiet) ToastWindow.Notify("Stopped looking for the server", seconds: 3);
    }

    private static void Stop()
    {
        _cts = null;
        ShortId = null;
        GameName = null;
        Searched = 0;
        EstimatedTotal = null;
        SlowDownSeconds = 0;
        Changed?.Invoke();
    }

    /// <summary>Progress updates come from a background thread; hop to the UI thread to raise Changed.</summary>
    private static void Report(CancellationTokenSource cts)
    {
        if (_cts != cts) return;
        if (_ui is { } ui) ui.Post(_ => { if (_cts == cts) Changed?.Invoke(); }, null);
        else Changed?.Invoke();
    }

    /// <returns>The server, or null after checking every public server. Throws on timeout or cancel.</returns>
    private static async Task<ServerInfo?> SearchAsync(long placeId, long playerCount, string shortId, CancellationTokenSource cts)
    {
        var ct = cts.Token;
        var giveUp = DateTime.Now + GiveUpAfter;
        string? cursor = null;

        while (true)
        {
            if (DateTime.Now > giveUp) throw new TimeoutException();
            ct.ThrowIfCancellationRequested();

            try
            {
                var (page, next) = await RobloxApi.GetServerPageAsync(placeId, cursor, excludeFull: false, ct);
                SlowDownSeconds = 0;

                // First page: guess the server count from the player count and server size.
                if (EstimatedTotal is null && playerCount > 0 && page.FirstOrDefault()?.MaxPlayers is > 0 and var size)
                    EstimatedTotal = (int)Math.Ceiling(playerCount / (double)size);

                Searched += page.Count;
                Report(cts);

                if (page.FirstOrDefault(s => ServerIds.Matches(s.Id, shortId)) is { } match) return match;
                if (next is null) return null; // checked every public server
                cursor = next;
            }
            catch (RateLimitedException)
            {
                // Roblox said "slow down": count down, then try the same page again.
                for (int s = (int)RetryAfter.TotalSeconds; s > 0; s--)
                {
                    SlowDownSeconds = s;
                    Report(cts);
                    await Task.Delay(1000, ct);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is not TimeoutException)
            {
                Paths.Log($"Server search page failed: {ex.Message}");
                await Task.Delay(RetryAfter, ct); // network hiccup: try the same page again
            }
        }
    }
}
