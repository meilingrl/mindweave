using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Startup;
using Mindweave.Desktop.ViewModels;
using Mindweave.Infrastructure.Languages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Erasing all data, a reset to first launch (requirements v0.38 §10.8, architecture §17.5, design
/// diagnostics-and-upkeep.md §2.4.1): 设置 › 数据与存储 › 清除全部数据. The dialog says what goes and what it does not reach,
/// offers a manual backup first, and goes ahead only once its name is typed. The keys go first, so a locked key store
/// changes nothing; then the session ends, the files go, and first-launch setup shows. The language stays.
/// </summary>
public class EraseAllUiTests
{
    private const string Marker = "ZQXV全部清除标记5512";

    [AvaloniaFact]
    public async Task Erasing_all_data_leaves_first_launch_setup_the_language_and_no_key()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        var workspace = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        Assert.NotEmpty(app.Credentials.Items);
        var conversations = app.Services.GetRequiredService<ConversationService>();
        await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace.Id, $"{Marker} 第一问");
        var backup = await app.Services.GetRequiredService<IDatabaseBackup>().BackupAsync(BackupReason.BeforeConversationDelete, CancellationToken.None);
        File.Copy(backup, app.Paths.DatabasePath + ".replaced-20261120T080000000Z");
        Directory.CreateDirectory(Path.Combine(app.Paths.DataDirectory, "mcp", "server-1"));
        await File.WriteAllTextAsync(Path.Combine(app.Paths.DataDirectory, "mcp", "server-1", "state.json"), Marker, CancellationToken.None);
        Assert.True(await new FileLanguageChoice(app.Paths.DataDirectory).WriteAsync(CurrentLanguage.Value));
        var language = await File.ReadAllTextAsync(Path.Combine(app.Paths.DataDirectory, FileLanguageChoice.FileName), CancellationToken.None);
        Assert.True(EraseUiTests.MarkerInDataFolder(app, Marker), "The marker is in the data before the reset, or the test proves nothing.");
        var oldRoot = app.Root;

        await BackupRestoreUiTests.OpenStorageAsync(app, window);
        ClickEraseAll(window);
        var dialog = app.Root.EraseAll;
        Assert.True(dialog.IsOpen);
        await dialog.Loading;
        window.UpdateLayout();
        Assert.True(Find<Control>(window, "EraseAllDialog").IsEffectivelyVisible);
        Assert.Equal(1, dialog.Plan!.Keys);
        Assert.Equal(2, dialog.Plan.Contents.Backups);
        Assert.Contains(UiText.EraseAllKeys(1), dialog.Goes);
        Assert.Equal(UiText.EraseAllNotReached(scriptKeepsCopies: false), Find<TextBlock>(window, "EraseAllNotReached").Text);
        var cancel = Find<Button>(window, "EraseAllCancel");
        Assert.True(cancel.IsDefault && cancel.IsCancel);
        Dispatcher.UIThread.RunJobs();
        Assert.True(cancel.IsFocused);

        // The name must be typed first.
        Assert.False(dialog.EraseCommand.CanExecute(null));
        dialog.Typed = "清除";
        Assert.False(dialog.EraseCommand.CanExecute(null));
        dialog.Typed = UiText.EraseAllName;
        Assert.True(dialog.EraseCommand.CanExecute(null));

        UiInput.Click(window, Find<Button>(window, "EraseAllConfirm"));
        await UiWait.UntilAsync(() => !ReferenceEquals(app.Root, oldRoot));
        await app.Session.LastReset;
        window.UpdateLayout();

        // When a file could not be moved aside, the data opens as before and the shell says which file (0.6.65, Windows).
        Assert.True(app.Root.Current is OnboardingViewModel, app.Root.Current is ShellViewModel shell ? $"The data opened as before: {shell.RestoreNotice}" : app.Root.Current?.GetType().Name);
        Assert.Empty(app.Credentials.Items);
        Assert.False(EraseUiTests.MarkerInDataFolder(app, Marker));
        Assert.Empty(Directory.GetDirectories(app.Paths.DataDirectory, "erasing-*"));
        Assert.Empty(Directory.GetFiles(app.Paths.DataDirectory, "mindweave.db.replaced-*"));
        Assert.False(Directory.Exists(Path.Combine(app.Paths.DataDirectory, "mcp")));
        Assert.Empty(app.Services.GetRequiredService<IBackupFiles>().ListBackups());
        Assert.Equal(language, await File.ReadAllTextAsync(Path.Combine(app.Paths.DataDirectory, FileLanguageChoice.FileName), CancellationToken.None));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_locked_key_store_changes_nothing_and_says_to_unlock_it()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        var seed = await BackupRestoreUiTests.SeedAsync(app);
        var oldRoot = app.Root;
        var dialog = app.Root.EraseAll;
        dialog.Open();
        await dialog.Loading;
        app.Credentials.Unavailable = true;
        dialog.Typed = UiText.EraseAllName;

        await dialog.EraseCommand.ExecuteAsync(null);
        await dialog.Running;

        Assert.Same(oldRoot, app.Root);
        Assert.True(dialog.IsOpen);
        Assert.Equal(UiText.EraseAllKeysLocked, dialog.Problem);
        Assert.Equal(ExitStage.Idle, app.Root.Exit.Stage);
        Assert.Equal([seed.Backup.Path], app.Services.GetRequiredService<IBackupFiles>().ListBackups().Select(b => b.Path));
        Assert.True(File.Exists(app.Paths.DatabasePath));

        // Work goes on as before.
        app.Credentials.Unavailable = false;
        dialog.CancelCommand.Execute(null);
        await SummaryNetworkScenario.AskAsync(app, app.Services.GetRequiredService<ConversationService>(), null, seed.Workspace, "之后的问题");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_running_answer_is_asked_about_in_the_resets_words_and_cancelling_changes_nothing()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var running = await ExitScenario.RunningAnswerAsync(app);
        var oldRoot = app.Root;
        var dialog = app.Root.EraseAll;
        dialog.Open();
        await dialog.Loading;
        dialog.Typed = UiText.EraseAllName;

        dialog.EraseCommand.Execute(null);
        await UiWait.UntilAsync(() => app.Root.Exit.IsTaskPromptOpen);
        Assert.Equal(UiText.EraseAllTaskTitle, app.Root.Exit.TaskTitle);
        Assert.Equal(UiText.EraseAllTaskConfirm, app.Root.Exit.TaskConfirm);
        Assert.Equal(UiText.EraseAllWithUnfinished(1, 0), app.Root.Exit.TaskMessage);
        app.Root.Exit.KeepRunningCommand.Execute(null);
        await dialog.Running;

        Assert.Same(oldRoot, app.Root);
        Assert.Equal(ExitStage.Idle, app.Root.Exit.Stage);
        Assert.NotEmpty(app.Credentials.Items);
        Assert.NotNull(app.Services.GetRequiredService<ConversationService>().Observe(running));
        Assert.Equal(UiText.ExitTitle, app.Root.Exit.TaskTitle);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Saving_a_manual_backup_first_opens_its_dialog_over_this_one()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("火车");
        var dialog = app.Root.EraseAll;
        dialog.Open();
        await dialog.Loading;
        window.UpdateLayout();

        UiInput.Click(window, Find<Button>(window, "EraseAllSaveBackupFirst"));

        Assert.True(app.Root.ManualBackup.IsOpen);
        Assert.True(dialog.IsOpen);
        window.Close();
    }

    /// <summary>
    /// A build for others presents itself only as Mindweave (release item 6): the notice names the copies the daily build's
    /// script keeps only in a build that script stamped; every other build's notice has no such clause.
    /// </summary>
    [AvaloniaFact]
    public async Task Only_a_build_the_daily_script_stamped_names_its_copies()
    {
        Assert.False(NamesDailyBuild(await NoticeAsync(null)));
        Assert.True(NamesDailyBuild(await NoticeAsync(s => s.AddSingleton(new EraseAllOptions { ScriptKeepsCopies = true }))));
    }

    private static bool NamesDailyBuild(string notice) =>
        notice.Contains("daily build", StringComparison.Ordinal) || notice.Contains("日常构建", StringComparison.Ordinal);

    private static async Task<string> NoticeAsync(Action<IServiceCollection>? overrides)
    {
        await using var app = DesktopHarness.Create(overrides);
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("火车");
        var dialog = app.Root.EraseAll;
        dialog.Open();
        await dialog.Loading;
        window.UpdateLayout();
        var notice = Find<TextBlock>(window, "EraseAllNotReached").Text ?? "";
        window.Close();
        return notice;
    }

    [AvaloniaFact]
    public async Task Data_and_storage_holds_one_card_from_least_to_most_and_no_second_log_folder()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("铁路史");
        await BackupRestoreUiTests.OpenStorageAsync(app, window);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<Views.Pages.StorageDetailsView>().Single();

        // Owner, 2026-11-30: everything that keeps or removes data and keys is here, in one card ordered from least to most;
        // the log folder is 诊断's alone.
        Assert.Equal(
            [UiText.LocationSection, UiText.BackupsLabel, UiText.EraseSection],
            view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("section-heading")).Select(t => t.Text));
        Assert.Equal(Bilingual.T("Erase data and keys", "清除数据与密钥"), UiText.EraseSection);
        var order = new[] { "EraseDeletedButton", "RemoveAllKeys", "EraseAllButton" }
            .Select(name => Avalonia.VisualExtensions.TranslatePoint(Find<Button>(window, name), new Avalonia.Point(0, 0), view)!.Value.Y)
            .ToArray();
        Assert.Equal(order.Order(), order);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name is "OpenLogFolder" or "LogFolder");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Remove_all_keys_sits_in_data_and_storage_asks_once_then_removes_every_key()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 1000);
        await app.StartWithWorkspaceAsync("铁路史");
        await app.ConfigureModelAsync();
        await app.Services.GetRequiredService<Application.Preferences.IWebSearchSettings>().SetKeyAsync("tvly-search-key", CancellationToken.None);
        app.Credentials.Items["c/left-behind"] = "sk-old";
        var storage = await BackupRestoreUiTests.OpenStorageAsync(app, window);
        window.UpdateLayout();
        var button = Find<Button>(window, "RemoveAllKeys");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal(UiText.RemoveAllKeysIntro, Find<TextBlock>(window, "RemoveAllKeysIntro").Text);

        storage.RemoveAllKeysCommand.Execute(null);
        window.UpdateLayout();
        Assert.True(storage.IsConfirmingKeysRemoval);
        Assert.False(button.IsVisible);
        Assert.True(Find<Border>(window, "RemoveAllKeysConfirm").IsVisible);
        storage.CancelRemoveAllKeysCommand.Execute(null);
        Assert.False(storage.IsConfirmingKeysRemoval);
        Assert.Equal(3, app.Credentials.Items.Count);

        app.Credentials.Unavailable = true;
        storage.RemoveAllKeysCommand.Execute(null);
        await storage.ConfirmRemoveAllKeysCommand.ExecuteAsync(null);
        Assert.True(storage.KeysStatusIsError);
        Assert.StartsWith(UiText.AllKeysRemoveFailed("x")[..12], storage.KeysStatus, StringComparison.Ordinal);
        app.Credentials.Unavailable = false;
        Assert.Equal(3, app.Credentials.Items.Count);

        storage.RemoveAllKeysCommand.Execute(null);
        await storage.ConfirmRemoveAllKeysCommand.ExecuteAsync(null);

        Assert.Empty(app.Credentials.Items);
        Assert.False(storage.KeysStatusIsError);
        Assert.Equal(UiText.AllKeysRemoved(3, 0), storage.KeysStatus);
        Assert.True(button.IsVisible);
        Assert.Null(await app.Services.GetRequiredService<Application.Models.ModelSettingsService>().GetActiveSnapshotAsync(CancellationToken.None));

        // Back on 设置, web search reads as without a key at once (found on Windows, 2026-11-30: it said Set until a restart).
        app.Workbench.GoBack();
        var settings = Assert.IsType<ViewModels.Pages.SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Tools!.Web!.Loaded;
        Assert.False(settings.Tools.Web.HasKey);
        window.Close();
    }

    /// <summary>清除全部数据… is at the foot of the storage page: scrolled into view and focused first, as the user does.</summary>
    internal static void ClickEraseAll(Window window)
    {
        var button = Find<Button>(window, "EraseAllButton");
        button.BringIntoView();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        button.Focus();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        UiInput.Click(window, button);
    }
}
