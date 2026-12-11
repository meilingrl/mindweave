using System.Globalization;
using System.Text.RegularExpressions;
using Mindweave.Infrastructure.Tests.Chat;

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

    [GeneratedRegex(
        @"; (?<polls>\d+) polls in [\d.]+ s, longest gap (?<gap>[\d.]+) s; thread pool (?<threads>\d+) threads, \d+ items queued, "
        + @"an empty item started after [\d.]+ s; processor time [\d.]+ s\.$")]
    private static partial Regex Report();
}
