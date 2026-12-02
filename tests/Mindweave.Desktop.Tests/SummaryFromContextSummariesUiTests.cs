using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Health check P5-1: a summary whose conversation was too long for the summary request is read partly from context
/// summaries, and the summary page says so in the shown version's line and in the history row.
/// </summary>
[Collection(Text.LanguageTests.Name)] // The gallery switches the language.
public class SummaryFromContextSummariesUiTests
{
    /// <summary>Four thousand characters: six such answers are past what a summary reads whole on default settings.</summary>
    private static readonly string LongAnswer = new('史', 4_000);

    [AvaloniaFact]
    public async Task A_summary_read_partly_from_context_summaries_says_so_on_its_page()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();

        var summary = await SummarizeLongConversationAsync(app, window);

        Assert.Contains(UiText.SummaryFromContextSummaries, summary.ShownLabel, StringComparison.Ordinal);
        Assert.Contains(UiText.SummaryFromContextSummaries, Assert.Single(summary.History).Coverage, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~SummaryFromContextSummariesUiTests.Gallery</c>):
    /// summary-from-context-summaries in each theme and language, the history opened.
    /// </summary>
    [AvaloniaTheory]
    [Trait("Category", "Gallery")]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    public async Task Gallery(string theme, UiLanguage language)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            await SummarizeLongConversationAsync(app, window);
            var history = window.GetVisualDescendants().OfType<SummaryView>().Single()
                .GetVisualDescendants().OfType<Avalonia.Controls.Expander>().Single(e => e.Name == "HistoryPanel");
            history.IsExpanded = true;
            window.UpdateLayout();
            Screenshots.Capture(window, $"summary-from-context-summaries-{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    private static async Task<SummaryViewModel> SummarizeLongConversationAsync(DesktopHarness app, Avalonia.Controls.Window window)
    {
        app.Client.Reply(LongAnswer);
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        for (var i = 1; i < 6; i++)
        {
            app.Client.Reply(LongAnswer);
            page.Composer.Text = $"问题 {i}";
            await page.Composer.SendCommand.ExecuteAsync(null);
            var count = (i + 1) * 2;
            await UiWait.UntilAsync(() => page.Messages.Count == count && page.Messages[^1].CanBranch);
        }

        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        window.UpdateLayout();
        return summary;
    }
}
