using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recaps;
using Mindweave.Application.Storage;
using Mindweave.Application.Preferences;
using Mindweave.Core.Conversations;
using TextBlock = Avalonia.Controls.TextBlock;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.SummaryNetwork;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Recaps on the summary network page (requirements v0.46 §10.10.4; return-and-review.md R5): a dot whose recap leaves
/// questions open wears the mark the user chose in the legend (a dashed ring by default, a small open circle, or none,
/// D-056), the details list the key points and the questions in words, and “不感兴趣” ends a question so the mark goes. The
/// Settings switch turns the writing off.
/// </summary>
public class RecapNetworkUiTests
{
    /// <summary>
    /// Light always; dark only when screenshots are asked for. No assertion here reads a colour, so a dark row would only
    /// repeat the light one; a canvas colour missing or not a brush in either theme is caught by
    /// <see cref="SummaryNetworkCanvasTests.Every_canvas_colour_is_defined_as_a_brush_in_both_themes"/>, any other key by
    /// <see cref="ThemeTests.Light_and_dark_define_the_same_keys_and_the_network_switches_ink_and_paper_together"/>.
    /// </summary>
    public static TheoryData<string> Themes =>
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")) ? new() { "Light" } : new() { "Light", "Dark" };

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task A_dot_with_open_questions_has_a_dashed_ring_and_the_details_say_them(string theme)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        var (summarized, branch, plain) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);

        // A summarized dot and a plain one with questions left open; the branch's recap leaves none.
        await SaveAsync(app, summarized, ["火车起源于矿山运输", "斯蒂芬森改进了蒸汽机车"], ["为什么铁轨是钢的？", "早期火车有多快？"]);
        await SaveAsync(app, plain, ["入门先学曝光三要素"], ["光圈和快门怎么配合？"]);
        await SaveAsync(app, branch, ["第一台机车由特里维西克制造"], []);
        var network = await OpenAsync(app, window);

        var paint = CanvasOf(window).PaintNodes();
        Assert.True(paint.Single(n => n.Node.Id == summarized).OpenRing);
        Assert.True(paint.Single(n => n.Node.Id == plain).OpenRing);
        Assert.False(paint.Single(n => n.Node.Id == branch).OpenRing);

        // By default the mark is the dashed ring: outside the summary ring, and it widens how far a dot reaches.
        var both = paint.Single(n => n.Node.Id == summarized);
        Assert.True(both.SummaryRing);
        Assert.False(both.OpenBadge);
        Assert.Equal(SummaryNetworkLayout.SummaryRingGap + SummaryNetworkLayout.OpenRingStep, both.OuterRingGap);
        Assert.True(both.OuterRingGap > paint.Single(n => n.Node.Id == plain).OuterRingGap);
        Assert.Equal(OpenQuestionMark.DashedRing, network.OpenMark);
        Assert.True(network.ShowsOpenQuestionsLegend);
        Assert.True(Find<Control>(window, "LegendOpenMark").IsVisible);
        Assert.Equal(UiText.LegendOpenMark(OpenQuestionMark.DashedRing), Find<TextBlock>(window, "OpenMarkLegendText").Text);
        Screenshots.Capture(window, $"recap-ring-{theme.ToLowerInvariant()}");
        UiInput.Click(window, Find<Button>(window, "LegendButton"));
        Assert.True(Find<Border>(window, "LegendCard").IsVisible);
        Screenshots.Capture(window, $"recap-legend-{theme.ToLowerInvariant()}");
        window.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Escape, null);

        network.Select(summarized);
        await network.RecapLoaded;
        window.UpdateLayout();
        var recap = Assert.IsType<RecapDetail>(network.Recap);
        Assert.Equal(["火车起源于矿山运输", "斯蒂芬森改进了蒸汽机车"], recap.KeyPoints);
        Assert.Equal(["为什么铁轨是钢的？", "早期火车有多快？"], recap.Questions.Select(q => q.Text));
        Assert.False(recap.IsOlder);
        Assert.True(Find<StackPanel>(window, "RecapSection").IsEffectivelyVisible);
        Assert.Equal(UiText.DetailOpenQuestionsHeading, Find<TextBlock>(window, "RecapQuestionsHeading").Text);
        Assert.Equal("2", Find<TextBlock>(window, "RecapQuestionsCount").Text);
        Assert.True(Find<TextBlock>(window, "RecapQuestionsHeading").IsEffectivelyVisible);
        Assert.False(Find<TextBlock>(window, "RecapOlder").IsEffectivelyVisible);
        Assert.Contains("为什么铁轨是钢的？", AutomationProperties.GetName(Find<StackPanel>(window, "RecapSection")), StringComparison.Ordinal);
        Screenshots.Capture(window, $"recap-details-{theme.ToLowerInvariant()}");

        // A recap without open questions shows its key points and no questions heading.
        network.Select(branch);
        await network.RecapLoaded;
        window.UpdateLayout();
        Assert.Equal(["第一台机车由特里维西克制造"], network.Recap!.KeyPoints);
        Assert.False(Find<TextBlock>(window, "RecapQuestionsHeading").IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task The_mark_is_chosen_in_the_legend_kept_and_followed_by_the_layout(string theme)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        var (summarized, _, plain) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        await SaveAsync(app, summarized, ["火车起源于矿山运输"], ["为什么铁轨是钢的？", "早期火车有多快？"]);
        await SaveAsync(app, plain, ["入门先学曝光三要素"], ["光圈和快门怎么配合？"]);
        var network = await OpenAsync(app, window);
        UiInput.Click(window, Find<Button>(window, "LegendButton"));
        Assert.True(Find<Border>(window, "LegendCard").IsVisible);
        Assert.True(Find<RadioButton>(window, "OpenMarkDashedRingButton").IsChecked);
        Screenshots.Capture(window, $"recap-mark-picker-{theme.ToLowerInvariant()}");

        // The small open circle: low beside the dot, away from its label, in no room of its own; the legend stays open.
        await ChooseAsync(window, network, "OpenMarkSmallCircleButton", OpenQuestionMark.SmallCircle);
        Assert.True(Find<Border>(window, "LegendCard").IsVisible);
        var both = CanvasOf(window).PaintNodes().Single(n => n.Node.Id == summarized);
        Assert.True(both.OpenBadge);
        Assert.False(both.OpenRing);
        Assert.Equal(SummaryNetworkLayout.SummaryRingGap, both.OuterRingGap);
        Assert.Equal(both.Center.Y + (both.Center.Y - both.UnreadDotCenter.Y), both.OpenBadgeCenter.Y, 3);
        Assert.NotEqual(both.LabelBounds.Center.X < both.Center.X, both.OpenBadgeCenter.X < both.Center.X);
        Assert.Equal(UiText.LegendOpenMark(OpenQuestionMark.SmallCircle), Find<TextBlock>(window, "OpenMarkLegendText").Text);
        Assert.True(Find<Control>(window, "OpenMarkSmallCircleIcon").IsVisible);
        Screenshots.Capture(window, $"recap-mark-small-circle-{theme.ToLowerInvariant()}");

        // None: no mark at all, the legend line stays so the choice can be undone, and the details still say the questions.
        await ChooseAsync(window, network, "OpenMarkNoneButton", OpenQuestionMark.None);
        var paint = CanvasOf(window).PaintNodes();
        Assert.All(paint, n => Assert.False(n.OpenRing || n.OpenBadge));
        Assert.Equal(SummaryNetworkLayout.SummaryRingGap, paint.Single(n => n.Node.Id == summarized).OuterRingGap);
        Assert.Equal(0, paint.Single(n => n.Node.Id == plain).OuterRingGap);
        Assert.True(Find<Control>(window, "LegendOpenMark").IsVisible);
        network.Select(summarized);
        await network.RecapLoaded;
        Assert.Equal(2, network.Recap!.Questions.Count);

        // Kept: stored under its own key, so the next start reads it back.
        Assert.Equal(OpenQuestionMark.None, await app.Services.GetRequiredService<IRecapSettings>().GetMarkAsync(CancellationToken.None));
        Assert.Equal("none", await app.Services.GetRequiredService<IPreferenceStore>().GetAsync(RecapSettingsService.MarkKey, CancellationToken.None));
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task The_recap_filter_fades_the_dots_without_one_and_moves_nothing(string theme)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        var (summarized, branch, plain) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        await SaveAsync(app, summarized, ["火车起源于矿山运输"], ["为什么铁轨是钢的？"]);
        await SaveAsync(app, plain, ["入门先学曝光三要素"], []);
        var network = await OpenAsync(app, window);
        Assert.Equal(2, network.RecapCount);
        var toggle = Find<ToggleButton>(window, "RecapFilterToggle");
        Assert.True(toggle.IsVisible);
        Assert.Equal(UiText.RecapFilter(2), toggle.Content);
        Assert.Equal(UiText.RecapFilter(2), AutomationProperties.GetName(toggle));
        Assert.All(CanvasOf(window).PaintNodes(), n => Assert.False(n.Dimmed));
        var places = network.Nodes.ToDictionary(n => n.Id, n => (n.X, n.Y));
        var viewport = CanvasOf(window).Current;

        // On: the dot without a recap and its line fade; the others stay, and nothing moves.
        UiInput.Click(window, toggle);
        Assert.True(network.IsRecapFilterOn);
        window.UpdateLayout();
        var paint = CanvasOf(window).PaintNodes();
        Assert.True(paint.Single(n => n.Node.Id == branch).Dimmed);
        Assert.False(paint.Single(n => n.Node.Id == summarized).Dimmed);
        Assert.False(paint.Single(n => n.Node.Id == plain).Dimmed);
        Assert.All(CanvasOf(window).PaintEdges(), e => Assert.Equal(e.Edge.From == branch || e.Edge.To == branch, e.Dimmed));
        Assert.Equal(places, network.Nodes.ToDictionary(n => n.Id, n => (n.X, n.Y)));
        Assert.Equal(viewport, CanvasOf(window).Current);
        Screenshots.Capture(window, $"recap-filter-{theme.ToLowerInvariant()}");

        // With a search too, a dot must match both: every conversation here is about trains, but the branch is filtered out.
        network.SearchText = "火车";
        Assert.Equal(new HashSet<ConversationId> { summarized, plain }, network.Matches.ToHashSet());

        // Off: everything comes back, and the search finds the branch again.
        UiInput.Click(window, toggle);
        window.UpdateLayout();
        Assert.All(CanvasOf(window).PaintNodes(), n => Assert.False(n.Dimmed));
        Assert.Contains(branch, network.Matches);
        network.SearchText = string.Empty;

        // Left on and opened again, from another section, the filter is off.
        UiInput.Click(window, toggle);
        Assert.True(network.IsRecapFilterOn);
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Explore);
        window.UpdateLayout();
        var again = await OpenAsync(app, window);
        Assert.False(again.IsRecapFilterOn);
        Assert.All(CanvasOf(window).PaintNodes(), n => Assert.False(n.Dimmed));
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task Write_recap_in_the_details_says_why_it_failed_with_retry_then_writes_one_and_says_it_is_up_to_date(string theme)
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        var (_, branch, _) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        var network = await OpenAsync(app, window);

        // A dot without a recap, one question, not rested: “写回顾” is offered (requirements §10.10.8).
        network.Select(branch);
        await network.RecapLoaded;
        window.UpdateLayout();
        Assert.Null(network.Recap);
        Assert.True(Find<StackPanel>(window, "RecapRequest").IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "WriteRecapButton").IsEffectivelyVisible);
        Assert.False(Find<TextBlock>(window, "RecapRequestStatus").IsEffectivelyVisible);
        Screenshots.Capture(window, $"recap-write-offered-{theme.ToLowerInvariant()}");

        // A failure says why through the shared request lines (C3-6), with 重试 in place of the action.
        app.Client.Recaps.FailNext(GenerationErrorKind.Network);
        UiInput.Click(window, Find<Button>(window, "WriteRecapButton"));
        await network.RecapRequested;
        window.UpdateLayout();
        var hints = Find<HintRequestView>(window, "RecapHints");
        Assert.True(hints.IsEffectivelyVisible);
        Assert.Equal(UiText.RecapNotWritten(RecapRequestOutcome.Refused(RecapRequestProblem.Failed, GenerationErrorKind.Network)), network.RecapHints.Note);
        Assert.True(network.RecapHints.CanRetry);
        Assert.False(network.RecapHints.NeedsSettings);
        Assert.False(Find<Button>(window, "WriteRecapButton").IsEffectivelyVisible);
        Screenshots.Capture(window, $"recap-write-failed-{theme.ToLowerInvariant()}");

        // 重试: while it is written the busy line says so; then the recap shows and the place says it is up to date.
        var gate = app.Client.Recaps.Hold();
        app.Client.Recaps.Replies.Enqueue("要点：第一台机车由特里维西克制造\n未解决：它比马车快多少？");
        UiInput.Click(window, hints.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HintRetryButton"));
        window.UpdateLayout();
        Assert.True(network.RecapHints.ShowsBusy);
        Assert.Equal(UiText.RecapWriting, network.RecapHints.BusyText);
        Assert.True(hints.IsEffectivelyVisible);
        Assert.Null(network.RecapHints.Note);
        Assert.False(Find<Button>(window, "WriteRecapButton").IsEffectivelyVisible);
        Screenshots.Capture(window, $"recap-write-running-{theme.ToLowerInvariant()}");
        gate.SetResult();
        await network.RecapRequested;
        await UiWait.UntilAsync(() => network.Recap is not null);
        window.UpdateLayout();
        Assert.Equal(["第一台机车由特里维西克制造"], network.Recap!.KeyPoints);
        Assert.False(Find<Button>(window, "WriteRecapButton").IsEffectivelyVisible);
        Assert.Equal(UiText.RecapUpToDate, Find<TextBlock>(window, "RecapRequestStatus").Text);
        Assert.True(Find<TextBlock>(window, "RecapRequestStatus").IsEffectivelyVisible);
        Assert.False(hints.IsEffectivelyVisible);
        Screenshots.Capture(window, $"recap-write-done-{theme.ToLowerInvariant()}");
        window.Close();
    }

    [Fact]
    public void A_stored_mark_reads_back_and_anything_else_is_the_dashed_ring()
    {
        foreach (var mark in Enum.GetValues<OpenQuestionMark>())
        {
            Assert.Equal(mark, RecapSettingsService.ParseMark(RecapSettingsService.NameOf(mark)));
        }

        Assert.Equal(OpenQuestionMark.DashedRing, RecapSettingsService.ParseMark(null));
        Assert.Equal(OpenQuestionMark.DashedRing, RecapSettingsService.ParseMark("ring"));
    }

    [AvaloniaFact]
    public async Task Not_interested_ends_each_question_and_the_ring_and_legend_go_with_the_last()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (summarized, _, _) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        await SaveAsync(app, summarized, ["火车起源于矿山运输"], ["为什么铁轨是钢的？", "早期火车有多快？"]);
        var network = await OpenAsync(app, window);
        network.Select(summarized);
        await network.RecapLoaded;
        window.UpdateLayout();

        // A page load that finds the recap unchanged keeps the one shown, so the buttons are not replaced under the pointer.
        var shown = network.Recap;
        var buttonsBefore = Find<ItemsControl>(window, "RecapQuestions").GetVisualDescendants().OfType<Button>().Where(b => b.Name == "DismissQuestionButton").ToList();
        var recapLoad = network.RecapLoaded;
        network.ChooseOpenMarkCommand.Execute(OpenQuestionMark.DashedRing);
        await network.MarkSaved;
        await UiWait.UntilAsync(() => network.RecapLoaded != recapLoad);
        await network.RecapLoaded;
        window.UpdateLayout();
        Assert.Same(shown, network.Recap);
        Assert.Equal(buttonsBefore, Find<ItemsControl>(window, "RecapQuestions").GetVisualDescendants().OfType<Button>().Where(b => b.Name == "DismissQuestionButton"));

        foreach (var left in new[] { 1, 0 })
        {
            var buttons = Find<ItemsControl>(window, "RecapQuestions").GetVisualDescendants().OfType<Button>().Where(b => b.Name == "DismissQuestionButton").ToList();
            Assert.Equal(left + 1, buttons.Count);
            Assert.Equal(UiText.IgnoreRecommendationName(network.Recap!.Questions[0].Text), AutomationProperties.GetName(buttons[0]));
            UiInput.Click(window, buttons[0]);
            await UiWait.UntilAsync(() => network.Recap?.Questions.Count == left);
            window.UpdateLayout();
        }

        // The key points stay; the questions and the ring are gone, and the legend no longer explains a ring.
        Assert.Equal(["火车起源于矿山运输"], network.Recap!.KeyPoints);
        Assert.False(Find<TextBlock>(window, "RecapQuestionsHeading").IsEffectivelyVisible);
        await UiWait.UntilAsync(() => !network.ShowsOpenQuestionsLegend);
        window.UpdateLayout();
        Assert.False(CanvasOf(window).PaintNodes().Single(n => n.Node.Id == summarized).OpenRing);

        // A newer recap does not bring a dismissed question back.
        var store = app.Services.GetRequiredService<IRecapStore>();
        Assert.Equal(2, (await store.DismissedAsync(summarized, CancellationToken.None)).Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_recap_written_while_the_page_is_open_shows_without_reopening_it()
    {
        var clock = new MovingClock();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<Application.IClock>(clock));
        var window = app.ShowWindow(1100, 720);
        var (summarized, _, _) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        await AskTwoMoreAsync(app, summarized);
        var network = await OpenAsync(app, window);
        network.Select(summarized);
        await network.RecapLoaded;
        Assert.Null(network.Recap);
        Assert.False(network.ShowsOpenQuestionsLegend);
        Assert.False(Find<ToggleButton>(window, "RecapFilterToggle").IsVisible); // No recap yet: no filter.

        // The background check writes it: the service raises the change, the page reads again.
        app.Client.Recaps.Replies.Enqueue("要点：火车起源于矿山运输\n未解决：为什么铁轨是钢的？");
        clock.Now += RecapSchedule.Rest + TimeSpan.FromHours(1);
        Assert.Equal(1, await app.Services.GetRequiredService<RecapService>().CheckAsync(CancellationToken.None));
        await UiWait.UntilAsync(() => network.Recap is { HasQuestions: true } && network.ShowsOpenQuestionsLegend);
        window.UpdateLayout();
        Assert.Equal(1, network.RecapCount);
        Assert.True(Find<ToggleButton>(window, "RecapFilterToggle").IsVisible);
        Assert.True(CanvasOf(window).PaintNodes().Single(n => n.Node.Id == summarized).OpenRing);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_settings_switch_turns_recaps_off_and_says_what_is_sent()
    {
        var clock = new MovingClock();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<Application.IClock>(clock));
        var window = app.ShowWindow(1100, 900);
        var (summarized, _, _) = await SummaryNetworkScenario.SeedTwoRootsAsync(app);
        await AskTwoMoreAsync(app, summarized);
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        window.UpdateLayout();

        var toggle = Find<CheckBox>(window, "WriteRecapsToggle");
        Assert.True(toggle.IsChecked);
        Assert.Equal(UiText.WriteRecaps, AutomationProperties.GetName(toggle));
        Assert.Equal(UiText.RecapsHint, AutomationProperties.GetHelpText(toggle));
        var row = toggle.FindAncestorOfType<Views.Pages.SettingRow>()!;
        Assert.Equal(UiText.RecapsHint, row.Info);
        Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == UiText.RecapsCost);

        SettingsInput.Click(window, toggle);
        await settings.Saving;
        Assert.False(await app.Services.GetRequiredService<IRecapSettings>().GetAutoAsync(CancellationToken.None));

        // Off: a check writes nothing and sends nothing, however due a conversation is.
        clock.Now += RecapSchedule.Rest + TimeSpan.FromHours(1);
        var sent = app.Client.Requests.Count;
        Assert.Equal(0, await app.Services.GetRequiredService<RecapService>().CheckAsync(CancellationToken.None));
        Assert.Equal(sent, app.Client.Requests.Count);
        window.Close();
    }

    private static async Task ChooseAsync(MainWindow window, SummaryNetworkHomeViewModel network, string button, OpenQuestionMark mark)
    {
        UiInput.Click(window, Find<RadioButton>(window, button));
        Assert.Equal(mark, network.OpenMark);
        await network.MarkSaved;
        await UiWait.UntilAsync(() => network.Session.OpenMark == mark && network.Nodes.Where(n => n.HasOpenQuestions).All(n => n.OpenMark == mark));
        window.UpdateLayout();
    }

    private static async Task<SummaryNetworkHomeViewModel> OpenAsync(DesktopHarness app, MainWindow window)
    {
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await UiWait.UntilAsync(() => network.Nodes.Count == 3);
        window.UpdateLayout();
        return network;
    }

    /// <summary>Stores a recap of everything the conversation has said so far, as the background check would.</summary>
    private static async Task SaveAsync(DesktopHarness app, ConversationId conversation, string[] keyPoints, string[] questions)
    {
        var messages = (await app.Services.GetRequiredService<ConversationService>().LoadAsync(conversation, CancellationToken.None))!.Messages;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }).Max(m => m.Seq);
        Assert.True(await app.Services.GetRequiredService<IRecapStore>().SaveAsync(
            conversation, new RecapDraft(keyPoints, questions), covers, Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));
    }

    /// <summary>Three questions in all: with its summary (it counts 2, D-060), the conversation is due once it rests.</summary>
    private static async Task AskTwoMoreAsync(DesktopHarness app, ConversationId conversation)
    {
        var conversations = app.Services.GetRequiredService<ConversationService>();
        await SummaryNetworkScenario.AskAsync(app, conversations, conversation, default, "火车最早用来运什么？");
        await SummaryNetworkScenario.AskAsync(app, conversations, conversation, default, "铁路是哪一年通车的？");
    }

    /// <summary>The application's clock, moved by hand past the rest a conversation needs before its recap is written.</summary>
    private sealed class MovingClock : Application.IClock
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset UtcNow => Now;
    }
}
