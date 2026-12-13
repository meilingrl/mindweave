namespace Mindweave.Infrastructure.Tests.Statistics;

/// <summary>Time zones for the statistics tests, built in code so they do not depend on the machine's zone database.</summary>
internal static class TestZones
{
    /// <summary>
    /// Central European time without depending on the machine's zone database: UTC+1, and UTC+2 from the last Sunday of
    /// March 02:00 to the last Sunday of October 03:00 (in 2026: 29 March and 25 October).
    /// </summary>
    public static readonly TimeZoneInfo Berlin = TimeZoneInfo.CreateCustomTimeZone(
        "Test/Berlin",
        TimeSpan.FromHours(1),
        "Test Berlin",
        "Test Berlin",
        "Test Berlin Summer",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date,
                DateTime.MaxValue.Date,
                TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday)),
        ]);
}
