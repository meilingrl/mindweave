using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Recaps;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Conversations;
using static Mindweave.Desktop.Tests.UiTree;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Recaps where the user comes back (requirements §10.10.3; return-and-review.md R3, R4): the questions left open on the
/// new exploration page, above the recommended questions, each naming its conversation; a click on one there or in the
/// network's details opens its own conversation with it, unsent; “不感兴趣” ends it; an archived conversation's questions
/// leave the page. A branch's entry in its parent carries the branch's recap.
/// </summary>
public class RecapReturnUiTests
{
    [AvaloniaFact]
    public async Task Open_questions_are_listed_above_the_recommended_ones_and_lead_back_to_their_conversation()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 820);
        await RecommendedQuestionsUiTests.SeedAsync(app);
        var root = await ConversationAsync(app, "火车是怎么发明的？");
        var sibling = await ConversationAsync(app, "铁轨用什么做？");
        var at = DateTimeOffset.UtcNow;
        await SaveAsync(app, root, ["火车起源于矿山运输"], ["早期火车有多快？"], at);
        await SaveAsync(app, sibling, ["铁轨先是木头，后来是铁和钢"], ["为什么铁轨是钢的？", "铁轨的间距是怎么定的？"], at.AddMinutes(1));
        // Every answer seen: the hints they pop up would cover the rows' crosses.
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        foreach (var conversation in await app.Services.GetRequiredService<ConversationService>().ListAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None))
        {
            await UiWait.UntilAsync(() => marks.IsUnread(conversation.Conversation.Id));
            marks.MarkSeen(conversation.Conversation.Id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);

        var (page, view) = await RecommendedQuestionsUiTests.OpenAsync(app, window);
        await page.OpenQuestionsLoaded;
        window.UpdateLayout();

        // Newest recap first, each recap's questions in its order, at most three; each names its conversation.
        Assert.Equal(["为什么铁轨是钢的？", "铁轨的间距是怎么定的？", "早期火车有多快？"], page.OpenQuestions.Select(q => q.Text));
        var panel = Find<StackPanel>(view, "OpenQuestionPanel");
        Assert.True(panel.IsEffectivelyVisible);
        Assert.True(panel.Bounds.Bottom <= Find<StackPanel>(view, "RecommendationPanel").Bounds.Top);
        var titles = (await app.Services.GetRequiredService<ConversationService>().ListAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None))
            .ToDictionary(c => c.Conversation.Id, c => c.Conversation.Title ?? UiText.NewConversation);
        Assert.Equal(UiText.OpenQuestionFrom(titles[sibling]), page.OpenQuestions[0].ConversationText);
        Assert.Equal(UiText.AskOpenQuestionName("为什么铁轨是钢的？"), AutomationProperties.GetName(Buttons(view, "OpenQuestionButton")[0]));

        // The placeholder stays the first recommended question: an open question belongs to another conversation.
        Assert.Equal(page.Recommendations[0].Question, Assert.Single(page.Composer.GhostSuggestions!));
        Screenshots.Capture(window, "recap-open-questions-new-exploration");

        // 不感兴趣 takes it off at once and for good.
        UiInput.Click(window, Buttons(view, "DismissOpenQuestionButton")[1], hover: true);
        await page.OpenQuestionsLoaded;
        Assert.Equal(["为什么铁轨是钢的？", "早期火车有多快？"], page.OpenQuestions.Select(q => q.Text));
        Assert.Equal(["为什么铁轨是钢的？"], (await app.Services.GetRequiredService<IRecaps>().GetAsync(sibling, CancellationToken.None))!.Questions.Select(q => q.Text));

        // A click opens the question's own conversation with it, and sends nothing.
        var requests = app.Client.Requests.Count;
        window.UpdateLayout();
        UiInput.Click(window, Buttons(view, "OpenQuestionButton")[0]);
        var opened = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        var route = Assert.IsType<ConversationRoute>(opened.Route);
        Assert.Equal(sibling, route.Id);
        Assert.Equal("为什么铁轨是钢的？", route.Ask!.Text);
        await opened.Loaded;
        Assert.Equal("为什么铁轨是钢的？", opened.Composer.Text);
        Assert.Equal(requests, app.Client.Requests.Count);

        // Sent, even edited, it counts as asked: it leaves the list.
        opened.Composer.Text += "说详细一点。";
        await opened.Composer.SendCommand.ExecuteAsync(null);
        await opened.Marking;
        Assert.Empty((await app.Services.GetRequiredService<IRecaps>().GetAsync(sibling, CancellationToken.None))!.Questions);
        await UiWait.UntilAsync(() => page.OpenQuestions.Select(q => q.Text).SequenceEqual(["早期火车有多快？"]));

        // Archiving a conversation takes its questions off the page. The question sent above is in a branch of root: archiving
        // refuses an answer still running there, so it is waited for as stored first.
        await UiWait.AnswersStoredAsync(app.Services.GetRequiredService<ConversationService>(), sibling);
        Assert.True((await app.Services.GetRequiredService<ConversationService>().ArchiveAsync(root, CancellationToken.None)).Archived);
        await UiWait.UntilAsync(() => page.OpenQuestions.Count == 0);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_question_in_the_network_details_opens_its_conversation_with_it_unsent()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (summarized, _, _) = await SummaryNetworkPageTests.SeedAsync(app);
        await SaveAsync(app, summarized, ["火车起源于矿山运输"], ["为什么铁轨是钢的？"], DateTimeOffset.UtcNow);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        network.Select(summarized);
        await network.RecapLoaded;
        window.UpdateLayout();

        var ask = Find<Button>(window, "AskQuestionButton");
        Assert.Equal(UiText.AskOpenQuestionName("为什么铁轨是钢的？"), AutomationProperties.GetName(ask));
        var requests = app.Client.Requests.Count;
        UiInput.Click(window, ask);

        var route = Assert.IsType<ConversationRoute>(Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage).Route);
        Assert.Equal(summarized, route.Id);
        Assert.Equal(network.Recap!.Questions[0].Id, route.Ask!.Id);
        Assert.Equal(requests, app.Client.Requests.Count);

        // Emptied, the input no longer comes from the question: what is sent then leaves it open.
        var opened = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await opened.Loaded;
        Assert.Equal("为什么铁轨是钢的？", opened.Composer.Text);
        opened.Composer.Text = string.Empty;
        opened.Composer.Text = "火车能开多远？";
        await opened.Composer.SendCommand.ExecuteAsync(null);
        await opened.Marking;
        Assert.Equal(["为什么铁轨是钢的？"], (await app.Services.GetRequiredService<IRecaps>().GetAsync(summarized, CancellationToken.None))!.Questions.Select(q => q.Text));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_branch_entry_shows_the_branch_recap_and_follows_it()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, branch, _) = await SummaryNetworkPageTests.SeedAsync(app);
        await SaveAsync(app, branch, ["第一台机车由特里维西克制造", "它跑在矿山的铁轨上"], ["它比马车快多少？"], DateTimeOffset.UtcNow);
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(root)));
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        window.UpdateLayout();

        var entry = Assert.Single(page.Messages.SelectMany(m => m.Branches));
        Assert.Equal("· 第一台机车由特里维西克制造\n· 它跑在矿山的铁轨上", entry.Recap!.KeyPoints);
        Assert.Equal(UiText.BranchOpenQuestions(["它比马车快多少？"]), entry.Recap.Questions);
        Assert.True(Find<TextBlock>(window, "BranchRecapPoints").IsEffectivelyVisible);
        Assert.True(Find<TextBlock>(window, "BranchRecapQuestions").IsEffectivelyVisible);
        Find<TextBlock>(window, "BranchRecapPoints").BringIntoView();
        window.UpdateLayout();
        Screenshots.Capture(window, "recap-branch-entry");

        // The question ends elsewhere: the entry follows, keeping its key points.
        var question = (await app.Services.GetRequiredService<IRecaps>().GetAsync(branch, CancellationToken.None))!.Questions[0];
        Assert.True(await app.Services.GetRequiredService<IRecaps>().EndQuestionAsync(app.Workbench.CurrentWorkspace!.Id, question.Id, OpenQuestionState.Dismissed, CancellationToken.None));
        await UiWait.UntilAsync(() => page.Messages.SelectMany(m => m.Branches).Single().Recap is { HasQuestions: false });
        window.UpdateLayout();
        Assert.False(Find<TextBlock>(window, "BranchRecapQuestions").IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>
    /// Health check 1.0, finding P9-3 (question 20 (b)): a question left open, typed by hand in its conversation rather than
    /// sent from the list, is answered. Nothing ends it, and nothing guesses that it was answered: the recap is older than the
    /// conversation, so the question stays listed, said to be perhaps answered since, on the new exploration page (opened
    /// before, it follows), on the branch's entry and in the network's details. The dot keeps its mark.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public async Task A_question_typed_by_hand_and_answered_stays_listed_as_perhaps_answered_since(string language)
    {
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language == "en" ? UiLanguage.English : UiLanguage.Chinese);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 820);
            var (root, branch, _) = await SummaryNetworkPageTests.SeedAsync(app);
            const string question = "它比马车快多少？";
            await SaveAsync(app, branch, ["第一台机车由特里维西克制造"], [question], DateTimeOffset.UtcNow);
            var (page, _) = await RecommendedQuestionsUiTests.OpenAsync(app, window);
            await page.OpenQuestionsLoaded;
            Assert.False(Assert.Single(page.OpenQuestions).MayBeAnswered);

            // Typed by hand in a plain visit, not filled in from the list, and answered.
            app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(branch)));
            var opened = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await opened.Loaded;
            opened.Composer.Text = question;
            await opened.Composer.SendCommand.ExecuteAsync(null);
            var conversations = app.Services.GetRequiredService<ConversationService>();
            await UiWait.AnswersStoredAsync(conversations, branch);
            await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);

            // The page opened before follows: the question stays, with the note.
            await UiWait.UntilAsync(() => page.OpenQuestions.Count == 1 && page.OpenQuestions[0].MayBeAnswered);
            Assert.Equal(question, page.OpenQuestions[0].Text);
            Assert.Equal(UiText.AskOpenQuestionName(question, mayBeAnswered: true), page.OpenQuestions[0].AskName);
            var (_, view) = await RecommendedQuestionsUiTests.OpenAsync(app, window);
            Assert.True(Find<TextBlock>(view, "OpenQuestionMayBeAnswered").IsEffectivelyVisible);
            Screenshots.Capture(window, $"recap-may-be-answered-new-exploration-{language}");

            // The branch's entry in its parent.
            app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(root)));
            var parent = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await parent.Loaded;
            await UiWait.UntilAsync(() => parent.Messages.SelectMany(m => m.Branches).Single().Recap?.Questions == UiText.BranchOpenQuestions([question], mayBeAnswered: true));
            window.UpdateLayout();
            Find<TextBlock>(window, "BranchRecapQuestions").BringIntoView();
            window.UpdateLayout();
            Screenshots.Capture(window, $"recap-may-be-answered-branch-entry-{language}");

            // The network's details; the dot keeps its mark, as the question is still open.
            var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
            network.Select(branch);
            await network.RecapLoaded;
            window.UpdateLayout();
            Assert.True(network.Recap!.MayBeAnswered);
            Assert.Equal(UiText.AskOpenQuestionName(question, mayBeAnswered: true), network.Recap.Questions[0].AskName);
            Assert.True(Find<TextBlock>(window, "RecapQuestionsMayBeAnswered").IsEffectivelyVisible);
            Assert.True((await app.Services.GetRequiredService<IRecapStore>().MarksAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None))[branch].HasOpenQuestions);
            Screenshots.Capture(window, $"recap-may-be-answered-network-details-{language}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    /// <summary>Chinese always; English only when screenshots are asked for.</summary>
    public static TheoryData<string> Languages =>
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")) ? new() { "zh" } : new() { "zh", "en" };

    [Fact]
    public void A_branch_entry_carries_the_key_points_then_the_open_questions_and_compares_by_value()
    {
        var child = ConversationId.New();
        var recap = new ConversationRecap(
            child,
            ["铁轨先是木头", "后来是钢"],
            [new OpenQuestion(OpenQuestionId.New(), child, "为什么是钢？", OpenQuestionState.Open), new OpenQuestion(OpenQuestionId.New(), child, "间距怎么定？", OpenQuestionState.Open)],
            4,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow);

        var shown = Assert.IsType<BranchRecap>(BranchRecap.Of(recap));
        Assert.Equal("· 铁轨先是木头\n· 后来是钢", shown.KeyPoints);
        Assert.Equal(UiText.BranchOpenQuestions(["为什么是钢？", "间距怎么定？"]), shown.Questions);
        Assert.Null(BranchRecap.Of(recap with { Questions = [] })!.Questions);
        Assert.Null(BranchRecap.Of(null));

        // The same recap read again keeps the row: entries compare by value.
        Assert.Equal(new BranchEntry(child, "铁轨", Recap: shown), new BranchEntry(child, "铁轨", Recap: BranchRecap.Of(recap)));
        Assert.Contains("为什么是钢？", new BranchEntry(child, "铁轨", Recap: shown).Label, StringComparison.Ordinal);
    }

    private static List<Button> Buttons(NewConversationView view, string name) =>
        [.. view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == name)];

    private static async Task<ConversationId> ConversationAsync(DesktopHarness app, string firstQuestion) =>
        (await app.Services.GetRequiredService<ConversationService>().ListAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None))
            .Single(c => c.FirstQuestion == firstQuestion).Conversation.Id;

    /// <summary>Stores a recap of everything the conversation has said so far, as the background check would, written at <paramref name="at"/>.</summary>
    private static async Task SaveAsync(DesktopHarness app, ConversationId conversation, string[] keyPoints, string[] questions, DateTimeOffset at)
    {
        var messages = (await app.Services.GetRequiredService<ConversationService>().LoadAsync(conversation, CancellationToken.None))!.Messages;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }).Max(m => m.Seq);
        Assert.True(await app.Services.GetRequiredService<IRecapStore>().SaveAsync(
            conversation, new RecapDraft(keyPoints, questions), covers, Guid.CreateVersion7(), at, CancellationToken.None));
    }
}
