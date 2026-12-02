using Avalonia.Headless.XUnit;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A wait's condition often looks something up that is not on screen yet (<c>Last</c> over the answers before the first
/// answer view exists). That is "not yet", not a failure: on CI (run 46894964914) such a lookup ended the wait at once.
/// </summary>
public sealed class UiWaitTests
{
    [AvaloniaFact]
    public async Task A_condition_that_looks_up_what_is_not_there_yet_is_retried()
    {
        var items = new List<string>();
        var rounds = 0;

        await UiWait.UntilAsync(() =>
        {
            if (++rounds == 3)
            {
                items.Add("answer");
            }

            return items.Last(i => i == "answer") == "answer" && items[0] == "answer";
        });

        Assert.Equal(3, rounds);
    }

    [AvaloniaFact]
    public async Task A_condition_still_failing_that_way_at_the_deadline_reports_the_last_failure()
    {
        var items = new List<string>();

        var timeout = await Assert.ThrowsAsync<TimeoutException>(() => UiWait.UntilAsync(() => items.Single() == "answer", 50));

        Assert.IsType<InvalidOperationException>(timeout.InnerException);
        Assert.Contains("items.Single()", timeout.Message);
        Assert.Contains("InvalidOperationException", timeout.Message);
    }

    [AvaloniaFact]
    public async Task Any_other_exception_ends_the_wait_at_once()
    {
        var rounds = 0;

        await Assert.ThrowsAsync<ObjectDisposedException>(() => UiWait.UntilAsync(() =>
        {
            rounds++;
            throw new ObjectDisposedException("store");
        }));
        await Assert.ThrowsAsync<IOException>(() => UiWait.UntilAsync(() => throw new IOException("disk")));

        Assert.Equal(1, rounds);
    }

    [AvaloniaFact]
    public async Task Settled_assertions_retry_a_lookup_of_what_is_not_there_yet()
    {
        var items = new List<string>();
        var rounds = 0;

        await UiWait.SettledAsync(() =>
        {
            if (++rounds == 3)
            {
                items.Add("answer");
            }

            Assert.Equal("answer", items.First());
        });

        Assert.Equal(3, rounds);
    }
}
