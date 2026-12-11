using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Return and review, increment 5 (requirements §10.10.6; return-and-review.md R8, acceptance scenario 11): “总结” with all
/// branches, through the real coordinator and stores.
/// </summary>
public class SummaryWithBranchesFlowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_root_summarized_with_its_branches_covers_each_one_and_sends_them_after_the_conversation()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var first = await h.BranchAsync(root, answer, "蒸汽机车");
        var firstAnswer = await h.AskAsync(first, "蒸汽机车谁造的？");
        var deeper = await h.BranchAsync(first, firstAnswer, "斯蒂芬森");
        await h.AskAsync(deeper, "斯蒂芬森还做了什么？");
        var second = await h.BranchAsync(root, answer, "铁轨");
        await h.AskAsync(second, "铁轨多宽？");
        await h.AskAsync(second, "为什么是这个宽度？");

        var node = await SummarizeWithBranchesAsync(h, root);

        var request = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary);
        var dialogue = request.Turns.Where(t => t.Role != ChatRole.System).Select(t => t.Content).ToList();
        Assert.Equal(["火车是怎么发明的？", "答：火车是怎么发明的？"], dialogue[..2]);
        var branches = dialogue[^1];
        Assert.Contains("3 个分支", branches, StringComparison.Ordinal);
        Assert.Contains("引用的段落：\n> 蒸汽机车\n", branches, StringComparison.Ordinal);
        Assert.Contains("从分支 1 分出", branches, StringComparison.Ordinal);
        Assert.Contains("问：为什么是这个宽度？\n答：答：为什么是这个宽度？", branches, StringComparison.Ordinal);
        // Each branch after its parent: the deeper one between the two it came from.
        Assert.True(branches.IndexOf("蒸汽机车谁造的", StringComparison.Ordinal) < branches.IndexOf("斯蒂芬森还做了什么", StringComparison.Ordinal));
        Assert.True(branches.IndexOf("斯蒂芬森还做了什么", StringComparison.Ordinal) < branches.IndexOf("铁轨多宽", StringComparison.Ordinal));

        var detail = (await h.SummaryService.GetAsync(node, Ct))!;
        var version = detail.Current;
        Assert.Equal(1, version.ToSeq);
        Assert.Equal(
            new[] { (first, (int?)1), (deeper, 1), (second, 3) }.OrderBy(b => b.Item1.ToString()),
            version.Branches.Select(b => (b.Conversation, b.ToSeq)).OrderBy(b => b.Conversation.ToString()));
        Assert.DoesNotContain(version.Branches, b => b.Shortened || b.Deleted);
        Assert.False(detail.Markers.HasLaterContent);
        Assert.False((await h.SummaryService.ForConversationAsync(root, Ct))!.Markers.HasLaterContent);
    }

    [Fact]
    public async Task Later_content_reacts_to_a_covered_branch_and_to_a_new_branch_but_not_for_the_conversation_alone()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, answer, "蒸汽机车");
        await h.AskAsync(branch, "蒸汽机车谁造的？");
        var (other, otherAnswer) = await h.RootWithAnswerAsync("轮船呢？");
        var otherBranch = await h.BranchAsync(other, otherAnswer, "明轮");
        await h.AskAsync(otherBranch, "明轮是什么？");

        await SummarizeWithBranchesAsync(h, root);
        await h.SummarizeAsync(other);
        Assert.False(await LaterAsync(h, root));

        // A finished answer in a covered branch.
        await h.AskAsync(branch, "后来呢？");
        Assert.True(await LaterAsync(h, root));

        // A summary of the conversation alone does not watch its branches.
        await h.AskAsync(otherBranch, "还有呢？");
        Assert.False(await LaterAsync(h, other));

        // A branch made later under a covered branch.
        var (third, thirdAnswer) = await h.RootWithAnswerAsync("飞机呢？");
        var thirdBranch = await h.BranchAsync(third, thirdAnswer, "螺旋桨");
        await h.AskAsync(thirdBranch, "螺旋桨怎么转？");
        await SummarizeWithBranchesAsync(h, third);
        Assert.False(await LaterAsync(h, third));
        await h.BranchAsync(thirdBranch, (await h.Conversations.LoadAsync(thirdBranch, Ct))!.Messages[1], "转");
        Assert.True(await LaterAsync(h, third));
        Assert.True((await h.SummaryService.GetAsync((await h.SummaryService.ForConversationAsync(third, Ct))!.Node.Id, Ct))!.Markers.HasLaterContent);
    }

    [Fact]
    public async Task It_is_refused_without_a_branch_and_while_a_branch_answers_and_an_archived_branch_is_not_covered()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        Assert.Equal(SummarizeRejection.NoBranches, (await h.SummaryService.SummarizeAsync(root, SummaryScope.WithBranches, Ct)).Rejection);

        var branch = await h.BranchAsync(root, answer, "蒸汽机车");
        var held = h.Client.Hold("部分");
        var asked = await h.Conversations.AskAsync(branch, "蒸汽机车谁造的？", Ct);
        await held.Started.Task;
        Assert.Equal(SummarizeRejection.BranchAnswerInProgress, (await h.SummaryService.SummarizeAsync(root, SummaryScope.WithBranches, Ct)).Rejection);
        Assert.True((await h.SummaryService.SummarizeAsync(root, SummaryScope.Conversation, Ct)).Accepted);
        held.Release.TrySetResult();
        await h.WaitForAnswerAsync(asked.Answer!.Value);
        await ChatHarness.UntilAsync(async () => await h.SummaryService.LatestTaskAsync(root, Ct) is { State: GenerationTaskState.Completed });

        // The only branch archived: nothing to cover.
        Assert.True((await h.Conversations.ArchiveAsync(branch, Ct)).Archived);
        Assert.Equal(SummarizeRejection.NoBranches, (await h.SummaryService.SummarizeAsync(root, SummaryScope.WithBranches, Ct)).Rejection);
    }

    [Fact]
    public async Task When_the_whole_does_not_fit_a_branch_with_a_summary_goes_as_its_summary_and_otherwise_it_is_refused()
    {
        var model = new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", ContextWindowTokens: 12_000);
        await using var h = await ChatHarness.StartAsync(model: model);
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var summarized = await h.BranchAsync(root, answer, "蒸汽机车");
        h.Client.Reply(new string('汽', 6_000));
        await h.AskAsync(summarized, "蒸汽机车谁造的？");
        await h.SummarizeAsync(summarized);
        var plain = await h.BranchAsync(root, answer, "铁轨");
        await h.AskAsync(plain, "铁轨多宽？");

        var node = await SummarizeWithBranchesAsync(h, root);

        var request = h.Client.Requests.Last(FakeChatClient.IsKnowledgeSummary);
        var branches = request.Turns[^1].Content;
        Assert.Contains("已有的总结或回顾", branches, StringComparison.Ordinal);
        Assert.Contains("不是原文：\n" + FakeChatClient.DefaultSummaryTitle + "\n总结了", branches, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('汽', 100), branches, StringComparison.Ordinal);
        Assert.Contains("问：铁轨多宽？", branches, StringComparison.Ordinal);
        var covered = (await h.SummaryService.GetAsync(node, Ct))!.Current.Branches;
        Assert.True(covered.Single(b => b.Conversation == summarized).Shortened);
        Assert.False(covered.Single(b => b.Conversation == plain).Shortened);

        // A long branch with neither a summary nor a recap cannot be shortened: refused, nothing saved.
        h.Client.Reply(new string('轨', 6_000));
        await h.AskAsync(plain, "为什么是这个宽度？");
        var refused = await h.SummaryService.SummarizeAsync(root, SummaryScope.WithBranches, Ct);
        Assert.Equal((SummarizeRejection.BranchesTooLong, 1), (refused.Rejection, refused.BranchesWithoutShortText));
        Assert.Single((await h.SummaryService.GetAsync(node, Ct))!.Versions);
    }

    [Fact]
    public async Task A_branch_with_a_recap_goes_as_its_key_points_when_the_whole_does_not_fit()
    {
        var model = new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", ContextWindowTokens: 12_000);
        await using var h = await ChatHarness.StartAsync(model: model);
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, answer, "蒸汽机车");
        h.Client.Reply(new string('汽', 12_000));
        var long1 = await h.AskAsync(branch, "蒸汽机车谁造的？");
        var recaps = h.Get<IRecapStore>();
        Assert.True(await recaps.SaveAsync(branch, new RecapDraft(["斯蒂芬森造了火箭号。"], []), long1.Seq, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        var node = await SummarizeWithBranchesAsync(h, root);

        var branches = h.Client.Requests.Last(FakeChatClient.IsKnowledgeSummary).Turns[^1].Content;
        Assert.Contains("- 斯蒂芬森造了火箭号。", branches, StringComparison.Ordinal);
        Assert.True((await h.SummaryService.GetAsync(node, Ct))!.Current.Branches.Single().Shortened);
    }

    [Fact]
    public async Task A_deleted_branch_stays_in_the_range_as_gone_and_an_edit_keeps_the_branches()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var kept = await h.BranchAsync(root, answer, "蒸汽机车");
        await h.AskAsync(kept, "蒸汽机车谁造的？");
        var gone = await h.BranchAsync(root, answer, "铁轨");
        await h.AskAsync(gone, "铁轨多宽？");
        var node = await SummarizeWithBranchesAsync(h, root);

        var scope = await h.ConversationDeletion.InspectAsync([gone], Ct);
        Assert.True((await h.ConversationDeletion.DeleteAsync(scope, Ct)).IsDeleted);
        Assert.Null(await h.Database.ReadAsync(c => SqliteConnections.ForeignKeyViolation(c), Ct));

        var detail = (await h.SummaryService.GetAsync(node, Ct))!;
        Assert.True(detail.Current.Branches.Single(b => b.Conversation == gone).Deleted);
        Assert.False(detail.Current.Branches.Single(b => b.Conversation == kept).Deleted);
        Assert.False(detail.Markers.HasLaterContent);

        var edited = await h.SummaryService.SaveEditAsync(node, detail.Current.Id, "改过的标题", "改过的正文", Ct);
        var after = (await h.SummaryService.GetAsync(node, Ct))!.Versions.Single(v => v.Id == edited);
        Assert.Equal(detail.Current.Branches.Select(b => (b.Conversation, b.ToSeq, b.Deleted)), after.Branches.Select(b => (b.Conversation, b.ToSeq, b.Deleted)));

        // Deleting the summarized conversation takes the rows with its versions.
        var all = await h.ConversationDeletion.InspectAsync([root], Ct);
        Assert.True((await h.ConversationDeletion.DeleteAsync(all, Ct)).IsDeleted);
        Assert.Equal(0, await h.CountAsync("summary_version_branch"));
    }

    [Fact]
    public async Task A_branch_question_goes_with_its_quotes_and_notes_and_a_quote_only_question_is_kept()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, answer, "蒸汽机车");
        // Fixed replies: the fake's default reply echoes its prompt, which would carry the quotes in through the answers.
        await AskQuotingAsync(h, branch, new Question("") { Quotes = [new QuoteBlock(0, "轨距是 1435 毫米。", "这个数字从哪来？")] }, "回答一");
        await AskQuotingAsync(h, branch, new Question("[1] 为什么重要？") { Quotes = [new QuoteBlock(0, "标准轨距", null)] }, "回答二");
        var paste = (await h.ResourceService.AttachPasteAsync(new DraftSlot(h.Workspace, branch, "main"), "开头的话。" + new string('长', 2_000), Ct)).Resource!;
        await AskQuotingAsync(h, branch, new Question("") { Attachments = [paste.Resource.Id] }, "回答三");

        await SummarizeWithBranchesAsync(h, root);

        var request = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary);
        var branches = request.Turns.Where(t => t.Role != ChatRole.System).Select(t => t.Content).Last();
        var lines = branches.Split('\n');
        Assert.Equal(lines.Count(l => l.StartsWith("答：", StringComparison.Ordinal)), lines.Count(l => l.StartsWith("问：", StringComparison.Ordinal)));
        Assert.Contains("轨距是 1435 毫米。", branches, StringComparison.Ordinal);
        Assert.Contains("这个数字从哪来？", branches, StringComparison.Ordinal);
        Assert.Contains("标准轨距", branches, StringComparison.Ordinal);
        // An attachment goes as its name and opening, as in the conversation's own messages (requirements §10.4.3).
        Assert.Contains("[附件：粘贴的文字]（开头）\n开头的话。", branches, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('长', 400), branches, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_goes_with_its_whole_passage_and_each_question_with_the_attempt_the_conversation_sends()
    {
        await using var h = await ChatHarness.StartAsync();
        var passage = new string('甲', 250) + "尾部独有的内容";
        h.Client.Reply(passage);
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, answer, passage);
        // The root's answer regenerated: the attempt the branch left from no longer goes with the conversation.
        h.Client.Reply("新的回答");
        await h.RetryAsync(root, answer.Id);
        h.Client.Reply("旧的那次回答");
        var old = await h.AskAsync(branch, "最后那几个字是什么意思？");
        h.Client.Reply("重新生成的回答");
        await h.RetryAsync(branch, old.Id);
        h.Client.CutOff("写到一半的回答");
        await h.AskAsync(branch, "还有呢？");

        await SummarizeWithBranchesAsync(h, root);

        var branches = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary).Turns[^1].Content;
        Assert.Contains("引用的段落：\n> " + passage + "\n", branches, StringComparison.Ordinal);
        // As the conversation's own messages go (ConversationRules.SelectContext, D-051): one attempt per question, the
        // latest with text, and one that did not complete is marked so.
        Assert.Contains("问：最后那几个字是什么意思？\n答：重新生成的回答\n", branches, StringComparison.Ordinal);
        Assert.DoesNotContain("旧的那次回答", branches, StringComparison.Ordinal);
        Assert.Contains("问：还有呢？\n答：写到一半的回答\n\n" + ModelPhrases.Current.AnswerCutOff, branches, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_question_taken_back_in_a_covered_branch_is_not_later_content()
    {
        // Health check P9-5; requirements §7.1 (v0.67) and §10.10.6.
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, answer, "蒸汽机车");
        await h.AskAsync(branch, "蒸汽机车谁造的？");
        var node = await SummarizeWithBranchesAsync(h, root);
        Assert.False(await LaterAsync(h, root));

        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var failed = await h.Conversations.AskAsync(branch, "后来呢？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        Assert.True(await LaterAsync(h, root));

        var question = (await h.Store.GetMessagesAsync(branch, Ct))[^2];
        await h.Store.TakeBackAsync(branch, question.Id, DateTimeOffset.UtcNow, null, Ct);

        Assert.False(await LaterAsync(h, root));
        var detail = (await h.SummaryService.GetAsync(node, Ct))!;
        Assert.False(detail.Markers.HasLaterContent);
        Assert.False(detail.HasLaterContent(detail.Node.Current));
    }

    private static async Task AskQuotingAsync(ChatHarness h, ConversationId id, Question question, string reply)
    {
        h.Client.Reply(reply);
        var sent = await h.Conversations.AskAsync(id, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await h.WaitForAnswerAsync(sent.Answer!.Value);
    }

    private static async Task<SummaryNodeId> SummarizeWithBranchesAsync(ChatHarness h, ConversationId conversation)
    {
        var outcome = await h.SummaryService.SummarizeAsync(conversation, SummaryScope.WithBranches, Ct);
        Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
        await ChatHarness.UntilAsync(async () =>
            await h.SummaryService.LatestTaskAsync(conversation, Ct) is { State: GenerationTaskState.Completed } s && s.Id == outcome.Task);
        return (await h.SummaryService.ForConversationAsync(conversation, Ct))!.Node.Id;
    }

    private static async Task<bool> LaterAsync(ChatHarness h, ConversationId conversation) =>
        (await h.SummaryService.ForConversationAsync(conversation, Ct))!.Markers.HasLaterContent;
}
