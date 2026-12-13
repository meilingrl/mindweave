using System.Text.RegularExpressions;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// A test that waits for something to happen sets its deadline through <c>TestWaits</c>, which makes every wait three times
/// as long on CI (docs/design/testing.md). A deadline written as a plain <see cref="TimeSpan"/> or a plain number of seconds
/// does not scale: a 5-second wait for a tool to start ran out on a Windows runner (CI 2026-12-03,
/// <c>ReasoningAndStatusTests</c>), where the same test takes about 0.1 s on the development Mac.
/// </summary>
public partial class TestWaitTests
{
    [Fact]
    public void Waits_in_tests_scale_with_TestWaits()
    {
        var found = Find(FixedWait());

        Assert.True(found.Count == 0, "Waits that do not scale on CI; use TestWaits.Seconds(n) or TestWaits.Ms(n):\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A wait counts only the time the test process runs (<c>WaitWatch</c>): a Windows runner paused a test process for
    /// seconds and a 15-second wait on the real clock ran out with 0.70 s of processor time used (CI 2026-12-12, twice).
    /// A task is waited for with <c>WithinAsync</c>, not <c>WaitAsync</c>, and a hand-written polling loop keeps a
    /// <c>WaitWatch</c> instead of a deadline on the real clock.
    /// </summary>
    [Fact]
    public void Waits_in_tests_count_only_the_time_the_process_runs()
    {
        var found = Find(RealClockWait());

        Assert.True(
            found.Count == 0,
            "Waits on the real clock, which a paused runner makes run out; use task.WithinAsync(TestWaits.Seconds(n)) or a WaitWatch:\n"
                + string.Join('\n', found));
    }

    private static List<string> Find(Regex pattern)
    {
        var tests = Path.Combine(Repository.Root(), "tests");
        var found = new List<string>();
        foreach (var path in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(tests, path).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                || relative.StartsWith("Mindweave.Architecture.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) && pattern.IsMatch(lines[i]))
                {
                    found.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return found;
    }

    /// <summary>
    /// A wait on a task or a child process's output given a written <see cref="TimeSpan"/>, or a deadline on the real clock
    /// written as a number. Helpers that take a variable already scaled it, and "nothing happens for this long" checks are
    /// not waits.
    /// </summary>
    [GeneratedRegex(@"(\.WaitAsync|WithinAsync|WaitForLineAsync)\(TimeSpan\.From|DateTime\.UtcNow\.Add(Seconds|Milliseconds)\(\d|DateTime\.UtcNow \+ TimeSpan\.From")]
    private static partial Regex FixedWait();

    /// <summary>
    /// A scaled wait timed on the real clock: <c>WaitAsync</c> given a <c>TestWaits</c> time, a deadline built from one or
    /// from a helper's scaled timeout, or a cancellation that fires after one.
    /// </summary>
    [GeneratedRegex(@"\.WaitAsync\(TestWaits\.|DateTime\.UtcNow \+ TestWaits\.|DateTime\.UtcNow\.AddMilliseconds\(timeoutMs\)|CancellationTokenSource\(TestWaits\.|CancelAfter\(TestWaits\.")]
    private static partial Regex RealClockWait();
}
