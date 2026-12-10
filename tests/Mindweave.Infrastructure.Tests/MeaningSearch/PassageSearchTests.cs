using Mindweave.Application.Conversations;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Application.Resources;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.MeaningSearch;

/// <summary>
/// The user's search for passages (requirements §10.11.3, items 3, 5, 6 and 9; design ask-anywhere.md §7, first increment
/// step 2): questions, answers, summaries and attachments of one workspace, by keyword and by meaning, merged; what each
/// passage shows, and where its jump goes.
/// </summary>
public class PassageSearchTests
{
    private const string Local = "http://localhost:11434/v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task ChooseEmbeddingAsync(ChatHarness h)
    {
        var (saved, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", Local, "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, Ct);
        await h.Models.SetEmbeddingAsync(saved.ModelConfigId, Ct);
    }

    private static async Task<(ConversationId Conversation, MessageId Question, MessageId Answer)> AskAsync(ChatHarness h, string question, string answer, params Core.Resources.ResourceId[] attachments)
    {
        h.Client.Reply(answer);
        var sent = await h.Conversations.StartAsync(h.Workspace, question, attachments, null, Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        // The place of a passage, and what is indexed with it, is the conversation's title, written after the answer.
        await h.TitleEndedAsync(sent.Conversation);
        var asked = (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Messages.Single(m => m.Role == MessageRole.User).Id;
        return (sent.Conversation, asked, sent.Answer!.Value);
    }

    private static Task<PassageResult> SearchAsync(ChatHarness h, string query) => h.Get<PassageSearch>().SearchAsync(h.Workspace, query, Ct);

    private static string Marked(Passage passage) => string.Join("|", passage.Marks.Select(m => passage.Excerpt.Substring(m.Start, m.Length)));

    [Fact]
    public async Task With_the_setting_empty_questions_and_answers_are_found_by_keyword_and_nothing_is_sent()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, question, answer) = await AskAsync(h, "火箭号跑多快？", "火箭号在雨山试验中跑出了约 47 公里的时速。");
        await AskAsync(h, "家里的猫爱吃什么？", "小猫喜欢吃鱼。");

        var found = await SearchAsync(h, "时速");

        Assert.Equal(MeaningOutcome.NotUsed, found.Outcome);
        var passage = Assert.Single(found.Passages);
        Assert.Equal((PassageKind.Answer, FakeChatClient.DefaultTitle, conversation, answer), (passage.Kind, passage.Place, passage.Conversation!.Value, passage.Message!.Value));
        Assert.Equal("时速", Marked(passage));
        var text = (await h.GetMessageAsync(answer))!.Text;
        Assert.Contains("时速", text[passage.Start..passage.End], StringComparison.Ordinal);
        Assert.Empty(h.Embeddings.Requests);

        var asked = Assert.Single((await SearchAsync(h, "多快")).Passages);
        Assert.Equal((PassageKind.Question, question), (asked.Kind, asked.Message!.Value));
    }

    [Fact]
    public async Task The_text_of_a_quote_is_found_by_keyword_as_part_of_its_question()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Reply("这是一段关于铁路的话。");
        var sent = await h.Conversations.StartAsync(h.Workspace, new Question("这是什么？") { Quotes = [new QuoteBlock(1, "轨距定为一四三五毫米。", null)] }, Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);
        var question = (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Messages.Single(m => m.Role == MessageRole.User).Id;

        var found = Assert.Single((await SearchAsync(h, "轨距")).Passages);

        Assert.Equal((PassageKind.Question, question), (found.Kind, found.Message!.Value));
        Assert.Equal("轨距", Marked(found));
    }

    [Fact]
    public async Task Building_the_index_takes_questions_and_answers_with_their_conversation_title()
    {
        await using var h = await ChatHarness.StartAsync();
        await AskAsync(h, "火箭号跑多快？", "火箭号在雨山试验中跑出了约 47 公里的时速。");
        await ChooseEmbeddingAsync(h);

        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        Assert.Contains(h.Embeddings.Texts, t => t == $"{FakeChatClient.DefaultTitle}\n\n火箭号跑多快？");
        Assert.Contains(h.Embeddings.Texts, t => t == $"{FakeChatClient.DefaultTitle}\n\n火箭号在雨山试验中跑出了约 47 公里的时速。");
        var state = h.MeaningIndex.State;
        Assert.True(state.Total >= 2 && state.Done == state.Total, $"{state.Done}/{state.Total}");
        Assert.True(await h.MeaningIndex.IndexedCharactersAsync(Ct) >= "火箭号跑多快？火箭号在雨山试验中跑出了约 47 公里的时速。".Length);
    }

    [Fact]
    public async Task An_answer_found_by_meaning_alone_comes_with_the_part_that_was_close()
    {
        await using var h = await ChatHarness.StartAsync();
        // Every piece is sent with its conversation's title (here 火车历史), so meaning is searched in another group of words.
        var (_, _, answer) = await AskAsync(h, "说说生活", string.Join("\n\n", Enumerable.Range(0, 60).Select(i => $"第{i}句讲别的事情。")) + "\n\n最后：小猫在窗台上晒太阳。");
        await AskAsync(h, "明天会怎样？", "明天会下雨。");
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        var found = await SearchAsync(h, "kitten");

        Assert.Equal(MeaningOutcome.Used, found.Outcome);
        var first = found.Passages[0];
        Assert.Equal((PassageKind.Answer, answer), (first.Kind, first.Message!.Value));
        Assert.Empty(first.Marks);
        var text = (await h.GetMessageAsync(answer))!.Text;
        Assert.Contains("小猫在窗台上晒太阳", text[first.Start..first.End], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_tool_result_does_not_take_the_place_of_an_answer_found_by_meaning()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _, answer) = await AskAsync(h, "说说生活", "小猫在窗台上晒太阳。");
        // A fetched page about the cat, long enough for more than 16 chunks; it is never attached, so the search never shows it.
        var page = string.Join("\n\n", Enumerable.Range(0, 20).Select(i => $"第{i}节：小猫。" + new string('字', 850)));
        await h.Get<Application.Runs.RunServices>().StoreResultAsync(
            new Application.Tools.ToolScope(h.Workspace, conversation, []), "网页",
            new Application.Tools.ToolOutput(page, "", Core.Resources.ResourceProvenance.External, []) { Origin = Core.Resources.ResourceOrigin.Web }, Ct);
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        var found = await SearchAsync(h, "kitten");

        Assert.Equal(MeaningOutcome.Used, found.Outcome);
        Assert.Contains(found.Passages, p => p.Message == answer);
    }

    [Fact]
    public async Task Parts_clearly_closer_in_meaning_come_before_weak_keyword_matches_on_common_pairs()
    {
        // The real-service check of 2026-12-08 (F7): two parts that share only 一次 and 用了 with the question came above the
        // battery part, which meaning ranked first by a clear lead. Every part with such a lead comes first, not only the closest.
        await using var h = await ChatHarness.StartAsync();
        h.Embeddings.Meanings.Add(["手机", "电池"]);
        await AskAsync(h, "说说番茄工作法", "工作二十五分钟后休息五分钟，每四轮长休息一次，帮助保持专注。");
        await AskAsync(h, "说说标准轨距", "1435 毫米的轨距沿用了英国矿山马车的轮距。");
        var (battery, _, _) = await AskAsync(h, "说说锂电池", "锂电池反复充放电使电极材料结构变化，满充满放和高温都会加速容量衰减。");
        var (fast, _, _) = await AskAsync(h, "快充伤电池吗？", "快充时电池发热更多，长期会加快老化。");
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        var found = await SearchAsync(h, "手机用了两年为什么充一次电用不了多久？");

        Assert.Equal(MeaningOutcome.Used, found.Outcome);
        Assert.All(found.Passages.Take(4), p => Assert.True(p.Conversation == battery || p.Conversation == fast, p.Excerpt));
    }

    [Fact]
    public async Task Content_not_indexed_yet_keeps_its_place_by_keyword()
    {
        // Its closeness in meaning is unknown, so no part found by meaning passes it.
        await using var h = await ChatHarness.StartAsync();
        await AskAsync(h, "家里的猫爱吃什么？", "小猫喜欢吃鱼。");
        await AskAsync(h, "明天会怎样？", "明天会下雨。");
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));
        var (vaccine, _, _) = await AskAsync(h, "猫疫苗的批号是多少？", "这批猫疫苗的批号是 QX-2209。");

        var found = await SearchAsync(h, "猫疫苗的批号是多少");

        Assert.Equal(MeaningOutcome.Used, found.Outcome);
        Assert.Equal(vaccine, found.Passages[0].Conversation);
    }

    [Fact]
    public async Task A_summary_with_the_words_in_its_title_comes_before_a_newer_one_with_them_in_its_body()
    {
        // C4-2: the user's search ranks summaries by keyword as 检索总结 does, titles weighing more than bodies.
        await using var h = await ChatHarness.StartAsync();
        var titled = await SummarizedAsync(h, "标题：蒸汽机车\n\n讲火车头的构造。");
        var mentioned = await SummarizedAsync(h, "标题：铁路旅行\n\n乘坐蒸汽机车的感受。");

        var found = await SearchAsync(h, "蒸汽机车");

        Assert.Equal([titled, mentioned], found.Passages.Where(p => p.Kind == PassageKind.Summary).Select(p => p.Summary!.Value));
    }

    private static async Task<Core.Summaries.SummaryNodeId> SummarizedAsync(ChatHarness h, string summary)
    {
        h.Client.Knowledge.Replies.Enqueue(summary);
        var (conversation, _, _) = await AskAsync(h, "说说这个", "好的。");
        Assert.True((await h.SummaryService.SummarizeAsync(conversation, Ct)).Accepted);
        await ChatHarness.UntilAsync(async () => await h.SummaryService.ForConversationAsync(conversation, Ct) is not null);
        return (await h.SummaryService.ForConversationAsync(conversation, Ct))!.Node.Id;
    }

    [Fact]
    public async Task Summaries_and_attachments_are_found_with_where_they_are()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Knowledge.Replies.Enqueue("标题：铁路的修建\n\n修建铁路先要勘测路线。");
        var (conversation, _, _) = await AskAsync(h, "铁路怎么修？", "先勘测。");
        Assert.True((await h.SummaryService.SummarizeAsync(conversation, Ct)).Accepted);
        await ChatHarness.UntilAsync(async () => await h.SummaryService.ForConversationAsync(conversation, Ct) is not null);
        var summary = (await h.SummaryService.ForConversationAsync(conversation, Ct))!;
        var pasted = await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), "第一段讲铁路的修建。\n\n第二段讲勘测员的工作。", Ct);
        await AskAsync(h, "看看这份材料", "好的。", pasted.Resource!.Resource.Id);

        var found = await SearchAsync(h, "勘测");

        Assert.True(found.Passages.Count >= 3, string.Join("\n", found.Passages));
        var inSummary = Assert.Single(found.Passages, p => p.Kind == PassageKind.Summary);
        Assert.Equal((summary.Node.DisplayName, summary.Node.Id), (inSummary.Place, inSummary.Summary!.Value));
        Assert.Contains("勘测", summary.Current.Title + (await h.SummaryNodes.GetAsync(summary.Node.Id, Ct))!.Current.Body[inSummary.Start..inSummary.End], StringComparison.Ordinal);
        var inAttachment = Assert.Single(found.Passages, p => p.Kind == PassageKind.Attachment);
        Assert.Equal(pasted.Resource!.Resource.Id, inAttachment.Resource!.Value);
        Assert.Equal(pasted.Resource.Resource.Name ?? string.Empty, inAttachment.Place);
        Assert.Contains("勘测员", (await h.ResourceService.GetAsync(inAttachment.Resource.Value, Ct))!.Text![inAttachment.Start..inAttachment.End], StringComparison.Ordinal);
        Assert.Contains(found.Passages, p => p.Kind == PassageKind.Answer);
    }

    [Fact]
    public async Task An_attachment_not_yet_sent_is_not_searched()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), "勘测员的工作。", Ct);

        Assert.Empty((await SearchAsync(h, "勘测")).Passages);
    }

    [Fact]
    public async Task When_the_embedding_service_fails_the_keyword_passages_still_come_and_the_outcome_says_so()
    {
        await using var h = await ChatHarness.StartAsync();
        await AskAsync(h, "火箭号跑多快？", "约 47 公里的时速。");
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        h.Embeddings.Unreachable();
        var found = await SearchAsync(h, "时速");

        Assert.Equal(MeaningOutcome.Unavailable, found.Outcome);
        Assert.Equal(PassageKind.Answer, Assert.Single(found.Passages).Kind);
    }

    [Fact]
    public async Task A_deleted_conversation_leaves_search_by_keyword_and_by_meaning()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _, _) = await AskAsync(h, "火车跑多快？", "火车的时速约 47 公里。");
        await ChooseEmbeddingAsync(h);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));
        Assert.NotEmpty((await SearchAsync(h, "railway")).Passages);

        await h.DeleteAsync(conversation);

        Assert.Empty((await SearchAsync(h, "时速")).Passages);
        Assert.Empty((await SearchAsync(h, "railway")).Passages);
        Assert.Equal(0, await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE message_id IS NOT NULL;"), CancellationToken.None));
    }

    [Fact]
    public async Task At_most_eight_passages_come_and_another_workspace_is_never_searched()
    {
        await using var h = await ChatHarness.StartAsync();
        for (var i = 0; i < 6; i++)
        {
            await AskAsync(h, $"第{i}个关于时速的问题", $"第{i}个关于时速的回答。");
        }

        var other = new Core.Workspaces.Workspace(Core.Workspaces.WorkspaceId.New(), Core.Workspaces.WorkspaceName.FromStored("别处"), DateTimeOffset.UtcNow);
        await h.Workspaces.AddAsync(other, Ct);
        h.Client.Reply("别处的时速。");
        var elsewhere = await h.Conversations.StartAsync(other.Id, "别处的时速？", Ct);
        await h.WaitForAnswerAsync(elsewhere.Answer!.Value);

        var found = await SearchAsync(h, "时速");

        Assert.Equal(PassageSearch.MaxPassages, found.Passages.Count);
        Assert.DoesNotContain(found.Passages, p => p.Conversation == elsewhere.Conversation);
    }

    [Fact]
    public void An_excerpt_starts_in_the_sentence_of_the_first_word_found_without_Markdown_marks()
    {
        var text = string.Concat(Enumerable.Repeat("前面的内容很长。", 30)) + "这里讲**火箭号**的时速，约 47 公里。\n\n- 后面还有";

        var passage = PassageSearch.Cut(PassageKind.Answer, "火车", text, 0, ["时速"], null);

        Assert.StartsWith("…这里讲火箭号的时速，约 47 公里。 - 后面还有", passage.Excerpt, StringComparison.Ordinal);
        Assert.Equal("时速", Marked(passage));
        Assert.StartsWith("这里讲**火箭号**", text[passage.Start..], StringComparison.Ordinal);
    }
}
