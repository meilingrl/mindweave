using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests.Performance;

/// <summary>
/// 设置 › 诊断 on 14 heavy days, each moment a case of the performance run (D-051, PerfCase): the page opened from 设置
/// and the switch to 全部, each until its 200 rows are laid out and drawn (the list draws them at once, not as you
/// scroll). The data: a year of requests at an ordinary rate, then 14 days at a heavy day's rate of 400 requests (about
/// 100 questions whose runs make four requests each), one in twenty failed. The full-size run is opt-in (MINDWEAVE_PERF=1,
/// see scripts/perf.sh); the smoke run keeps the seed and the measured path working and asserts no times.
/// </summary>
public class DiagnosticsPerformanceTests
{
    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    /// <summary>The requests before the 14 days, the requests on each of the 14 days, one failed in so many, and the timed runs.</summary>
    private sealed record Shape(int Older, int PerDay, int FailEvery, int Runs)
    {
        public static Shape Smoke { get; } = new(20, 10, 5, 1);

        public static Shape Full { get; } = new(18_000, 400, 20, 3);

        public int Recent => PerDay * 14;

        public int Failures => (Recent + FailEvery - 1) / FailEvery;
    }

    [AvaloniaFact]
    public Task Smoke() => RunAsync(Shape.Smoke, enforce: false);

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public Task Fourteen_heavy_days_open_and_show_all_within_budget()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(Shape.Full, enforce: true);
    }

    private static async Task RunAsync(Shape shape, bool enforce)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1200, 800);
        var workspace = await app.StartWithWorkspaceAsync("诊断");
        await SeedAsync(app, workspace.Id, shape);
        var failures = Math.Min(shape.Failures, DiagnosticsViewModel.Shown);
        var all = Math.Min(shape.Recent, DiagnosticsViewModel.Shown);

        app.Workbench.Navigate(new NavigationRequest(MainSection.Settings, SettingsHomeRoute.Instance));
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        var opens = new List<TimeSpan>();
        var switches = new List<TimeSpan>();
        for (var run = 0; run <= shape.Runs; run++)
        {
            // From 诊断 in 设置 until the failures are rows, laid out and drawn.
            Pump(window, () => true, TimeSpan.FromSeconds(30));
            Settle();
            var watch = Stopwatch.StartNew();
            settings.ShowDiagnosticsCommand.Execute(null);
            var page = Assert.IsType<DiagnosticsViewModel>(app.Workbench.CurrentPage);
            Pump(window, () => page.Loaded.IsCompleted && !page.IsLoading && page.Rows.Count == failures, TimeSpan.FromSeconds(30));
            window.CaptureRenderedFrame()?.Dispose();
            var open = watch.Elapsed;
            Assert.Equal(failures, Drawn(window));

            // From 全部 until the newest requests are rows, laid out and drawn.
            Settle();
            watch.Restart();
            page.ShowsAll = true;
            Pump(window, () => page.Loaded.IsCompleted && !page.IsLoading && page.Rows.Count == all && !page.Rows.All(r => r.IsFailed), TimeSpan.FromSeconds(30));
            window.CaptureRenderedFrame()?.Dispose();
            var shown = watch.Elapsed;
            Assert.Equal(all, Drawn(window));
            if (run > 0)
            {
                opens.Add(open);
                switches.Add(shown);
            }

            app.Workbench.GoBack();
            Assert.Same(settings, app.Workbench.CurrentPage);
        }

        window.Close();
        Report($"{shape}: open {Ms(Median(opens))} ({failures} failures); show all {Ms(Median(switches))} ({all} requests)");
        if (enforce)
        {
            Assert.Null(PerfCase.Check("diagnostics: open on 14 heavy days", Median(opens), PerfMoment.Opening));
            Assert.Null(PerfCase.Check("diagnostics: show all of 14 heavy days", Median(switches), PerfMoment.Opening));
        }
    }

    /// <summary>The rows the page's list has laid out.</summary>
    private static int Drawn(Window window) =>
        window.GetVisualDescendants().OfType<DiagnosticsView>().Single()
            .GetVisualDescendants().OfType<Button>().Count(b => b.Name == "RequestRow" && b.Bounds.Height > 0);

    /// <summary>
    /// The requests, written by SQL in one transaction: the older ones spread over the year before the 14 days, the recent
    /// ones over the 14 days, with a service's usage, cache and timings, and a rate limit's details on a failure.
    /// </summary>
    private static Task<int> SeedAsync(DesktopHarness app, WorkspaceId workspace, Shape shape)
    {
        var now = DateTimeOffset.UtcNow;
        var recentStart = now.AddDays(-14).AddHours(1).ToUnixTimeMilliseconds();
        var recentStep = (now.AddMinutes(-1).ToUnixTimeMilliseconds() - recentStart) / shape.Recent;
        var olderStart = now.AddDays(-365).ToUnixTimeMilliseconds();
        var olderStep = (recentStart - olderStart) / Math.Max(1, shape.Older);
        return app.Services.GetRequiredService<SqliteDatabase>().WriteAsync(
            (c, t) => c.Execute(t, """
                WITH RECURSIVE n(i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < $older + $recent - 1)
                INSERT INTO ai_request (id, workspace_id, kind, purpose, model, base_url, started_at, finished_at, response_ms, first_text_ms,
                                        outcome, http_status, provider_request_id, error_kind, error_detail, output_chars,
                                        prompt_tokens, completion_tokens, cache_read_tokens, cache_write_tokens)
                SELECT printf('00000000-0000-0000-0000-%012d', i), $workspace, 'answer',
                       CASE i % 4 WHEN 0 THEN 'answer' WHEN 1 THEN 'answer' WHEN 2 THEN 'title' ELSE 'summary' END,
                       CASE i % 3 WHEN 0 THEN 'deepseek-flash' WHEN 1 THEN 'glm-5' ELSE 'claude-sonnet' END,
                       CASE i % 3 WHEN 0 THEN 'https://api.deepseek.com' WHEN 1 THEN 'https://open.bigmodel.cn/api/paas/v4' ELSE 'https://relay.example.org/v1' END,
                       s, s + 4200, 900, 1300,
                       CASE WHEN i % $fail = 0 THEN 'failed' ELSE 'completed' END,
                       CASE WHEN i % $fail = 0 THEN 429 END,
                       printf('req_%08d', i),
                       CASE WHEN i % $fail = 0 THEN 'quota_or_rate_limited' END,
                       CASE WHEN i % $fail = 0 THEN 'Rate limit reached for requests per minute. Please retry after 20 seconds.' END,
                       CASE WHEN i % $fail = 0 THEN 0 ELSE 1800 END,
                       CASE WHEN i % $fail = 0 THEN NULL ELSE 6000 + i % 3000 END,
                       CASE WHEN i % $fail = 0 THEN NULL ELSE 400 + i % 900 END,
                       CASE WHEN i % 7 = 3 OR i % $fail = 0 THEN NULL ELSE 4000 END,
                       CASE WHEN i % 7 = 3 OR i % $fail = 0 THEN NULL ELSE 0 END
                FROM (SELECT i, CASE WHEN i < $older THEN $olderStart + i * $olderStep ELSE $recentStart + (i - $older) * $recentStep END AS s FROM n);
                """,
                ("$workspace", workspace.ToString()), ("$older", shape.Older), ("$recent", shape.Recent), ("$fail", shape.FailEvery),
                ("$olderStart", olderStart), ("$olderStep", olderStep), ("$recentStart", recentStart), ("$recentStep", recentStep)),
            CancellationToken.None);
    }

    /// <summary>Pumps the UI thread, laying out the window, until <paramref name="done"/>.</summary>
    private static void Pump(Window window, Func<bool> done, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            if (done())
            {
                return;
            }

            Assert.True(deadline.Elapsed < timeout, $"Not done within {timeout.TotalSeconds} s.");
            Thread.Sleep(1);
        }
    }

    private static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static TimeSpan Median(IEnumerable<TimeSpan> samples)
    {
        var ordered = samples.Order().ToArray();
        return ordered[ordered.Length / 2];
    }

    private static string Ms(TimeSpan value) => value.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + " ms";

    private static void Report(string line) => Output?.WriteLine(line);
}
