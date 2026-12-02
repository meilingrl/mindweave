using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// The test clock's timers behave as a real <see cref="TimeProvider"/>'s do (health check 0.7, finding P6-2): a negative due
/// time or period means "never", so a one-shot timer fires once and a timer turned off stays quiet.
/// </summary>
public class ManualTimeTests
{
    [Fact]
    public void A_one_shot_timer_fires_once()
    {
        var clock = new ManualTime();
        var fired = 0;
        using var timer = clock.CreateTimer(_ => fired++, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(1));
        clock.Advance(TimeSpan.Zero);
        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(1, fired);
    }

    [Fact]
    public void A_timer_created_with_no_due_time_never_fires()
    {
        var clock = new ManualTime();
        var fired = 0;
        using var timer = clock.CreateTimer(_ => fired++, null, Timeout.InfiniteTimeSpan, TimeSpan.FromSeconds(1));

        clock.Advance(TimeSpan.Zero);
        clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(0, fired);
    }

    [Fact]
    public void A_timer_changed_to_never_stays_quiet_until_it_is_changed_back()
    {
        var clock = new ManualTime();
        var fired = 0;
        using var timer = clock.CreateTimer(_ => fired++, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        clock.Advance(TimeSpan.Zero);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(0, fired);

        timer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        clock.Advance(TimeSpan.FromSeconds(2));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, fired);
    }

    [Fact]
    public void A_periodic_timer_fires_once_per_period()
    {
        var clock = new ManualTime();
        var fired = 0;
        using var timer = clock.CreateTimer(_ => fired++, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        clock.Advance(TimeSpan.FromSeconds(1));
        clock.Advance(TimeSpan.FromSeconds(1));
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(3, fired);
    }
}
