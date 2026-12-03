using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Reading;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Quoting step 1 (requirements §10.11.1, D-054) through the real window: 引用 beside 创建分支 on a selection, the numbered
/// list in the composer with notes, the quotes above a sent question leading back to their passages, an answer's [n] of a
/// quote, and the list kept like the draft's words. Only the AI service is faked.
/// </summary>
public class QuoteUiTests
{
    private const string Answer =
        "蒸汽机车由**斯蒂芬森**改良，铁路随后在英国普及。\n\n轨距定为 1435 毫米，据说来自马车的轮距。\n\n第一条公共铁路在 1825 年通车。";

    [AvaloniaFact]
    public async Task A_quoted_passage_goes_with_the_question_numbered_and_leads_back_to_where_it_was()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        var page = await StartConversationAsync(app, window);
        var answerId = page.Messages[1].Id;

        // 引用 sits beside 创建分支 and adds the selection as [1], then [2]; a note goes on the first.
        await QuoteAsync(window, "铁路随后", "quotes-selection-card");
        await QuoteAsync(window, "1435 毫米");
        Assert.Equal([("[1]", "铁路随后"), ("[2]", "1435 毫米")], page.Composer.Quotes.Select(q => (q.Label, q.Text)));
        Assert.All(page.Composer.Quotes, q => Assert.Equal(answerId, q.Block.Passage!.Message));
        page.Composer.Quotes[0].Note = "为什么这么快？";
        page.Composer.Text = "比较 [1] 和 [2]。";
        window.UpdateLayout();
        Screenshots.Capture(window, "quotes-composer");

        app.Client.Reply("如 [1] 所说，铁路普及很快；[2] 则是历史的偶然。");
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[3].State == MessageState.Complete);

        // The model got them as numbered material, the note with its quote, before the user's words.
        var turn = Testing.FakeChatClient.Dialogue(app.Client.Requests.Last(Testing.FakeChatClient.IsAnswer))[^1].Content;
        Assert.Contains("> 铁路随后", turn, StringComparison.Ordinal);
        Assert.Contains("为什么这么快？", turn, StringComparison.Ordinal);
        Assert.EndsWith("比较 [1] 和 [2]。", turn, StringComparison.Ordinal);

        // They left the composer with the question and show above its words, numbered, with the note.
        Assert.Empty(page.Composer.Quotes);
        var question = page.Messages[2];
        Assert.Equal([1, 2], question.Quotes.Select(q => q.Number));
        Assert.Equal("比较 [1] 和 [2]。", question.Body);
        Assert.True(question.Quotes[0].HasNote);
        await UiWait.UntilAsync(() => TryAnswer(window) is { IsLayoutCurrent: true } a && a.DataContext == page.Messages[3]);
        window.UpdateLayout();
        Screenshots.Capture(window, "quotes-sent");

        // The answer's [1] and [2] are links to the quotes, though it searched nothing (D-054).
        Assert.Equal([1, 2], page.Messages[3].CitationNumbers.Order());
        Assert.True(page.Messages[3].OpenCitation(1));

        // A quote leads back to its passage, selected and highlighted like a branch's source.
        question.Quotes[0].GoCommand.Execute(null);
        window.UpdateLayout();
        var highlighted = Assert.Single(HighlightedBlocks(window));
        Assert.True(highlighted.Highlights.TryGetValue("branch-source", out var highlight));
        var range = Assert.Single(highlight!.Ranges);
        Assert.Equal("铁路随后", highlighted.LayoutText.Substring(range.Start, range.Length));
        Assert.Null(page.SourceNotice);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Removing_a_quote_renumbers_the_rest_quotes_alone_can_be_sent_and_a_full_list_refuses_more()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        var page = await StartConversationAsync(app, window);
        var composer = page.Composer;

        Assert.True(composer.AddQuote(new QuoteBlock(0, "甲", null)));
        Assert.True(composer.AddQuote(new QuoteBlock(0, "乙", "批注")));
        Assert.True(composer.SendCommand.CanExecute(null));
        composer.Quotes[0].RemoveCommand.Execute(null);
        Assert.Equal([(1, "乙", "批注")], composer.Quotes.Select(q => (q.Number, q.Text, q.Note)));

        for (var i = composer.Quotes.Count; i < ConversationService.MaxQuotes; i++)
        {
            Assert.True(composer.AddQuote(new QuoteBlock(0, "q" + i, null)));
        }

        Assert.False(composer.AddQuote(new QuoteBlock(0, "one more", null)));
        Assert.Equal(ConversationService.MaxQuotes, composer.Quotes.Count);
        Assert.Equal(UiText.SendRejected(SendRejection.TooManyQuotes), composer.Notice);

        // Back to one quote and no words: it is sent as the question.
        while (composer.Quotes.Count > 1)
        {
            composer.Quotes[^1].RemoveCommand.Execute(null);
        }

        app.Client.Reply("这是对引用本身的回答。");
        await composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[3].State == MessageState.Complete);
        Assert.Equal(["乙"], page.Messages[2].Quotes.Select(q => q.Text));
        Assert.False(page.Messages[2].ShowsQuestionBubble);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_composers_quotes_are_kept_and_follow_the_draft_between_pages_of_one_conversation()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        var id = (await StartConversationAsync(app, window)).Id;
        var otherId = (await StartConversationAsync(app, window)).Id;
        var first = await OpenAsync(app, id);

        // Kept like the draft's words: stored shortly after, with the note.
        first.Composer.AddQuote(new QuoteBlock(0, "铁路随后", null));
        first.Composer.Quotes[0].Note = "关键";
        Assert.True(await app.Services.GetRequiredService<IReadingState>().FlushAsync());
        var stored = await app.Services.GetRequiredService<IReadingStateStore>().GetDraftQuotesAsync(id, ViewerSlotKey.Primary, CancellationToken.None);
        Assert.Equal([(1, "铁路随后", "关键")], stored.Select(q => (q.Number, q.Text, q.Note)));

        // A second page of the same conversation shows them; one added there shows on the first when it is shown again.
        await OpenAsync(app, otherId);
        var second = await OpenAsync(app, id);
        Assert.NotSame(first, second);
        Assert.Equal(["铁路随后"], second.Composer.Quotes.Select(q => q.Text));
        second.Composer.AddQuote(new QuoteBlock(0, "1825 年", null));
        app.Workbench.GoBack();
        app.Workbench.GoBack();
        Assert.Same(first, app.Workbench.CurrentPage);
        await UiWait.UntilAsync(() => first.Composer.Quotes.Count == 2);

        // Sent from another page, they are not left in this one.
        await OpenAsync(app, otherId);
        var third = await OpenAsync(app, id);
        await UiWait.UntilAsync(() => third.Composer.Quotes.Count == 2);
        app.Client.Reply("好的。");
        third.Composer.Text = "解释一下";
        await third.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => third.Messages.Count == 4 && !third.Messages[3].IsInProgress);
        app.Workbench.GoBack();
        app.Workbench.GoBack();
        Assert.Same(first, app.Workbench.CurrentPage);
        await UiWait.UntilAsync(() => first.Composer.Quotes.Count == 0);
        window.Close();
    }

    private static async Task<MainWindow> OpenAsync(DesktopHarness app)
    {
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("火车历史");
        await app.ConfigureModelAsync();
        window.UpdateLayout();
        return window;
    }

    private static async Task<ConversationViewModel> OpenAsync(DesktopHarness app, ConversationId id)
    {
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(id)));
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        await UiWait.UntilAsync(() => page.Messages.Count >= 2);
        return page;
    }

    private static async Task<ConversationViewModel> StartConversationAsync(DesktopHarness app, Window window)
    {
        app.Client.Reply(Answer);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.Composer.Text = "火车是怎么发明的？";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].CanBranch);
        await CurrentView(window).Restored;
        window.UpdateLayout();
        return page;
    }

    /// <summary>Drags across <paramref name="quote"/> in the page's last answer and clicks 引用 on the card beside it.</summary>
    private static async Task QuoteAsync(Window window, string quote, string? screenshot = null)
    {
        await UiWait.UntilAsync(() => TryAnswer(window) is { IsLayoutCurrent: true, DataContext: MessageItemViewModel { CanBranch: true } });
        await UiInput.PastDoubleClickAsync();
        window.UpdateLayout();
        var answer = TryAnswer(window)!;
        Select(window, answer, quote);
        Assert.True(answer.BranchButton.IsEffectivelyVisible);
        Assert.True(answer.QuoteButton.IsEffectivelyVisible);
        if (screenshot is not null)
        {
            Screenshots.Capture(window, screenshot);
        }

        answer.QuoteButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(answer.SelectionActions.IsVisible);
    }

    private static void Select(Window window, AnswerView answer, string quote)
    {
        var block = SourceAnchors.Blocks(answer.Renderer).First(b => b.LayoutText.Contains(quote, StringComparison.Ordinal));
        block.BringIntoView();
        window.UpdateLayout();
        var start = block.LayoutText.IndexOf(quote, StringComparison.Ordinal);
        var end = start + quote.Length;
        var from = block.GetTextRangeBoundsInControl(start, 1)[0];
        var to = block.GetTextRangeBoundsInControl(end, 1)[0];
        var down = block.TranslatePoint(new Point(from.X + 1, from.Center.Y), window)!.Value;
        var up = block.TranslatePoint(new Point(to.X + 1, to.Center.Y), window)!.Value;
        window.MouseDown(down, MouseButton.Left);
        window.MouseMove(up, RawInputModifiers.LeftMouseButton);
        window.MouseUp(up, MouseButton.Left);
        window.UpdateLayout();
    }

    private static List<MarkdownTextBlock> HighlightedBlocks(Window window) =>
        [.. CurrentView(window).GetVisualDescendants().OfType<MarkdownTextBlock>().Where(b => b.Highlights.TryGetValue("branch-source", out _))];

    private static AnswerView? TryAnswer(Window window) =>
        CurrentView(window).GetVisualDescendants().OfType<AnswerView>().LastOrDefault(a => a.DataContext is MessageItemViewModel { IsAnswer: true });
}
