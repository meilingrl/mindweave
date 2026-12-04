using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recaps;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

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
        Assert.Equal(requests, app.Client.Requests.Count);

        // Archiving a conversation takes its questions off the page.
        Assert.True((await app.Services.GetRequiredService<ConversationService>().ArchiveAsync(sibling, CancellationToken.None)).Archived);
        await UiWait.UntilAsync(() => page.OpenQuestions.Select(q => q.Text).SequenceEqual(["早期火车有多快？"]));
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
        window.Close();
    }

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
