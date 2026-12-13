using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Trial (prototypes/passage-search): two directions for the user's search by meaning (design ask-anywhere.md §7, first
/// increment step 2), drawn over the real network page with fixed passages. A: the results take the details' place on the
/// right. B: the results drop down under the search box. Each in the results, the moment while meaning is still searched,
/// and when search by meaning was not available. Skipped unless <c>MINDWEAVE_SCREENSHOT_DIR</c> is set
/// (<c>--filter Category=Gallery</c>).
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class PassageSearchShots
{
    private enum State
    {
        Results,
        Searching,
        Unavailable,
    }

    private sealed record Passage(string Icon, string Where, string Text);

    public static TheoryData<string, UiLanguage> Looks => new()
    {
        { "Light", UiLanguage.Chinese },
        { "Dark", UiLanguage.Chinese },
        { "Light", UiLanguage.English },
    };

    private static bool En => CurrentLanguage.Value == UiLanguage.English;

    private static string L(string english, string chinese) => En ? english : chinese;

    private const string Query = "速度";

    private static IReadOnlyList<Passage> Passages =>
    [
        new("IconExplore", L("火箭号速度 · Answer", "火箭号速度 · 回答"), "火箭号在 1829 年的雨山试验中跑出了约 47 公里的时速，靠的是多管锅炉：产汽更快，速度才提得上去。"),
        new("IconSummary", L("火车起源 · Summary", "火车起源 · 总结"), "早期机车最大的问题不是跑不快，而是跑不久：锅炉漏气、车轮打滑，常常半路停下，要等修好再走。"),
        new("IconAttachmentText", L("铁路技术史.pdf · Attachment", "铁路技术史.pdf · 附件"), "利物浦—曼彻斯特铁路 1830 年开通时，列车的平均速度约为每小时 27 公里，已比马车快一倍，票价却便宜不少。"),
        new("IconExplore", L("谁造了第一台 · Answer", "谁造了第一台 · 回答"), "特里维西克的机车 1804 年就拉动了十吨铁，但时速只有八公里，铁轨也常被压断。"),
        new("IconExplore", L("铁轨 · Question", "铁轨 · 提问"), "铁轨不够结实的时候，火车是不是只能开得很慢？"),
    ];

    [AvaloniaTheory]
    [MemberData(nameof(Looks))]
    public async Task Render_both_directions(string theme, UiLanguage language)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Set MINDWEAVE_SCREENSHOT_DIR to render these shots.");

        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1280, 820, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
            var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
            var view = window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single();
            var findBox = Find<TextBox>(view, "FindBox");
            findBox.Width = 200;
            findBox.PlaceholderText = L("Find titles and passages", "查找标题与内容");
            network.Select(null);
            network.SearchText = Query;
            Settle(window);
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            var titles = network.Nodes.Where(n => network.Matches.Contains(n.Id)).Select(n => n.ShortTitle).ToList();

            // A: the results in the details' place.
            var card = Find<Border>(view, "DetailsCard");
            var cardPanel = (Panel)card.Child!;
            foreach (var states in new[] { State.Results, State.Searching, State.Unavailable })
            {
                // Over what the details show, on the card's own ground; the fold button stays above.
                var scroller = new ScrollViewer { Content = Results(titles, states, wide: false), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                scroller.Classes.Add("autohide");
                var cover = new Border { Child = scroller };
                cover.Bind(Border.BackgroundProperty, cover.GetResourceObservable("PanelBackground"));
                cardPanel.Children.Add(cover);
                Settle(window);
                Screenshots.Capture(window, $"passages-a-{Name(states)}-{look}");
                cardPanel.Children.Remove(cover);
            }

            // B: the results drop down under the search box; the details stay as they were.
            var overlay = OverlayLayer.GetOverlayLayer(window)!;
            foreach (var states in new[] { State.Results, State.Searching, State.Unavailable })
            {
                var at = findBox.TranslatePoint(new Point(0, findBox.Bounds.Height + 4), window)!.Value;
                var drop = new Border
                {
                    Width = 460,
                    MaxHeight = 560,
                    Padding = new Thickness(16, 14, 10, 12),
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(1),
                    Child = new ScrollViewer { Content = Results(titles, states, wide: true), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                };
                // The overlay is outside the page, so the page's own styles (Styles/Scoped/Pages.axaml) come along.
                drop.Styles.Add(new StyleInclude(new Uri("avares://Mindweave/")) { Source = new Uri("avares://Mindweave/Styles/Scoped/Pages.axaml") });
                drop.Bind(Border.BackgroundProperty, drop.GetResourceObservable("FloatingBackground"));
                drop.Bind(Border.BorderBrushProperty, drop.GetResourceObservable("FloatingBorder"));
                drop.Bind(Border.BoxShadowProperty, drop.GetResourceObservable("PopupShadow"));
                Canvas.SetLeft(drop, at.X);
                Canvas.SetTop(drop, at.Y);
                overlay.Children.Add(drop);
                Settle(window);
                Screenshots.Capture(window, $"passages-b-{Name(states)}-{look}");
                overlay.Children.Remove(drop);
            }

            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    private static string Name(State state) => state.ToString().ToLowerInvariant();

    /// <summary>Titles first, as typed; then the passages, each with where it is and the words searched for marked.</summary>
    private static StackPanel Results(List<string> titles, State state, bool wide)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, wide ? 6 : 6, 0) };
        panel.Children.Add(Heading(L("Titles", "标题"), titles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var title in titles)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(1, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.Bind(Shape.FillProperty, dot.GetResourceObservable("SummaryNetworkRingMatch"));
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            var text = new TextBlock { Text = title };
            text.Classes.Add("details-body");
            row.Children.Add(text);
            panel.Children.Add(row);
        }

        panel.Children.Add(Rule());
        var shown = state == State.Searching ? [] : state == State.Unavailable ? Passages.Where(p => p.Text.Contains(Query, StringComparison.Ordinal)).ToList() : Passages;
        panel.Children.Add(Heading(L("Passages", "段落"), state == State.Searching ? null : shown.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (state == State.Searching)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
            line.Children.Add(new Views.ActivitySpinner { VerticalAlignment = VerticalAlignment.Center });
            var text = new TextBlock { Text = L("Searching by meaning…", "正在按语义查找…"), VerticalAlignment = VerticalAlignment.Center };
            text.Classes.Add("details-foot");
            line.Children.Add(text);
            panel.Children.Add(line);
            return panel;
        }

        foreach (var passage in shown)
        {
            panel.Children.Add(PassageRow(passage, wide));
        }

        var foot = new TextBlock
        {
            Margin = new Thickness(0, 14, 0, 0),
            Text = state == State.Unavailable
                ? L("Search by meaning was not available; these were found by keyword.", "语义检索不可用，以上按关键词找到。")
                : L("Found by keyword and meaning.", "按关键词与语义找到。"),
        };
        foot.Classes.Add("details-foot");
        if (state == State.Unavailable)
        {
            foot.Bind(TextBlock.ForegroundProperty, foot.GetResourceObservable("WarningText"));
        }

        panel.Children.Add(foot);
        return panel;
    }

    private static DockPanel Heading(string text, string? count)
    {
        var heading = new DockPanel();
        var title = new TextBlock { Text = text };
        title.Classes.Add("details-heading");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(title);
        if (count is not null)
        {
            var number = new TextBlock { Text = count };
            number.Classes.Add("details-count");
            row.Children.Add(number);
        }

        heading.Children.Add(row);
        return heading;
    }

    private static Rectangle Rule()
    {
        var rule = new Rectangle();
        rule.Classes.Add("details-rule");
        return rule;
    }

    /// <summary>Where it is (icon and place, quiet), then up to three lines of the passage; the whole row is the jump.</summary>
    private static Button PassageRow(Passage passage, bool wide)
    {
        var where = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var icon = new PathIcon { Width = 12, Height = 12, Data = (Geometry)Avalonia.Application.Current!.FindResource(passage.Icon)! };
        icon.Bind(PathIcon.ForegroundProperty, icon.GetResourceObservable("MutedText"));
        where.Children.Add(icon);
        var place = new TextBlock { Text = passage.Where, VerticalAlignment = VerticalAlignment.Center };
        place.Classes.Add("details-foot");
        where.Children.Add(place);

        var text = new TextBlock { MaxLines = wide ? 2 : 3, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) };
        text.Classes.Add("details-body");
        var inlines = new InlineCollection();
        var rest = passage.Text;
        while (rest.IndexOf(Query, StringComparison.Ordinal) is var at and >= 0)
        {
            inlines.Add(new Run(rest[..at]));
            var found = new Run(Query);
            found.Bind(TextElement.BackgroundProperty, text.GetResourceObservable("SourceHighlight"));
            found.Bind(TextElement.ForegroundProperty, text.GetResourceObservable("SourceHighlightText"));
            inlines.Add(found);
            rest = rest[(at + Query.Length)..];
        }

        inlines.Add(new Run(rest));
        text.Inlines = inlines;

        var body = new StackPanel();
        body.Children.Add(where);
        body.Children.Add(text);
        var row = new Button
        {
            Content = body,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 6),
            Margin = new Thickness(-6, 6, -6, 0),
        };
        row.Classes.Add("quiet");
        return row;
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        window.UpdateLayout();
    }
}
