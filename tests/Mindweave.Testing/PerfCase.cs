using System.Globalization;
using System.Text.Json;

namespace Mindweave.Testing;

/// <summary>
/// What a person is doing at a measured moment (D-051): the class says how long it may take before they notice.
/// </summary>
public enum PerfMoment
{
    /// <summary>A direct reaction: a click, typing, a streamed chunk. About 0.1 s.</summary>
    Direct,

    /// <summary>Opening a page, a conversation or the network. About 1 s.</summary>
    Opening,

    /// <summary>Longer work that shows a visible progress state. No time limit; only the baseline guards it.</summary>
    Progress,
}

/// <summary>
/// One measured case of the performance run (D-051, docs/design/testing.md "Performance"). Each case is checked twice:
/// here against the perceptible class of its moment, and by <c>scripts/perf.sh</c> against the baseline recorded on the
/// same machine, which flags a slowdown of more than 25%. The measured time is appended to the file named by
/// <c>MINDWEAVE_PERF_RESULTS</c>, one JSON object per line, for that comparison.
/// </summary>
public static class PerfCase
{
    private static readonly Lock Gate = new();

    /// <summary>The longest a moment of <paramref name="moment"/> may take, times <see cref="PerfBudget.Scale"/>; null for none.</summary>
    public static TimeSpan? Limit(PerfMoment moment) => moment switch
    {
        PerfMoment.Direct => PerfBudget.Ms(100),
        PerfMoment.Opening => PerfBudget.Ms(1_000),
        _ => null,
    };

    /// <summary>
    /// Records <paramref name="measured"/> for the case <paramref name="name"/> (a stable name: the baseline is keyed by
    /// it) and returns why it is past its class, or null when it is within it.
    /// </summary>
    public static string? Check(string name, TimeSpan measured, PerfMoment moment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Record(name, measured, moment);
        return Limit(moment) is { } limit && measured > limit
            ? string.Create(CultureInfo.InvariantCulture, $"{name} took {measured.TotalMilliseconds:F1} ms, past the {moment} class ({limit.TotalMilliseconds:F0} ms): a person would notice.")
            : null;
    }

    /// <summary>Runs <paramref name="action"/> once to warm up, then five times; returns the median of the five.</summary>
    public static async Task<TimeSpan> MedianAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await action();
        var samples = new List<TimeSpan>();
        for (var i = 0; i < 5; i++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await action();
            samples.Add(watch.Elapsed);
        }

        return samples.Order().ElementAt(samples.Count / 2);
    }

    private static void Record(string name, TimeSpan measured, PerfMoment moment)
    {
        var path = Environment.GetEnvironmentVariable("MINDWEAVE_PERF_RESULTS");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var line = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["case"] = name,
            ["ms"] = Math.Round(measured.TotalMilliseconds, 2),
            ["moment"] = moment.ToString(),
        });
        lock (Gate)
        {
            File.AppendAllText(path, line + Environment.NewLine);
        }
    }
}
