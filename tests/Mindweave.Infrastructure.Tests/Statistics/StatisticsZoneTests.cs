using Mindweave.Application.Statistics;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Statistics;

/// <summary>
/// Low finding gap-unprompted-10: statistics count days in the machine's zone as it is when they load, not as it was when the
/// app started. Changes the process's zone (the TZ variable), so it runs alone; macOS and Linux only, where TZ sets it.
/// </summary>
[Collection(ProcessTimeZoneTests.Name)]
public class StatisticsZoneTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_zone_change_while_the_app_runs_moves_today()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not take its zone from TZ.");
        await using var h = await ChatHarness.StartAsync(configure: false);

        // 20:00 UTC on 31 March 2026: already 1 April in Shanghai, still 31 March in Berlin.
        var service = new UsageStatisticsService(
            new SqliteStatisticsStore(h.Database),
            h.Settings,
            TimeProvider.System,
            new UsageStatisticsOptions { Time = new ManualTime(new DateTimeOffset(2026, 3, 31, 20, 0, 0, TimeSpan.Zero)) });
        var before = Environment.GetEnvironmentVariable("TZ");
        try
        {
            Environment.SetEnvironmentVariable("TZ", "Asia/Shanghai");
            TimeZoneInfo.ClearCachedData();
            Assert.Equal(new DateOnly(2026, 4, 1), (await service.LoadAsync(null, UsagePeriod.Daily, Ct)).Today);

            Environment.SetEnvironmentVariable("TZ", "Europe/Berlin");
            Assert.Equal(new DateOnly(2026, 3, 31), (await service.LoadAsync(null, UsagePeriod.Daily, Ct)).Today);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TZ", before);
            TimeZoneInfo.ClearCachedData();
        }
    }
}

/// <summary>Tests that change the process's time zone run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessTimeZoneTests
{
    public const string Name = "ProcessTimeZone";
}
