using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nimbus.Games;
using Nimbus.Views;

namespace Nimbus.Services;

/// <summary>
/// "Wait for a spot": keeps checking a full server and joins the moment someone leaves.
/// Uses Roblox's public server list only (the same one the server browser shows).
/// </summary>
public static class ServerWaiter
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(15);
    private const int MissesBeforeClosed = 6;

    private static CancellationTokenSource? _cts;

    public static bool IsWaiting => _cts is not null;

    /// <summary>The server being waited on (to show "Cancel" on its row).</summary>
    public static string? WaitingJobId { get; private set; }
    public static string? WaitingName { get; private set; }

    /// <summary>Raised on the UI thread when waiting starts or stops.</summary>
    public static event Action? Changed;

    /// <param name="launch">Called on the UI thread with the join link once there's room.</param>
    public static void Start(long placeId, string jobId, string gameName, Action<string> launch)
    {
        Cancel(quiet: true);
        var cts = new CancellationTokenSource();
        _cts = cts;
        WaitingJobId = jobId;
        WaitingName = gameName;
        Changed?.Invoke();

        ToastWindow.Notify("Waiting for a spot", $"{gameName}: Nimbus will join as soon as someone leaves.",
            actionLabel: "Cancel", action: () => Cancel(), seconds: 8);
        Paths.Log($"Waiting for a spot in {jobId} (place {placeId})");

        var ui = TaskScheduler.FromCurrentSynchronizationContext();
        _ = Task.Run(() => LoopAsync(placeId, jobId, cts.Token), cts.Token).ContinueWith(t =>
        {
            if (_cts != cts) return; // replaced or cancelled
            Stop();
            switch (t.Status == TaskStatus.RanToCompletion ? t.Result : Outcome.Error)
            {
                case Outcome.Room:
                    ToastWindow.Notify("A spot opened up!", $"Joining {gameName}...", seconds: 4);
                    launch(Format.LaunchLink(placeId, jobId));
                    break;
                case Outcome.Closed:
                    ToastWindow.Notify("Couldn't find that server", "It may have closed, or it isn't full any more. Try joining it normally.", seconds: 7);
                    break;
                case Outcome.TimedOut:
                    ToastWindow.Notify("Stopped waiting", $"No spot opened in {GiveUpAfter.TotalMinutes:0} minutes.", seconds: 6);
                    break;
                default:
                    ToastWindow.Notify("Stopped waiting", "Couldn't check the server. Try again in a bit.", seconds: 6);
                    break;
            }
        }, CancellationToken.None, TaskContinuationOptions.None, ui);
    }

    public static void Cancel() => Cancel(quiet: false);

    private static void Cancel(bool quiet)
    {
        if (_cts is null) return;
        _cts.Cancel();
        Stop();
        if (!quiet) ToastWindow.Notify("Stopped waiting for a spot", seconds: 3);
    }

    private static void Stop()
    {
        _cts = null;
        WaitingJobId = null;
        WaitingName = null;
        Changed?.Invoke();
    }

    private enum Outcome { Room, Closed, TimedOut, Error }

    private static async Task<Outcome> LoopAsync(long placeId, string jobId, CancellationToken ct)
    {
        var giveUp = DateTime.Now + GiveUpAfter;
        int misses = 0;

        while (DateTime.Now < giveUp)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                // Fullest servers come first, so a full (or nearly full) server is usually on page 1.
                var servers = await RobloxApi.GetServersAsync(placeId, maxPages: 3, ct, excludeFull: false,
                                                              stopWhen: s => s.Id == jobId);
                var target = servers.FirstOrDefault(s => s.Id == jobId);
                if (target is null)
                {
                    if (++misses >= MissesBeforeClosed) return Outcome.Closed;
                }
                else
                {
                    misses = 0;
                    if (!target.IsFull) return Outcome.Room;
                }
            }
            catch (RateLimitedException)
            {
                await Task.Delay(TimeSpan.FromSeconds(15), ct); // back off, then keep going
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Paths.Log($"Server wait check failed: {ex.Message}");
            }
            await Task.Delay(CheckEvery, ct);
        }
        return Outcome.TimedOut;
    }
}
