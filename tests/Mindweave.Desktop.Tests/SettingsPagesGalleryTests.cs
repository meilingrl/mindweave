using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Languages;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// 诊断 and 数据与存储 as whole pages, for judging their layout together (owner, 2026-11-30; MINDWEAVE_SCREENSHOT_DIR, run with
/// <c>--filter FullyQualifiedName~SettingsPagesGallery</c>): pages-1 诊断 (requests, log folder, package, nothing else),
/// pages-2 数据与存储 (location, backups, and the one card from least to most).
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class SettingsPagesGalleryTests
{
    [AvaloniaTheory]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    public async Task Both_pages_as_they_look(string theme, UiLanguage language)
    {
        var shots = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(shots), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 1180, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            await BackupRestoreUiTests.SeedAsync(app);

            app.Workbench.Navigate(new Navigation.NavigationRequest(Navigation.MainSection.Settings));
            Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage).ShowDiagnosticsCommand.Execute(null);
            await Assert.IsType<DiagnosticsViewModel>(app.Workbench.CurrentPage).Loaded;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"pages-1-diagnostics-{look}");

            app.Workbench.GoBack();
            var storage = await BackupRestoreUiTests.OpenStorageAsync(app, window);
            storage.Refresh();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Screenshots.Capture(window, $"pages-2-storage-{look}");
            window.Close();
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }
}
