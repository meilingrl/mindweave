using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Infrastructure.Hosting;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.ExitScenario;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Saving before the window closes (architecture §12.3, requirement §9.3): drafts and exports are finished first, and a
/// failed save keeps the window open for a retry or a return to work.
/// </summary>
public class ExitSavingTests
{
    [AvaloniaFact]
    public async Task Drafts_typed_just_before_quitting_are_saved_before_the_window_closes()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);

        // A message draft (saved 0.5 s after typing) and a summary edit draft (1 s throttle), both still pending.
        page.Composer.Text = "还没发出去的问题";
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        await summary.BeginEditCommand.ExecuteAsync(null);
        summary.EditBody = "我自己的笔记";

        window.Close();
        await app.Root.Exit.Running;

        Assert.Equal(1, app.Shell.ExitRequests);
        var reading = app.Services.GetRequiredService<IReadingStateStore>();
        Assert.Equal("还没发出去的问题", await reading.GetDraftAsync(page.Id, ViewerSlotKey.Primary, CancellationToken.None));
        var detail = await app.Services.GetRequiredService<Application.Summaries.SummaryService>().GetAsync(summary.Node, CancellationToken.None);
        Assert.Equal("我自己的笔记", detail!.Draft?.Body);
    }

    [AvaloniaFact]
    public async Task A_failed_save_keeps_the_window_open_and_retrying_exits_once_saving_works()
    {
        var failing = new FailingDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IReadingStateStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var window = app.ShowWindow(1100, 720);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        failing.Fail = true;
        page.Composer.Text = "还没发出去的问题";

        window.Close();
        await app.Root.Exit.Running;

        Assert.Equal(ExitStage.Failed, app.Root.Exit.Stage);
        Assert.True(app.Root.Exit.IsFailed);
        Assert.Equal(0, app.Shell.ExitRequests);
        Assert.False(closed);
        Assert.Equal("还没发出去的问题", page.Composer.Text);

        // Asking to quit again while the failure is shown changes nothing.
        window.Close();
        Assert.True(Quit(app, window, ExitEntry.Lifetime));
        Assert.Equal(ExitStage.Failed, app.Root.Exit.Stage);
        Assert.False(closed);

        failing.Fail = false;
        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;

        Assert.Equal(1, app.Shell.ExitRequests);
        Assert.Equal("还没发出去的问题", await app.Services.GetRequiredService<IReadingStateStore>().GetDraftAsync(page.Id, ViewerSlotKey.Primary, CancellationToken.None));
        window.Close();
        Assert.True(closed);
    }

    /// <summary>
    /// errors-9 (D-042; architecture §12.3 step 5, requirements §9.3): after a retry has failed too, a third choice quits
    /// without saving, and the message first names what is lost. The first failure offers only retry and return.
    /// </summary>
    [AvaloniaFact]
    public async Task After_a_failed_retry_quitting_without_saving_is_offered_and_says_what_is_lost()
    {
        var failing = new FailingDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IReadingStateStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        failing.Fail = true;
        page.Composer.Text = "还没发出去的问题";

        window.Close();
        await app.Root.Exit.Running;
        Assert.True(app.Root.Exit.IsFailed);
        Assert.False(app.Root.Exit.CanQuitWithoutSaving);
        Assert.False(app.Root.Exit.QuitWithoutSavingCommand.CanExecute(null));
        Assert.DoesNotContain(UiText.QuitWithoutSaving, app.Root.Exit.FailedBody, StringComparison.Ordinal);

        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;

        Assert.True(app.Root.Exit.IsFailed);
        Assert.True(app.Root.Exit.CanQuitWithoutSaving);
        Assert.Equal(new UnsavedWork(SummaryEdits: false, Drafts: true, Answers: false), app.Root.Exit.Unsaved);
        Assert.EndsWith(UiText.QuitWithoutSavingLoses(app.Root.Exit.Unsaved), app.Root.Exit.FailedBody, StringComparison.Ordinal);
        window.UpdateLayout();
        Assert.True(UiTree.Find<Avalonia.Controls.Button>(window, "ExitQuitWithoutSaving").IsEffectivelyVisible);

        app.Root.Exit.QuitWithoutSavingCommand.Execute(null);

        Assert.Equal(ExitStage.Releasing, app.Root.Exit.Stage);
        Assert.Equal(1, app.Shell.ExitRequests);
    }

    [AvaloniaFact]
    public async Task Returning_after_a_failed_retry_takes_the_third_choice_away_again()
    {
        var failing = new FailingDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IReadingStateStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        failing.Fail = true;
        page.Composer.Text = "还没发出去的问题";
        window.Close();
        await app.Root.Exit.Running;
        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;
        Assert.True(app.Root.Exit.CanQuitWithoutSaving);

        app.Root.Exit.ReturnCommand.Execute(null);
        window.Close();
        await app.Root.Exit.Running;

        Assert.True(app.Root.Exit.IsFailed);
        Assert.False(app.Root.Exit.CanQuitWithoutSaving);
        Assert.Equal(0, app.Shell.ExitRequests);
    }

    [Fact]
    public void What_is_lost_names_each_kind_and_everything_when_nothing_was_saved()
    {
        var drafts = UiText.QuitWithoutSavingLoses(new UnsavedWork(false, true, false));
        var edits = UiText.QuitWithoutSavingLoses(new UnsavedWork(true, false, false));
        var answers = UiText.QuitWithoutSavingLoses(new UnsavedWork(false, false, true));
        var all = UiText.QuitWithoutSavingLoses(null);

        Assert.Equal(3, new[] { drafts, edits, answers }.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(all, UiText.QuitWithoutSavingLoses(new UnsavedWork(true, true, true)));
        Assert.True(all.Length > drafts.Length && all.Length > edits.Length && all.Length > answers.Length);
    }

    [AvaloniaFact]
    public async Task A_summary_draft_whose_page_was_left_is_kept_and_retried_until_it_is_saved()
    {
        var failing = new FailingSummaryDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<ISummaryStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        await summary.BeginEditCommand.ExecuteAsync(null);
        failing.Fail = true;
        summary.EditBody = "我自己的笔记";

        // Leaving the page tries to save the draft (and fails); the page is disposed.
        app.Workbench.GoBack();
        Assert.IsNotType<SummaryViewModel>(app.Workbench.CurrentPage);

        window.Close();
        await app.Root.Exit.Running;
        Assert.Equal(ExitStage.Failed, app.Root.Exit.Stage);

        // Still failing: retrying must not quit with the draft lost.
        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;
        Assert.True(app.Root.Exit.IsFailed);
        Assert.Equal(0, app.Shell.ExitRequests);

        failing.Fail = false;
        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;

        Assert.Equal(1, app.Shell.ExitRequests);
        var detail = await app.Services.GetRequiredService<Application.Summaries.SummaryService>().GetAsync(summary.Node, CancellationToken.None);
        Assert.Equal("我自己的笔记", detail!.Draft?.Body);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_left_draft_that_failed_to_save_is_not_written_back_over_a_newer_draft_or_a_discard(bool discard)
    {
        var failing = new FailingSummaryDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<ISummaryStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var first = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await first.Loaded;
        await first.BeginEditCommand.ExecuteAsync(null);
        failing.Fail = true;
        first.EditBody = "旧的草稿";
        app.Workbench.GoBack();

        // Storage works again; the same summary is opened and its draft settled anew.
        failing.Fail = false;
        page.Summary.OpenSummaryCommand.Execute(null);
        var second = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await second.Loaded;
        await second.BeginEditCommand.ExecuteAsync(null);
        if (discard)
        {
            await second.DiscardEditCommand.ExecuteAsync(null);
        }
        else
        {
            second.EditBody = "新的草稿";
            Assert.True(await app.Services.GetRequiredService<Application.Summaries.SummaryDrafts>().FlushAsync());
        }

        window.Close();
        await app.Root.Exit.Running;

        Assert.Equal(1, app.Shell.ExitRequests);
        var detail = await app.Services.GetRequiredService<Application.Summaries.SummaryService>().GetAsync(second.Node, CancellationToken.None);
        Assert.Equal(discard ? null : "新的草稿", detail!.Draft?.Body);
    }

    /// <summary>Low finding gap-summary-3: when a summary edit can never be saved, the failed exit says which summary and what to press.</summary>
    [Fact]
    public void A_failed_exit_names_the_summaries_whose_edits_cannot_be_saved()
    {
        Assert.Equal(string.Empty, UiText.UnsaveableSummaryEdits([]));
        var text = UiText.UnsaveableSummaryEdits(["蒸汽机车史", "铁路发展"]);
        Assert.Contains("《蒸汽机车史》、《铁路发展》", text, StringComparison.Ordinal);
        Assert.Contains(UiText.DiscardEdit, text, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task An_export_still_writing_its_file_is_finished_before_the_window_closes()
    {
        var writer = new GatedExportWriter();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IExportFileWriter>(writer));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        app.Shell.NextExport = _ => new ExportDestination("导出.md", "/unused/导出.md", null);
        var export = summary.ExportCommand.ExecuteAsync(null);
        await writer.Started.Task;

        window.Close();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, app.Shell.ExitRequests);

        writer.Release.SetResult();
        await export;
        await app.Root.Exit.Running;
        Assert.Equal(1, writer.Writes);
        Assert.Equal(1, app.Shell.ExitRequests);
    }

    [AvaloniaFact]
    public async Task A_share_still_writing_its_file_is_finished_before_the_window_closes()
    {
        var writer = new GatedExportWriter();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IExportFileWriter>(writer));
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        app.Services.GetRequiredService<ShareRequests>().Open(app.Workbench.CurrentWorkspace!.Id, page.Id);
        await app.Root.Share.Loading;
        app.Shell.NextShare = _ => new ExportDestination("share.html", "/unused/share.html", null);
        var save = app.Root.Share.SaveCommand.ExecuteAsync(null);
        await writer.Started.Task;

        window.Close();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, app.Shell.ExitRequests);

        writer.Release.SetResult();
        await save;
        await app.Root.Exit.Running;
        Assert.Equal(1, writer.Writes);
        Assert.Equal(1, app.Shell.ExitRequests);
    }

    /// <summary>
    /// The end of the session saves by the same list as the exit (health check architecture-5, D-042): when the window went
    /// without the exit sequence, an export still writing its file is finished before the database closes.
    /// </summary>
    [AvaloniaFact]
    public async Task The_end_of_a_session_without_the_exit_sequence_finishes_an_export_still_writing()
    {
        var writer = new GatedExportWriter();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IExportFileWriter>(writer));
        app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        app.Shell.NextExport = _ => new ExportDestination("导出.md", "/unused/导出.md", null);
        var export = summary.ExportCommand.ExecuteAsync(null);
        await writer.Started.Task;

        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var ended = Task.Run(async () => await app.HandOverToHost(instance).DisposeAsync(), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(ended.IsCompleted);
        Assert.True(app.Services.GetRequiredService<SqliteDatabase>().IsOpen);

        writer.Release.SetResult();
        await export;
        await ended;
        Assert.Equal(1, writer.Writes);
    }

    /// <summary>
    /// gap-lifecycle-3: an export writing to a folder that stopped answering kept the app on "saving" for good. It gets a
    /// bounded time, is then cancelled, and the exit goes on; the page says the export failed.
    /// </summary>
    [AvaloniaFact]
    public async Task An_export_that_does_not_finish_is_cancelled_and_the_exit_goes_on()
    {
        var writer = new GatedExportWriter();
        await using var app = DesktopHarness.Create(s =>
        {
            s.AddSingleton<IExportFileWriter>(writer);
            s.AddSingleton(new SaveBeforeCloseOptions { FileWriteWait = TimeSpan.FromMilliseconds(300) });
        });
        var window = app.ShowWindow(1100, 720);
        var summary = await SummaryPageAsync(app);
        app.Shell.NextExport = _ => new ExportDestination("导出.md", "/unused/导出.md", null);
        var export = summary.ExportCommand.ExecuteAsync(null);
        await writer.Started.Task;

        window.Close();
        await app.Root.Exit.Running.WithinAsync(TestWaits.Seconds(10), TestContext.Current.CancellationToken);
        await export.WithinAsync(TestWaits.Seconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(1, app.Shell.ExitRequests);
        Assert.Equal(0, writer.Writes);
        Assert.True(summary.NoticeIsError);
    }

    /// <summary>The same for a write that does not even answer its cancellation: the exit goes on without it.</summary>
    [AvaloniaFact]
    public async Task A_share_that_ignores_its_cancellation_does_not_hold_the_exit()
    {
        var writer = new GatedExportWriter { IgnoresCancellation = true };
        await using var app = DesktopHarness.Create(s =>
        {
            s.AddSingleton<IExportFileWriter>(writer);
            s.AddSingleton(new SaveBeforeCloseOptions { FileWriteWait = TimeSpan.FromMilliseconds(300) });
        });
        var window = app.ShowWindow(1100, 720);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        app.Services.GetRequiredService<ShareRequests>().Open(app.Workbench.CurrentWorkspace!.Id, page.Id);
        await app.Root.Share.Loading;
        app.Shell.NextShare = _ => new ExportDestination("share.html", "/unused/share.html", null);
        var save = app.Root.Share.SaveCommand.ExecuteAsync(null);
        await writer.Started.Task;

        window.Close();
        await app.Root.Exit.Running.WithinAsync(TestWaits.Seconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, app.Shell.ExitRequests);
        writer.Release.SetResult();
        await save;
    }

    private static async Task<SummaryViewModel> SummaryPageAsync(DesktopHarness app)
    {
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        return summary;
    }

    /// <summary>An export writer that holds the write until released.</summary>
    private sealed class GatedExportWriter : IExportFileWriter
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Writes { get; private set; }

        /// <summary>Holds on after its token is cancelled, as a write stuck in the system would.</summary>
        public bool IgnoresCancellation { get; init; }

        public async Task<ExportWriteMode> WriteAsync(ExportDestination destination, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await (IgnoresCancellation ? Release.Task : Release.Task.WaitAsync(cancellationToken));
            Writes++;
            return ExportWriteMode.Atomic;
        }
    }

    [AvaloniaFact]
    public async Task Returning_after_a_failed_save_accepts_new_questions_and_does_not_revive_stopped_answers()
    {
        var failing = new FailingDrafts();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IReadingStateStore>(sp => failing.Wrap(sp.GetRequiredService<SqliteDatabase>())));
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        var answer = await RunningAnswerAsync(app);
        failing.Fail = true;
        page.Composer.Text = "草稿";

        Assert.True(app.Root.Exit.InterceptClose());
        app.Root.Exit.StopAndExitCommand.Execute(null);
        await app.Root.Exit.Running;
        Assert.True(app.Root.Exit.IsFailed);
        Assert.Equal(MessageState.Stopped, (await StoredAsync(app, answer)).State);

        failing.Fail = false;
        app.Root.Exit.ReturnCommand.Execute(null);

        Assert.Equal(ExitStage.Idle, app.Root.Exit.Stage);
        Assert.Equal(0, app.Shell.ExitRequests);
        var generation = app.Services.GetRequiredService<GenerationCoordinator>();
        Assert.False(generation.IsClosed);
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var fresh = await conversations.StartAsync(app.Workbench.CurrentWorkspace!.Id, "新的问题", CancellationToken.None);
        await UiWait.UntilAsync(() => conversations.LoadAsync(fresh.Conversation, CancellationToken.None).Result!.Messages.All(m => m.IsFinished));
        Assert.Equal(MessageState.Complete, (await StoredAsync(app, fresh.Answer!.Value)).State);
        Assert.Equal(MessageState.Stopped, (await StoredAsync(app, answer)).State);
    }
}
