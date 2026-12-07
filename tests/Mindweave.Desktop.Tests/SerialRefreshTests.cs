using Avalonia.Headless.XUnit;
using Mindweave.Application.Storage;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Tests;

public class SerialRefreshTests
{
    [AvaloniaFact]
    public async Task A_request_during_a_refresh_runs_once_more_after_it_and_never_overlaps()
    {
        var gates = new List<TaskCompletionSource>();
        var running = 0;
        var maxRunning = 0;
        var refresh = new SerialRefresh(async () =>
        {
            running++;
            maxRunning = Math.Max(maxRunning, running);
            var gate = new TaskCompletionSource();
            gates.Add(gate);
            await gate.Task;
            running--;
        });

        var first = refresh.Request();
        var second = refresh.Request();
        var third = refresh.Request();
        Assert.Single(gates);

        gates[0].SetResult();
        await UiWait.UntilAsync(() => gates.Count == 2);
        Assert.False(first.IsCompleted);

        gates[1].SetResult();
        await Task.WhenAll(first, second, third);
        Assert.Equal(2, gates.Count);
        Assert.Equal(1, maxRunning);

        // Idle again: the next request starts a new run at once.
        var fourth = refresh.Request();
        Assert.Equal(3, gates.Count);
        gates[2].SetResult();
        await fourth;
    }

    /// <summary>
    /// A page that reloads while its session ends (the database closed before the page is let go: an exit, a restore,
    /// erasing) meets closed storage. That is expected there (StorageClosedException), not a failed read: it is not
    /// reported, so the shell does not say a page could not load, and a queued request still runs. CI 2026-12-07 (0.8.14):
    /// another test's network page, reloading after its harness closed the database, was reported in a test watching.
    /// </summary>
    [AvaloniaFact]
    public async Task A_refresh_that_meets_closed_storage_is_not_reported()
    {
        var runs = 0;
        SerialRefresh? refresh = null;
        refresh = new SerialRefresh(async () =>
        {
            await Task.Yield();
            if (++runs == 1)
            {
                throw new StorageClosedException();
            }
        });

        var reported = new List<Exception>();
        void OnFailed(object? sender, Exception e)
        {
            if (ReferenceEquals(sender, refresh))
            {
                reported.Add(e);
            }
        }

        SerialRefresh.Failed += OnFailed;
        try
        {
            var first = refresh.Request();
            var second = refresh.Request();
            await first;
            await second;
        }
        finally
        {
            SerialRefresh.Failed -= OnFailed;
        }

        Assert.Equal(2, runs);
        Assert.Empty(reported);
    }
}
