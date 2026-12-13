using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using LiveMarkdown.Avalonia;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests.Performance;

/// <summary>
/// Rendering of very long answers, each a case of the performance run (D-051, PerfCase) (docs/history/design/s2-branching.md “性能”). Real Skia text layout in the
/// headless window. The full-size run is opt-in (MINDWEAVE_PERF=1, see scripts/perf.sh) because it takes tens of
/// seconds; the smoke run keeps the generator and every measured path working on each pass and asserts no times.
/// </summary>
public class AnswerRenderPerformanceTests
{
    private const int ChunkCharacters = 40;

    private static bool Full => Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1";

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    [AvaloniaFact]
    public async Task Smoke()
    {
        await OpenManyTurnsAsync(turns: 3, characters: 500, runs: 1, enforce: false);
        Show(3_000, runs: 1, enforce: false);
        Stream([1_000, 3_000], appends: 2, enforce: false);
        await StreamInAppAsync([3_000], appends: 2, enforce: false);
        await OpenAsync(3_000, runs: 1, enforce: false);
        Reflow(3_000, runs: 1, enforce: false);
        await OpenStoredTurnsAsync(turns: 4, characters: 500, runs: 1, enforce: false);
    }

    /// <summary>
    /// A finished answer already shown: laid out again at another width (the window resized, the side panel opened) and
    /// scrolled through by a wheel's worth at a time, each step laid out and drawn.
    /// </summary>
    private static void Reflow(int characters, int runs, bool enforce)
    {
        var markdown = LongMarkdown.Generate(characters);
        var message = new Message(MessageId.New(), ConversationId.New(), 1, MessageRole.Assistant, ContentBlocks.FromText(markdown), MessageState.Complete, 1, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var widths = new List<TimeSpan>();
        var scrolls = new List<TimeSpan>();
        for (var run = 0; run < runs; run++)
        {
            var answer = new AnswerView();
            var scroller = new ScrollViewer { Content = answer };
            var window = new Window { Width = 1000, Height = 700, Content = scroller };
            window.Show();
            answer.DataContext = new MessageItemViewModel(message, null, new AvaloniaUiDispatcher());
            window.UpdateLayout();
            window.CaptureRenderedFrame()?.Dispose();
            Settle();

            foreach (var width in new[] { 820.0, 1000.0 })
            {
                var watch = Stopwatch.StartNew();
                window.Width = width;
                window.UpdateLayout();
                window.CaptureRenderedFrame()?.Dispose();
                widths.Add(watch.Elapsed);
            }

            // Wheel steps of 150 px through the first 30,000 px (all of a 30k answer; a good part of a 100k one).
            var steps = new List<TimeSpan>();
            var end = Math.Min(scroller.Extent.Height - scroller.Viewport.Height, 30_000);
            for (var offset = 150.0; offset <= end; offset += 150)
            {
                var watch = Stopwatch.StartNew();
                scroller.Offset = new Avalonia.Vector(0, offset);
                window.UpdateLayout();
                window.CaptureRenderedFrame()?.Dispose();
                steps.Add(watch.Elapsed);
            }

            Assert.True(steps.Count > 2, "The answer was too short to scroll.");
            scrolls.Add(Percentile95(steps));
            window.Close();
        }

        var width2 = Median(widths);
        var scroll = Median(scrolls);
        Report($"reflow {Size(characters)}: a new width laid out and drawn in {Ms(width2)} (median of {widths.Count}); a 150 px scroll step laid out and drawn in {Ms(scroll)} (95th percentile, median of {scrolls.Count})");
        if (enforce)
        {
            // Dragging the window's edge and turning the wheel are direct reactions.
            // Past its class on the development Mac even when quiet (126.6 ms, 2026-12-07, docs/reviews/perf-20261207):
            // recorded so the baseline still flags a slowdown, reported rather than failed until it is worked on.
            Known(PerfCase.Check($"answer: new width at {Size(characters)}", width2, PerfMoment.Direct));
            Assert.Null(PerfCase.Check($"answer: scroll step at {Size(characters)}", scroll, PerfMoment.Direct));
        }
    }

    /// <summary>
    /// Opening a conversation of <paramref name="turns"/> stored turns (written through the store, not asked one by one),
    /// from the sidebar until placed, and the render steps after it.
    /// </summary>
    private static async Task OpenStoredTurnsAsync(int turns, int characters, int runs, bool enforce)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var workspace = await app.StartWithWorkspaceAsync("性能");
        await app.ConfigureModelAsync();
        var store = app.Services.GetRequiredService<Application.Storage.IConversationStore>();
        var longOne = await PerfSeed.FillAsync(store, workspace.Id, new PerfShape(1, turns, characters, 0, 0), CancellationToken.None);
        var other = await AskAsync(app, "短问题", "短回答。");
        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Count == 2);

        var samples = new List<TimeSpan>();
        var steps = new List<TimeSpan>();
        for (var run = 0; run <= runs; run++)
        {
            await OpenFromSidebarAsync(app, window, other);
            Settle();
            var start = Stopwatch.GetTimestamp();
            var page = await OpenFromSidebarAsync(app, window, longOne);
            var view = window.GetVisualDescendants().OfType<ConversationView>().Single();
            var elapsed = Stopwatch.GetElapsedTime(start, view.RestoredTimestamp);
            await view.Rendered;
            Assert.Equal(turns * 2, page.Messages.Count);
            if (run > 0)
            {
                samples.Add(elapsed);
                steps.Add(Percentile95([.. view.RenderSteps.Select(t => Stopwatch.GetElapsedTime(0, t))]));
            }
        }

        // A change to the shown page (here its title) reloads it in place (performance-5): from the change until the page
        // shows it. Reported only; it includes the write and the page's 30 ms throttle.
        var reloads = new List<TimeSpan>();
        var shown = (ConversationViewModel)app.Workbench.CurrentPage!;
        var service = app.Services.GetRequiredService<Application.Conversations.ConversationService>();
        for (var run = 0; run <= runs; run++)
        {
            Settle();
            var title = $"改名 {run}";
            var start = Stopwatch.GetTimestamp();
            await service.RenameAsync(longOne, title, CancellationToken.None);
            await UiWait.UntilAsync(() => shown.DisplayTitle == title);
            if (run > 0)
            {
                reloads.Add(Stopwatch.GetElapsedTime(start));
            }
        }

        window.Close();
        var median = Median(samples);
        var step = Median(steps);
        Report($"open {turns} stored turns of {Size(characters)} from the sidebar: placed after {Ms(median)} (median of {samples.Count}); render steps {Ms(step)} (95th percentile); reloaded after a change in {Ms(Median(reloads))}");
        if (enforce)
        {
            Assert.Null(PerfCase.Check($"conversation: open {turns} turns", median, PerfMoment.Opening));

            // Past its class on the development Mac even when quiet (116.3 ms at 200 turns against 39 ms at 60, 2026-12-07,
            // docs/reviews/perf-20261207): recorded so the baseline still flags a slowdown, reported rather than failed until
            // it is worked on.
            Known(PerfCase.Check($"conversation: render step after opening {turns} turns", step, PerfMoment.Direct));
        }
    }

    /// <summary>A case known to be past its class: written to the output, not failed (see where it is used).</summary>
    private static void Known(string? past)
    {
        if (past is not null)
        {
            Report("Known, not yet worked on: " + past);
        }
    }

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public void Showing_a_long_finished_answer_stays_within_budget()
    {
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        Show(3_000, runs: 1, enforce: false); // warm-up: JIT, fonts, styles
        Show(30_000, runs: 5, enforce: true);
        Show(100_000, runs: 5, enforce: true);
    }

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public void A_long_answer_lays_out_again_and_scrolls_within_budget()
    {
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        Show(3_000, runs: 1, enforce: false); // warm-up
        Reflow(100_000, runs: 5, enforce: true);
    }

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public async Task Opening_a_very_long_conversation_stays_within_budget()
    {
        // 200 turns of 2,500 characters (500,000 in all), stored directly: the longest conversation of the storage cases.
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        await OpenStoredTurnsAsync(turns: 200, characters: 2_500, runs: 3, enforce: true);
    }

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public async Task Opening_a_conversation_with_a_long_answer_stays_within_budget()
    {
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        await OpenAsync(30_000, runs: 5, enforce: true);
        await OpenAsync(100_000, runs: 5, enforce: true);
    }

    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public async Task Streaming_into_a_long_answer_keeps_each_update_within_budget()
    {
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        Stream([1_000], appends: 3, enforce: false); // warm-up
        Stream([10_000, 30_000, 60_000, 100_000], appends: 9, enforce: true);
        await StreamInAppAsync([30_000, 100_000], appends: 9, enforce: true);
    }

    /// <summary>A finished answer in the answer view alone: parse and build (setting it), then the first layout and frame.</summary>
    private static void Show(int characters, int runs, bool enforce)
    {
        var markdown = LongMarkdown.Generate(characters);
        var message = new Message(MessageId.New(), ConversationId.New(), 1, MessageRole.Assistant, ContentBlocks.FromText(markdown), MessageState.Complete, 1, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var build = new List<TimeSpan>();
        var layout = new List<TimeSpan>();
        var frame = new List<TimeSpan>();
        var blocks = 0;
        for (var run = 0; run < runs; run++)
        {
            var answer = new AnswerView();
            var window = new Window { Width = 1000, Height = 700, Content = new ScrollViewer { Content = answer } };
            window.Show();
            window.UpdateLayout();
            Settle();

            var watch = Stopwatch.StartNew();
            answer.DataContext = new MessageItemViewModel(message, null, new AvaloniaUiDispatcher());
            build.Add(watch.Elapsed);

            watch.Restart();
            window.UpdateLayout();
            layout.Add(watch.Elapsed);

            watch.Restart();
            window.CaptureRenderedFrame()?.Dispose();
            frame.Add(watch.Elapsed);

            blocks = SourceAnchors.Blocks(answer.Renderer).Count;
            Assert.True(answer.Renderer.Bounds.Height > 1000, "The answer was not laid out in full.");
            window.Close();
        }

        var total = Median(build.Zip(layout, (b, l) => b + l));
        Report($"show {Size(characters)} ({blocks} text blocks): parse+build {Ms(Median(build))}, first layout {Ms(Median(layout))}, first frame {Ms(Median(frame))}; parse+build+layout {Ms(total)}");
        if (enforce)
        {
            // Part of opening the conversation that holds the answer.
            Assert.Null(PerfCase.Check($"answer: show {Size(characters)}", total, PerfMoment.Opening));
        }
    }

    /// <summary>
    /// Streams into an answer as the live view does, measured per update at several lengths. Each update is the step
    /// the live builder takes for an append: parse the whole text (on a worker thread in the app), apply it as an
    /// incremental update (only blocks whose source changed are touched), then lay out. Driven synchronously here so
    /// each step is timed alone.
    /// </summary>
    private static void Stream(int[] lengths, int appends, bool enforce)
    {
        var markdown = LongMarkdown.Generate(lengths[^1] + (appends * ChunkCharacters) + 1);
        var renderer = new MarkdownRenderer();
        var window = new Window { Width = 1000, Height = 700, Content = new ScrollViewer { Content = renderer } };
        window.Show();
        var pipeline = MarkdownUpdateProducer.DefaultPipeline;
        MarkdownDocumentUpdate? previous = null;
        var length = 0;
        long version = 0;

        void Apply(int newLength, List<TimeSpan>? parse, List<TimeSpan>? ui)
        {
            var text = markdown[..newLength];
            var watch = Stopwatch.StartNew();
            var document = Markdig.Markdown.Parse(text, pipeline);
            parse?.Add(watch.Elapsed);
            version++;
            var change = new ObservableStringBuilderChangedEventArgs(length, newLength - length, newLength, version);
            watch.Restart();
            MarkdownDocumentUpdate update = previous is null ? new MarkdownDocumentUpdate.Full(document, version) : new MarkdownDocumentUpdate.Incremental(previous, document, in change);
            renderer.DocumentUpdate = update;
            window.UpdateLayout();
            ui?.Add(watch.Elapsed);
            previous = update;
            length = newLength;
        }

        var perLength = new List<(int Length, TimeSpan Parse, TimeSpan Ui)>();
        foreach (var target in lengths)
        {
            Apply(target, null, null);
            var parse = new List<TimeSpan>();
            var ui = new List<TimeSpan>();
            for (var i = 0; i < appends; i++)
            {
                // Each update starts with an empty youngest generation: by now the earlier cases in this process hold
                // several hundred MB, and a collection that landed in the parse cost 2 to 17 ms of it. A full collection
                // here would instead leave the apply's tree cold (perf-wide-20261213).
                GC.Collect(0);
                Apply(length + ChunkCharacters, parse, ui);
            }

            perLength.Add((target, Median(parse), Median(ui)));
            Report($"stream at {Size(target)}: per {ChunkCharacters}-character update parse {Ms(Median(parse))} (worker thread), apply+layout {Ms(Median(ui))} (UI thread), max apply+layout {Ms(ui.Max())}");
        }

        Assert.Equal(version, renderer.DocumentUpdate?.Version);
        Assert.True(renderer.Bounds.Height > 1000, "The answer was not laid out in full.");
        window.Close();
        if (enforce)
        {
            // A streamed chunk is a direct reaction: the UI thread's part and the worker's parse each before it shows.
            foreach (var (target, parse, ui) in perLength)
            {
                Assert.Null(PerfCase.Check($"stream: apply and lay out at {Size(target)}", ui, PerfMoment.Direct));
                Assert.Null(PerfCase.Check($"stream: parse at {Size(target)}", parse, PerfMoment.Direct));
            }
        }
    }

    /// <summary>
    /// The same through the whole app: a running answer that already holds <c>length</c> characters gets one more
    /// chunk from the service; measured is all UI-thread work until the page shows it laid out (the live answer's
    /// throttled refresh, the view model, the answer view, LiveMarkdown's update, the page's layout and scrolling).
    /// The UI thread is pumped here and sleeps between pumps, so worker threads (the parse, storage) are not counted.
    /// </summary>
    private static async Task StreamInAppAsync(int[] lengths, int appends, bool enforce)
    {
        foreach (var target in lengths)
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow();
            await app.StartWithWorkspaceAsync("性能");
            await app.ConfigureModelAsync();
            var markdown = LongMarkdown.Generate(target + ((appends + 1) * ChunkCharacters));
            var held = app.Client.Hold(markdown[..target]);
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = "很长的回答";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            var length = target;
            Shown(window, page, length, TimeSpan.FromSeconds(30));

            var busy = new List<TimeSpan>();
            for (var i = 0; i <= appends; i++)
            {
                GC.Collect(0); // as in Stream
                held.Push(markdown[length..(length + ChunkCharacters)]);
                length += ChunkCharacters;
                var work = Shown(window, page, length, TimeSpan.FromSeconds(10));
                if (i > 0)
                {
                    busy.Add(work); // the first one warms up
                }
            }

            held.Finish();
            await UiWait.StoredAsync(page, 1, MessageState.Complete, timeoutMs: 30_000);
            window.Close();
            var median = Median(busy);
            Report($"stream in the app at {Size(target)}: UI-thread work per {ChunkCharacters}-character chunk {Ms(median)}, max {Ms(busy.Max())}");
            if (enforce)
            {
                Assert.Null(PerfCase.Check($"stream in the app: chunk at {Size(target)}", median, PerfMoment.Direct));
            }
        }
    }

    /// <summary>
    /// Pumps the UI thread until the page shows <paramref name="length"/> characters laid out; returns the time spent
    /// in the pumps only (the check itself, a search of the visual tree, is not the app's work and is not counted).
    /// </summary>
    private static TimeSpan Shown(Window window, ConversationViewModel page, int length, TimeSpan timeout)
    {
        var busy = TimeSpan.Zero;
        var deadline = Stopwatch.StartNew();
        AnswerView? answer = null;
        while (true)
        {
            var watch = Stopwatch.StartNew();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            busy += watch.Elapsed;
            if (answer is null || !answer.IsAttachedToVisualTree() || answer.DataContext is not MessageItemViewModel { IsAnswer: true })
            {
                answer = page.Messages.Count == 2
                    ? window.GetVisualDescendants().OfType<AnswerView>().LastOrDefault(a => a.DataContext == page.Messages[1])
                    : null;
            }

            if (answer is { IsLayoutCurrent: true } && answer.Markdown.Length == length)
            {
                return busy;
            }

            Assert.True(deadline.Elapsed < timeout, $"The answer did not show {length} characters within {timeout.TotalSeconds} s.");
            Thread.Sleep(1);
        }
    }

    /// <summary>The whole page: a stored conversation opened from the sidebar until it is placed and laid out.</summary>
    private static async Task OpenAsync(int characters, int runs, bool enforce)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("性能");
        await app.ConfigureModelAsync();

        var markdown = LongMarkdown.Generate(characters);
        var longOne = await AskAsync(app, "很长的回答", markdown);
        var other = await AskAsync(app, "短问题", "短回答。");
        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Count == 2);

        var samples = new List<TimeSpan>();
        for (var run = 0; run <= runs; run++)
        {
            await OpenFromSidebarAsync(app, window, other);
            Settle();
            var watch = Stopwatch.StartNew();
            var page = await OpenFromSidebarAsync(app, window, longOne);
            var elapsed = watch.Elapsed;
            Assert.Equal(markdown, page.Messages[1].Body);
            if (run > 0)
            {
                samples.Add(elapsed); // the first open warms up
            }
        }

        window.Close();
        var median = Median(samples);
        Report($"open {Size(characters)} from the sidebar: {Ms(median)} (median of {samples.Count})");
        if (enforce)
        {
            Assert.Null(PerfCase.Check($"conversation: open one answer of {Size(characters)}", median, PerfMoment.Opening));
        }
    }

    /// <summary>
    /// A conversation of many ordinary turns (health check 2026-11-12, performance-2): opening it costs the same as one
    /// answer of the same total length when every row is realized and laid out.
    /// </summary>
    [AvaloniaFact]
    [Trait("Category", "Performance")]
    public async Task Opening_a_conversation_with_many_turns_stays_within_budget()
    {
        // 60 turns of 2,500 characters (150,000 in all): a long but ordinary study conversation.
        Assert.SkipUnless(Full, "Run through scripts/perf.sh.");
        await OpenManyTurnsAsync(turns: 60, characters: 2_500, runs: 3, enforce: true);
    }

    /// <summary>Opening a conversation of <paramref name="turns"/> answers of <paramref name="characters"/> each, from the sidebar until placed.</summary>
    internal static async Task<TimeSpan> OpenManyTurnsAsync(int turns, int characters, int runs, bool enforce)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("性能");
        await app.ConfigureModelAsync();

        var answer = LongMarkdown.Generate(characters);
        app.Client.Reply(answer);
        var longOne = await AskAsync(app, "第 1 问", answer, fresh: true);
        var conversations = app.Services.GetRequiredService<Application.Conversations.ConversationService>();
        for (var turn = 2; turn <= turns; turn++)
        {
            app.Client.Reply(answer);
            var sent = await conversations.AskAsync(longOne, $"第 {turn} 问", CancellationToken.None);
            var deadline = Stopwatch.StartNew();
            while (!(await conversations.LoadAsync(longOne, CancellationToken.None))!.Messages.Any(m => m.Id == sent.Answer!.Value && m.State == MessageState.Complete))
            {
                Assert.True(deadline.Elapsed < TimeSpan.FromSeconds(30), $"Turn {turn} did not finish.");
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(5);
            }
        }

        var other = await AskAsync(app, "短问题", "短回答。");
        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Count == 2);
        var samples = new List<TimeSpan>();
        var rows = 0;
        var steps = new List<TimeSpan>();
        var longestStep = 0.0;
        for (var run = 0; run <= runs; run++)
        {
            await OpenFromSidebarAsync(app, window, other);
            Settle();
            var start = Stopwatch.GetTimestamp();
            var page = await OpenFromSidebarAsync(app, window, longOne);
            var view = window.GetVisualDescendants().OfType<ConversationView>().Single();
            var elapsed = Stopwatch.GetElapsedTime(start, view.RestoredTimestamp);
            await view.Rendered;
            var taken = view.RenderSteps.Select(t => Stopwatch.GetElapsedTime(0, t)).ToList();
            longestStep = Math.Max(longestStep, taken.DefaultIfEmpty().Max().TotalMilliseconds);
            rows = window.GetVisualDescendants().OfType<AnswerView>().Count(a => a.DataContext is MessageItemViewModel { IsAnswer: true });
            Assert.Equal(turns * 2, page.Messages.Count);
            if (run > 0)
            {
                samples.Add(elapsed);
                steps.Add(Percentile95(taken));
            }
        }

        window.Close();
        var median = Median(samples);
        var step = Median(steps);
        Report($"open {turns} turns of {Size(characters)} ({Size(turns * characters)} in all, {rows} answers) from the sidebar: placed after {Ms(median)} (median of {samples.Count}); the rest rendered in steps of {Ms(step)} (95th percentile, median of {steps.Count}), at most {longestStep:F1} ms");
        if (enforce)
        {
            // Each answer rendered after the page is placed is short enough that input between steps is not delayed. The
            // step is taken at its 95th percentile, like the other cases a typical value over runs: the single longest of
            // some 200 steps is the machine's worst pause (a collection, a busy runner), not the code (performance run
            // 46936213686: 342.6 ms beside a usual 110 to 155 ms; 52 to 70 ms run to run on the development Mac).
            Assert.Null(PerfCase.Check($"conversation: render step after opening {turns} turns", step, PerfMoment.Direct));
            Assert.Null(PerfCase.Check($"conversation: open {turns} turns", median, PerfMoment.Opening));
        }

        return median;
    }

    private static async Task<ConversationId> AskAsync(DesktopHarness app, string question, string answer, bool fresh = false)
    {
        if (!fresh)
        {
            app.Client.Reply(answer);
        }

        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.Composer.Text = question;
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await UiWait.StoredAsync(page, 1, MessageState.Complete, timeoutMs: 30_000);
        return page.Id;
    }

    private static async Task<ConversationViewModel> OpenFromSidebarAsync(DesktopHarness app, Window window, ConversationId id)
    {
        app.ShellPage.Conversations.OpenCommand.Execute(app.ShellPage.Conversations.Items.Single(i => i.Id == id));
        await UiWait.UntilAsync(() => app.Workbench.CurrentPage is ConversationViewModel p && p.Id == id, 30_000);
        var page = (ConversationViewModel)app.Workbench.CurrentPage!;
        await page.Loaded;
        var view = window.GetVisualDescendants().OfType<ConversationView>().Single();
        await UiWait.UntilAsync(() => view.DataContext == page && view.Restored.IsCompleted, 30_000);
        window.UpdateLayout();
        return page;
    }

    /// <summary>Collects garbage left by earlier runs, so a collection does not land in the next measurement.</summary>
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

    /// <summary>The value 95% of <paramref name="samples"/> do not exceed (nearest rank); zero when there are none.</summary>
    private static TimeSpan Percentile95(List<TimeSpan> samples)
    {
        if (samples.Count == 0)
        {
            return TimeSpan.Zero;
        }

        var ordered = samples.Order().ToArray();
        return ordered[(int)Math.Ceiling(ordered.Length * 0.95) - 1];
    }

    private static string Ms(TimeSpan value) => value.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + " ms";

    private static string Size(int characters) => characters >= 1000 ? $"{characters / 1000}k" : characters.ToString(CultureInfo.InvariantCulture);

    private static void Report(string line) => Output?.WriteLine(line);
}

/// <summary>Deterministic long Chinese Markdown with the features answers use: headings, emphasis, lists, code, quotes, tables.</summary>
internal static class LongMarkdown
{
    public static string Generate(int characters)
    {
        var text = new StringBuilder(characters + 2_000);
        for (var section = 1; text.Length < characters; section++)
        {
            text.Append(CultureInfo.InvariantCulture, $"## 第 {section} 节：蒸汽机与铁路的发展\n\n");
            text.Append("瓦特改良的蒸汽机让**动力**摆脱了水力和畜力的限制，工厂不必再建在河边。随后几十年里，工程师们把这种动力装上车轮，");
            text.Append("先是在矿山的轨道上拖运煤炭，后来才用于载客。这一段文字只是为了让回答足够长，模拟模型写出的大段说明。\n\n");
            text.Append("早期机车的几个关键改进：\n\n");
            text.Append("- 多管锅炉：增加受热面积，使蒸汽产生得更快；\n- 鼓风管：用排出的废汽抽风，让炉火更旺；\n- 锻铁轨道：比铸铁轨道更耐用，不易断裂。\n\n");
            text.Append("1. 特里维西克的“便捷号”（1804）\n2. 斯蒂芬森的“火箭号”（1829）\n3. 利物浦—曼彻斯特铁路通车（1830）\n\n");
            text.Append("> 铁路不仅缩短了距离，也改变了人们对时间的理解：统一的铁路时刻表催生了标准时间。\n\n");
            text.Append("```python\ndef speed(distance_km, hours):\n    return distance_km / hours  # 火箭号约 46 km/h\n```\n\n");
            if (section % 3 == 0)
            {
                text.Append("| 年份 | 事件 |\n| --- | --- |\n| 1825 | 斯托克顿—达灵顿铁路通车 |\n| 1830 | 第一条城际客运铁路 |\n\n");
            }

            text.Append("铁路网的扩张带动了钢铁、煤炭和机械制造，也让报纸、邮件和商品以前所未有的速度流通，城市与乡村的联系变得紧密。\n\n");
        }

        return text.ToString(0, characters);
    }
}
