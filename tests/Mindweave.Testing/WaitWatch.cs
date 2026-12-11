using System.Diagnostics;
using System.Globalization;

namespace Mindweave.Testing;

/// <summary>
/// What a polling wait says about the test process when it runs out (timing puzzles RUN and LONG, docs/reviews/timing-20261208):
/// how often it polled and the longest gap between two polls, the thread pool's threads and queued items, how long an
/// empty queued item took to start, and the processor time the process used during the wait. Hundreds of polls with short
/// gaps mean the awaited work itself was slow. Few polls with gaps of seconds, a long queue or a late queued item mean the
/// whole process stalled, as a starved thread pool would. Little processor time with everything late means the machine
/// paused the process. It only prints: a wait that is met costs one clock read per poll.
/// </summary>
public sealed class WaitWatch
{
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly TimeSpan _processorAtStart = Environment.CpuUsage.TotalTime;
    private long _lastPoll;
    private int _polls;
    private TimeSpan _longestGap;

    /// <summary>Marks one check of the condition.</summary>
    public void Poll()
    {
        var now = Stopwatch.GetTimestamp();
        var gap = Stopwatch.GetElapsedTime(_polls == 0 ? _started : _lastPoll, now);
        if (gap > _longestGap)
        {
            _longestGap = gap;
        }

        _lastPoll = now;
        _polls++;
    }

    /// <summary>The line a wait that ran out adds to its message.</summary>
    public async Task<string> ReportAsync()
    {
        var waited = Stopwatch.GetElapsedTime(_started);
        var processor = Environment.CpuUsage.TotalTime - _processorAtStart;
        // The last check is a gap too: a stall inside it ends the wait without another poll.
        var longestGap = _polls == 0 ? waited : TimeSpan.FromTicks(Math.Max(_longestGap.Ticks, Stopwatch.GetElapsedTime(_lastPoll).Ticks));
        var threads = ThreadPool.ThreadCount;
        var pending = ThreadPool.PendingWorkItemCount;
        return $"{_polls} polls in {Seconds(waited)}, longest gap {Seconds(longestGap)}; thread pool {threads} threads, "
            + $"{pending} items queued, {await QueuedItemAsync()}; processor time {Seconds(processor)}";
    }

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
