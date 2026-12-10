using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Markdig.Syntax;
using Mindweave.Desktop.Charts;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;

namespace Mindweave.Desktop.Tests;

/// <summary>Mermaid blocks in answers are drawn by the app (requirements §10.4.7, docs/design/charts.md).</summary>
public class ChartRenderingTests
{
    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    private static string Fence(string mermaid) => $"```mermaid\n{mermaid}\n```";

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task Every_kind_is_drawn_in_the_answer(string theme)
    {
        var answer = "下面是几张图。\n\n" + string.Join("\n\n说明文字。\n\n", ChartSamples.All.Select(s => Fence(s.Text))) + "\n\n最后一段照常显示。";
        await using var app = DesktopHarness.Create();
        var window = await OpenAnswerAsync(app, answer, theme);

        var charts = window.GetVisualDescendants().OfType<ChartView>().ToList();
        Assert.Equal(ChartSamples.All.Count, charts.Count);
        Assert.All(charts, c => Assert.True(c.ShowsChart, c.Source));
        Assert.All(charts, c => Assert.NotNull(c.Canvas.Scene));
        var text = string.Concat(SourceAnchors.Blocks(AnswerOf(window).Renderer).Select(b => b.LayoutText));
        Assert.DoesNotContain("flowchart", text, StringComparison.Ordinal);
        Assert.Contains("最后一段照常显示。", text, StringComparison.Ordinal);

        for (var i = 0; i < charts.Count; i++)
        {
            ScrollTo(window, charts[i]);
            Screenshots.Capture(window, charts[i], $"charts-{theme.ToLowerInvariant()}-{ChartSamples.All[i].Name}");
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_block_that_cannot_be_drawn_shows_its_text_and_says_why()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAnswerAsync(app, "开头。\n\n" + Fence("graph TD\nA --> B\nA -->") + "\n\n" + Fence("gantt\ntitle 计划") + "\n\n结尾。");

        var charts = window.GetVisualDescendants().OfType<ChartView>().ToList();
        Assert.Equal(2, charts.Count);
        Assert.All(charts, c => Assert.True(c.IsFallback));
        var notes = charts.Select(c => c.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ChartNote").Text).ToList();
        Assert.Equal(UiText.ChartNotDrawn(ChartProblem.Syntax, 3, null), notes[0]);
        Assert.Equal(UiText.ChartNotDrawn(ChartProblem.Kind, 0, "gantt"), notes[1]);
        var text = string.Concat(SourceAnchors.Blocks(AnswerOf(window).Renderer).Select(b => b.LayoutText));
        Assert.Contains("A -->", text, StringComparison.Ordinal);
        Assert.Contains("title 计划", text, StringComparison.Ordinal);
        Assert.Contains("结尾。", text, StringComparison.Ordinal);
        ScrollTo(window, charts[0]);
        Screenshots.Capture(window, charts[0], "charts-light-not-drawn");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Show_text_switches_to_the_mermaid_text_and_back()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAnswerAsync(app, Fence(ChartSamples.Pie));
        var chart = window.GetVisualDescendants().OfType<ChartView>().Single();
        var toggle = chart.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ChartToggle");

        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();

        Assert.False(chart.ShowsChart);
        var shown = string.Concat(SourceAnchors.Blocks(AnswerOf(window).Renderer).Select(b => b.LayoutText));
        Assert.Contains("\"通勤\" : 1.5", shown, StringComparison.Ordinal);
        Screenshots.Capture(window, chart, "charts-light-show-text");

        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        Assert.True(chart.ShowsChart);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Copy_puts_the_text_on_the_clipboard_and_the_picture_is_drawn_at_twice_the_size()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAnswerAsync(app, Fence(ChartSamples.Flowchart));
        var chart = window.GetVisualDescendants().OfType<ChartView>().Single();

        using var bitmap = chart.Canvas.ToBitmap();
        Assert.NotNull(bitmap);
        Assert.Equal((int)Math.Ceiling(chart.Canvas.Scene!.Size.Width * ChartCanvas.ImageScale), bitmap.PixelSize.Width);

        chart.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ChartCopy")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var clipboard = TopLevel.GetTopLevel(window)!.Clipboard!;
        await UiWait.UntilAsync(() => chart.ShowsCopied);
        Assert.Equal(chart.Source, await clipboard.TryGetTextAsync());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Switching_the_theme_keeps_the_drawing_and_takes_the_new_colours()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAnswerAsync(app, Fence(ChartSamples.Mindmap));
        var chart = window.GetVisualDescendants().OfType<ChartView>().Single();
        var scene = chart.Canvas.Scene;
        var light = Avalonia.Application.Current!.FindResource(ThemeVariant.Light, "ChartSeries0");

        window.RequestedThemeVariant = ThemeVariant.Dark;
        window.UpdateLayout();

        Assert.Same(scene, chart.Canvas.Scene);
        Assert.True(chart.Canvas.TryFindResource("ChartSeries0", chart.Canvas.ActualThemeVariant, out var dark));
        Assert.NotEqual(light?.ToString(), dark?.ToString());
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_larger_text_size_lays_the_chart_out_again_with_larger_text()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = await OpenAnswerAsync(app, Fence(ChartSamples.Flowchart));
            var chart = window.GetVisualDescendants().OfType<ChartView>().Single();
            var before = chart.Canvas.Scene!.Size;

            Mindweave.Desktop.Services.TextSize.Apply(18);
            window.UpdateLayout();

            Assert.Equal(18, chart.Canvas.BaseSize);
            Assert.True(chart.Canvas.Scene!.Size.Width > before.Width, $"{chart.Canvas.Scene.Size} after {before}");
            window.Close();
        }
        finally
        {
            Mindweave.Desktop.Services.TextSize.Apply(Mindweave.Application.Preferences.TextSizeLevel.Default);
        }
    }

    /// <summary>Requirements §10.4.7 rule 5, acceptance 11.9.10: relations, not pixels, so fonts may differ.</summary>
    [AvaloniaFact]
    public async Task A_chart_wider_than_the_answer_scrolls_sideways_inside_it_and_the_page_keeps_its_width()
    {
        await using var app = DesktopHarness.Create();
        var wide = "flowchart LR\n" + string.Join('\n', Enumerable.Range(1, 19).Select(i => $"    N{i}[第{i}步] --> N{i + 1}[第{i + 1}步]"));
        var window = await OpenAnswerAsync(app, "开头。\n\n" + Fence(wide) + "\n\n结尾。");
        var chart = window.GetVisualDescendants().OfType<ChartView>().Single();
        Assert.True(chart.ShowsChart);
        var scroll = chart.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "ChartScroll");
        var answer = AnswerOf(window);
        var page = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "Scroller");

        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"extent {scroll.Extent} in viewport {scroll.Viewport}");
        var right = scroll.TranslatePoint(new Point(scroll.Bounds.Width, 0), answer);
        Assert.NotNull(right);
        Assert.True(right.Value.X <= answer.Bounds.Width + 0.5, $"right edge {right.Value.X} in an answer {answer.Bounds.Width} wide");
        Assert.True(page.Extent.Width <= page.Viewport.Width + 0.5, $"page extent {page.Extent} in viewport {page.Viewport}");
        window.Close();
    }

    /// <summary>On the UI thread: the renderer is a control, and the first control made binds Avalonia's UI dispatcher to
    /// its thread. Made on a test thread, every later headless test in the process failed (2026-12-07).</summary>
    [AvaloniaFact]
    public void Only_a_complete_mermaid_block_becomes_a_chart()
    {
        MarkdownSetup.EnsureRegistered();
        _ = new LiveMarkdown.Avalonia.MarkdownRenderer();
        var open = AnswerMarkdown.Parse("文字\n\n```mermaid\ngraph TD\nA --> B");
        var closed = AnswerMarkdown.Parse("文字\n\n```mermaid\ngraph TD\nA --> B\n```");
        var other = AnswerMarkdown.Parse("```python\nprint(1)\n```");

        Assert.IsNotType<ChartBlock>(Assert.Single(open.Descendants<FencedCodeBlock>()));
        var chart = Assert.IsType<ChartBlock>(Assert.Single(closed.Descendants<FencedCodeBlock>()));
        Assert.Equal("graph TD\nA --> B", string.Join('\n', Enumerable.Range(0, chart.Lines.Count).Select(i => chart.Lines.Lines[i].Slice.ToString())));
        Assert.IsNotType<ChartBlock>(Assert.Single(other.Descendants<FencedCodeBlock>()));
    }

    private static async Task<MainWindow> OpenAnswerAsync(DesktopHarness app, string answer, string theme = "Light")
    {
        var window = app.ShowWindow(1000, 760, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        await app.StartWithWorkspaceAsync("图表");
        await app.ConfigureModelAsync();
        app.Client.Reply(answer);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.Composer.Text = "画几张图";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].CanBranch);
        await UiWait.UntilAsync(() => window.GetVisualDescendants().OfType<AnswerView>().Any(a => a.DataContext is MessageItemViewModel { CanBranch: true } && a.IsRendered));
        window.UpdateLayout();
        return window;
    }

    /// <summary>Scrolls the conversation so the chart's top sits near the top of the view.</summary>
    private static void ScrollTo(Window window, Control chart)
    {
        var scroller = chart.GetVisualAncestors().OfType<ScrollViewer>().First(s => s.VerticalScrollBarVisibility != Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        if (chart.TranslatePoint(default, scroller) is { } top)
        {
            scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + top.Y - 24));
        }

        window.UpdateLayout();
    }

    private static AnswerView AnswerOf(Window window) =>
        window.GetVisualDescendants().OfType<AnswerView>().Last(a => a.DataContext is MessageItemViewModel { IsAnswer: true });
}
