using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Mindweave.Application.Languages;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Taking a question back (requirements v0.50 §6.2, D-061): the last question whose answer did not complete offers
/// 撤回并编辑; it goes back into the input box, and with its attempts folds into one quiet line 「已撤回的提问」 that opens
/// to show them dimmed. A draft already in the input box is replaced only after the user confirms.
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class TakeBackUiTests
{
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public async Task A_question_taken_back_returns_to_the_input_and_folds_into_one_line(UiLanguage language)
    {
        try
        {
            CurrentLanguage.Set(language);
            var en = language == UiLanguage.English ? "-en" : string.Empty;
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow();
            var page = await FailedAsync(app);
            window.UpdateLayout();

            // Only the last question, whose answer failed, offers it.
            Assert.False(page.Messages[0].CanTakeBack);
            Assert.True(page.Messages[2].CanTakeBack);
            await UiWait.UntilAsync(() => Row(app, page).Mark == ConversationMark.NeedsAttention);
            var button = Visible<Button>(window, "TakeBackButton");
            Assert.Same(page.Messages[2], button.DataContext);
            Screenshots.Capture(window, "take-back-offered" + en);

            // An icon after copy, named in its tip; a completed question has copy alone.
            var meta = QuestionMeta(window, page.Messages[2]);
            Assert.Equal(["QuestionTime", "QuestionCopy", "TakeBackButton"], meta.Children.Where(c => c.IsVisible).Select(c => c.Name));
            Assert.IsType<PathIcon>(button.Content);
            Assert.StartsWith(UiText.TakeBack, (string?)ToolTip.GetTip(button));
            Assert.Equal(["QuestionTime", "QuestionCopy"], QuestionMeta(window, page.Messages[0]).Children.Where(c => c.IsVisible).Select(c => c.Name));
            Screenshots.Capture(window, (Control)meta.Parent!, "take-back-row" + en);
            Screenshots.Capture(window, (Control)QuestionMeta(window, page.Messages[0]).Parent!, "take-back-row-completed" + en);

            UiInput.Click(window, button);
            await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);

            // The failure was dealt with by taking it back: the sidebar no longer asks for attention.
            await UiWait.UntilAsync(() => Row(app, page).Mark == ConversationMark.None);
            window.UpdateLayout();
            Assert.Equal("蒸汽机车谁造的", page.Composer.Text);
            Assert.False(page.Messages[2].ShowsContent);
            Assert.False(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanRetry);
            Assert.False(page.Messages[2].CanTakeBack);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "TakeBackButton" && b.IsEffectivelyVisible);
            Assert.DoesNotContain(Bubbles(window), b => b == "蒸汽机车谁造的");
            Screenshots.Capture(window, "take-back-folded" + en);

            // Sent again, edited: it follows the folded line.
            app.Client.Reply("第一台实用的蒸汽机车由理查德·特里维西克在 1804 年造出。");
            page.Composer.Text = "第一台蒸汽机车是谁造的？";
            await page.Composer.SendCommand.ExecuteAsync(null);
            await UiWait.StoredAsync(page, 5, MessageState.Complete);
            window.UpdateLayout();
            Assert.Same(page.Messages[2].TakenBack, page.Messages[3].TakenBack);
            Assert.True(page.Messages[4].ShowsContent);
            Screenshots.Capture(window, "take-back-sent-again" + en);

            var line = Visible<Button>(window, "TakenBackLine");
            line.Command!.Execute(null);
            window.UpdateLayout();
            Assert.True(page.Messages[2].ShowsContent);
            Assert.True(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanBranch);
            Assert.Contains(Bubbles(window), b => b == "蒸汽机车谁造的");
            Assert.Equal(UiText.TakenBackHide, ToolTip.GetTip(line));
            Screenshots.Capture(window, "take-back-open" + en);
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [AvaloniaFact]
    public async Task A_draft_in_the_input_is_replaced_only_after_confirming()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await FailedAsync(app);
        page.Composer.Text = "还没写完的草稿";

        page.TakeBackCommand.Execute(page.Messages[2]);
        Assert.Equal(UiText.TakeBackReplaceConfirm, page.Lifecycle.Confirmation?.Message);
        page.Lifecycle.CancelConfirmationCommand.Execute(null);
        Assert.Equal("还没写完的草稿", page.Composer.Text);
        Assert.False(page.Messages[2].IsTakenBack);

        page.TakeBackCommand.Execute(page.Messages[2]);
        await page.Lifecycle.ConfirmCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);
        Assert.Equal("蒸汽机车谁造的", page.Composer.Text);
        window.Close();
    }

    /// <summary>Until it has a title, the page is named by the first question that stands, as the sidebar names it (P5-2).</summary>
    [AvaloniaFact]
    public async Task Until_it_has_a_title_the_page_is_named_by_a_question_that_stands()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        app.Client.Titles.FailNext(GenerationErrorKind.Unauthorized, 20);
        app.Client.Fail(GenerationErrorKind.Network, "connection reset", ["第一台蒸汽机车由"]);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.Composer.Text = "蒸汽机车谁造的";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        await UiWait.StoredAsync(page, 1, MessageState.Failed);
        await UiWait.UntilAsync(() => page.Messages[0].CanTakeBack);
        page.TakeBackCommand.Execute(page.Messages[0]);
        await UiWait.UntilAsync(() => page.Messages[0].IsTakenBack);

        app.Client.Reply("理查德·特里维西克。");
        page.Composer.Text = "第一台蒸汽机车是谁造的？";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.StoredAsync(page, 3, MessageState.Complete);

        Assert.Equal("第一台蒸汽机车是谁造的？", page.DisplayTitle);
        window.Close();
    }

    /// <summary>
    /// A branch made from an attempt stays readable after its question is taken back (§6.2): going back to its source opens
    /// the folded line, so the passage is shown, not the closed line 「已撤回的提问」 (ch04-06-G4).
    /// </summary>
    [AvaloniaFact]
    public async Task Going_back_to_a_source_in_a_turn_taken_back_opens_the_turn()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await FailedAsync(app);
        await CurrentView(window).Restored;
        await UiWait.AnswersRenderedAsync(window);
        var attempt = CurrentView(window).GetVisualDescendants().OfType<AnswerView>().Single(a => a.DataContext == page.Messages[3]);
        var block = SourceAnchors.Blocks(attempt.Renderer).Single(b => b.LayoutText.Contains("蒸汽机车", StringComparison.Ordinal));
        var start = block.LayoutText.IndexOf("蒸汽机车", StringComparison.Ordinal);
        (block.SelectionStart, block.SelectionEnd) = (start, start + "蒸汽机车".Length);
        Assert.True(await page.CreateBranchAsync(Assert.IsType<BranchSelection>(attempt.CaptureSelection())));
        var child = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        Assert.NotEqual(page.Id, child.Id);
        await child.Loaded;

        app.Workbench.GoBack();
        var parent = await ShownAsync(app, window, page.Id);
        parent.TakeBackCommand.Execute(parent.Messages[2]);
        await UiWait.UntilAsync(() => parent.Messages[2].IsTakenBack);

        app.ShellPage.Conversations.OpenCommand.Execute(app.ShellPage.Conversations.Items.Single(i => i.Id == child.Id));
        var branch = await ShownAsync(app, window, child.Id);
        branch.ReturnToSourceCommand.Execute(null);
        var source = await ShownAsync(app, window, page.Id);

        Assert.True(source.Messages[2].TakenBack!.IsOpen);
        Assert.True(source.Messages[3].ShowsContent);
        Assert.Null(source.SourceNotice);
        var highlighted = Assert.Single(CurrentView(window).GetVisualDescendants().OfType<MarkdownTextBlock>(), b => b.Highlights.TryGetValue("branch-source", out _));
        Assert.True(highlighted.IsEffectivelyVisible);
        var scroller = Scroller(window);
        var top = highlighted.TranslatePoint(default, scroller)!.Value.Y;
        Assert.InRange(top, -highlighted.Bounds.Height, scroller.Viewport.Height);
        Screenshots.Capture(window, "take-back-source-opened");
        window.Close();
    }

    /// <summary>
    /// A reading place inside a turn taken back is restored inside it on a new page of the conversation (opened from the
    /// sidebar, after a language switch or a restart), not on its closed line; a place at the line leaves it closed.
    /// </summary>
    [AvaloniaFact]
    public async Task A_reading_place_inside_a_turn_taken_back_opens_it_on_a_new_page()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await FailedAsync(app, "第一台蒸汽机车由" + Paragraphs("尝试"), "铁路源于矿山里的轨道运输。" + Paragraphs("回答"));
        page.TakeBackCommand.Execute(page.Messages[2]);
        await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);
        app.Client.Reply("第一台实用的蒸汽机车由理查德·特里维西克在 1804 年造出。" + Paragraphs("重答"));
        page.Composer.Text = "第一台蒸汽机车是谁造的？";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.StoredAsync(page, 5, MessageState.Complete);
        await UiWait.AnswersRenderedAsync(window);

        // Read at the closed line: it is shown either way, so a new page leaves the turn closed.
        await ReadAtAsync(window, page, 2, () => RowTop(window, 2));
        page = await ReopenedAsync(app, window, page);
        Assert.False(page.Messages[2].TakenBack!.IsOpen);
        Assert.InRange(RowTop(window, 2), 0, ReadingLine);

        // Opened by its line and read inside the attempt: a new page opens the turn and puts the reader back there.
        page.Messages[2].TakenBack!.ToggleCommand.Execute(null);
        await UiWait.AnswersRenderedAsync(window);
        await ReadAtAsync(window, page, 3, () => ParagraphTop(window, page, "尝试第 10 段"));
        page = await ReopenedAsync(app, window, page);
        Assert.True(page.Messages[2].TakenBack!.IsOpen);
        Assert.True(page.Messages[3].ShowsContent);
        Assert.InRange(ParagraphTop(window, page, "尝试第 10 段"), 0, ReadingLine);
        window.Close();
    }

    private const double ReadingLine = 8;

    private static string Paragraphs(string label) =>
        string.Concat(Enumerable.Range(1, 30).Select(i => $"\n\n{label}第 {i} 段：铁路的历史很长，这一段讲早期机车在矿山轨道上的试验与改进。"));

    private static double RowTop(Window window, int row) =>
        Find<ItemsControl>(CurrentView(window), "MessageList").ContainerFromIndex(row)!.TranslatePoint(default, Scroller(window))!.Value.Y;

    private static double ParagraphTop(Window window, ConversationViewModel page, string text)
    {
        var answer = CurrentView(window).GetVisualDescendants().OfType<AnswerView>().Single(a => a.DataContext == page.Messages[3]);
        var block = SourceAnchors.Blocks(answer.Renderer).Single(b => b.LayoutText.Contains(text, StringComparison.Ordinal));
        return block.TranslatePoint(default, Scroller(window))!.Value.Y;
    }

    /// <summary>Scrolls what <paramref name="top"/> measures to just above the reading line and waits until the place is kept at <paramref name="row"/>.</summary>
    private static async Task ReadAtAsync(Window window, ConversationViewModel page, int row, Func<double> top)
    {
        var scroller = Scroller(window);
        scroller.Offset = new Vector(0, scroller.Offset.Y + top() - ReadingLine + 2);
        window.UpdateLayout();
        await UiWait.UntilAsync(() => !CurrentView(window).IsPositionPending);
        Assert.Equal(page.Messages[row].Id, (await page.CurrentPositionAsync())?.Message);
    }

    /// <summary>The conversation opened again from the sidebar after another page: a new page, placed at its reading position.</summary>
    private static async Task<ConversationViewModel> ReopenedAsync(DesktopHarness app, Window window, ConversationViewModel page)
    {
        app.ShellPage.Conversations.NewCommand.Execute(null);
        await UiWait.UntilAsync(() => app.Workbench.CurrentPage is NewConversationViewModel);
        app.ShellPage.Conversations.OpenCommand.Execute(Row(app, page));
        var reopened = await ShownAsync(app, window, page.Id);
        Assert.NotSame(page, reopened);
        await UiWait.AnswersRenderedAsync(window);
        return reopened;
    }

    private static async Task<ConversationViewModel> ShownAsync(DesktopHarness app, Window window, ConversationId id)
    {
        await UiWait.UntilAsync(() => app.Workbench.CurrentPage is ConversationViewModel page && page.Id == id);
        var current = (ConversationViewModel)app.Workbench.CurrentPage!;
        await current.Loaded;
        await UiWait.UntilAsync(() => CurrentView(window).DataContext == current && CurrentView(window).Restored.IsCompleted);
        window.UpdateLayout();
        return current;
    }

    /// <summary>A conversation whose first question was answered and whose second failed after half a sentence, or after <paramref name="attempt"/>.</summary>
    private static async Task<ConversationViewModel> FailedAsync(DesktopHarness app, string attempt = "第一台蒸汽机车由", string answer = "铁路源于矿山里的轨道运输。")
    {
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        app.Client.Reply(answer);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.Composer.Text = "火车是怎么发明的？";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        await UiWait.StoredAsync(page, 1, MessageState.Complete);

        app.Client.Fail(GenerationErrorKind.Network, "connection reset", [attempt]);
        page.Composer.Text = "蒸汽机车谁造的";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.StoredAsync(page, 3, MessageState.Failed);
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[2].CanTakeBack);
        return page;
    }

    private static ConversationItemViewModel Row(DesktopHarness app, ConversationViewModel page) =>
        app.ShellPage.Conversations.Items.Single(i => i.Id == page.Id);

    private static T Visible<T>(Window window, string name)
        where T : Control =>
        CurrentView(window).GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static StackPanel QuestionMeta(Window window, MessageItemViewModel question) =>
        CurrentView(window).GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "QuestionMeta" && p.DataContext == question);

    private static List<string?> Bubbles(Window window) =>
        [.. CurrentView(window).GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible && t.Parent is Border { Classes: var c } && c.Contains("question")).Select(t => t.Text)];
}
