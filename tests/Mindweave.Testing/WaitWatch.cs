using System.Diagnostics;
using System.Globalization;

namespace Mindweave.Testing;

/// <summary>
/// The deadline of a polling wait, counted in the time the test process was running, and what the wait says about the
/// process when it runs out.
/// </summary>
/// <remarks>
/// <para>
/// <b>The deadline.</b> A wait polls every 10 to 100 ms. A gap of more than <see cref="StandStill"/> between two polls
/// means the process stood still: the machine paused it, as a shared CI runner does (Windows CI 2026-12-12, 0.70 s of
/// processor time in 15.7 s, 8 polls, a gap of 4.73 s). The part of such a gap past <see cref="StandStill"/> is not
/// counted against the wait, since the awaited work was paused too. A wait whose work really hangs keeps polling at its
/// pace, so it runs out at its timeout as before. A process that stands still for good still fails, once the real
/// clock passes the timeout plus <see cref="Allowance"/>.
/// </para>
/// <para>
/// <b>The report</b> (timing puzzles RUN and LONG, docs/reviews/timing-20261208): how often the wait polled and the
/// longest gap between two polls, how long it stood still, the thread pool's threads and queued items, how long an empty
/// queued item took to start, and the processor time the process used during the wait. Hundreds of polls with short
/// gaps mean the awaited work itself was slow. Few polls with gaps of seconds, a long queue or a late queued item mean
/// the whole process stalled, as a starved thread pool would. Little processor time with everything late means the
/// machine paused the process. A wait that is met costs one clock read per poll.
/// </para>
/// </remarks>
public sealed class WaitWatch
{
    /// <summary>The longest gap between two polls that counts in full; the rest of a longer gap is standing still.</summary>
    public static readonly TimeSpan StandStill = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan MaxAllowance = TimeSpan.FromMinutes(2);

    private readonly TimeProvider _time;
    private readonly long _started;
    private readonly TimeSpan _processorAtStart = Environment.CpuUsage.TotalTime;
    private long _lastPoll;
    private int _polls;
    private TimeSpan _longestGap;
    private TimeSpan _stoodStill;

    /// <summary>A watch on a wait of <paramref name="timeout"/>, already scaled (<see cref="TestWaits"/>).</summary>
    /// <param name="time">The clock gaps are measured with; the real one when null.</param>
    public WaitWatch(TimeSpan timeout, TimeProvider? time = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        Timeout = timeout;
        _time = time ?? TimeProvider.System;
        _started = _time.GetTimestamp();
    }

    /// <summary>The time the wait may run, counted while the process runs.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>
    /// How much longer than <see cref="Timeout"/> the real clock may run while the process stands still: twice the
    /// timeout, two minutes at most, so a wait still ends well before CI's five-minute hang limit.
    /// </summary>
    public TimeSpan Allowance => Timeout * 2 < MaxAllowance ? Timeout * 2 : MaxAllowance;

    /// <summary>
    /// Whether the wait has run out: the time counted since it started reached <see cref="Timeout"/>, or the real clock
    /// passed <see cref="Timeout"/> plus <see cref="Allowance"/>.
    /// </summary>
    public bool IsOver
    {
        get
        {
            var now = _time.GetTimestamp();
            var waited = _time.GetElapsedTime(_started, now);
            return waited - StoodStill(now) >= Timeout || waited >= Timeout + Allowance;
        }
    }

    /// <summary>Marks one check of the condition.</summary>
    public void Poll()
    {
        var now = _time.GetTimestamp();
        var gap = _time.GetElapsedTime(_polls == 0 ? _started : _lastPoll, now);
        if (gap > _longestGap)
        {
            _longestGap = gap;
        }

        _stoodStill += Still(gap);
        _lastPoll = now;
        _polls++;
    }

    /// <summary>The line a wait that ran out adds to its message.</summary>
    public async Task<string> ReportAsync()
    {
        var now = _time.GetTimestamp();
        var waited = _time.GetElapsedTime(_started, now);
        var processor = Environment.CpuUsage.TotalTime - _processorAtStart;
        // The last check is a gap too: a stall inside it ends the wait without another poll.
        var current = _time.GetElapsedTime(_polls == 0 ? _started : _lastPoll, now);
        var longestGap = current > _longestGap ? current : _longestGap;
        var threads = ThreadPool.ThreadCount;
        var pending = ThreadPool.PendingWorkItemCount;
        return $"{_polls} polls in {Seconds(waited)}, longest gap {Seconds(longestGap)}, stood still {Seconds(StoodStill(now))} (not counted); "
            + $"thread pool {threads} threads, {pending} items queued, {await QueuedItemAsync()}; processor time {Seconds(processor)}";
    }

    /// <summary>The time stood still so far, the gap since the last poll included.</summary>
    private TimeSpan StoodStill(long now) => _stoodStill + Still(_time.GetElapsedTime(_polls == 0 ? _started : _lastPoll, now));

    private static TimeSpan Still(TimeSpan gap) => gap > StandStill ? gap - StandStill : TimeSpan.Zero;

    /// <summary>How long an empty item queued on the thread pool took to start, waiting 5 s at most.</summary>
    private static async Task<string> QueuedItemAsync()
    {
        var queued = Stopwatch.GetTimestamp();
        var started = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        ThreadPool.UnsafeQueueUserWorkItem(_ => started.TrySetResult(Stopwatch.GetElapsedTime(queued)), null);
        return await Task.WhenAny(started.Task, Task.Delay(5000)) == started.Task
            ? $"an empty item started after {Seconds(await started.Task)}"
            : $"an empty item not started after {Seconds(Stopwatch.GetElapsedTime(queued))}";
    }

    private static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0.000 s", CultureInfo.InvariantCulture);
}
