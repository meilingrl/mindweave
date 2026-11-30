using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Startup;
using Mindweave.Desktop.ViewModels;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Erasing all data (requirements v0.38 §10.8), for looking at (MINDWEAVE_SCREENSHOT_DIR, run with
/// <c>--filter FullyQualifiedName~EraseAllGallery</c>): reset-1 the card in 数据与存储 with both buttons, reset-2 the dialog,
/// reset-3 the name typed, reset-4 a locked key store, reset-5 first-launch setup afterwards.
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class EraseAllGalleryTests
{
    [AvaloniaTheory]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    public async Task Erasing_all_as_it_looks(string theme, UiLanguage language)
    {
        var shots = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(shots), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            var variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720, variant);
            await BackupRestoreUiTests.SeedAsync(app);

            var storage = await BackupRestoreUiTests.OpenStorageAsync(app, window);
            storage.Refresh();
            window.UpdateLayout();
            Find<Button>(window, "EraseAllButton").BringIntoView();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"reset-1-storage-{look}");

            var dialog = app.Root.EraseAll;
            dialog.Open();
            await dialog.Loading;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"reset-2-dialog-{look}");

            dialog.Typed = UiText.EraseAllName;
            window.UpdateLayout();
            Screenshots.Capture(window, $"reset-3-typed-{look}");

            app.Credentials.Unavailable = true;
            await dialog.EraseCommand.ExecuteAsync(null);
            await dialog.Running;
            window.UpdateLayout();
            Assert.Equal(UiText.EraseAllKeysLocked, dialog.Problem);
            Screenshots.Capture(window, $"reset-4-locked-{look}");
            app.Credentials.Unavailable = false;

            var oldRoot = app.Root;
            await dialog.EraseCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => !ReferenceEquals(app.Root, oldRoot));
            await app.Session.LastReset;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<OnboardingViewModel>(app.Root.Current);
            Assert.Empty(app.Services.GetRequiredService<IBackupFiles>().ListBackups());
            Screenshots.Capture(window, $"reset-5-first-launch-{look}");
            window.Close();
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
