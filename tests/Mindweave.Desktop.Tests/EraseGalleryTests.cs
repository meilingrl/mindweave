using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Startup;
using Mindweave.Core.Branches;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Infrastructure.Sqlite;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Erasing deleted content for good (requirements §10.8), for looking at (MINDWEAVE_SCREENSHOT_DIR, run with
/// <c>--filter FullyQualifiedName~EraseGallery</c>): erase-1 the delete confirmation's new line, erase-2 the card in
/// 数据与存储, erase-3 the dialog with a running answer, erase-4 too little space, erase-5 done, erase-6 数据与存储 afterwards, with the backup badged 清除时.
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class EraseGalleryTests
{
    [AvaloniaTheory]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    public async Task Erasing_as_it_looks(string theme, UiLanguage language)
    {
        var shots = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(shots), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            var variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            var english = language == UiLanguage.English;
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720, variant);

            // A conversation with a branch: its delete makes a backup, and the confirmation says where to erase it.
            var root = await app.StartWithConversationAsync(waitForTitle: false);
            await root.CreateBranchAsync(new BranchSelection(root.Messages[1].Id, 0, english ? "steam" : "蒸汽", "{\"v\":1}", 1, "test-profile"));
            var child = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await child.Loaded;
            app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(root.Id)));
            root = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await root.Loaded;
            await root.Lifecycle.DeleteCommand.ExecuteAsync(null);
            var deletion = app.Root.ConversationDeletion;
            await deletion.Loading;
            window.UpdateLayout();
            Screenshots.Capture(window, $"erase-1-delete-confirm-{look}");
            await deletion.DeleteCommand.ExecuteAsync(null);

            // Data a restore replaced, with a conversation no longer in the current data.
            var database = app.Services.GetRequiredService<SqliteDatabase>();
            await app.Services.GetRequiredService<Application.Conversations.ConversationService>()
                .StartAsync(app.Workbench.CurrentWorkspace!.Id, english ? "Later question" : "后来的问题", CancellationToken.None);
            await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Count == 1);
            var copy = await database.BackupAsync(BackupReason.BeforeRestore, CancellationToken.None);
            File.Move(copy, $"{app.Paths.DatabasePath}.replaced-20261120T080000000Z");
            var later = app.ShellPage.Conversations.Items[0].Id;
            var laterScope = await app.Services.GetRequiredService<Application.Conversations.IConversationDeletion>().InspectAsync([later], CancellationToken.None);
            await app.Services.GetRequiredService<Application.Conversations.IConversationDeletion>().DeleteAsync(laterScope, CancellationToken.None);

            var storage = await BackupRestoreUiTests.OpenStorageAsync(app, window);
            storage.Refresh();
            window.UpdateLayout();
            Find<Button>(window, "EraseDeletedButton").BringIntoView();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"erase-2-storage-{look}");

            var running = await ExitScenario.RunningAnswerAsync(app);
            var dialog = app.Root.Erase;
            dialog.Open();
            await dialog.Loading;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"erase-3-dialog-{look}");
            dialog.CancelCommand.Execute(null);

            database.FreeSpaceForTests = _ => 96 * 1024;
            dialog.Open();
            await dialog.Loading;
            window.UpdateLayout();
            Assert.NotNull(dialog.SpaceProblem);
            Screenshots.Capture(window, $"erase-4-space-{look}");
            dialog.CancelCommand.Execute(null);
            database.FreeSpaceForTests = null;

            dialog.Open();
            await dialog.Loading;
            await dialog.EraseCommand.ExecuteAsync(null);
            await dialog.Running;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"erase-5-done-{look}");
            Assert.True((await ExitScenario.StoredAsync(app, running)).IsFinished);
            dialog.CancelCommand.Execute(null);
            storage.Refresh();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"erase-6-storage-after-{look}");
            window.Close();
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
