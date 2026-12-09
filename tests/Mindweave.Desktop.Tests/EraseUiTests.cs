using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Startup;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Infrastructure.Sqlite;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Erasing deleted content for good (requirements §10.8, design diagnostics-and-upkeep.md §2.4, acceptance scenarios 9 and
/// 10): 设置 › 数据与存储 › 彻底清除已删除的内容. The dialog names the backups that still hold deleted content, says what it
/// does not reach and that it cannot be undone; erasing rewrites the database, makes one fresh backup and deletes those
/// backups. Too little space refuses with nothing changed; running answers are stopped only after a yes.
/// </summary>
public class EraseUiTests
{
    private const string Marker = "ZQXV彻底清除标记7731";

    [AvaloniaFact]
    public async Task A_deleted_conversation_with_branches_once_erased_is_in_no_file_and_one_fresh_backup_is_left()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        var workspace = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var kept = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace.Id, "火车是怎么发明的？");
        var root = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace.Id, $"{Marker} 第一问");
        await SummaryNetworkScenario.BranchAsync(app, conversations, root, $"{Marker} 分支里的问");
        var deletion = app.Services.GetRequiredService<IConversationDeletion>();
        var scope = await deletion.InspectAsync([root], CancellationToken.None);
        Assert.True(scope.IsCascade);
        var deleted = await deletion.DeleteAsync(scope, CancellationToken.None);
        Assert.True(deleted.IsDeleted);
        Assert.True(MarkerInDataFolder(app), "The backup made before the delete keeps the marker, or the test proves nothing.");

        var page = await BackupRestoreUiTests.OpenStorageAsync(app, window);
        ClickErase(window);
        var dialog = app.Root.Erase;
        Assert.True(dialog.IsOpen);
        await dialog.Loading;
        window.UpdateLayout();
        Assert.True(Find<Control>(window, "EraseDialog").IsEffectivelyVisible);
        var copy = Assert.Single(dialog.Copies);
        Assert.Equal(deleted.BackupPath, copy.Copy.Backup!.Path);
        Assert.Equal(UiText.BackupBeforeConversationDelete, copy.Badge);
        Assert.Null(copy.Warning);
        Assert.Equal(UiText.EraseStepDelete(1, copy.Copy.SizeBytes), dialog.DeleteStep);
        Assert.Equal(UiText.EraseStepBackup(replacesEarlier: false), dialog.BackupStep);
        Assert.Equal(UiText.EraseNotReached, Find<TextBlock>(window, "EraseNotReached").Text);
        Assert.False(Find<Control>(window, "EraseRunningWork").IsEffectivelyVisible);
        var cancel = Find<Button>(window, "EraseCancel");
        Assert.True(cancel.IsDefault);
        Assert.True(cancel.IsCancel);
        Dispatcher.UIThread.RunJobs();
        Assert.True(cancel.IsFocused);
        Assert.Equal(UiText.EraseConfirm, dialog.ConfirmText);

        UiInput.Click(window, Find<Button>(window, "EraseConfirm"));
        await dialog.Running;
        window.UpdateLayout();

        Assert.Equal(EraseStage.Done, dialog.Stage);
        Assert.Equal(UiText.EraseDone(1), Find<TextBlock>(window, "EraseResult").Text);
        Assert.False(MarkerInDataFolder(app));
        var files = app.Services.GetRequiredService<IBackupFiles>();
        var fresh = Assert.Single(files.ListBackups());
        Assert.Equal(BackupReason.AfterErase, fresh.Reason);
        Assert.Equal(BackupProblem.None, files.Check(fresh));
        var row = Assert.Single(page.Rows);
        Assert.Equal(UiText.BackupMadeWhenErasing, row.Badge);
        Assert.Equal(UiText.EraseBackupHint, row.Hint);
        UiInput.Click(window, Find<Button>(window, "EraseClose"));
        Assert.False(dialog.IsOpen);

        // Erasing again replaces that backup with its own: there is never more than one.
        ClickErase(window);
        await dialog.Loading;
        Assert.Empty(dialog.Copies);
        Assert.Equal(UiText.EraseStepBackup(replacesEarlier: true), dialog.BackupStep);
        await dialog.EraseCommand.ExecuteAsync(null);
        await dialog.Running;
        var second = Assert.Single(files.ListBackups());
        Assert.Equal(BackupReason.AfterErase, second.Reason);
        Assert.NotEqual(fresh.Path, second.Path);
        dialog.CancelCommand.Execute(null);

        // The app goes on, and opens normally on the rewritten data.
        await SummaryNetworkScenario.AskAsync(app, conversations, kept, workspace.Id, "再问一个");
        await app.RestartAsync();
        Assert.IsType<ShellViewModel>(app.Root.Current);
        var listed = await app.Services.GetRequiredService<ConversationService>().ListAsync(workspace.Id, CancellationToken.None);
        Assert.Equal([kept], listed.Select(c => c.Conversation.Id));
        window.Close();
    }

    /// <summary>
    /// A "恢复前" backup holds what was written before the restore, so erasing lists it as holding deleted content; a
    /// database a restore replaced is the same. The dialog says beside each that it may be the only copy (health-1.0 P1-1).
    /// </summary>
    [AvaloniaFact]
    public async Task After_a_restore_the_copies_of_the_data_from_before_it_are_marked_as_maybe_the_only_copy()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        var workspace = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace.Id, "火车是怎么发明的？");
        await app.Services.GetRequiredService<IDatabaseBackup>().BackupAsync(BackupReason.Migration, CancellationToken.None);
        await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace.Id, "高铁为什么快？");

        // The backup is restored from the storage page: the second question, never deleted, is now only in the "恢复前" backup.
        var oldRoot = app.Root;
        await BackupRestoreUiTests.OpenStorageAsync(app, window);
        UiInput.Click(window, Find<Button>(window, "RestoreBackupButton"));
        UiInput.Click(window, Find<Button>(window, "BackupRestoreConfirm"));
        await UiWait.UntilAsync(() => !ReferenceEquals(app.Root, oldRoot));
        await app.Session.LastRestore;
        var beforeRestore = Assert.Single(app.Services.GetRequiredService<IBackupFiles>().ListBackups(), b => b.Reason == BackupReason.BeforeRestore);

        // A restore on the startup recovery page leaves the replaced database instead, with no "恢复前" backup. Artificial
        // setup: a copy of the same data under a replaced name stands in for one.
        File.Copy(beforeRestore.Path, $"{app.Paths.DatabasePath}.replaced-20261201T080000000Z");

        await BackupRestoreUiTests.OpenStorageAsync(app, window);
        ClickErase(window);
        var dialog = app.Root.Erase;
        await dialog.Loading;
        window.UpdateLayout();

        Assert.Equal(2, dialog.Copies.Count);
        Assert.Contains(dialog.Copies, c => c.Copy.Backup?.Path == beforeRestore.Path);
        Assert.Contains(dialog.Copies, c => c.Copy.Leftover is not null);
        var warnings = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == UiText.EraseOnlyCopyBeforeRestore && t.IsEffectivelyVisible);
        Assert.Equal(2, warnings.Count());
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_too_little_free_space_erasing_is_refused_and_nothing_changes()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        var seed = await BackupRestoreUiTests.SeedAsync(app);
        var database = app.Services.GetRequiredService<SqliteDatabase>();
        database.FreeSpaceForTests = _ => 1;
        await BackupRestoreUiTests.OpenStorageAsync(app, window);

        ClickErase(window);
        var dialog = app.Root.Erase;
        await dialog.Loading;
        window.UpdateLayout();

        var needed = dialog.Plan!.Space.Needed;
        Assert.Equal(UiText.EraseNotEnoughSpace(needed, 1), Find<TextBlock>(window, "EraseSpaceProblem").Text);
        Assert.True(Find<Control>(window, "EraseSpaceProblem").IsEffectivelyVisible);
        Assert.False(dialog.EraseCommand.CanExecute(null));

        // Space that runs out between opening and confirming is caught again, before anything changes.
        database.FreeSpaceForTests = null;
        dialog.CancelCommand.Execute(null);
        dialog.Open();
        await dialog.Loading;
        Assert.True(dialog.EraseCommand.CanExecute(null));
        var before = ReadWhileOpen(app.Paths.DatabasePath); // The app holds it open: read with full sharing, as Windows requires.
        database.FreeSpaceForTests = _ => 1;
        await dialog.EraseCommand.ExecuteAsync(null);
        await dialog.Running;

        Assert.Equal(EraseStage.Confirm, dialog.Stage);
        Assert.Equal(UiText.EraseNotEnoughSpace(needed, 1), dialog.SpaceProblem);
        Assert.Equal([seed.Backup.Path], app.Services.GetRequiredService<IBackupFiles>().ListBackups().Select(b => b.Path));
        Assert.Equal(before, ReadWhileOpen(app.Paths.DatabasePath));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_running_answer_is_named_kept_on_cancel_and_stopped_only_after_the_yes()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await BackupRestoreUiTests.SeedAsync(app);
        var running = await ExitScenario.RunningAnswerAsync(app);
        var conversations = app.Services.GetRequiredService<ConversationService>();
        await BackupRestoreUiTests.OpenStorageAsync(app, window);

        var dialog = app.Root.Erase;
        ClickErase(window);
        await dialog.Loading;
        window.UpdateLayout();
        Assert.Equal(UiText.EraseStopsWork(1, 0), Find<TextBlock>(window, "EraseRunningWorkText").Text);
        Assert.Equal(UiText.EraseStopAndConfirm, dialog.ConfirmText);
        dialog.CancelCommand.Execute(null);
        Assert.False(dialog.IsOpen);
        Assert.NotNull(conversations.Observe(running));

        dialog.Open();
        await dialog.Loading;
        await dialog.EraseCommand.ExecuteAsync(null);
        await dialog.Running;

        Assert.Equal(EraseStage.Done, dialog.Stage);
        Assert.True((await ExitScenario.StoredAsync(app, running)).IsFinished);
        Assert.Equal(BackupReason.AfterErase, Assert.Single(app.Services.GetRequiredService<IBackupFiles>().ListBackups()).Reason);

        // New work is accepted again.
        await SummaryNetworkScenario.AskAsync(app, conversations, null, app.Workbench.CurrentWorkspace!.Id, "之后的问题");
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_nothing_left_in_backups_it_still_rewrites_and_says_no_backup_is_deleted()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("火车");
        await BackupRestoreUiTests.OpenStorageAsync(app, window);

        ClickErase(window);
        var dialog = app.Root.Erase;
        await dialog.Loading;

        Assert.Empty(dialog.Copies);
        Assert.Equal(UiText.EraseStepDelete(0, 0), dialog.DeleteStep);
        await dialog.EraseCommand.ExecuteAsync(null);
        await dialog.Running;
        Assert.Equal(EraseStage.Done, dialog.Stage);
        Assert.Equal(UiText.EraseDone(0), dialog.ResultText);
        window.Close();
    }

    [AvaloniaFact]
    public void A_delete_that_makes_a_backup_says_the_backup_keeps_the_content_and_where_to_erase_it()
    {
        Assert.EndsWith(UiText.BackupKeepsDeletedContent, UiText.ConversationDeleteContents(2, 1, 0), StringComparison.Ordinal);
        Assert.EndsWith(UiText.BackupKeepsDeletedContent, UiText.ConversationDeleteContents(1, 0, 0, attachments: 1), StringComparison.Ordinal);
        Assert.EndsWith(UiText.BackupKeepsDeletedContent, UiText.DeleteWorkspaceContents(3, 1), StringComparison.Ordinal);

        // A plain delete makes no backup, so there is nothing to say about one.
        Assert.DoesNotContain(UiText.BackupKeepsDeletedContent, UiText.ConversationDeleteContents(1, 0, 0), StringComparison.Ordinal);
    }

    /// <summary>彻底清除已删除的内容… is at the foot of the storage page: scrolled into view first, as the user does.</summary>
    internal static void ClickErase(Window window)
    {
        var button = Find<Button>(window, "EraseDeletedButton");
        button.BringIntoView();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        // Focus on press brings the button fully into view; done first, so it does not move under the pointer.
        button.Focus();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        UiInput.Click(window, button);
    }

    /// <summary>Whether any file under the data folder holds the marker, as UTF-8 bytes.</summary>
    internal static bool MarkerInDataFolder(DesktopHarness app, string marker = Marker)
    {
        var needle = Encoding.UTF8.GetBytes(marker);
        return Directory.EnumerateFiles(app.Paths.DataDirectory, "*", SearchOption.AllDirectories)
            .Where(HoldsContent)
            .Any(file => ReadWhileOpen(file).AsSpan().IndexOf(needle) >= 0);
    }

    /// <summary>
    /// Every file but the write-ahead log's shared-memory index ("-shm"). It holds only page numbers and checksums, never
    /// row content, and the open database keeps it locked: .NET's own file lock on macOS then refuses to open it, sharing
    /// or not (the dispatcher's merge run, 2026-11-30).
    /// </summary>
    internal static bool HoldsContent(string file) => !file.EndsWith("-shm", StringComparison.Ordinal);

    /// <summary>
    /// A file the app may hold open or be writing just then. It is opened with full sharing, which Windows requires while
    /// the database holds it (File.ReadAllBytes asks the writer to give up its write access); a busy one is tried again
    /// for a moment.
    /// </summary>
    internal static byte[] ReadWhileOpen(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            }
            catch (IOException) when (attempt < 20 && File.Exists(file))
            {
                Thread.Sleep(50);
            }
        }
    }
}
