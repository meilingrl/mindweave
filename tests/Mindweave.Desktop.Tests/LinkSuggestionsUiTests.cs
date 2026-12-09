using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// AI-suggested links the user confirms (requirements §10.3.4, 2026-11-16) in the real window: the toolbar's 关联 menu keeps
/// one row at 1100 px and offers 建议关联 only with three summaries, never by itself; pending suggestions drawn light and
/// dash-dotted with "建议" and a legend, apart from every other line and hidden with 隐藏关联; the review list with the
/// note edited before 接受, 忽略 and 全部忽略; the whole path by keyboard; the "AI 建议，经你确认" marker wherever links are
/// listed; and the quiet line with 重试 when a request stores nothing.
/// </summary>
public class LinkSuggestionsUiTests
{
    /// <summary>A summary of an exploration of its own, so it may be paired with any summary of the train exploration.</summary>
    private const string Steam = "蒸汽机";
    private const string Leaf = "火箭号速度";
    private const string Sibling = "铁轨";

    [AvaloniaFact]
    public async Task The_toolbar_keeps_one_row_at_1100_px_with_links_and_recommendations()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await RecommendedNodesUiTests.PrepareAsync(app, network, window);
        await app.Services.GetRequiredService<ISummaryLinks>().CreateAsync(SummaryNodeOf(network, Steam), SummaryNodeOf(network, Sibling), "对比", CancellationToken.None);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        window.UpdateLayout();

        // Every tool there: the two views, find, show all, zoom, list, 换一批推荐, 隐藏推荐, 关联 — on one row.
        Assert.True(network.ShowsRecommendationTools && network.ShowsLinkTools);
        AssertOneRow(window);

        window.Close();
    }

    [AvaloniaFact]
    public async Task Suggest_links_is_only_ever_manual_and_offered_with_at_least_three_summaries()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SettledAsync(network);

        // Opening the network, its background looks and a restart's worth of waiting never ask for suggestions.
        app.PreparationTime.Advance(TimeSpan.FromSeconds(30));
        await app.Services.GetRequiredService<Application.Recommendations.RecommendationService>().SettledAsync();
        await app.Services.GetRequiredService<LinkSuggestionService>().SettledAsync();
        Assert.DoesNotContain(app.Client.Requests, FakeChatClient.IsLinkSuggestion);
        Assert.Empty(network.SuggestionEdges);

        // Three summaries: offered, with what it does.
        LinksMenu.Open(window);
        var item = LinksMenu.Entry(window, "SuggestLinksMenuItem");
        Assert.True(item.IsEffectivelyEnabled);
        Assert.Equal(UiText.SuggestLinks, item.Header);
        Assert.Equal(UiText.SuggestLinksTip, AutomationProperties.GetHelpText(item));
        Assert.False(LinksMenu.Shows(window, "SuggestLinksUnavailable"));
        LinksMenu.Close(window);

        // Two: unavailable, and the menu says why in words (and the entry's help text and tip).
        await DeleteSummaryAsync(app, SummaryNodeOf(network, Sibling));
        await UiWait.UntilAsync(() => network.Nodes.Count(n => n.HasSummary) == 2 && !network.Suggestions!.CanSuggest);
        LinksMenu.Open(window);
        item = LinksMenu.Entry(window, "SuggestLinksMenuItem");
        Assert.False(item.IsEffectivelyEnabled);
        Assert.Equal(UiText.SuggestLinksNeedsSummaries, AutomationProperties.GetHelpText(item));
        Assert.Equal(UiText.SuggestLinksNeedsSummaries, ToolTip.GetTip(item));
        Assert.True(ToolTip.GetShowOnDisabled(item));
        Assert.Equal(UiText.SuggestLinksNeedsSummaries, LinksMenu.Entry(window, "SuggestLinksUnavailable").Header);
        LinksMenu.Close(window);
        Assert.False(network.Suggestions!.SuggestCommand.CanExecute(null));
        Assert.DoesNotContain(app.Client.Requests, FakeChatClient.IsLinkSuggestion);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Pending_suggestions_are_drawn_light_and_dash_dotted_with_their_word_and_a_legend_and_follow_hide_links()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await RecommendedNodesUiTests.PrepareAsync(app, network, window);
        await app.Services.GetRequiredService<ISummaryLinks>().CreateAsync(SummaryNodeOf(network, Steam), SummaryNodeOf(network, Leaf), null, CancellationToken.None);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        var positions = network.Session.Positions.ToDictionary(p => p.Key, p => p.Value);
        Assert.False(LegendCard.Shows(window, "SuggestionLegend"));

        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "都讲铁路的起点"), (Leaf, Sibling, null, "轨道决定速度"));

        // Drawn between the two summaries; nothing about the layout changed; never part of it.
        Assert.Equal(2, network.SuggestionEdges.Count);
        Assert.Equal(positions, network.Session.Positions.ToDictionary(p => p.Key, p => p.Value));

        // The words on each line: "建议", with the note when there is one, in a dashed frame at the middle.
        var canvas = CanvasOf(window);
        var paints = canvas.PaintSuggestions();
        Assert.Equal(new HashSet<string?> { UiText.LinkSuggestionLabel("对比"), UiText.LinkSuggestionTag }, paints.Select(p => p.Label).ToHashSet());
        Assert.All(paints, p => Assert.True(OnLine(p.LabelBounds.Center, p.From, p.To)));

        // Dash-dot, unlike the dashed link, the solid branch line and the round-dotted recommendation line; a lighter tone than
        // the link's active one.
        var palette = SummaryNetworkPalette.From(canvas);
        var pen = palette.LinkSuggestionPen(false);
        Assert.Equal(4, pen.DashStyle!.Dashes!.Count);
        Assert.NotEqual(pen.DashStyle.Dashes, palette.LinkPen(false).DashStyle!.Dashes);
        Assert.Null(palette.EdgePen(EdgeState.Normal).DashStyle);
        Assert.NotEqual(pen.DashStyle.Dashes, palette.RecommendationLink(false).DashStyle!.Dashes);
        Assert.Equal(PenLineCap.Flat, pen.LineCap);
        var colour = ((ISolidColorBrush)pen.Brush!).Color;
        foreach (var other in new[] { palette.Link, palette.Edge, palette.EdgeTrail, palette.Recommendation })
        {
            Assert.NotEqual(colour, ((ISolidColorBrush)other).Color);
        }

        Assert.All(canvas.PaintLinks(), l => Assert.Null(l.Label));

        // The legend says what the line is, in words.
        window.UpdateLayout();
        var legend = Find<StackPanel>(window, "SuggestionLegend");
        Assert.True(LegendCard.Shows(window, "SuggestionLegend"));
        Assert.Contains(legend.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == UiText.LegendLinkSuggestion);

        // Ignoring them all moves nothing either.
        await network.Suggestions!.IgnoreAllCommandHelperAsync();
        Assert.Equal(positions, network.Session.Positions.ToDictionary(p => p.Key, p => p.Value));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Words_of_suggestions_whose_middles_meet_move_along_their_lines_instead_of_covering_each_other_or_a_note()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await app.Services.GetRequiredService<ISummaryLinks>().CreateAsync(SummaryNodeOf(network, Leaf), SummaryNodeOf(network, Sibling), "原因", CancellationToken.None);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        await SuggestAsync(app, window, network, (Steam, Leaf, "对比", "一"), (Steam, Sibling, "例子", "二"));

        // The sibling put onto the leaf: both suggestions (and the link between them) have the same middle.
        var leaf = network.Nodes.Single(n => n.ShortTitle == Leaf);
        network.PutDotForTests(NodeOf(network, Sibling), leaf.X + 1, leaf.Y + 1);
        window.UpdateLayout();
        var canvas = CanvasOf(window);
        var paints = canvas.PaintSuggestions();
        var notes = canvas.PaintLinks().Select(l => l.NoteBounds).ToList();
        Assert.Equal(2, paints.Count);
        Assert.False(paints[0].LabelBounds.Intersects(paints[1].LabelBounds));
        Assert.All(paints, p => Assert.DoesNotContain(notes, n => n.Intersects(p.LabelBounds)));
        Assert.All(paints, p => Assert.True(OnLine(p.LabelBounds.Center, p.From, p.To)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_suggestions_words_never_cover_a_summary_lying_on_its_line_and_a_click_there_selects_the_summary()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Leaf, "对比", "一"));

        // The sibling put in the middle of the suggested pair: the words move off it, and it stays clickable.
        var root = network.Nodes.Single(n => n.ShortTitle == Steam);
        var leaf = network.Nodes.Single(n => n.ShortTitle == Leaf);
        var sibling = NodeOf(network, Sibling);
        network.PutDotForTests(sibling, (root.X + leaf.X) / 2, (root.Y + leaf.Y) / 2);
        window.UpdateLayout();
        var canvas = CanvasOf(window);
        var paint = Assert.Single(canvas.PaintSuggestions());
        var node = canvas.PaintNodes().Single(n => n.Node.Id == sibling);
        Assert.False(paint.LabelBounds.Contains(node.Center), $"The words {paint.LabelBounds} cover the summary at {node.Center}");
        Assert.True(OnLine(paint.LabelBounds.Center, paint.From, paint.To));

        UiInput.Click(window, canvas, at: node.Center);
        window.UpdateLayout();
        Assert.Equal(sibling, network.Selected?.Conversation);
        Assert.Null(network.HighlightedSuggestion);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Hiding_links_hides_the_suggestion_lines_and_legend_but_the_review_list_stays()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await app.Services.GetRequiredService<ISummaryLinks>().CreateAsync(SummaryNodeOf(network, Steam), SummaryNodeOf(network, Leaf), null, CancellationToken.None);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "都讲铁路的起点"));
        Assert.Single(network.SuggestionEdges);

        LinksMenu.Choose(window, "ToggleLinksMenuItem");
        await UiWait.UntilAsync(() => !network.ToggleLinksCommand.IsRunning);
        window.UpdateLayout();
        Assert.Empty(network.SuggestionEdges);
        Assert.Empty(CanvasOf(window).PaintSuggestions());
        Assert.False(LegendCard.Shows(window, "SuggestionLegend"));
        Assert.True(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);
        Assert.Single(network.Suggestions!.Items);

        LinksMenu.Choose(window, "ToggleLinksMenuItem");
        await UiWait.UntilAsync(() => network.SuggestionEdges.Count == 1);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Accepting_with_an_edited_note_makes_a_confirmed_link_marked_in_the_details_the_list_view_and_the_summary_page()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "都讲铁路的起点"), (Leaf, Sibling, "原因", "轨道决定速度"));
        Assert.True(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);
        var row = Row(window, Steam);

        // 改说明: over 16 characters is said while typing and 接受 waits; 完成 keeps the edited note for 接受.
        UiInput.Click(window, Find<Button>(row, "EditSuggestedNoteButton"));
        var box = Find<TextBox>(row, "SuggestedNoteBox");
        await UiWait.UntilAsync(() => box.IsFocused);
        Assert.Equal(UiText.SuggestedNoteEditorName(NameOf(network, Steam), NameOf(network, Sibling)), AutomationProperties.GetName(box));
        box.Text = new string('长', 17);
        window.UpdateLayout();
        Assert.True(Find<TextBlock>(row, "SuggestedNoteError").IsEffectivelyVisible);
        Assert.Equal(UiText.LinkNoteTooLong(17), Find<TextBlock>(row, "SuggestedNoteError").Text);
        Assert.False(Find<Button>(row, "AcceptSuggestionButton").IsEffectivelyEnabled);
        box.Text = "起点对比";
        window.UpdateLayout();
        UiInput.Click(window, Find<Button>(row, "SaveSuggestedNoteButton"));
        Assert.Equal("起点对比", Find<Border>(row, "SuggestedNote").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Empty(await app.Services.GetRequiredService<ISummaryLinks>().ListAsync(network.Workspace.Id, CancellationToken.None));

        UiInput.Click(window, Find<Button>(row, "AcceptSuggestionButton"));
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1 && network.Suggestions!.Items.Count == 1);
        var link = Assert.Single(await app.Services.GetRequiredService<ISummaryLinks>().ListAsync(network.Workspace.Id, CancellationToken.None));
        Assert.Equal(("起点对比", SummaryLinkOrigin.Confirmed), (link.Note, link.Origin));
        Assert.Single(network.SuggestionEdges);

        // The details of either end list it with the marker, in words and for a screen reader.
        network.Select(NodeOf(network, Sibling));
        await network.LinksReloaded;
        await network.Links!.Loaded;
        window.UpdateLayout();
        var linkRow = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LinkRow" && b.IsEffectivelyVisible && ((SummaryLinkItem)b.DataContext!).IsConfirmed);
        Assert.True(Find<TextBlock>(linkRow, "LinkConfirmedMarker").IsEffectivelyVisible);
        Assert.Equal(UiText.LinkConfirmedMarker, Find<TextBlock>(linkRow, "LinkConfirmedMarker").Text);
        Assert.Equal(UiText.LinkItemName(NameOf(network, Steam), "起点对比", confirmed: true), AutomationProperties.GetName(linkRow));

        // The list view says it after the note.
        network.IsListView = !network.IsListView;
        await UiWait.UntilAsync(() => network.Items.Any(i => i.Links.Contains(UiText.LinkConfirmedMarker, StringComparison.Ordinal)));
        Assert.Equal(UiText.LinksLine([(NameOf(network, Steam), "起点对比", true)]), network.Items.Single(i => i.Node == NodeOf(network, Sibling)).Links);
        network.IsListView = !network.IsListView;

        // The summary page too.
        app.Workbench.Navigate(new NavigationRequest(MainSection.SummaryNetwork, new SummaryRoute(SummaryNodeOf(network, Steam))));
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        await UiWait.UntilAsync(() => summary.Shown is not null);
        await summary.Links!.Loaded;
        window.UpdateLayout();
        var pageMarker = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LinkConfirmedMarker" && t.IsEffectivelyVisible);
        Assert.Equal(UiText.LinkConfirmedMarker, pageMarker.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ignore_removes_one_and_remembers_it_and_ignore_all_asks_once()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "一"), (Leaf, Sibling, "原因", "二"), (Steam, Leaf, null, "三"));
        Assert.Equal(3, network.SuggestionEdges.Count);

        var row = Row(window, Leaf, Sibling);
        Assert.Equal(UiText.IgnoreLinkSuggestionName(NameOf(network, Leaf), NameOf(network, Sibling)), AutomationProperties.GetName(Find<Button>(row, "IgnoreSuggestionButton")));
        UiInput.Click(window, Find<Button>(row, "IgnoreSuggestionButton"));
        await UiWait.UntilAsync(() => network.SuggestionEdges.Count == 2);
        Assert.Equal(1, await CountAsync(app, "state = 'ignored'"));

        // 全部忽略 asks once (how many, and that they are not suggested again), 取消 keeps them, the second time it ignores.
        UiInput.Click(window, Find<Button>(window, "IgnoreAllSuggestionsButton"));
        window.UpdateLayout();
        Assert.True(Find<Border>(window, "IgnoreAllConfirmation").IsEffectivelyVisible);
        Assert.Equal(UiText.IgnoreAllLinkSuggestionsConfirm(2), network.Suggestions!.IgnoreAllConfirmText);
        UiInput.Click(window, Find<Button>(window, "CancelIgnoreAllButton"));
        Assert.Equal(2, network.Suggestions.Items.Count);
        UiInput.Click(window, Find<Button>(window, "IgnoreAllSuggestionsButton"));
        window.UpdateLayout();
        UiInput.Click(window, Find<Button>(window, "ConfirmIgnoreAllButton"));
        await UiWait.UntilAsync(() => network.SuggestionEdges.Count == 0 && network.Suggestions.Items.Count == 0);
        Assert.Equal(3, await CountAsync(app, "state = 'ignored'"));
        window.UpdateLayout();
        Assert.False(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);
        Assert.Empty(await app.Services.GetRequiredService<ISummaryLinks>().ListAsync(network.Workspace.Id, CancellationToken.None));

        // Asked again with the same pairs: nothing new, said quietly.
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, (NameOf(network, Steam), NameOf(network, Sibling), "对比", "一"));
        await network.Suggestions.SuggestCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.Equal(UiText.LinkSuggestionsNoneNew, Find<TextBlock>(window, "LinkSuggestionsNote").Text);
        Assert.False(Find<Button>(window, "RetryLinkSuggestionsButton").IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ignore_all_ignores_only_the_suggestions_it_asked_about_never_ones_that_arrived_after()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "一"));
        var panel = network.Suggestions!;

        // 全部忽略 asked about one suggestion; meanwhile a request (started before) stores two new ones in its place.
        UiInput.Click(window, Find<Button>(window, "IgnoreAllSuggestionsButton"));
        window.UpdateLayout();
        Assert.True(panel.IsConfirmingIgnoreAll);
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, (NameOf(network, Leaf), NameOf(network, Sibling), "原因", "二"), (NameOf(network, Steam), NameOf(network, Leaf), null, "三"));
        Assert.Equal(new Application.Recommendations.RecommendationOutcome(2), await app.Services.GetRequiredService<ILinkSuggestions>().SuggestAsync(network.Workspace.Id, CancellationToken.None));
        await UiWait.UntilAsync(() => panel.Items.Count == 2 && panel.Items.All(i => i.Suggestion.Touches(SummaryNodeOf(network, Leaf))));

        // The question no longer matches what is shown, so it closes; confirming what was asked ignores none of the new ones.
        Assert.False(panel.IsConfirmingIgnoreAll);
        await panel.ConfirmIgnoreAllCommand.ExecuteAsync(null);
        await panel.Loaded;
        Assert.Equal(2, panel.Items.Count);
        Assert.Equal(0, await CountAsync(app, "state = 'ignored'"));
        Assert.Equal(2, await CountAsync(app, "state = 'pending'"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_whole_path_works_from_the_keyboard_with_names_for_a_screen_reader()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SettledAsync(network);
        var gate = app.Client.LinkSuggestions.Hold();
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, (NameOf(network, Steam), NameOf(network, Sibling), "对比", "都讲铁路的起点"));

        // The 关联 button by keyboard: Enter opens its menu, Enter on 建议关联 asks; a second ask while it runs does nothing.
        var button = LinksMenu.Button(window);
        Assert.Equal(UiText.LinksMenuName, AutomationProperties.GetName(button));
        button.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(button.Flyout!.IsOpen);
        var entry = LinksMenu.Entry(window, "SuggestLinksMenuItem");
        await UiWait.UntilAsync(() => entry.IsFocused || entry.IsSelected);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => network.Suggestions!.IsRunning && app.Client.Requests.Any(FakeChatClient.IsLinkSuggestion));
        window.UpdateLayout();
        Assert.True(Find<StackPanel>(window, "LinkSuggestionsBusyLine").IsEffectivelyVisible);
        Assert.False(network.Suggestions!.SuggestCommand.CanExecute(null));
        gate.TrySetResult();
        await UiWait.UntilAsync(() => network.Suggestions.Items.Count == 1 && !network.Suggestions.IsRunning);
        await network.SuggestionsReloaded;
        window.UpdateLayout();
        Assert.Single(app.Client.Requests, FakeChatClient.IsLinkSuggestion);

        // Tab reaches each control of the row, each named; Enter on 改说明 opens the editor; typing and Enter keep the note;
        // Tab to 接受 and Enter accepts.
        var row = Row(window, Steam);
        Assert.Equal(UiText.LinkSuggestionName(NameOf(network, Steam), NameOf(network, Sibling), "对比", "都讲铁路的起点"), AutomationProperties.GetName(row));
        Find<Button>(row, "SuggestedNameA").Focus(NavigationMethod.Tab);
        Assert.Equal(UiText.ShowSuggestedSummaryName(NameOf(network, Steam)), AutomationProperties.GetName(Find<Button>(row, "SuggestedNameA")));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Assert.True(Find<Button>(row, "SuggestedNameB").IsFocused);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        var edit = Find<Button>(row, "EditSuggestedNoteButton");
        Assert.True(edit.IsFocused);
        Assert.Equal(UiText.EditSuggestedNoteName(NameOf(network, Steam), NameOf(network, Sibling)), AutomationProperties.GetName(edit));
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var box = Find<TextBox>(row, "SuggestedNoteBox");
        await UiWait.UntilAsync(() => box.IsFocused);
        box.SelectAll();
        window.KeyTextInput("起点");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.UpdateLayout();
        Assert.Equal("起点", network.Suggestions.Items[0].Note);
        var accept = Find<Button>(row, "AcceptSuggestionButton");
        accept.Focus(NavigationMethod.Tab);
        Assert.Equal(UiText.AcceptLinkSuggestionName(NameOf(network, Steam), NameOf(network, Sibling)), AutomationProperties.GetName(accept));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Assert.True(Find<Button>(row, "IgnoreSuggestionButton").IsFocused);
        accept.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        var link = Assert.Single(await app.Services.GetRequiredService<ISummaryLinks>().ListAsync(network.Workspace.Id, CancellationToken.None));
        Assert.Equal(("起点", SummaryLinkOrigin.Confirmed), (link.Note, link.Origin));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_list_view_lists_the_suggestions_and_a_name_shows_its_summary_on_the_network()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "都讲铁路的起点"));

        network.IsListView = !network.IsListView;
        window.UpdateLayout();
        Assert.True(Find<StackPanel>(window, "LinkSuggestionsList").IsEffectivelyVisible);
        Assert.False(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);
        var row = Row(window, Steam);
        UiInput.Click(window, Find<Button>(row, "SuggestedNameB"));
        Assert.False(network.IsListView);
        Assert.Equal(NodeOf(network, Sibling), network.Selected!.Conversation);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_click_on_a_suggestions_words_shows_its_row_with_accept_focused()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "一"), (Leaf, Sibling, "原因", "二"));
        network.Select(NodeOf(network, Leaf));
        window.UpdateLayout();
        Assert.False(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);

        var canvas = CanvasOf(window);
        var target = canvas.PaintSuggestions().Single(p => p.Label == UiText.LinkSuggestionLabel("原因"));
        UiInput.Click(window, canvas, at: target.LabelBounds.Center);
        window.UpdateLayout();
        Assert.Null(network.Selected);
        Assert.Equal(target.Suggestion.Id, network.HighlightedSuggestion);
        Assert.True(Find<StackPanel>(window, "SuggestionsSection").IsEffectivelyVisible);
        var row = Row(window, Leaf, Sibling);
        Assert.True(((LinkSuggestionItem)row.DataContext!).IsHighlighted);
        Assert.Contains("highlighted", row.Classes);
        await UiWait.UntilAsync(() => Find<Button>(row, "AcceptSuggestionButton").IsFocused);
        Assert.True(canvas.PaintSuggestions().Single(p => p.Suggestion.Id == target.Suggestion.Id).Active);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Selecting_a_recommended_node_after_a_suggestion_leaves_no_line_drawn_active()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await RecommendedNodesUiTests.PrepareAsync(app, network, window);
        await SuggestAsync(app, window, network, (Leaf, Sibling, "原因", "二"));
        var canvas = CanvasOf(window);
        network.SelectSuggestion(network.Suggestions!.Items[0].Id);
        Assert.True(canvas.PaintSuggestions().Single().Active);

        UiInput.Click(window, canvas, at: canvas.PaintRecommendations().Single().Center);

        Assert.NotNull(network.SelectedRecommendation);
        Assert.Null(network.HighlightedSuggestion);
        Assert.False(network.Suggestions.Items[0].IsHighlighted);
        Assert.False(canvas.PaintSuggestions().Single().Active);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_the_details_folded_away_a_suggestion_dealt_with_folds_them_again()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SuggestAsync(app, window, network, (Steam, Sibling, "对比", "一"), (Leaf, Sibling, "原因", "二"));
        network.Details.Collapse(true);
        window.UpdateLayout();
        Assert.False(Find<Grid>(window, "DetailsArea").IsEffectivelyVisible);

        // A click on its words opens the details on its row; dealing with it leaves nothing selected, so they fold again.
        network.SelectSuggestion(network.Suggestions!.Items.Single(i => i.Reason == "二").Id);
        window.UpdateLayout();
        Assert.True(Find<Grid>(window, "DetailsArea").IsEffectivelyVisible);
        UiInput.Click(window, Find<Button>(Row(window, Leaf, Sibling), "IgnoreSuggestionButton"));
        await UiWait.UntilAsync(() => network.SuggestionEdges.Count == 1);
        window.UpdateLayout();

        Assert.Null(network.HighlightedSuggestion);
        Assert.False(Find<Grid>(window, "DetailsArea").IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "ExpandDetailsButton").IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_failure_is_said_quietly_with_retry_and_a_refused_key_or_no_model_points_to_the_settings()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SettledAsync(network);
        var dialogs = window.GetVisualDescendants().OfType<Window>().Count();

        app.Client.LinkSuggestions.FailNext(GenerationErrorKind.ServerError);
        LinksMenu.Choose(window, "SuggestLinksMenuItem");
        await UiWait.UntilAsync(() => network.Suggestions!.HasNote);
        window.UpdateLayout();
        Assert.True(Find<WrapPanel>(window, "LinkSuggestionsNoteLine").IsEffectivelyVisible);
        Assert.Equal(UiText.LinkSuggestionsProblemText(Application.Recommendations.RecommendationProblem.Failed, GenerationErrorKind.ServerError), Find<TextBlock>(window, "LinkSuggestionsNote").Text);
        var retry = Find<Button>(window, "RetryLinkSuggestionsButton");
        Assert.True(retry.IsEffectivelyVisible);
        Assert.Equal(UiText.RetryLinkSuggestionsName, AutomationProperties.GetName(retry));
        Assert.False(Find<Button>(window, "LinkSuggestionsSettingsButton").IsEffectivelyVisible);
        Assert.Equal(dialogs, window.GetVisualDescendants().OfType<Window>().Count());

        // 重试 asks again; stored, the line goes. (Two pairs off any line of descent: the default answer pairs a summary
        // with its own ancestor, which is never kept.)
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, (NameOf(network, Steam), NameOf(network, Leaf), "对比", "一"), (NameOf(network, Leaf), NameOf(network, Sibling), "原因", "二"));
        UiInput.Click(window, retry);
        await UiWait.UntilAsync(() => network.Suggestions!.Items.Count == 2 && !network.Suggestions.IsRunning);
        window.UpdateLayout();
        Assert.False(Find<WrapPanel>(window, "LinkSuggestionsNoteLine").IsEffectivelyVisible);

        // A refused key: said, with a way to the settings, and the stored suggestions stay.
        app.Client.LinkSuggestions.FailNext(GenerationErrorKind.Unauthorized);
        await network.Suggestions!.SuggestCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.Equal(UiText.LinkSuggestionsProblemText(Application.Recommendations.RecommendationProblem.Credentials, GenerationErrorKind.Unauthorized), Find<TextBlock>(window, "LinkSuggestionsNote").Text);
        Assert.Equal(2, network.Suggestions.Items.Count);
        var settings = Find<Button>(window, "LinkSuggestionsSettingsButton");
        Assert.True(settings.IsEffectivelyVisible);
        Assert.False(retry.IsEffectivelyVisible);

        // Back on the network after another section, the page says the same (the request was the user's own).
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Explore);
        network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SettledAsync(network);
        Assert.Equal(UiText.LinkSuggestionsProblemText(Application.Recommendations.RecommendationProblem.Credentials, GenerationErrorKind.Unauthorized), network.Suggestions!.Note);

        // No model: why, and the settings.
        await app.Services.GetRequiredService<SqliteDatabase>().WriteAsync((c, t) => c.Execute(t, "DELETE FROM app_state WHERE key = 'active_model_config_id';"), CancellationToken.None);
        await network.Suggestions.SuggestCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.Equal(UiText.LinkSuggestionsProblemText(Application.Recommendations.RecommendationProblem.NotConfigured, null), Find<TextBlock>(window, "LinkSuggestionsNote").Text);
        UiInput.Click(window, Find<Button>(window, "LinkSuggestionsSettingsButton"));
        Assert.Equal(MainSection.Settings, app.Workbench.CurrentSection);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_model_not_found_points_to_the_settings_and_a_locked_key_store_to_retry()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SummaryNetworkScenario.SeedSeenAsync(app, secondExploration: true);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await SettledAsync(network);

        // A second try does not find the model: the model connection in the settings is where it is fixed.
        app.Client.LinkSuggestions.FailNext(GenerationErrorKind.ModelNotFound);
        await network.Suggestions!.SuggestCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.True(Find<Button>(window, "LinkSuggestionsSettingsButton").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "RetryLinkSuggestionsButton").IsEffectivelyVisible);

        // A locked key store: unlocked, the same request works, so 重试 and not the settings.
        app.Client.LinkSuggestions.FailNext(GenerationErrorKind.CredentialUnavailable);
        await network.Suggestions.SuggestCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.True(Find<Button>(window, "RetryLinkSuggestionsButton").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "LinkSuggestionsSettingsButton").IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>Asks through the toolbar's menu with the model naming these pairs (by short names), and waits for them on the network.</summary>
    internal static async Task SuggestAsync(DesktopHarness app, Window window, SummaryNetworkHomeViewModel network, params (string A, string B, string? Note, string? Reason)[] pairs)
    {
        await SettledAsync(network);
        var named = pairs.Select(p => (NameOf(network, p.A), NameOf(network, p.B), p.Note, p.Reason)).ToArray();
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, named);
        LinksMenu.Choose(window, "SuggestLinksMenuItem");
        await UiWait.UntilAsync(() => network.Suggestions!.Items.Count == pairs.Length && !network.Suggestions.IsRunning);
        await UiWait.UntilAsync(() => network.SuggestionsReloaded.IsCompleted && network.SuggestionEdges.Count == (network.LinksHidden ? 0 : pairs.Length));
        window.UpdateLayout();
    }

    private static async Task SettledAsync(SummaryNetworkHomeViewModel network)
    {
        await network.Loaded;
        await network.Suggestions!.Loaded;
        await UiWait.UntilAsync(() => network.SuggestionsReloaded.IsCompleted);
    }

    /// <summary>Whether <paramref name="point"/> lies on the segment from <paramref name="from"/> to <paramref name="to"/> (within half a pixel).</summary>
    private static bool OnLine(Avalonia.Point point, Avalonia.Point from, Avalonia.Point to)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        var distance = Math.Abs((dx * (from.Y - point.Y)) - ((from.X - point.X) * dy)) / length;
        var t = (((point.X - from.X) * dx) + ((point.Y - from.Y) * dy)) / (length * length);
        return distance < 0.5 && t is > 0 and < 1;
    }

    /// <summary>The toolbar's tools all sit on one row: the same top for each one shown.</summary>
    private static void AssertOneRow(Window window)
    {
        var toolbar = Assert.IsType<WrapPanel>(Find<TextBox>(window, "FindBox").GetVisualParent());
        var shown = toolbar.Children.Where(c => c.IsVisible).ToList();
        Assert.True(shown.Count >= 8);
        var row = shown.Max(c => c.Bounds.Height);
        Assert.True(
            shown.All(c => c.Bounds.Top < row / 2) && toolbar.Bounds.Height <= row,
            "Toolbar wraps: " + string.Join(", ", shown.Select(c => $"{c.Name}@{c.Bounds}")) + $" in {toolbar.Bounds}");
    }

    private static ConversationId NodeOf(SummaryNetworkHomeViewModel network, string shortTitle) => network.Nodes.Single(n => n.ShortTitle == shortTitle).Id;

    private static SummaryNodeId SummaryNodeOf(SummaryNetworkHomeViewModel network, string shortTitle) => network.SummaryOf(NodeOf(network, shortTitle));

    private static string NameOf(SummaryNetworkHomeViewModel network, string shortTitle) => network.Nodes.Single(n => n.ShortTitle == shortTitle).DisplayName;

    /// <summary>The shown suggestion row with the summary of <paramref name="shortTitle"/> (and of <paramref name="other"/>, when given).</summary>
    private static Border Row(Window window, string shortTitle, string? other = null)
    {
        var network = Assert.IsType<SummaryNetworkHomeViewModel>(((Control)window.Content!).GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single().DataContext);
        var node = SummaryNodeOf(network, shortTitle);
        SummaryNodeId? second = other is null ? null : SummaryNodeOf(network, other);
        return window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SuggestionRow" && b.IsEffectivelyVisible
            && b.DataContext is LinkSuggestionItem item && item.Suggestion.Touches(node) && (second is not { } s || item.Suggestion.Touches(s)));
    }

    private static Task<long> CountAsync(DesktopHarness app, string where) =>
        app.Services.GetRequiredService<SqliteDatabase>().ReadAsync(c => c.Scalar<long>(null, $"SELECT count(*) FROM link_suggestion WHERE {where};"), CancellationToken.None);

    private static async Task DeleteSummaryAsync(DesktopHarness app, SummaryNodeId node)
    {
        var summaries = app.Services.GetRequiredService<Application.Summaries.SummaryService>();
        var detail = (await summaries.GetAsync(node, CancellationToken.None))!;
        await summaries.DeleteVersionsAsync(node, detail.Versions.Select(v => v.Id).ToHashSet(), CancellationToken.None);
    }
}

internal static class LinkSuggestionsPanelTestExtensions
{
    /// <summary>全部忽略 as the two clicks do it: ask, then confirm; waits for the reload.</summary>
    public static async Task IgnoreAllCommandHelperAsync(this LinkSuggestionsPanel panel)
    {
        panel.AskIgnoreAllCommand.Execute(null);
        await panel.ConfirmIgnoreAllCommand.ExecuteAsync(null);
        await panel.Loaded;
    }
}
