using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Application.Tools;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// The titles of matching summaries (requirements §10.9, docs/design/reply-quality.md Q4, Q7): one local keyword search of
/// the workspace's summaries before each answer; at most three titles go with the question, by the follow-up rule (L9), and
/// they are the first thing left out when room is short. The same search covers the key points of recaps (requirements
/// §10.10.7, docs/design/return-and-review.md R6).
/// </summary>
[Collection(Languages.LanguageTests.Name)]
public class MatchingSummariesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MatchingSummaries.Document Doc(string name, string body) =>
        new(name, MatchingSummaries.TermsOf(name), MatchingSummaries.TermsOf(body), DateTimeOffset.UnixEpoch);

    private static MatchingSummaries.Document Recap(string title, params string[] keyPoints) =>
        new(title, MatchingSummaries.TermsOf(title), MatchingSummaries.TermsOf(string.Join('\n', keyPoints)), DateTimeOffset.UnixEpoch) { KeyPoints = keyPoints };

    private static IReadOnlyList<string> Rank(string query, params MatchingSummaries.Document[] documents) =>
        [.. MatchingSummaries.Rank(MatchingSummaries.TermsOf(query), documents, documents.Length).Select(d => d.Name)];

    private static string NoteOfLast(ChatHarness h) => FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer));

    private static readonly MatchingSummaries.Document[] Workspace =
    [
        Doc("火车的发明", "斯蒂芬森的火箭号在雨山试验中胜出，证明蒸汽机车可以牵引列车。"),
        Doc("无砟轨道", "无砟轨道把钢轨固定在混凝土轨道板上，平顺性好，维护少。"),
        Doc("受电弓", "受电弓把碳滑板压在接触线上，从接触网取电。"),
        Doc("Entropy", "Entropy measures how many microstates fit a macrostate; the second law says it does not decrease."),
        Doc("Photosynthesis basics", "Plants turn light, water and carbon dioxide into sugar and oxygen in the chloroplast."),
    ];

    [Theory]
    [InlineData("火车是怎么发明的？", "火车的发明")] // two words of the title
    [InlineData("受电弓为什么不会打火？", "受电弓")] // the whole title
    [InlineData("斯蒂芬森的火箭号为什么能赢？", "火车的发明")] // three words of the body
    [InlineData("Can you explain entropy again?", "Entropy")]
    [InlineData("How does photosynthesis make sugar?", "Photosynthesis basics")]
    public void A_question_on_a_topic_finds_its_summary(string question, string expected) =>
        Assert.Equal([expected], Rank(question, Workspace));

    [Theory]
    [InlineData("量子纠缠是什么？")]
    [InlineData("What is the capital of France?")]
    [InlineData("这是什么？为什么是这样的？")] // only words that name no topic
    [InlineData("轨道的作用是什么")] // one word of a title is not enough, and "道的" is no word
    [InlineData("Why does the light change colour at dusk?")] // one body word
    public void A_question_on_something_else_finds_none(string question) =>
        Assert.Empty(Rank(question, Workspace));

    [Fact]
    public void At_most_three_titles_best_first()
    {
        var many = Enumerable.Range(1, 5).Select(i => Doc($"蒸汽机车 {i}", string.Concat(Enumerable.Repeat("锅炉 ", i)))).ToArray();
        var found = Rank("蒸汽机车的锅炉", [.. many, Doc("其他", "无关")]);
        Assert.Equal(3, found.Count);
    }

    [Fact]
    public void A_word_in_every_summary_says_nothing()
    {
        var all = new[] { Doc("火车 一", "历史"), Doc("火车 二", "速度 极限 纪录"), Doc("火车 三", "轨道") };
        Assert.Empty(Rank("火车", all));
        Assert.Equal(["火车 二"], Rank("火车的速度极限纪录", all));
    }

    [Theory]
    [InlineData("What about the second one?", "火车史", "蒸汽机车", null, "火车史 蒸汽机车 What about the second one?")]
    [InlineData("这一种为什么更快，它的原理在高速列车上是否同样适用呢", "火车史", null, null, "火车史 这一种为什么更快，它的原理在高速列车上是否同样适用呢")]
    [InlineData("A question long enough to stand on its own without the title", "火车史", "蒸汽机车", null, "蒸汽机车 A question long enough to stand on its own without the title")]
    [InlineData("A question long enough to stand on its own without the title", "火车史", null, null, "A question long enough to stand on its own without the title")]
    public void The_query_follows_the_pre_search_rule_and_a_branch_adds_its_selection(string question, string? title, string? quote, string? previous, string expected)
    {
        Assert.Equal(expected, WebRun.SummaryQuery(question, title, quote, previous));

        // One rule: what the pre-search uses for a short or referring question is what the summary search uses.
        if (WebRun.PreSearchQuery(question, title, quote, previous) != question)
        {
            Assert.Equal(WebRun.PreSearchQuery(question, title, quote, previous), WebRun.SummaryQuery(question, title, quote, previous));
        }
    }

    [Fact]
    public async Task A_question_on_a_summarized_topic_carries_its_title_and_one_on_another_topic_none()
    {
        await using var h = await ChatHarness.StartAsync();
        var (summarized, _) = await h.RootWithAnswerAsync("蒸汽机车是怎么工作的？");
        await h.SettleAsync(summarized);
        await h.SummarizeAsync(summarized); // titled FakeChatClient.DefaultSummaryTitle, 蒸汽机车

        // Acceptance 8: its title is in the request, with the question.
        await h.RootWithAnswerAsync("蒸汽机车的锅炉为什么要多根管子？");
        var request = h.Client.Requests.Last(FakeChatClient.IsAnswer);
        Assert.Equal(AnswerPrompt.SummariesPart([FakeChatClient.DefaultSummaryTitle]), FakeChatClient.NoteOf(request));
        Assert.Contains("- " + FakeChatClient.DefaultSummaryTitle, FakeChatClient.NoteOf(request), StringComparison.Ordinal);

        // No match: no titles line.
        await h.RootWithAnswerAsync("量子纠缠是怎么回事？");
        Assert.Empty(FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));

        // The conversation's own summary is in the request already: it is not named again.
        await h.AskAsync(summarized, "蒸汽机车后来被什么取代了？");
        Assert.Empty(FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));
    }

    [Fact]
    public async Task A_short_follow_up_searches_with_the_title_and_a_branch_with_its_selection()
    {
        await using var h = await ChatHarness.StartAsync();
        var (summarized, _) = await h.RootWithAnswerAsync("蒸汽机车是怎么工作的？");
        await h.SettleAsync(summarized);
        await h.SummarizeAsync(summarized);

        // Acceptance 9: "the second one?" alone matches nothing; with the conversation's title it does.
        h.Client.Titles.Replies.Enqueue("蒸汽机车的改进");
        var (root, answer) = await h.RootWithAnswerAsync("早期有哪几项改进？");
        Assert.Empty(FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));
        await h.SettleAsync(root);
        await h.AskAsync(root, "第二个呢？");
        Assert.Equal(AnswerPrompt.SummariesPart([FakeChatClient.DefaultSummaryTitle]), FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));

        // In a branch the selected passage goes with the question, and the branch part stays first.
        var child = await h.BranchAsync(root, answer, "蒸汽机车");
        await h.AskAsync(child, "A question long enough to stand on its own, about something else entirely");
        Assert.Equal(AnswerPrompt.RequestPart(true, [KnownMatch.Summary(FakeChatClient.DefaultSummaryTitle)]), FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));
    }

    [Fact]
    public async Task Short_of_room_the_titles_are_left_out_first()
    {
        await using var h = await ChatHarness.StartAsync();
        var (summarized, _) = await h.RootWithAnswerAsync("蒸汽机车是怎么工作的？");
        await h.SettleAsync(summarized);
        await h.SummarizeAsync(summarized);
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", ContextWindowTokens: 12_000), Ct);

        // A question that fits only without the titles line.
        var budget = ContextBudget.For((await h.Models.GetActiveSnapshotAsync(Ct))!).Available;
        var room = budget - TokenEstimator.PerRequest - TokenEstimator.Message(AnswerPrompt.Fixed);
        var question = "蒸汽机车" + new string('啊', room);
        while (TokenEstimator.Message(question) > room)
        {
            question = question[..^1];
        }

        Assert.True(TokenEstimator.Message(question) + TokenEstimator.Message(RequestNote.Of(AnswerPrompt.SummariesPart([FakeChatClient.DefaultSummaryTitle]))) > room);
        var sent = await h.Conversations.StartAsync(h.Workspace, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Empty(FakeChatClient.NoteOf(h.Client.Requests.Last(FakeChatClient.IsAnswer)));
    }

    [Fact]
    public void The_titles_part_stays_small_and_says_to_build_on_them()
    {
        foreach (var language in new[] { UiLanguage.English, UiLanguage.Chinese })
        {
            try
            {
                CurrentLanguage.Set(language);
                var part = AnswerPrompt.SummariesPart(["蒸汽机车的工作原理", "无砟轨道的结构", "受电弓与接触网"]);
                var size = TokenEstimator.Estimate(part);
                Assert.True(size <= 90, $"{language}: {size}");
                Assert.Contains("- 无砟轨道的结构\n", part, StringComparison.Ordinal);
            }
            finally
            {
                CurrentLanguage.Set(UiLanguage.Chinese);
            }
        }

        Assert.Contains("do not explain it again from the start", PromptLibrary.Get("answer-summaries", UiLanguage.English), StringComparison.Ordinal);
        Assert.Equal(string.Empty, AnswerPrompt.SummariesPart([]));
        Assert.Equal(string.Empty, AnswerPrompt.RequestPart(false, []));
    }

    [Fact]
    public void A_recap_is_ranked_with_the_summaries_by_its_title_and_key_points()
    {
        var steam = Recap("蒸汽机车的改进", "瓦特改良了冷凝器", "高压蒸汽让机车更轻");
        var workspace = new[] { Doc("无砟轨道", "无砟轨道把钢轨固定在混凝土轨道板上。"), steam, Doc("受电弓", "受电弓从接触网取电。") };

        Assert.Equal(["蒸汽机车的改进"], Rank("蒸汽机车早期有什么改进？", workspace)); // words of its title
        Assert.Equal(["蒸汽机车的改进"], Rank("瓦特的冷凝器为什么能省煤？", workspace)); // three words of its key points
        Assert.Empty(Rank("量子纠缠是什么？", workspace));

        // One limit for both: at most three, best first.
        var many = Enumerable.Range(1, 3).Select(i => Doc($"蒸汽机车 {i}", "锅炉")).Append(Recap("蒸汽机车的锅炉", "锅炉 锅炉")).Append(Doc("其他", "无关")).ToArray();
        Assert.Equal(3, Rank("蒸汽机车的锅炉", many).Count);
    }

    [Fact]
    public void The_recaps_part_gives_each_title_with_its_key_points_after_the_summary_titles()
    {
        var recap = new KnownMatch("无砟轨道的结构", ["钢轨固定在混凝土轨道板上", "平顺性好，维护少"]);
        var part = AnswerPrompt.RecapsPart([recap]);
        Assert.Contains("- 无砟轨道的结构\n  - 钢轨固定在混凝土轨道板上\n  - 平顺性好，维护少\n", part, StringComparison.Ordinal);
        Assert.Contains("用户没有核对", part, StringComparison.Ordinal);

        // A summary and a recap: the titles line first, then the recaps.
        Assert.Equal(
            AnswerPrompt.SummariesPart(["蒸汽机车"]) + "\n\n" + part,
            AnswerPrompt.KnownPart([recap, KnownMatch.Summary("蒸汽机车")]));
        Assert.Equal(AnswerPrompt.SummariesPart(["蒸汽机车"]), AnswerPrompt.KnownPart([KnownMatch.Summary("蒸汽机车")]));

        // An untitled conversation's recap gives its key points alone.
        Assert.Contains("\n- 钢轨固定在混凝土轨道板上\n- 平顺性好，维护少\n", AnswerPrompt.RecapsPart([recap with { Title = "" }]), StringComparison.Ordinal);
        Assert.Equal(string.Empty, AnswerPrompt.RecapsPart([KnownMatch.Summary("蒸汽机车")]));

        foreach (var language in new[] { UiLanguage.English, UiLanguage.Chinese })
        {
            try
            {
                CurrentLanguage.Set(language);
                var three = AnswerPrompt.RecapsPart([recap, recap with { Title = "蒸汽机车的改进" }, recap with { Title = "受电弓与接触网" }]);
                Assert.True(TokenEstimator.Estimate(three) <= 200, $"{language}: {TokenEstimator.Estimate(three)}");
            }
            finally
            {
                CurrentLanguage.Set(UiLanguage.Chinese);
            }
        }

        Assert.Contains("not checked by the user", PromptLibrary.Get("answer-recaps", UiLanguage.English), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_question_on_a_topic_with_a_recap_carries_its_title_and_key_points()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Titles.Replies.Enqueue("无砟轨道的结构");
        var (recapped, answer) = await h.RootWithAnswerAsync("无砟轨道是什么？");
        await h.SettleAsync(recapped);
        string[] points = ["无砟轨道把钢轨固定在混凝土轨道板上", "平顺性好，维护少"];
        Assert.True(await h.Get<IRecapStore>().SaveAsync(recapped, new RecapDraft(points, []), answer.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        // Acceptance 9: the conversation's title and its key points go with the question.
        var (other, _) = await h.RootWithAnswerAsync("无砟轨道的轨道板怎么铺？");
        Assert.Equal(AnswerPrompt.RecapsPart([new KnownMatch("无砟轨道的结构", points)]), NoteOfLast(h));

        // No match: nothing.
        await h.RootWithAnswerAsync("量子纠缠是怎么回事？");
        Assert.Empty(NoteOfLast(h));

        // The conversation's own recap is not named in it.
        await h.AskAsync(recapped, "无砟轨道的轨道板怎么铺？");
        Assert.Empty(NoteOfLast(h));

        // Once the conversation has a summary, the summary stands for it: its recap is no longer searched.
        await h.SettleAsync(recapped);
        await h.SummarizeAsync(recapped);
        await h.AskAsync(other, "无砟轨道的轨道板为什么要用混凝土？");
        Assert.DoesNotContain(points[0], NoteOfLast(h), StringComparison.Ordinal);
    }

    /// <summary>
    /// The words of summary bodies kept in memory (V13) are those of the workspace's summaries at its last search, also when
    /// that search has nothing to rank (only the asking conversation's summary is left), and none once the workspace is deleted.
    /// </summary>
    [Fact]
    public async Task The_words_kept_of_summary_bodies_go_with_the_summaries_and_with_the_workspace()
    {
        await using var h = await ChatHarness.StartAsync();
        var asking = await SummarizedAsync(h, "蒸汽机车", "斯蒂芬森的火箭号在雨山试验中胜出，证明蒸汽机车可以牵引列车。");
        var second = await SummarizedAsync(h, "受电弓", "受电弓把碳滑板压在接触线上，从接触网取电。");
        var third = await SummarizedAsync(h, "无砟轨道", "无砟轨道把钢轨固定在混凝土轨道板上，平顺性好，维护少。");
        var matching = h.Get<MatchingSummaries>();
        const string Question = "受电弓的碳滑板为什么会磨损？";
        Assert.Equal(["受电弓"], (await matching.MatchesAsync(h.Workspace, Question, [], Ct)).Select(m => m.Title));
        Assert.Equal(3, matching.KeptBodies(h.Workspace));

        Assert.Equal(ConversationDeleteStatus.Deleted, (await h.DeleteAsync(second, third)).Status);
        Assert.Empty(await matching.MatchesAsync(h.Workspace, Question, [asking], Ct));
        Assert.Equal(1, matching.KeptBodies(h.Workspace));

        Assert.Equal(WorkspaceDeleteStatus.Deleted, (await h.WorkspaceDeletion.DeleteAsync(h.Workspace, Ct)).Status);
        Assert.Equal(0, matching.KeptBodies(h.Workspace));
    }

    /// <summary>
    /// The words of summary bodies are kept by version (V13), so a summary edited after a search is searched by its new words,
    /// not its old ones.
    /// </summary>
    [Fact]
    public async Task A_summary_edited_after_a_search_is_searched_by_its_new_words()
    {
        await using var h = await ChatHarness.StartAsync();
        var edited = await SummarizedAsync(h, "读书笔记", "斯蒂芬森的火箭号在雨山试验中胜出，证明蒸汽机车可以牵引列车。");
        await SummarizedAsync(h, "受电弓", "受电弓把碳滑板压在接触线上，从接触网取电。");
        await SummarizedAsync(h, "无砟轨道", "无砟轨道把钢轨固定在混凝土轨道板上，平顺性好，维护少。");
        var matching = h.Get<MatchingSummaries>();
        const string Old = "斯蒂芬森的火箭号为什么能赢？"; // three words of the first body
        const string New = "牛顿三大定律是什么？"; // three words of the edited body
        Assert.Equal(["读书笔记"], (await matching.MatchesAsync(h.Workspace, Old, [], Ct)).Select(m => m.Title));
        Assert.Empty(await matching.MatchesAsync(h.Workspace, New, [], Ct));

        var entry = (await h.SummaryService.ForConversationAsync(edited, Ct))!;
        Assert.NotNull(await h.SummaryNodes.SaveEditAsync(entry.Node.Id, entry.Current.Id, "读书笔记", "牛顿的三大定律描述了力与运动的关系。", DateTimeOffset.UtcNow, Ct));

        Assert.Equal(["读书笔记"], (await matching.MatchesAsync(h.Workspace, New, [], Ct)).Select(m => m.Title));
        Assert.Empty(await matching.MatchesAsync(h.Workspace, Old, [], Ct));
    }

    /// <summary>
    /// The words kept of summary bodies are shared within the workspace's own cache, not in the process's intern pool, so they
    /// go when the cache lets them go (V13 after review).
    /// </summary>
    [Fact]
    public async Task The_words_kept_of_summary_bodies_are_not_held_by_the_process()
    {
        await using var h = await ChatHarness.StartAsync();
        var word = "zq" + Guid.NewGuid().ToString("N");
        await SummarizedAsync(h, "受电弓", $"受电弓把碳滑板压在接触线上，型号 {word}。");
        Assert.Equal(["受电弓"], (await h.Get<MatchingSummaries>().MatchesAsync(h.Workspace, "受电弓的碳滑板为什么会磨损？", [], Ct)).Select(m => m.Title));
        Assert.Null(string.IsInterned(word));
    }

    /// <summary>A conversation in the harness's workspace with a summary titled <paramref name="title"/> of <paramref name="body"/>.</summary>
    private static async Task<ConversationId> SummarizedAsync(ChatHarness h, string title, string body)
    {
        var sent = await h.Conversations.StartAsync(h.Workspace, title + "是什么？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.SettleAsync(sent.Conversation);
        h.Client.Knowledge.Replies.Enqueue($"标题：{title}\n\n{body}");
        await h.SummarizeAsync(sent.Conversation);
        await h.SettleAsync(sent.Conversation);
        return sent.Conversation;
    }
}
