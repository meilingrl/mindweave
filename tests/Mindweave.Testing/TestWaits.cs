using System.Globalization;
using System.Runtime.CompilerServices;

namespace Mindweave.Testing;

/// <summary>
/// How long a test waits for a condition before failing. On a CI runner every wait is three times as long: the shared
/// runners are slow and uneven, and a different 5-second wait ran out there on almost every run (2026-11-20/21). A wait
/// that is met returns at once, so passing tests take no longer; only a real failure is reported later.
/// <c>MINDWEAVE_TEST_WAIT_SCALE</c> (a whole number, 1 or more) sets the factor anywhere. A wait counts only the time
/// the test process runs (<see cref="WaitWatch"/>), so a runner that pauses the process makes it longer, not failed.
/// </summary>
public static class TestWaits
{
    public static int Scale { get; } = ReadScale();

    /// <summary>The time to wait, in milliseconds, for a wait written as <paramref name="timeoutMs"/>.</summary>
    public static int Ms(int timeoutMs) => checked(timeoutMs * Scale);

    /// <summary>
    /// The time to wait for a wait written as <paramref name="seconds"/> seconds: what a test passes to <see cref="WithinAsync(Task, TimeSpan, CancellationToken, string?, string?, int)"/> on
    /// a task it waits for. A <c>TimeSpan</c> written in a test's wait does not scale, and ran out on a Windows runner
    /// (2026-12-03); <c>TestWaitTests</c> keeps them out.
    /// </summary>
    public static TimeSpan Seconds(int seconds) => TimeSpan.FromMilliseconds(Ms(checked(seconds * 1000)));

    /// <summary>
    /// Waits for <paramref name="task"/> as <c>WaitAsync</c> does, with a deadline counted while the process runs
    /// (<see cref="WaitWatch"/>): it looks every 100 ms, a pause of the whole process does not count, and a task that
    /// does not end throws <see cref="TimeoutException"/> naming it and how the process stood. A task that fails or is
    /// canceled throws what it threw.
    /// </summary>
    public static async Task WithinAsync(
        this Task task,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        [CallerArgumentExpression(nameof(task))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(task);
        await EndedWithinAsync(task, timeout, expression, file, line, cancellationToken).ConfigureAwait(false);
        await task.ConfigureAwait(false);
    }

    /// <inheritdoc cref="WithinAsync(Task, TimeSpan, CancellationToken, string?, string?, int)"/>
    public static async Task<T> WithinAsync<T>(
        this Task<T> task,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        [CallerArgumentExpression(nameof(task))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(task);
        await EndedWithinAsync(task, timeout, expression, file, line, cancellationToken).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }

    private static async Task EndedWithinAsync(Task task, TimeSpan timeout, string? expression, string? file, int line, CancellationToken cancellationToken)
    {
        var watch = new WaitWatch(timeout);
        while (true)
        {
            watch.Poll();
            if (task.IsCompleted)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (watch.IsOver)
            {
                throw new TimeoutException(
                    $"Not done within {timeout.TotalMilliseconds:0} ms: {expression} ({Path.GetFileName(file)}:{line}); {await watch.ReportAsync().ConfigureAwait(false)}.");
            }

            using var tick = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var delay = Task.Delay(100, tick.Token);
            await Task.WhenAny(task, delay).ConfigureAwait(false);
            await tick.CancelAsync().ConfigureAwait(false);
        }
    }

    private static int ReadScale()
    {
        if (int.TryParse(Environment.GetEnvironmentVariable("MINDWEAVE_TEST_WAIT_SCALE"), NumberStyles.None, CultureInfo.InvariantCulture, out var scale)
            && scale >= 1)
        {
            return scale;
        }

        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase) ? 3 : 1;
    }
}
