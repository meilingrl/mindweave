using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests.Performance;

/// <summary>
/// A large workspace in the whole app, each moment a case of the performance run (D-051, PerfCase; docs/evolution.md D4, E6):
/// start-up, the sidebar on a switch of workspace and on a reload, the summary network page and the share dialog. The data
/// is a heavy year of use: 1,000 conversations in one workspace with a chain of ten branch levels and one conversation with
/// 200 direct branches, and twenty more workspaces of 50 conversations each. The full-size run is opt-in (MINDWEAVE_PERF=1, see
/// scripts/perf.sh); the smoke run keeps the seed and every measured path working and asserts no times.
/// </summary>
public class WorkspacePerformanceTests
{
    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    /// <summary>The size of a run: conversations in the large workspace, its branches, and the other workspaces.</summary>
    private sealed record Shape(int Conversations, int ChainDepth, int WideBranches, int OtherWorkspaces, int OtherConversations, int Runs)
    {
        public static Shape Smoke { get; } = new(12, 2, 3, 2, 2, 1);

        public static Shape Full { get; } = new(1_000, 10, 200, 20, 50, 3);

        /// <summary>The rows of the large workspace's sidebar: every conversation and branch.</summary>
        public int Rows => Conversations + ChainDepth + WideBranches;
    }

    [AvaloniaFact]
    public Task Smoke() => RunAsync(Shape.Smoke, enforce: false);

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public Task A_large_workspace_starts_switches_and_reloads_within_budget()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(Shape.Full, enforce: true);
    }

    private static async Task RunAsync(Shape shape, bool enforce)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1200, 800);
        var large = await app.StartWithWorkspaceAsync("性能");
        await app.ConfigureModelAsync();
        var seeding = Stopwatch.StartNew();
        var small = await SeedAsync(app, large, shape);
        seeding.Stop();

        // Start-up: from launching (a new window, the start) until the shell shows the large workspace's sidebar laid out.
        // The first start warms up.
        var starts = new List<TimeSpan>();
        for (var run = 0; run <= shape.Runs; run++)
        {
            await app.ExitForRestartAsync();
            window.Close();
            Settle();
            var watch = Stopwatch.StartNew();
            window = app.ShowWindow(1200, 800);
            await app.StartAsync();
            Pump(window, () => app.Root.Current is ShellViewModel && app.ShellPage.Conversations.Items.Count == shape.Rows, TimeSpan.FromSeconds(30));
            if (run > 0)
            {
                starts.Add(watch.Elapsed);
            }
        }

        // A switch of workspace: from the small one to the large one, until its sidebar is laid out.
        var switches = new List<TimeSpan>();
        for (var run = 0; run <= shape.Runs; run++)
        {
            app.Workbench.SwitchWorkspace(small);
            Pump(window, () => app.ShellPage.Conversations.Items.Count == shape.OtherConversations, TimeSpan.FromSeconds(30));
            Settle();
            var watch = Stopwatch.StartNew();
            app.Workbench.SwitchWorkspace(large.Id);
            Pump(window, () => app.ShellPage.Conversations.Items.Count == shape.Rows, TimeSpan.FromSeconds(30));
            if (run > 0)
            {
                switches.Add(watch.Elapsed);
            }
        }

        // A reload after a change (an answer finished, a title saved): the read on a worker, then the rows on the UI thread.
        // Its UI-thread part runs once per reload, so it is optimized only after 30 calls (scripts/perf.sh): the
        // warm-up reloads it that often first, or the case measures unoptimized code (perf-wide-20261213).
        var list = app.ShellPage.Conversations;
        var reloads = new List<TimeSpan>();
        var reloadUi = new List<TimeSpan>();
        const int reloadWarmUps = 30;
        for (var run = 1 - reloadWarmUps; run <= shape.Runs; run++)
        {
            Settle();
            var watch = Stopwatch.StartNew();
            var reload = list.ReloadNow();
            var ui = Pump(window, () => reload.IsCompleted, TimeSpan.FromSeconds(30));
            await reload;
            if (run > 0)
            {
                reloads.Add(watch.Elapsed);
                reloadUi.Add(ui);
            }
        }

        // The summary network of the large workspace, from the section's button until its canvas is laid out and drawn.
        var networks = new List<TimeSpan>();
        for (var run = 0; run <= shape.Runs; run++)
        {
            app.ShellPage.ShowSectionCommand.Execute(MainSection.Explore);
            Pump(window, () => app.Workbench.CurrentPage is not SummaryNetworkHomeViewModel, TimeSpan.FromSeconds(30));
            Settle();
            var watch = Stopwatch.StartNew();
            app.ShellPage.ShowSectionCommand.Execute(MainSection.SummaryNetwork);
            var network = Assert.IsType<SummaryNetworkHomeViewModel>(app.Workbench.CurrentPage);
            Pump(window, () => network.Loaded.IsCompleted && network.Nodes.Count > 0, TimeSpan.FromSeconds(30));
            window.CaptureRenderedFrame()?.Dispose();
            if (run > 0)
            {
                networks.Add(watch.Elapsed);
            }
        }

        // The share dialog, from a row's "Share…" until every conversation of the large workspace is a dot, laid out and drawn.
        var share = app.Root.Share;
        var shares = new List<TimeSpan>();
        var shareUi = new List<TimeSpan>();
        for (var run = 0; run <= shape.Runs; run++)
        {
            Settle();
            var watch = Stopwatch.StartNew();
            list.ShareRowCommand.Execute(list.Items[0]);
            var ui = Pump(window, () => share.IsOpen && share.Loading.IsCompleted && share.Dots.Count == shape.Rows, TimeSpan.FromSeconds(30));
            window.CaptureRenderedFrame()?.Dispose();
            if (run > 0)
            {
                shares.Add(watch.Elapsed);
                shareUi.Add(ui);
            }

            share.CloseCommand.Execute(null);
            Pump(window, () => !share.IsOpen, TimeSpan.FromSeconds(30));
        }

        // Content ticked in the dialog once it is drawn: every dot is drawn again under the name content leaves by, and the
        // ticked conversations are read ("reading" shows) until the list of what would leave is there, laid out and drawn.
        // The dialog is laid out anew, so it is timed as an opening. It opens the dialog itself, so the opens timed above
        // stay as they were.
        var contents = new List<TimeSpan>();
        var contentUi = new List<TimeSpan>();
        var ticked = 0;
        for (var run = 0; run <= shape.Runs; run++)
        {
            list.ShareRowCommand.Execute(list.Items[0]);
            Pump(window, () => share.IsOpen && share.Loading.IsCompleted && share.Dots.Count == shape.Rows, TimeSpan.FromSeconds(30));
            window.CaptureRenderedFrame()?.Dispose();
            Settle();
            var watch = Stopwatch.StartNew();
            share.IncludesContent = true;
            var tick = watch.Elapsed;
            var ui = tick + Pump(window, () => !share.IsReading && share.Building.IsCompleted, TimeSpan.FromSeconds(30));
            var frame = Stopwatch.StartNew();
            window.CaptureRenderedFrame()?.Dispose();
            if (run > 0)
            {
                contents.Add(watch.Elapsed);
                contentUi.Add(ui + frame.Elapsed);
                ticked = share.Dots.Count(d => d.IsTicked);
            }

            share.CloseCommand.Execute(null);
            Pump(window, () => !share.IsOpen, TimeSpan.FromSeconds(30));
        }

        window.Close();
        Report($"{shape}: seed {seeding.Elapsed.TotalSeconds:F1} s; start-up {Ms(Median(starts))}; switch to the large workspace {Ms(Median(switches))}; reload {Ms(Median(reloads))} ({Ms(Median(reloadUi))} on the UI thread); summary network {Ms(Median(networks))}; share dialog {Ms(Median(shares))} ({Ms(Median(shareUi))} pumping the UI thread); content ticked {Ms(Median(contents))} ({Ms(Median(contentUi))} on the UI thread, {ticked} conversations)");
        if (enforce)
        {
            Assert.Null(PerfCase.Check("start-up: 1,000 conversations", Median(starts), PerfMoment.Opening));
            Assert.Null(PerfCase.Check("sidebar: switch to 1,000 conversations", Median(switches), PerfMoment.Opening));
            Assert.Null(PerfCase.Check("sidebar: reload 1,000 conversations, UI thread", Median(reloadUi), PerfMoment.Direct));
            Assert.Null(PerfCase.Check("network: open the page of 1,000 conversations", Median(networks), PerfMoment.Opening));
            Assert.Null(PerfCase.Check("share: open the dialog on 1,000 conversations", Median(shares), PerfMoment.Opening));

            // Was at the edge of its class or past it (2026-12-09, unverified sweep share-0.6.13-5: 1,033-1,436 ms, nearly
            // all of it on the UI thread). Since 2026-12-11 (V12 of the fix rounds) the dialog lets go of its dots and
            // ticking content moves them instead of drawing them again: about 275-284 ms in Release, so it fails past its class.
            Assert.Null(PerfCase.Check("share: tick content on 1,000 conversations", Median(contents), PerfMoment.Opening));
        }
    }

    /// <summary>Fills the large workspace and the others through the real stores; returns one of the others.</summary>
    private static async Task<WorkspaceId> SeedAsync(DesktopHarness app, Workspace large, Shape shape)
    {
        var store = app.Services.GetRequiredService<IConversationStore>();
        var branches = app.Services.GetRequiredService<IBranchStore>();
        var workspaces = app.Services.GetRequiredService<IWorkspaceStore>();
        var seed = new PerfShape(shape.Conversations, 3, 1_500, shape.ChainDepth, 1);
        var root = await PerfSeed.FillAsync(store, large.Id, seed, CancellationToken.None);
        await PerfSeed.FillBranchChainAsync(store, branches, root, seed, CancellationToken.None);
        var wide = (await store.ListAsync(large.Id, CancellationToken.None)).First(s => s.Conversation.Id != root && s.Parent is null).Conversation.Id;
        await PerfSeed.FillWideAsync(store, branches, wide, shape.WideBranches, 1_500, CancellationToken.None);

        var other = WorkspaceId.New();
        for (var i = 0; i < shape.OtherWorkspaces; i++)
        {
            var id = i == 0 ? other : WorkspaceId.New();
            await workspaces.AddAsync(new Workspace(id, WorkspaceName.FromStored($"工作区 {i}"), DateTimeOffset.UtcNow), CancellationToken.None);
            await PerfSeed.FillAsync(store, id, new PerfShape(shape.OtherConversations, 1, 1_500, 0, 0), CancellationToken.None);
        }

        return other;
    }

    /// <summary>Pumps the UI thread, laying out the window, until <paramref name="done"/>; returns the time spent in the pumps.</summary>
    private static TimeSpan Pump(Window window, Func<bool> done, TimeSpan timeout)
    {
        var busy = TimeSpan.Zero;
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            var watch = Stopwatch.StartNew();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            busy += watch.Elapsed;
            if (done())
            {
                return busy;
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
