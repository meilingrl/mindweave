using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Import;
using Mindweave.Application.Languages;
using Mindweave.Application.Share;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Share;
using static Mindweave.Desktop.Tests.UiTree;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Importing a manual backup through the import dialog (docs/design/sharing-backup.md §5), with the real services: the same
/// "Import…" and drop as a share, per workspace what will happen, and after it what was done.
/// </summary>
[Collection(Text.LanguageTests.Name)] // One test reads the dialog in both languages.
public sealed class ManualBackupImportUiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-backup-import-ui", Guid.NewGuid().ToString("N"));

    public ManualBackupImportUiTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [AvaloniaFact]
    public async Task Import_takes_a_backup_shows_each_workspace_and_then_names_what_was_done()
    {
        var package = Path.Combine(_dir, "Mindweave.mwbackup");
        Workspace first, second;
        await using (var there = DesktopHarness.Create())
        {
            there.ShowWindow(1100, 720);
            (first, second) = await ManualBackupScenario.SeedAsync(there);
            await ManualBackupScenario.SaveAsync(there, package);
        }

        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("Here");
        var import = app.Root.Import;
        Assert.True(import.Takes([package]));
        app.Shell.NextSharedFile = () => package;
        import.Pick();
        await import.Opening;
        window.UpdateLayout();

        Assert.True(import.IsOpen);
        Assert.True(import.IsBackup);
        Assert.Equal(UiText.ImportBackupTitle, import.Title);
        Assert.Null(import.Problem);
        Assert.False(import.ShowsTargets);
        Assert.False(Find<StackPanel>(window, "ImportTargets").IsVisible);
        Assert.True(import.ImportCommand.CanExecute(null));
        Assert.Equal(
            new[] { (UiText.ImportBackupWorkspace(first.Name.Value, true), UiText.ImportNew(1)), (UiText.ImportBackupWorkspace(second.Name.Value, true), UiText.ImportNew(1)) }.Order(),
            import.BackupWorkspaces.Select(w => (w.Heading, Assert.Single(w.Lines))).Order());

        await import.ImportCommand.ExecuteAsync(null);
        window.UpdateLayout();

        Assert.True(import.IsDone);
        Assert.True(import.IsOpen);
        Assert.Equal(UiText.ImportBackupDoneHeading, import.CountsHeading);
        Assert.Equal(UiText.ShareClose, import.CloseText);
        Assert.False(import.ImportCommand.CanExecute(null));
        Assert.Contains(import.BackupWorkspaces, w => w.Heading == UiText.ImportBackupWorkspace(first.Name.Value, true) && w.Lines.SequenceEqual([UiText.ImportBackupDoneNew(1)]));
        Assert.Contains(app.Workbench.Workspaces, w => w.Id == first.Id);
        Assert.Contains(app.Workbench.Workspaces, w => w.Id == second.Id);

        // The same backup again: everything is here.
        import.CloseCommand.Execute(null);
        await import.OpenAsync(package);
        Assert.True(import.IsAllHere);
        Assert.Equal(UiText.ImportBackupAllHere, import.AllHereText);
        Assert.False(import.ImportCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task A_conversation_asked_in_on_both_sides_is_said_to_be_joined_by_time()
    {
        var start = Path.Combine(_dir, "start.mwbackup");
        var later = Path.Combine(_dir, "later.mwbackup");
        await using var there = DesktopHarness.Create();
        there.ShowWindow(1100, 720);
        var (first, _) = await ManualBackupScenario.SeedAsync(there);
        await ManualBackupScenario.SaveAsync(there, start);

        await using var app = DesktopHarness.Create();
        app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("Here");
        await app.ConfigureModelAsync();
        await ImportAsync(app, start);
        var conversation = (await app.Services.GetRequiredService<IConversations>().ListAsync(first.Id, CancellationToken.None)).Single().Conversation.Id;
        await ManualBackupScenario.AskAsync(there, conversation, "Asked there?");
        await ManualBackupScenario.AskAsync(app, conversation, "Asked here?");
        await ManualBackupScenario.SaveAsync(there, later);

        var import = app.Root.Import;
        await import.OpenAsync(later);

        var workspace = import.BackupWorkspaces.Single(w => w.Heading == UiText.ImportBackupWorkspace(first.Name.Value, false));
        Assert.Contains(UiText.ImportBackupJoined(1), workspace.Lines);
        await import.ImportCommand.ExecuteAsync(null);
        Assert.Contains(UiText.ImportBackupDoneJoined(1), import.BackupWorkspaces.SelectMany(w => w.Lines));
        var messages = await app.Services.GetRequiredService<Application.Storage.IConversationStore>().GetMessagesAsync(conversation, CancellationToken.None);
        Assert.Equal(["A question in the first workspace?", "Asked there?", "Asked here?"], messages.Where(m => m.Role == MessageRole.User).Select(m => m.Text));
    }

    [AvaloniaFact]
    public async Task While_an_answer_is_written_where_the_backup_adds_it_asks_to_finish_it_first()
    {
        var start = Path.Combine(_dir, "start.mwbackup");
        var later = Path.Combine(_dir, "later.mwbackup");
        await using var there = DesktopHarness.Create();
        there.ShowWindow(1100, 720);
        var (first, _) = await ManualBackupScenario.SeedAsync(there);
        await ManualBackupScenario.SaveAsync(there, start);
        await using var app = DesktopHarness.Create();
        app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("Here");
        await app.ConfigureModelAsync();
        await ImportAsync(app, start);
        var conversation = (await app.Services.GetRequiredService<IConversations>().ListAsync(first.Id, CancellationToken.None)).Single().Conversation.Id;
        await ManualBackupScenario.AskAsync(there, conversation, "Asked there?");
        await ManualBackupScenario.SaveAsync(there, later);
        var held = app.Client.Hold("Being written");
        await app.Services.GetRequiredService<IConversations>().AskAsync(conversation, "Asked here?", CancellationToken.None);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(10));

        var import = app.Root.Import;
        await import.OpenAsync(later);

        Assert.Equal(UiText.ImportBackupRunning, import.Problem);
        Assert.False(import.ImportCommand.CanExecute(null));
        held.Release.SetResult();
    }

    /// <summary>
    /// Scenario 13 (V6), from the Windows test of 0.9.13: a share of two conversations imported into a new workspace, then
    /// the backup of the workspace they were shared from. The dialog says they become the user's own, names the workspace
    /// that holds them, counts them nowhere else, and says the backup's new workspace will be empty; after the import it
    /// says so again. Light screenshots of both, for looking at (MINDWEAVE_SCREENSHOT_DIR).
    /// </summary>
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese, "“Windows check”，新工作区",
        "2 个来自分享文件的会话是你自己的，导入后不再只读", "2 个会话已在工作区“Euler”中，留在原处", "新工作区导入后是空的",
        "2 个来自分享文件的会话已是你自己的，不再只读", "2 个会话留在了工作区“Euler”中", "新工作区是空的")]
    [InlineData(UiLanguage.English, "“Windows check”, a new workspace",
        "2 conversations from a shared file are your own and will no longer be read-only", "2 conversations are already in the workspace “Euler” and will stay there", "The new workspace will be empty",
        "2 conversations from a shared file are now your own and no longer read-only", "2 conversations stayed in the workspace “Euler”", "The new workspace is empty")]
    public async Task A_backup_after_its_own_share_says_where_its_conversations_are_and_that_its_workspace_is_empty(
        UiLanguage language, string heading, string own, string elsewhere, string empty, string ownDone, string elsewhereDone, string emptyDone)
    {
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            var share = Path.Combine(_dir, "share.html");
            var package = Path.Combine(_dir, "backup.mwbackup");
            await using (var there = DesktopHarness.Create())
            {
                there.ShowWindow(1100, 720);
                var workspace = await there.StartWithWorkspaceAsync("Windows check");
                await there.ConfigureModelAsync();
                await ManualBackupScenario.StartAsync(there, workspace.Id, "Why is Euler's identity beautiful?");
                await ManualBackupScenario.StartAsync(there, workspace.Id, "How is it used in circuits?");
                var source = await there.Services.GetRequiredService<IShares>().ReadAsync(workspace.Id, CancellationToken.None);
                var document = await there.Services.GetRequiredService<IShareContents>().BuildAsync("Euler", workspace.Id, source, ShareSelection.All(source.Parents), SharedParts.Day, "0.9.13", CancellationToken.None);
                await File.WriteAllBytesAsync(share, SharePage.Encode(document, there.Services.GetRequiredService<IShareMarkdown>()), CancellationToken.None);
                await ManualBackupScenario.SaveAsync(there, package);
            }

            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("Import check");
            var import = app.Root.Import;
            await import.OpenAsync(share);
            import.Targets.Single(t => t.Workspace is null).IsChosen = true;
            await import.ImportCommand.ExecuteAsync(null);
            Assert.False(import.IsOpen);

            await import.OpenAsync(package);
            window.UpdateLayout();
            Screenshots.Capture(window, $"backup-after-share-1-before-light-{(language == UiLanguage.English ? "en" : "zh")}");
            var group = Assert.Single(import.BackupWorkspaces);
            Assert.Equal(heading, group.Heading);
            Assert.Equal([own, elsewhere, empty], group.Lines);

            await import.ImportCommand.ExecuteAsync(null);

            // The received conversation open behind the dialog is the user's own now: its input asks in it.
            var page = Assert.IsType<Mindweave.Desktop.ViewModels.Conversations.ConversationViewModel>(app.Workbench.CurrentPage);
            await UiWait.UntilAsync(() => !page.IsReceived && page.Composer.Placeholder == UiText.AskPlaceholder);
            window.UpdateLayout();
            Screenshots.Capture(window, $"backup-after-share-2-after-light-{(language == UiLanguage.English ? "en" : "zh")}");
            group = Assert.Single(import.BackupWorkspaces);
            Assert.Equal(heading, group.Heading);
            Assert.Equal([ownDone, elsewhereDone, emptyDone], group.Lines);
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    [AvaloniaFact]
    public async Task A_file_that_is_no_backup_is_refused_and_says_why()
    {
        await using var app = DesktopHarness.Create();
        app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("Here");
        var path = Path.Combine(_dir, "broken.mwbackup");
        await File.WriteAllTextAsync(path, "not a package");

        var import = app.Root.Import;
        await import.OpenAsync(path);

        Assert.True(import.IsOpen);
        Assert.Equal(UiText.ImportBackupRefused(ImportRefusal.NotAShare), import.Problem);
        Assert.False(import.ShowsChoice);
        Assert.Empty(import.BackupWorkspaces);
    }

    internal static async Task ImportAsync(DesktopHarness app, string path)
    {
        await app.Root.Import.OpenAsync(path);
        await app.Root.Import.ImportCommand.ExecuteAsync(null);
        Assert.True(app.Root.Import.IsDone);
        app.Root.Import.CloseCommand.Execute(null);
    }
}
