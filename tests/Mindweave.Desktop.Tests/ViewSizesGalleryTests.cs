using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Zoom and text size as they look (requirements §10.12), for the owner: a conversation at text sizes 12, 14, 18 and 24,
/// the window at 80, 150 and 200 percent with the percentage shown, and 设置 › 外观.
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class ViewSizesGalleryTests
{
    private const string EnglishAnswer = "## Why steam came first\n\nSteam engines were **reliable and well understood** by the 1820s, so railways began with them.\n\n- Coal was cheap near the first lines.\n- Boilers could be built by existing workshops.\n\n| Year | Line |\n|---|---|\n| 1825 | Stockton–Darlington |\n| 1830 | Liverpool–Manchester |\n\n```\nspeed = distance / time\n```";

    private const string ChineseAnswer = "## 为什么先有蒸汽机车\n\n到 19 世纪 20 年代，蒸汽机已经**可靠而且为人熟知**，所以铁路从它开始。\n\n- 最早的线路附近煤很便宜。\n- 现有的工场就能造锅炉。\n\n| 年份 | 线路 |\n|---|---|\n| 1825 | 斯托克顿—达灵顿 |\n| 1830 | 利物浦—曼彻斯特 |\n\n```\nspeed = distance / time\n```";

    private static RawInputModifiers Command => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    [AvaloniaTheory]
    [InlineData(UiLanguage.English)]
    [InlineData(UiLanguage.Chinese)]
    public async Task Zoom_and_text_size_as_they_look(UiLanguage language)
    {
        var shots = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(shots), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        var english = language == UiLanguage.English;
        var tag = english ? "en" : "zh";
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720, ThemeVariant.Light);
            await app.StartWithWorkspaceAsync(english ? "Trains" : "火车");
            await app.ConfigureModelAsync();
            app.Client.Reply(english ? EnglishAnswer : ChineseAnswer);
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = english ? "Why did railways start with steam?" : "铁路为什么从蒸汽机车开始？";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].CanBranch);
            await UiWait.UntilAsync(() => Answers(window).Any(a => a.IsRendered));
            page.Composer.Text = english ? "And electric trains?" : "那电力机车呢？";
            var textSize = app.Services.GetService(typeof(Services.TextSize)) as Services.TextSize;

            foreach (var pixels in new[] { 12, 14, 18, 24 })
            {
                textSize!.Pixels = pixels;
                window.UpdateLayout();
                Screenshots.Capture(window, $"sizes-text-{pixels}px-{tag}");
            }

            textSize!.Pixels = 14;
            foreach (var (percent, width, height) in new[] { (80, 1100.0, 720.0), (150, 1100.0, 720.0), (200, 1440.0, 900.0) })
            {
                app.Root.Zoom.Reset();
                window.Width = width;
                window.Height = height;
                while (app.Root.Zoom.Percent < percent)
                {
                    window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");
                }

                while (app.Root.Zoom.Percent > percent)
                {
                    window.KeyPress(Key.OemMinus, Command, PhysicalKey.Minus, "-");
                }

                window.UpdateLayout();
                Screenshots.Capture(window, $"sizes-zoom-{percent}-{tag}");
            }

            app.Root.Zoom.Reset();
            window.Width = 1100;
            window.Height = 720;
            await Task.Delay(TimeSpan.FromSeconds(1.7)); // The percentage goes after a second and a half.
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
            var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            await settings.Loaded;
            window.UpdateLayout();
            Screenshots.Capture(window, $"sizes-settings-{tag}");
            settings.Sizes.ZoomInCommand.Execute(null);
            for (var i = 0; i < 5; i++)
            {
                settings.Sizes.TextLargerCommand.Execute(null);
            }

            window.UpdateLayout();
            Screenshots.Capture(window, $"sizes-settings-110-20px-{tag}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
            Services.Zoom.Apply(Application.Preferences.ZoomLevel.Default);
            Services.TextSize.Apply(Application.Preferences.TextSizeLevel.Default);
        }
    }
}
