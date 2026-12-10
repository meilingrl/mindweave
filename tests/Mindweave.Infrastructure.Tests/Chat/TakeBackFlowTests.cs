using Microsoft.Data.Sqlite;
using Mindweave.Application.Ai;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Taking a question back (requirements v0.50 §6.2, architecture §5, D-061): the last question whose answer did not
/// complete is marked, never edited; it and its attempts stay readable and leave what the model is given.
/// </summary>
public class TakeBackFlowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_question_taken_back_is_kept_marked_and_left_out_of_the_next_request()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var failed = await h.Conversations.AskAsync(conversation, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[^2];

        var at = DateTimeOffset.FromUnixTimeMilliseconds(1_765_000_000_000);
        var marked = await h.Store.TakeBackAsync(conversation, question.Id, at, null, Ct);

        Assert.Equal(at, marked.TakenBackAt);
        var stored = await h.Store.GetMessagesAsync(conversation, Ct);
        Assert.Equal(4, stored.Count);
        Assert.Equal(at, stored[2].TakenBackAt);
        Assert.Equal(question.Text, stored[2].Text);
        Assert.Null(stored[3].TakenBackAt);

        // Twice is refused: it is no longer a question that may be taken back.
        await Assert.ThrowsAsync<AnswerInProgressException>(() => h.Store.TakeBackAsync(conversation, question.Id, at, null, Ct));

        await h.AskAsync(conversation, "第一台蒸汽机车是谁造的？");
        var dialogue = FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content).ToList();
        Assert.Equal(["火车是怎么发明的？", first.Text, "第一台蒸汽机车是谁造的？"], dialogue);
    }

    /// <summary>
    /// In the list, a failed answer taken back no longer asks for attention, and a conversation without a title is named by a
    /// question that stands; by the one taken back only while there is none.
    /// </summary>
    [Fact]
    public async Task The_list_reads_past_a_turn_taken_back()
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Titles.FailNext(GenerationErrorKind.Unauthorized, 20);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var started = await h.Conversations.StartAsync(h.Workspace, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(started.Answer!.Value);
        var conversation = started.Conversation;
        Assert.Equal(MessageState.Failed, (await RowAsync(h, conversation)).LastAnswerState);

        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];
        await h.Store.TakeBackAsync(conversation, question.Id, DateTimeOffset.UtcNow, null, Ct);
        var taken = await RowAsync(h, conversation);
        Assert.Null(taken.LastAnswerState);
        Assert.Equal("蒸汽机车谁造的？", taken.FirstQuestion);

        await h.AskAsync(conversation, "第一台蒸汽机车是谁造的？");
        var resent = await RowAsync(h, conversation);
        Assert.Equal(MessageState.Complete, resent.LastAnswerState);
        Assert.Equal("第一台蒸汽机车是谁造的？", resent.FirstQuestion);
    }

    private static async Task<ConversationSummary> RowAsync(ChatHarness h, ConversationId conversation) =>
        (await h.Store.ListAsync(h.Workspace, Ct)).Single(r => r.Conversation.Id == conversation);

    /// <summary>
    /// Through the conversation: the question's attachment goes back into the conversation's draft in the same write, the
    /// page hears the change, and the edited question is sent again with it. A second take-back is refused with nothing.
    /// </summary>
    [Fact]
    public async Task Taking_back_returns_the_attachments_to_the_draft_to_send_again()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var draft = new DraftSlot(h.Workspace, conversation, "main");
        var path = Path.Combine(Path.GetTempPath(), $"take-back-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "蒸汽机车年表", Ct);
        var file = (await h.ResourceService.AttachFileAsync(draft, path, Ct)).Resource!.Resource.Id;
        File.Delete(path);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var failed = await h.Conversations.AskAsync(conversation, "按年表，蒸汽机车谁造的？", [file], Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        Assert.Empty(await h.Resources.GetDraftAsync(draft, Ct));
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[^2];
        var changed = new List<ConversationId>();
        h.Conversations.ConversationChanged += (_, id) => changed.Add(id);

        var taken = await h.Conversations.TakeBackAsync(conversation, question.Id, draft, Ct);

        Assert.NotNull(taken);
        Assert.True(taken.IsTakenBack);
        Assert.Equal("按年表，蒸汽机车谁造的？", ContentBlocks.TypedTextOf(taken.Blocks));
        Assert.Equal([file], (await h.Resources.GetDraftAsync(draft, Ct)).Select(r => r.Resource.Id));
        Assert.Contains(conversation, changed);
        Assert.Null(await h.Conversations.TakeBackAsync(conversation, question.Id, draft, Ct));

        h.Client.Reply("理查德·特里维西克。");
        var again = await h.Conversations.AskAsync(conversation, "按年表，第一台蒸汽机车谁造的？", [file], Ct);
        Assert.True(again.Accepted, again.Rejection?.ToString());
        await h.WaitForAnswerAsync(again.Answer!.Value);
        var messages = await h.Store.GetMessagesAsync(conversation, Ct);
        Assert.Equal([file], ContentBlocks.AttachmentsOf(messages[^2].Blocks).Select(a => a.Resource));
        Assert.Equal([file], ContentBlocks.AttachmentsOf(messages[2].Blocks).Select(a => a.Resource));
        Assert.Empty(await h.Resources.GetDraftAsync(draft, Ct));
    }

    /// <summary>
    /// Health check P5-1, case 1: a branch's context is frozen when it is made (§6.2), so a take-back in the parent
    /// afterwards leaves the turn it left from whole in what the branch sends: the question goes with the answer.
    /// </summary>
    [Fact]
    public async Task A_branch_from_an_attempt_taken_back_does_not_send_the_answer_without_its_question()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句话"]);
        var failed = await h.Conversations.AskAsync(root, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var stored = await h.Store.GetMessagesAsync(root, Ct);
        var child = (await h.Conversations.CreateBranchAsync(root, BranchFlowTests.Selection(stored[^1], "半句"), Ct)).Child;

        Assert.NotNull(await h.Conversations.TakeBackAsync(root, stored[^2].Id, new DraftSlot(h.Workspace, root, "main"), Ct));
        await h.AskAsync(child, "这半句是什么意思？");

        var phrases = Mindweave.Application.Languages.ModelPhrases.Current;
        Assert.Equal(
            ["火车是怎么发明的？", first.Text, "蒸汽机车谁造的？", "半句话\n\n" + phrases.AnswerCutOff, BranchContext.QuotedQuestion("半句", "这半句是什么意思？", phrases)],
            FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content));
    }

    /// <summary>Health check P5-1, case 2: 新建分支 after a take-back leaves from the last message that stands.</summary>
    [Fact]
    public async Task A_new_branch_after_a_take_back_does_not_send_the_attempt_taken_back()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句话"]);
        var failed = await h.Conversations.AskAsync(root, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var question = (await h.Store.GetMessagesAsync(root, Ct))[^2];
        await h.Store.TakeBackAsync(root, question.Id, DateTimeOffset.UtcNow, null, Ct);

        var child = (await h.Conversations.ContinueInBranchAsync(root, Ct)).Child;
        await h.AskAsync(child, "三");

        Assert.Equal(
            ["火车是怎么发明的？", first.Text, "三"],
            FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content));
    }

    /// <summary>
    /// Health check P5-1, case 2, in a branch whose only question was taken back: 新建分支 leaves from no message of it, and
    /// the new branch still has what the branch has above it, and the branch's quote, which goes with the first question
    /// after it in the chain, as the branch would send it: in the request, the title request and the summary's background.
    /// </summary>
    [Fact]
    public async Task A_new_branch_of_a_quoted_branch_with_nothing_standing_carries_its_quote()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var branch = await h.BranchAsync(root, first, "火车");
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句话"]);
        var failed = await h.Conversations.AskAsync(branch, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        await h.Store.TakeBackAsync(branch, (await h.Store.GetMessagesAsync(branch, Ct))[0].Id, DateTimeOffset.UtcNow, null, Ct);

        var child = (await h.Conversations.ContinueInBranchAsync(branch, Ct)).Child;
        h.Client.Reply("答");
        await h.AskAsync(child, "三");

        Assert.Equal(
            ["火车是怎么发明的？", first.Text, BranchContext.QuotedQuestion("火车", "三", Mindweave.Application.Languages.ModelPhrases.Current)],
            FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content));
        // The title is asked with the quote too, as the branch's own would be.
        static bool ChildTitle(ChatRequest r) => FakeChatClient.IsTitle(r) && r.Turns[^1].Content.Contains('三', StringComparison.Ordinal);
        await ChatHarness.UntilAsync(() => Task.FromResult(h.Client.Requests.Any(ChildTitle)));
        Assert.Contains("> 火车", h.Client.Requests.Last(ChildTitle).Turns[^1].Content, StringComparison.Ordinal);
        // And its summary has it as the branch's background, with the answer it is from.
        await h.SummarizeAsync(child);
        Assert.Contains(
            PromptLibrary.Get("summary-branch-background", ("quote", "火车"), ("excerpt", first.Text)),
            h.Client.Requests.Last(FakeChatClient.IsKnowledgeSummary).Turns.Where(t => t.Role == ChatRole.System).Select(t => t.Content));
    }

    [Fact]
    public async Task A_completed_answer_s_question_cannot_be_taken_back()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];

        await Assert.ThrowsAsync<AnswerInProgressException>(() => h.Store.TakeBackAsync(conversation, question.Id, DateTimeOffset.UtcNow, null, Ct));
        Assert.Null((await h.Store.GetMessagesAsync(conversation, Ct))[0].TakenBackAt);
    }

    [Fact]
    public async Task Only_a_question_can_carry_the_mark()
    {
        await using var h = await ChatHarness.StartAsync();
        var (_, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");

        var refused = await Assert.ThrowsAsync<SqliteException>(() => h.Database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction, "UPDATE message SET taken_back_at = 1 WHERE id = $id;", ("$id", answer.Id.ToString())),
            Ct));
        Assert.Contains("CHECK", refused.Message, StringComparison.Ordinal);
    }
}
