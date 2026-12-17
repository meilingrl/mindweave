using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>S4 as the reader sees it: summarize from the conversation, read, candidates, edits, history and deletion.</summary>
public class SummaryUiTests
{
    [Fact]
    public void Comparing_lines_keeps_the_readers_words_and_highlights_whole_text_elements()
    {
        var changes = SummaryComparison.Between("Train", "New train", "A\n新车🚉运行。\nB\n我的笔记", "A\n新车🚂运行。\nB");
        Assert.Equal(3, changes.Count);
        Assert.True(changes[0].IsTitle);
        Assert.Equal("🚉", changes[1].Before.Changed);
        Assert.Equal("🚂", changes[1].After.Changed);
        Assert.Equal("新车", changes[1].Before.Prefix);
        Assert.Equal("运行。", changes[1].After.Suffix);
        Assert.Equal("我的笔记", changes[2].Before.Changed);
        Assert.False(changes[2].HasAfter);
        Assert.Empty(SummaryComparison.Between("A", "A", "one\r\ntwo", "one\ntwo"));
        var added = Assert.Single(SummaryComparison.Between("A", "A", string.Empty, "新增"));
        Assert.False(added.HasBefore);
        Assert.Equal("新增", added.After.Changed);
        var combining = Assert.Single(SummaryComparison.Between("", "", "Cafe\u0301", "Cafe\u0300"));
        Assert.Equal("e\u0301", combining.Before.Changed);
    }

    [Theory]
    [InlineData("one\n\ntwo", "one\ntwo")]
    [InlineData("one\ntwo", "one\n\n\ntwo")]
    [InlineData("one\n  \ntwo", "one\n\t\ntwo")]
    public void Blank_lines_have_a_visible_label_in_a_comparison(string before, string after)
    {
        var change = Assert.Single(SummaryComparison.Between("A", "A", before, after));
        Assert.True(change.IsSpacingChange);
        Assert.False(change.HasBefore);
        Assert.False(change.HasAfter);
    }

    [Fact]
    public void Large_rewrites_are_shown_in_full_without_a_quadratic_alignment_table()
    {
        var existing = string.Join('\n', Enumerable.Range(0, 2000).Select(i => $"old {i}"));
        var candidate = string.Join('\n', Enumerable.Range(0, 2000).Select(i => $"new {i}"));
        var change = Assert.Single(SummaryComparison.Between("A", "A", existing, candidate));
        Assert.Equal(existing, change.Before.Prefix + change.Before.Changed + change.Before.Suffix);
        Assert.Equal(candidate, change.After.Prefix + change.After.Changed + change.After.Suffix);
    }

    [AvaloniaFact]
    public async Task Comparing_a_candidate_preserves_the_handwritten_version_and_does_not_read_the_other_one()
    {
        var clock = ManualTime.Running();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<TimeProvider>(clock));
        var window = app.ShowWindow(1100, 720);
        var seed = await Scenes.SeedAsync(app, summaries: true);
        await Scenes.LinkGalleryAsync(app, seed);
        var page = await Scenes.OpenSummaryAsync(app, window, seed.Nodes[seed.Gauge]);
        await page.Links!.Loaded;
        var original = page.Shown!;
        Assert.Equal(SummaryOrigin.Edited, original.Origin);
        var compare = UiTree.Find<Avalonia.Controls.Button>(window, "CompareCandidate");
        var history = UiTree.Find<Avalonia.Controls.Expander>(window, "HistoryPanel");
        var links = UiTree.Find<Avalonia.Controls.StackPanel>(window, "LinksArea");
        var edit = UiTree.Find<Avalonia.Controls.Button>(window, "EditButton");
        Assert.True(links.IsEffectivelyVisible && edit.IsEffectivelyVisible);
        history.IsExpanded = true;
        await UiWait.LayoutSettledAsync(window);
        UiInput.Click(window, compare);
        await UiWait.LayoutSettledAsync(window);
        var changes = UiTree.Find<Avalonia.Controls.ScrollViewer>(window, "ComparisonScroll");
        Assert.True(changes.IsEffectivelyVisible);
        Assert.Equal(AppearMotion.Fade, Motion.GetAppear(changes));
        Assert.False(links.IsEffectivelyVisible);
        Assert.False(edit.IsEffectivelyVisible);
        Assert.False(history.IsEffectivelyVisible);
        Assert.False(UiTree.Find<Avalonia.Controls.ContentControl>(window, "BodyHost").IsEffectivelyVisible);
        var labels = changes.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>()
            .Select(row => row.Inlines is { Count: > 0 } runs ? string.Concat(runs.OfType<Run>().Select(r => r.Text)) : row.Text ?? string.Empty).ToList();
        Assert.Contains(labels, label => label.Contains("我的笔记", StringComparison.Ordinal));
        Assert.Contains(labels, label => label.Contains("俄罗斯", StringComparison.Ordinal));
        Assert.Same(original, page.Shown);
        Assert.True(page.HasCandidate);
        Screenshots.Capture(window, "summary-changes");
        window.Width = 720;
        window.Height = 480;
        await UiWait.LayoutSettledAsync(window);
        Assert.True(changes.Viewport.Height > window.Bounds.Height / 2);
        var old = changes.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Classes.Contains("before"));
        var updated = changes.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Classes.Contains("after"));
        Assert.True(old.Bounds.Bottom <= updated.Bounds.Top);
        Assert.Equal(old.Bounds.Width, updated.Bounds.Width, 0.5);
        Screenshots.Capture(window, "summary-changes-narrow");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(changes.IsEffectivelyVisible);
        Assert.Equal(original.Id, page.Shown!.Id);
        Assert.True(history.IsEffectivelyVisible && history.IsExpanded);
        Assert.True(links.IsEffectivelyVisible && edit.IsEffectivelyVisible);
        history.IsExpanded = false;
        UiInput.Click(window, compare);
        UiInput.Click(window, UiTree.Find<Avalonia.Controls.Button>(window, "ViewCandidateButton"));
        Assert.False(changes.IsEffectivelyVisible);
        Assert.True(page.ShownIsCandidate);
        Assert.False(page.ShownIsRead);
        Assert.Contains("俄罗斯", page.Shown.Body, StringComparison.Ordinal);
        UiInput.Click(window, compare);
        clock.Advance(SummaryRules.MinimumReadTime + TimeSpan.FromSeconds(2));
        await page.ReportProgressAsync(1, "50");
        Assert.False(page.ShownIsRead);
        UiInput.Click(window, compare);
        await page.ReportProgressAsync(1, null);
        Assert.False(page.ShownIsRead);
        page.ShowCurrentCommand.Execute(null);
        Assert.Equal(original.Body, page.Shown.Body);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Comparing_long_summaries_keeps_the_original_scroll_position_and_the_two_scrolls_independent()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1024, 640);
        var (summary, _, _) = await OpenSummaryWithHistoryAsync(app, window);
        await summary.BeginEditCommand.ExecuteAsync(null);
        var text = string.Join("\n\n", Enumerable.Range(1, 64).Select(i => $"第 {i} 段 缆索牵引适合陡坡，但缆绳易磨损，需要定期检查与更换。"));
        summary.EditBody = text;
        await summary.SaveEditCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.Shown?.Origin == SummaryOrigin.Edited);
        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n{text.Replace("陡坡", "坡道", StringComparison.Ordinal)}");
        summary.ReturnToConversationCommand.Execute(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
        summary = await OpenSummaryAsync(app, page);
        await UiWait.UntilAsync(() => summary.HasCandidate);
        await UiWait.LayoutSettledAsync(window);

        var body = SummaryScroller(window);
        body.Offset = new Vector(0, (body.Extent.Height - body.Viewport.Height) / 2);
        await UiWait.LayoutSettledAsync(window);
        var place = body.Offset.Y;
        Assert.True(place > 200);
        var compare = UiTree.Find<Avalonia.Controls.Button>(window, "CompareCandidate");
        UiInput.Click(window, compare);
        await UiWait.LayoutSettledAsync(window);
        var differences = UiTree.Find<Avalonia.Controls.ScrollViewer>(window, "ComparisonScroll");
        differences.Offset = new Vector(0, 150);
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal(150, differences.Offset.Y, 1);
        UiInput.Click(window, compare);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(body.IsEffectivelyVisible);
        Assert.Equal(place, body.Offset.Y, 1);
        Assert.Equal(text, summary.Shown!.Body);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_summary_made_midway_is_listed_unread_and_reading_it_long_enough_marks_it_read()
    {
        var clock = ManualTime.Running();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<TimeProvider>(clock));
        var window = app.ShowWindow();
        var page = await app.StartWithConversationAsync(waitForTitle: false);

        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        Assert.Equal(UiText.SummaryEntry(FakeChatClient.DefaultSummaryTitle), page.Summary.SummaryEntryText);
        Assert.Equal(UiText.MarkerUnread, page.Summary.SummaryMarkersText);
        Assert.Equal(UiText.Resummarize, page.Summary.SummarizeLabel);

        // The network section lists it; opening the list does not read it.
        app.ShellPage.ShowSectionCommand.Execute(MainSection.SummaryNetwork);
        var list = Assert.IsType<SummaryNetworkHomeViewModel>(app.Workbench.CurrentPage);
        await list.Loaded;
        var item = Assert.Single(list.Items);
        Assert.Equal(UiText.MarkerUnread, item.Markers);

        list.OpenCommand.Execute(item.Node);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        Assert.Contains("总结了", string.Concat(SourceAnchors.Blocks(view.Renderer).Select(b => b.LayoutText)), StringComparison.Ordinal);
        Screenshots.Capture(window, "06-summary");

        // Fully in view at once, but opened only just now: not read yet.
        await summary.ReportProgressAsync(1.0, null);
        Assert.False(summary.ShownIsRead);
        clock.Advance(SummaryRules.MinimumReadTime + TimeSpan.FromSeconds(1));
        await summary.ReportProgressAsync(1.0, null);
        Assert.True(summary.ShownIsRead);
        await UiWait.UntilAsync(() => summary.MarkersText.Length == 0);

        await summary.ToggleReadCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.MarkersText == UiText.MarkerUnread);
        Assert.False(summary.ShownIsRead);

        summary.ReturnToConversationCommand.Execute(null);
        Assert.Equal(page.Id, Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage).Id);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_regenerated_summary_waits_as_a_candidate_beside_the_edited_current_version()
    {
        await using var app = DesktopHarness.Create();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);

        // Edit the current version; the draft survives leaving the page.
        await summary.BeginEditCommand.ExecuteAsync(null);
        summary.EditBody = "我自己的笔记";
        await UiWait.UntilAsync(() => Detail(app, summary.Node).Draft is { Body: "我自己的笔记" }, 4000);
        summary.ReturnToConversationCommand.Execute(null);
        summary = await OpenSummaryAsync(app, Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage));
        await summary.BeginEditCommand.ExecuteAsync(null);
        Assert.Equal("我自己的笔记", summary.EditBody);
        await summary.SaveEditCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.Shown?.Origin == SummaryOrigin.Edited && summary.ShownIsRead);

        // Regenerate: the edit stays current and the new text is a candidate, clearly labelled.
        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n新生成的正文");
        summary.ReturnToConversationCommand.Execute(null);
        page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
        summary = await OpenSummaryAsync(app, page);

        // The page may be the one opened before, refreshed by the change notification rather than rebuilt.
        await UiWait.UntilAsync(() => summary.HasCandidate);
        Assert.Equal("我自己的笔记", summary.Shown!.Body);

        // The read tag follows the version on screen and says which one; on the current version it is the node's own
        // marker, the one the network and the list show.
        Assert.Equal(UiText.MarkerRead, summary.ShownReadMarker);
        Assert.StartsWith(UiText.CurrentVersionRead(true), summary.ShownMarkersText, StringComparison.Ordinal);
        Assert.Contains(UiText.MarkerCandidate, summary.ShownMarkersText, StringComparison.Ordinal);

        summary.ShowCandidateCommand.Execute(null);
        Assert.True(summary.ShownIsCandidate);
        Assert.Equal("新生成的正文", summary.Shown!.Body);
        Assert.Equal(UiText.ThisVersionRead(false), summary.ShownReadMarker);
        Assert.StartsWith(UiText.ThisVersionRead(false), summary.ShownMarkersText, StringComparison.Ordinal);

        await summary.AdoptCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !summary.HasCandidate);
        Assert.Equal("新生成的正文", Detail(app, summary.Node).Current.Body);
        Assert.Contains(summary.History, h => h.Version.Body == "我自己的笔记" && !h.IsCurrent);
    }

    [AvaloniaFact]
    public async Task Deleting_versions_asks_first_says_what_becomes_current_and_the_last_one_takes_the_summary_away()
    {
        await using var app = DesktopHarness.Create();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);
        await summary.BeginEditCommand.ExecuteAsync(null);
        summary.EditBody = "第二版";
        await summary.SaveEditCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.History.Count == 2);

        summary.History.Single(h => h.IsCurrent).IsSelected = true;
        summary.DeleteSelectedCommand.Execute(null);
        Assert.Equal(UiText.DeleteVersionsConfirm(1, summary.History.Single(h => !h.IsCurrent).Version), summary.Confirmation!.Message);
        await summary.ConfirmCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.History.Count == 1 && summary.Shown?.Seq == 1);

        Assert.Single(summary.History).IsSelected = true;
        summary.DeleteSelectedCommand.Execute(null);
        Assert.Contains("总结本身也会被删除", summary.Confirmation!.Message, StringComparison.Ordinal);
        await summary.ConfirmCommand.ExecuteAsync(null);

        var conversation = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await conversation.Loaded;
        await UiWait.UntilAsync(() => !conversation.Summary.HasSummary);
        Assert.Equal(2, conversation.Messages.Count);
        Assert.Equal(UiText.Summarize, conversation.Summary.SummarizeLabel);
    }

    [AvaloniaFact]
    public async Task A_failed_summary_says_so_in_the_conversation_and_a_retry_succeeds()
    {
        await using var app = DesktopHarness.Create();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        app.Client.Knowledge.TruncateNext();

        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.SummaryFailure is not null);
        Assert.Contains("截断", page.Summary.SummaryFailure!.CopyText, StringComparison.Ordinal); // The service's text, in the details.
        Assert.False(page.Summary.HasSummary);

        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.SummaryFailure is null);
    }

    [AvaloniaFact]
    public async Task Summarizing_while_an_answer_is_generated_is_refused_with_a_reason()
    {
        await using var app = DesktopHarness.Create();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        var held = app.Client.Hold("部分");
        page.Composer.Text = "继续";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await held.Started.Task;

        await page.Summary.SummarizeCommand.ExecuteAsync(null);

        Assert.Equal(UiText.SummarizeRejected(Application.Summaries.SummarizeRejection.AnswerInProgress), page.Summary.SummaryNotice);
        held.Release.TrySetResult();
    }

    /// <summary>
    /// A summary body goes through the same pipeline and styles as answers: bold covers exactly its words, and a
    /// paragraph holding only a one-line <c>$$…$$</c> is a centred formula block.
    /// </summary>
    [AvaloniaFact]
    public async Task A_summary_draws_bold_and_a_one_line_display_formula_like_an_answer()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n缆索牵引**适合陡坡**，但缆绳易磨损。\n\n$$P = F\\,v$$\n\n其中 $v$ 是缆绳速度。");
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        await OpenSummaryAsync(app, page);
        window.UpdateLayout();
        var renderer = window.GetVisualDescendants().OfType<SummaryView>().Single().Renderer;

        var formula = Assert.Single(renderer.GetVisualDescendants().OfType<RaTeX.Avalonia.FormulaControl>(), f => f.Classes.Contains("MathBlock"));
        var centre = formula.TranslatePoint(new Point(formula.Bounds.Width / 2, 0), renderer)!.Value.X;
        Assert.InRange(centre, (renderer.Bounds.Width / 2) - 2, (renderer.Bounds.Width / 2) + 2);
        Assert.DoesNotContain(SourceAnchors.Blocks(renderer), b => b.LayoutText.Contains("$$", StringComparison.Ordinal));

        var runs = SourceAnchors.Blocks(renderer).SelectMany(b => b.TextLayout.TextLines).SelectMany(l => l.TextRuns)
            .OfType<Avalonia.Media.TextFormatting.ShapedTextRun>().ToList();
        // Bold in the weight in use (Medium with a bold colour, D-027), plain text lighter.
        var bold = Mindweave.Desktop.Markdown.BoldWeight.Weight;
        Assert.All(runs.Where(r => r.Text.Span.ToString() is "适合陡坡"), r => Assert.Equal(bold, r.Properties.Typeface.Weight));
        Assert.Contains(runs, r => r.Text.Span.ToString() == "适合陡坡");
        Assert.All(runs.Where(r => r.Text.Span.ToString().Contains("缆绳易磨损", StringComparison.Ordinal)), r => Assert.True(r.Properties.Typeface.Weight < bold));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_page_has_one_primary_action_and_adopt_takes_it_only_while_the_candidate_is_on_screen()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n新生成的正文");
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
        var summary = await OpenSummaryAsync(app, page);
        await UiWait.UntilAsync(() => summary.HasCandidate);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        Avalonia.Controls.Button Named(string name) => view.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == name);
        string[] Primaries() =>
            [.. view.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Where(b => b.Classes.Contains("primary") && b.IsEffectivelyVisible).Select(b => b.Name ?? string.Empty)];

        Assert.Equal(["ReturnButton"], Primaries());
        Assert.Contains("secondary", Named("AdoptButton").Classes);

        summary.ShowCandidateCommand.Execute(null);
        window.UpdateLayout();
        Assert.Equal(["AdoptButton"], Primaries());
        Assert.Contains("secondary", Named("ReturnButton").Classes);

        // Renaming takes the bar's place and the candidate steps aside, so the name's save is the one primary.
        Avalonia.Controls.Control Part(string name) => view.GetVisualDescendants().OfType<Avalonia.Controls.Control>().Single(c => c.Name == name);
        summary.BeginRenameCommand.Execute(null);
        window.UpdateLayout();
        Assert.False(Part("ActionBar").IsEffectivelyVisible);
        Assert.True(Part("RenameRow").IsEffectivelyVisible);
        Assert.False(Part("CandidatePanel").IsEffectivelyVisible);
        Assert.Equal(["CommitRenameButton"], Primaries());
        summary.CancelRenameCommand.Execute(null);
        window.UpdateLayout();
        Assert.True(Part("ActionBar").IsEffectivelyVisible);
        Assert.False(Part("RenameRow").IsEffectivelyVisible);
        Assert.Equal(["AdoptButton"], Primaries());

        // The candidate's note is muted inside the notice, not primary text.
        var note = view.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Single(t => t.Name == "CandidateNote");
        Assert.True(Avalonia.Controls.ResourceNodeExtensions.TryFindResource(view, "MutedText", view.ActualThemeVariant, out var muted));
        Assert.Equal(((Avalonia.Media.ISolidColorBrush)muted!).Color, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(note.Foreground).Color);

        // Confirming a discard is a danger step; with no question open the button is plain again.
        summary.DiscardCommand.Execute(null);
        window.UpdateLayout();
        Assert.True(summary.ConfirmationIsDestructive);
        Assert.True(Part("ConfirmationPanel").IsEffectivelyVisible);
        Assert.Contains("danger", Named("ConfirmButton").Classes);
        summary.CancelConfirmationCommand.Execute(null);
        window.UpdateLayout();
        Assert.DoesNotContain("danger", Named("ConfirmButton").Classes);

        // Editing hides the view's bar and the candidate; save is then the one primary.
        summary.ShowCurrentCommand.Execute(null);
        await summary.BeginEditCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.False(Named("ReturnButton").IsEffectivelyVisible);
        Assert.False(view.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Single(b => b.Name == "CandidatePanel").IsEffectivelyVisible);
        Assert.Equal(["SaveEditButton"], Primaries());
        Assert.Equal(UiText.EditingVersion(summary.Shown!.Seq), summary.EditingHeading);
        await summary.DiscardEditCommand.ExecuteAsync(null);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_history_steps_aside_while_editing()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var (summary, _, history) = await OpenSummaryWithHistoryAsync(app, window);
        Assert.True(history.IsEffectivelyVisible);

        // "Set current", delete or view would change the version under the open edit.
        await summary.BeginEditCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.False(history.IsEffectivelyVisible);
        summary.EditBody = "第二版";
        await summary.SaveEditCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.History.Count == 2);
        window.UpdateLayout();
        Assert.True(history.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task History_rows_show_their_parts_and_which_version_is_shown()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var (summary, view, history) = await OpenSummaryWithHistoryAsync(app, window);
        await AddEditedVersionAsync(summary, window);

        Assert.Equal(UiText.HistoryHeadingCount(2), summary.HistoryHeader);
        var current = summary.History[0];
        var first = summary.History[1];
        Assert.Equal((UiText.VersionNumber(2), "当前", true), (current.Number, current.Role, current.IsEdited));
        Assert.Equal((UiText.VersionNumber(1), "历史", false), (first.Number, first.Role, first.IsEdited));
        Assert.Equal(UiText.VersionCoverage(first.Version), first.Coverage);
        Assert.True(current.IsShown);
        Assert.False(first.IsShown);

        summary.ShowVersionCommand.Execute(first.Id);
        Assert.True(first.IsShown);
        Assert.False(current.IsShown);

        // The shown row's neutral badges (已读, 手改) get the page surface and an outline against the row highlight.
        history.IsExpanded = true;
        summary.ShowVersionCommand.Execute(current.Id);
        window.UpdateLayout();
        var shownRow = view.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Single(b => b.Classes.Contains("history-row") && b.Classes.Contains("shown"));
        var neutral = shownRow.GetVisualDescendants().OfType<Avalonia.Controls.Border>()
            .Where(b => b.Classes.Contains("badge") && !b.Classes.Contains("accent") && !b.Classes.Contains("warning") && b.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(neutral);
        Assert.True(Avalonia.Controls.ResourceNodeExtensions.TryFindResource(view, "OutlineBrush", view.ActualThemeVariant, out var outline));
        Assert.All(neutral, b =>
        {
            Assert.Equal(new Thickness(1), b.BorderThickness);
            Assert.Equal(((Avalonia.Media.ISolidColorBrush)outline!).Color, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(b.BorderBrush).Color);
        });
        var otherRow = view.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Single(b => b.Classes.Contains("history-row") && !b.Classes.Contains("shown"));
        Assert.All(otherRow.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Where(b => b.Classes.Contains("badge")), b => Assert.Equal(default, b.BorderThickness));
        window.Close();
    }

    /// <summary>
    /// Low finding gap-summary-4: a reload (the page's own read mark about 8 s after opening, a rename, a naming result)
    /// keeps the versions the user ticked; it used to clear them and disable "delete selected".
    /// </summary>
    [AvaloniaFact]
    public async Task Ticked_versions_stay_ticked_when_the_page_reloads()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var (summary, _, _) = await OpenSummaryWithHistoryAsync(app, window);
        await AddEditedVersionAsync(summary, window);
        var older = summary.History.Single(h => !h.IsCurrent).Id;
        summary.History.Single(h => h.Id == older).IsSelected = true;
        Assert.True(summary.HasSelectedVersions);

        summary.BeginRenameCommand.Execute(null);
        summary.RenameText = "改过的名字";
        await summary.CommitRenameCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.DisplayName == "改过的名字");

        Assert.True(summary.History.Single(h => h.Id == older).IsSelected);
        Assert.False(summary.History.Single(h => h.IsCurrent).IsSelected);
        Assert.True(summary.HasSelectedVersions);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Deleting_history_waits_for_a_tick_and_confirms_with_a_danger_button()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var (summary, view, history) = await OpenSummaryWithHistoryAsync(app, window);
        await AddEditedVersionAsync(summary, window);
        history.IsExpanded = true;
        window.UpdateLayout();
        var first = summary.History[1];

        // Delete waits for a tick, in the model and on the button itself.
        var delete = view.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "DeleteSelectedButton");
        Assert.False(summary.HasSelectedVersions);
        Assert.False(delete.IsEffectivelyEnabled);
        first.IsSelected = true;
        Assert.True(summary.HasSelectedVersions);
        Assert.True(delete.IsEffectivelyEnabled);
        first.IsSelected = false;
        Assert.False(summary.HasSelectedVersions);
        Assert.False(delete.IsEffectivelyEnabled);

        // Deleting is a destructive question; its confirm button is a danger one.
        first.IsSelected = true;
        summary.DeleteSelectedCommand.Execute(null);
        window.UpdateLayout();
        Assert.True(summary.ConfirmationIsDestructive);
        Assert.Contains("danger", view.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "ConfirmButton").Classes);
        summary.CancelConfirmationCommand.Execute(null);
        window.Close();
    }

    [Fact]
    public void Times_are_shown_as_a_chinese_date_and_a_24_hour_clock_in_local_time()
    {
        var local = new DateTime(2026, 3, 14, 9, 30, 0, DateTimeKind.Local);
        var at = new DateTimeOffset(local);
        Assert.Equal("2026年3月14日 09:30", UiText.FormatTime(at));
        Assert.Equal("2026年3月14日 09:30", UiText.FormatTime(at.ToUniversalTime()));
        Assert.Equal("2026年11月5日 21:05", UiText.FormatTime(new DateTimeOffset(new DateTime(2026, 11, 5, 21, 5, 0, DateTimeKind.Local))));
        Assert.DoesNotContain("PM", UiText.FormatTime(at.AddHours(5)), StringComparison.Ordinal);
    }

    /// <summary>Health check 2026-11-12, requirements-2: "mark unread" sticks for the opening it was set in.</summary>
    [AvaloniaFact]
    public async Task Marking_a_read_summary_unread_is_not_undone_by_the_next_progress_report()
    {
        var clock = ManualTime.Running();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<TimeProvider>(clock));
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);
        await ReadToTheEndAsync(summary, clock);

        await summary.ToggleReadCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !summary.ShownIsRead);
        clock.Advance(TimeSpan.FromSeconds(1));
        await summary.ReportProgressAsync(1.0, null);

        Assert.False(Detail(app, summary.Node).ReadState(summary.Shown!.Id).IsRead);
        Assert.False(summary.ShownIsRead);
    }

    /// <summary>Health check 2026-11-12, gap-summary-2: adopting a candidate without viewing it does not mark it read.</summary>
    [AvaloniaFact]
    public async Task An_adopted_candidate_not_yet_viewed_starts_unread()
    {
        var clock = ManualTime.Running();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<TimeProvider>(clock));
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);
        await ReadToTheEndAsync(summary, clock);

        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n新生成的正文");
        summary.ReturnToConversationCommand.Execute(null);
        page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
        summary = await OpenSummaryAsync(app, page);
        await UiWait.UntilAsync(() => summary.HasCandidate);
        Assert.False(summary.ShownIsCandidate);

        await summary.AdoptCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !summary.HasCandidate && summary.ShownIsCurrent);
        await summary.ReportProgressAsync(1.0, null);

        Assert.False(Detail(app, summary.Node).ReadState(summary.Shown!.Id).IsRead);
    }

    /// <summary>Requirements §4, reading position (ch04-06-G3): a summary opens again at the place last read.</summary>
    [AvaloniaFact]
    public async Task A_long_summary_opens_again_at_the_place_last_read()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        var body = string.Join("\n\n", Enumerable.Range(1, 60).Select(i => $"第 {i} 段：缆索牵引适合陡坡，但缆绳易磨损，需要定期检查与更换。"));
        app.Client.Knowledge.Replies.Enqueue($"标题：{FakeChatClient.DefaultSummaryTitle}\n\n{body}");
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);
        window.UpdateLayout();
        var scroller = SummaryScroller(window);
        Assert.True(scroller.Extent.Height > 3 * scroller.Viewport.Height, $"extent {scroller.Extent.Height}, viewport {scroller.Viewport.Height}");

        // Scroll to about the middle and leave; the view reports the place as it is taken off screen.
        var left = (scroller.Extent.Height - scroller.Viewport.Height) / 2;
        scroller.Offset = new Vector(0, left);
        window.UpdateLayout();
        var version = summary.Shown!.Id;
        summary.ReturnToConversationCommand.Execute(null);
        await UiWait.UntilAsync(() => Detail(app, summary.Node).ReadState(version).Locator is { } l && double.Parse(l, System.Globalization.CultureInfo.InvariantCulture) > 0);

        window.Close();

        // Reopened after the app starts again (requirements §6.3: reading positions are restored after reopening).
        await app.RestartAsync();
        window = app.ShowWindow();
        var conversation = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await conversation.Loaded;
        var again = await OpenSummaryAsync(app, conversation);
        Assert.NotSame(summary, again);
        window.UpdateLayout();
        scroller = SummaryScroller(window);
        await UiWait.UntilAsync(() => scroller.Offset.Y > 0);
        Assert.InRange(scroller.Offset.Y, left - scroller.Viewport.Height, left + scroller.Viewport.Height);
        window.Close();
    }

    /// <summary>
    /// Requirements §10.12 item 1: at 200 percent on a small screen the page is 720 × 437.5, and the header (tags, a wrapped
    /// action bar, links, the candidate) takes most of it. The open history still shows a whole row and the text keeps a few
    /// lines; the page scrolls as a whole for the rest. It used to squeeze both to nothing (found on Linux, whose Chinese
    /// lines are taller). At the window's first size the page fits and does not scroll.
    /// </summary>
    [AvaloniaFact]
    public async Task On_a_short_page_the_open_history_shows_a_whole_row_and_the_text_keeps_a_few_lines()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var seed = await Scenes.SeedAsync(app, summaries: true);
        await Scenes.LinkGalleryAsync(app, seed);
        await Scenes.OpenSummaryAsync(app, window, seed.Nodes[seed.Gauge]);
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        var panel = UiTree.Find<Avalonia.Controls.Expander>(view, "HistoryPanel");
        panel.IsExpanded = true;
        window.MinHeight = 0;
        (window.Width, window.Height) = (720, 437.5);
        await Scenes.SettleAsync(window);
        Assert.Equal(437.5, window.ClientSize.Height, 0.5);
        var history = panel.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().First();
        var row = history.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Classes.Contains("history-row"));
        Assert.True(history.Viewport.Height >= row.Bounds.Height, $"history {history.Viewport.Height}, row {row.Bounds.Height}");
        Assert.True(SummaryScroller(window).Viewport.Height >= 100, $"text {SummaryScroller(window).Viewport.Height}");
        var page = UiTree.Find<Avalonia.Controls.ScrollViewer>(view, "PageScroller");
        Assert.True(page.Extent.Height > page.Viewport.Height, $"page {page.Extent.Height} in {page.Viewport.Height}");

        (window.Width, window.Height) = (1100, 720);
        await Scenes.SettleAsync(window);
        Assert.Equal(page.Viewport.Height, page.Extent.Height, 0.5);
        window.Close();
    }

    private static Avalonia.Controls.ScrollViewer SummaryScroller(Avalonia.Controls.Window window) =>
        window.GetVisualDescendants().OfType<SummaryView>().Single().GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().Single(s => s.Name == "Scroller");

    private static async Task ReadToTheEndAsync(SummaryViewModel summary, ManualTime clock)
    {
        await summary.ReportProgressAsync(1.0, null);
        clock.Advance(SummaryRules.MinimumReadTime + TimeSpan.FromSeconds(1));
        await summary.ReportProgressAsync(1.0, null);
        Assert.True(summary.ShownIsRead);
    }

    private static Application.Storage.SummaryDetail Detail(DesktopHarness app, SummaryNodeId node) =>
        app.Services.GetRequiredService<Application.Summaries.SummaryService>().GetAsync(node, CancellationToken.None).Result!;

    /// <summary>A conversation summarized once, its summary page open and laid out; returns the page, its view and the history panel.</summary>
    private static async Task<(SummaryViewModel Summary, SummaryView View, Avalonia.Controls.Expander History)> OpenSummaryWithHistoryAsync(DesktopHarness app, Avalonia.Controls.Window window)
    {
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await page.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Summary.HasSummary && page.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, page);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        var history = view.GetVisualDescendants().OfType<Avalonia.Controls.Expander>().Single(e => e.Name == "HistoryPanel");
        return (summary, view, history);
    }

    /// <summary>Saves an edit, so the history lists the edited version 2 (current) over the generated version 1.</summary>
    private static async Task AddEditedVersionAsync(SummaryViewModel summary, Avalonia.Controls.Window window)
    {
        await summary.BeginEditCommand.ExecuteAsync(null);
        window.UpdateLayout();
        summary.EditBody = "第二版";
        await summary.SaveEditCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => summary.History.Count == 2);
        window.UpdateLayout();
    }

    private static async Task<SummaryViewModel> OpenSummaryAsync(DesktopHarness app, ConversationViewModel page)
    {
        await UiWait.UntilAsync(() => page.Summary.HasSummary);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        return summary;
    }
}
