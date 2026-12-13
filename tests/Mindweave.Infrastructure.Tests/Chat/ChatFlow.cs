using Mindweave.Application.Storage;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Summaries;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Common conversation steps on a <see cref="ChatHarness"/>, each waiting until its result is stored. Shared by the
/// Chat and Faults suites instead of a private copy in every file.
/// </summary>
internal static class ChatFlow
{
    /// <summary>The material the attachment flows paste: three paragraphs, the second on who improved the steam engine.</summary>
    public const string Material = "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明：瓦特改良了蒸汽机。\n\n第三段讲信号灯。";

    /// <summary>An answer of 1,000 characters, about 1,000 estimated tokens: a few turns fill a small context.</summary>
    public static readonly string LongAnswer = new('史', 1_000);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A selection of <paramref name="quote"/> in <paramref name="source"/>, to branch from.</summary>
    public static BranchSelection Selection(Message source, string quote) =>
        new(source.Id, 0, quote, "{\"v\":1}", 1, "test-profile");

    /// <summary>Starts a conversation with <paramref name="question"/> and waits for its finished answer.</summary>
    public static async Task<(ConversationId Root, Message Answer)> RootWithAnswerAsync(this ChatHarness h, string question)
    {
        var sent = await h.Conversations.StartAsync(h.Workspace, question, Ct);
        return (sent.Conversation, await h.WaitForAnswerAsync(sent.Answer!.Value));
    }

    /// <summary>Asks <paramref name="question"/> in <paramref name="conversation"/> and waits for its finished answer.</summary>
    public static async Task<Message> AskAsync(this ChatHarness h, ConversationId conversation, string question)
    {
        var sent = await h.Conversations.AskAsync(conversation, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return await h.WaitForAnswerAsync(sent.Answer!.Value);
    }

    /// <summary>Asks <paramref name="question"/> in <paramref name="conversation"/>, answered with <paramref name="reply"/>.</summary>
    public static Task<Message> AskAsync(this ChatHarness h, ConversationId conversation, string question, string reply)
    {
        h.Client.Reply(reply);
        return h.AskAsync(conversation, question);
    }

    /// <summary>
    /// Starts a conversation of <paramref name="turns"/> questions, each answered with <see cref="LongAnswer"/>, and waits
    /// for every answer.
    /// </summary>
    public static async Task<ConversationId> LongConversationAsync(this ChatHarness h, int turns)
    {
        h.Client.Reply(LongAnswer);
        var sent = await h.Conversations.StartAsync(h.Workspace, "问题 0", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        for (var i = 1; i < turns; i++)
        {
            h.Client.Reply(LongAnswer);
            await h.AskAsync(sent.Conversation, $"问题 {i}");
        }

        return sent.Conversation;
    }

    /// <summary>Pastes <paramref name="text"/> into a new exploration's draft; returns the attachment's resource.</summary>
    public static async Task<ResourceId> PasteAsync(this ChatHarness h, string text) =>
        (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), text, Ct)).Resource!.Resource.Id;

    /// <summary>
    /// Starts a conversation with <paramref name="question"/> and <paramref name="material"/> pasted as its attachment, and
    /// waits for its finished answer.
    /// </summary>
    public static async Task<(ConversationId Conversation, Message Answer)> AskWithAttachmentAsync(
        this ChatHarness h, string question, string material = Material, int timeoutMs = 5000)
    {
        var resource = await h.PasteAsync(material);
        var sent = await h.Conversations.StartAsync(h.Workspace, question, [resource], null, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return (sent.Conversation, await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: timeoutMs));
    }

    /// <summary>Branches from <paramref name="answer"/> quoting <paramref name="quote"/>; returns the child conversation.</summary>
    public static async Task<ConversationId> BranchAsync(this ChatHarness h, ConversationId parent, Message answer, string quote = "q")
    {
        var branch = await h.Conversations.CreateBranchAsync(parent, Selection(answer, quote), Ct);
        Assert.True(branch.Accepted, branch.Rejection?.ToString());
        return branch.Child;
    }

    /// <summary>Retries <paramref name="answer"/> once the conversation has no unfinished answer, and waits for the new one.</summary>
    public static async Task<Message> RetryAsync(this ChatHarness h, ConversationId conversation, MessageId answer)
    {
        await ChatHarness.UntilAsync(() => !h.Generation.HasUnfinishedAnswer(conversation));
        var sent = await h.Conversations.RetryAsync(conversation, answer, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return await h.WaitForAnswerAsync(sent.Answer!.Value);
    }

    /// <summary>Summarizes <paramref name="conversation"/> and waits until that task completed; returns the summary node.</summary>
    public static async Task<SummaryNodeId> SummarizeAsync(this ChatHarness h, ConversationId conversation)
    {
        var outcome = await h.SummaryService.SummarizeAsync(conversation, Ct);
        Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
        await ChatHarness.UntilAsync(async () =>
            await h.SummaryService.LatestTaskAsync(conversation, Ct) is { State: GenerationTaskState.Completed } s && s.Id == outcome.Task);
        return (await h.SummaryService.ForConversationAsync(conversation, Ct))!.Node.Id;
    }

    /// <summary>Summarizes <paramref name="conversation"/> with <paramref name="reply"/> as the summary; returns the summary node.</summary>
    public static Task<SummaryNodeId> SummarizeAsync(this ChatHarness h, ConversationId conversation, string reply)
    {
        h.Client.Knowledge.Replies.Enqueue(reply);
        return h.SummarizeAsync(conversation);
    }

    /// <summary>A root conversation with one answer, summarized; its title settled first so later counts do not race it.</summary>
    public static async Task<(ConversationId Conversation, SummaryNodeId Node)> SummarizedRootAsync(this ChatHarness h, string question)
    {
        var (root, _) = await h.RootWithAnswerAsync(question);
        await h.SettleAsync(root);
        return (root, await h.SummarizeAsNamedAsync(root, question));
    }

    /// <summary>
    /// Summarizes with a title of its own, so no two summaries share a name and no background naming task renames one
    /// while a test compares names.
    /// </summary>
    public static Task<SummaryNodeId> SummarizeAsNamedAsync(this ChatHarness h, ConversationId conversation, string question)
    {
        var name = question.TrimEnd('？');
        h.Client.Knowledge.Replies.Enqueue($"标题：{name}的总结\n短名：{name}\n\n关于{name}的正文。");
        return h.SummarizeAsync(conversation);
    }

    /// <summary>A question whose answer row is streaming, written directly so the store's guards can be tried without the coordinator.</summary>
    public static async Task<(GenerationTaskId Task, MessageId Answer)> SeedStreamingAsync(this ChatHarness h)
    {
        var held = h.Client.Hold("x");
        var sent = await h.Conversations.StartAsync(h.Workspace, "q", Ct);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5), Ct);
        await h.Generation.StopAsync(sent.Answer!.Value);

        // Re-create a streaming row directly so the guards can be exercised without the coordinator.
        var conversation = sent.Conversation;
        var now = DateTimeOffset.UtcNow;
        var answer = new Message(MessageId.New(), conversation, 0, MessageRole.Assistant, ContentBlocks.FromText(string.Empty), MessageState.Pending, 0, null, null, null, now, null);
        var question = new Message(MessageId.New(), conversation, 0, MessageRole.User, ContentBlocks.FromText("q2"), MessageState.Complete, 0, null, null, null, now, now);
        var task = AnswerTask(conversation, answer.Id);
        await h.Store.AppendQuestionAsync(question, answer, task, Ct);
        Assert.True(await h.Store.MarkRunningAsync(task.Id, answer.Id, now, Ct));
        return (task.Id, answer.Id);
    }

    /// <summary>An answer task for <paramref name="answer"/>, with a fixed model snapshot.</summary>
    public static GenerationTaskRecord AnswerTask(ConversationId conversation, MessageId answer) =>
        new(GenerationTaskId.New(), GenerationTaskKind.Answer, conversation, answer,
            new ModelSnapshot("m", "https://fake.example/v1", ChatProtocol.ChatCompletions, "fake-model", "ref", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions)),
            [], DateTimeOffset.UtcNow);

    /// <summary>The number of rows in <paramref name="table"/>.</summary>
    public static Task<long> CountAsync(this ChatHarness h, string table) =>
        h.Database.ReadAsync(c => c.Scalar<long>(null, $"SELECT count(*) FROM {table};"), Ct);
}
