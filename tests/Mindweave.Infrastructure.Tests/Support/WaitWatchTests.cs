using System.Globalization;
using System.Text.RegularExpressions;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// A wait that runs out says how often it polled, its longest gap between two polls and how the thread pool stood (timing
/// puzzles RUN and LONG, docs/reviews/timing-20261208): on a Windows runner a whole test process stalled for tens of
/// seconds, and a timeout that names only its condition cannot tell that from slow work.
/// </summary>
public partial class WaitWatchTests
{
    [Fact]
    public async Task A_wait_that_runs_out_reports_its_polls_its_longest_gap_and_the_thread_pool()
    {
        var rounds = 0;

        var timeout = await Assert.ThrowsAsync<TimeoutException>(() => ChatHarness.UntilAsync(
            () =>
            {
                if (++rounds == 2)
                {
                    Thread.Sleep(200);
                }

                return false;
            },
            50));

        var report = Report().Match(timeout.Message);
        Assert.True(report.Success, timeout.Message);
        Assert.Equal(rounds, int.Parse(report.Groups["polls"].Value, CultureInfo.InvariantCulture));
        Assert.True(double.Parse(report.Groups["gap"].Value, CultureInfo.InvariantCulture) >= 0.2, timeout.Message);
        Assert.True(int.Parse(report.Groups["threads"].Value, CultureInfo.InvariantCulture) >= 1, timeout.Message);
    }

    /// <summary>
    /// A runner that pauses the process (Windows CI 2026-12-12: 8 polls in 15.7 s, a gap of 4.73 s, 0.70 s of processor
    /// time) makes the wait longer, not failed: the part of a gap past one second is not counted.
    /// </summary>
    [Fact]
    public void A_pause_of_the_process_is_not_counted_against_the_wait()
    {
        var time = new SteppedTime();
        var watch = new WaitWatch(TimeSpan.FromSeconds(5), time);

        PollFor(watch, time, TimeSpan.FromSeconds(3));
        time.Step(TimeSpan.FromSeconds(8));
        watch.Poll();

        // 3 s polling, then a gap of 8 s of which 1 s counts: 4 s of the 5, though 11 s have passed.
        Assert.False(watch.IsOver);
        PollFor(watch, time, TimeSpan.FromSeconds(0.9));
        Assert.False(watch.IsOver);
        PollFor(watch, time, TimeSpan.FromSeconds(0.2));
        Assert.True(watch.IsOver);
    }

    /// <summary>A wait whose work really hangs keeps polling at its pace, so it runs out at its timeout as before.</summary>
    [Fact]
    public void A_wait_that_keeps_polling_runs_out_at_its_timeout()
    {
        var time = new SteppedTime();
        var watch = new WaitWatch(TimeSpan.FromSeconds(5), time);

        PollFor(watch, time, TimeSpan.FromSeconds(4.9));
        Assert.False(watch.IsOver);
        PollFor(watch, time, TimeSpan.FromSeconds(0.2));
        Assert.True(watch.IsOver);
    }

    /// <summary>
    /// A process that stands still for good still fails: once the real clock passes the timeout and its allowance (twice
    /// the timeout), even in the middle of a gap that has no poll after it.
    /// </summary>
    [Fact]
    public void A_process_that_stands_still_for_good_runs_out_after_the_allowance()
    {
        var time = new SteppedTime();
        var watch = new WaitWatch(TimeSpan.FromSeconds(5), time);
        watch.Poll();

        time.Step(TimeSpan.FromSeconds(14.9));
        Assert.False(watch.IsOver);
        time.Step(TimeSpan.FromSeconds(0.2));
        Assert.True(watch.IsOver);
        Assert.Equal(TimeSpan.FromMinutes(2), new WaitWatch(TimeSpan.FromMinutes(5), time).Allowance);
    }

    /// <summary>
    /// The shared polling wait, on the real clock: a check that holds the polling thread without using the processor, as a
    /// paused runner does, for longer than the whole wait. A deadline on the real clock ran out here.
    /// </summary>
    [Fact]
    public async Task A_polling_wait_outlasts_a_stall_longer_than_its_timeout()
    {
        // 1.5 s once scaled, whatever the scale.
        var timeoutMs = 1500 / TestWaits.Scale;
        var stall = TimeSpan.FromMilliseconds(TestWaits.Ms(timeoutMs) + 1100);
        var rounds = 0;

        await ChatHarness.UntilAsync(
            () =>
            {
                if (++rounds == 1)
                {
                    Thread.Sleep(stall);
                    return false;
                }

                return true;
            },
            timeoutMs);

        Assert.Equal(2, rounds);
    }

    [Fact]
    public async Task A_task_wait_returns_the_result_and_one_that_does_not_end_names_the_task()
    {
        Assert.Equal(7, await Task.FromResult(7).WithinAsync(TestWaits.Seconds(1), TestContext.Current.CancellationToken));
        var never = new TaskCompletionSource<int>();
        var shortWait = TimeSpan.FromMilliseconds(300);

        var timeout = await Assert.ThrowsAsync<TimeoutException>(() => never.Task.WithinAsync(shortWait, TestContext.Current.CancellationToken));

        Assert.Contains("never.Task", timeout.Message);
        Assert.Contains("WaitWatchTests.cs:", timeout.Message);
        Assert.Contains("stood still", timeout.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => never.Task.WithinAsync(TestWaits.Seconds(5), new CancellationToken(true)));
    }

    private static void PollFor(WaitWatch watch, SteppedTime time, TimeSpan span)
    {
        for (var at = TimeSpan.Zero; at < span; at += TimeSpan.FromMilliseconds(20))
        {
            time.Step(TimeSpan.FromMilliseconds(20));
            watch.Poll();
        }
    }

    [GeneratedRegex(
        @"; (?<polls>\d+) polls in [\d.]+ s, longest gap (?<gap>[\d.]+) s, stood still [\d.]+ s \(not counted\); thread pool (?<threads>\d+) threads, "
        + @"\d+ items queued, an empty item started after [\d.]+ s; processor time [\d.]+ s\.$")]
    private static partial Regex Report();

    /// <summary>A clock whose timestamps move only when the test steps it.</summary>
    private sealed class SteppedTime : TimeProvider
    {
        private long _now = 1;

        public void Step(TimeSpan by) => _now += (long)(by.TotalSeconds * TimestampFrequency);

        public override long GetTimestamp() => _now;
    }
}
