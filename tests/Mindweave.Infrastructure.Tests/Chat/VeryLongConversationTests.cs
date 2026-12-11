using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Summaries;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// The owner's second hand test of P5-1 (2026-12-03): conversations of more than 60,000 tokens, with the context capacity
/// set to 8,000–12,000. Every run of about 4,000 tokens became one context summary of about 800, and fifteen of them did
/// not fit: 总结 was refused as too long even compressed, and at 12,000 the conversation could not be continued. When the
/// summaries of single runs do not fit, older runs are now summarized together in larger runs, so a long conversation
/// always fits a small window.
/// </summary>
public class VeryLongConversationTests(ITestOutputHelper output)
{
    /// <summary>About 1,000 estimated tokens.</summary>
    private static readonly string LongAnswer = new('史', 1_000);

    /// <summary>A context summary as long as the prompt allows (600 characters).</summary>
    private static readonly string FullContextSummary = new('要', 600);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(8_000)]
    [InlineData(10_000)]
    [InlineData(12_000)]
    public async Task A_conversation_of_60000_tokens_is_summarized_on_a_small_window(int capacity)
    {
        var (h, conversation) = await LongConversation.StartAsync();
        await using var harness = h;
        await SetCapacityAsync(h, capacity);
        var before = h.Client.Requests.Count;

        var node = await h.SummarizeAsync(conversation);

        var requests = h.Client.Requests.Skip(before).ToList();
        output.WriteLine($"{requests.Count} requests, {requests.Count(FakeChatClient.IsSummary)} of them context summaries");
        Assert.All(requests, r => Assert.True(Fits(r), Size(r)));
        Assert.True((await h.SummaryService.GetAsync(node, Ct))!.Versions.Single().MadeFromContextSummaries);
    }

    [Theory]
    [InlineData(8_000)]
    [InlineData(12_000)]
    public async Task A_conversation_of_60000_tokens_can_be_continued_on_a_small_window(int capacity)
    {
        var (h, conversation) = await LongConversation.StartAsync();
        await using var harness = h;
        await SetCapacityAsync(h, capacity);
        var before = h.Client.Requests.Count;

        h.Client.Reply("接着讲。");
        var answer = await h.AskAsync(conversation, "接着讲");

        Assert.Equal(MessageState.Complete, answer.State);
        Assert.All(h.Client.Requests.Skip(before), r => Assert.True(Fits(r), Size(r)));
    }

    /// <summary>
    /// The conversation of 60 turns written once on the default capacity and copied for each row: each row then stores
    /// context summaries for its own capacity in its own copy.
    /// </summary>
    private static readonly SeededFolder<ConversationId> LongConversation = new("a conversation of 60 turns", async (h, _) =>
    {
        var conversation = await LongConversationAsync(h, turns: 60);
        await h.SettleAsync(conversation);
        return conversation;
    });

    /// <summary>The capacity set, and every context summary the step asks for as long as allowed.</summary>
    private static async Task SetCapacityAsync(ChatHarness h, int capacity)
    {
        EnqueueFullContextSummaries(h);
        var settings = (await h.Models.GetActiveSnapshotAsync(Ct))!;
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", settings.Model, null, capacity), Ct);
    }

    /// <summary>The estimated input and the output asked for stay within the capacity, less the margin.</summary>
    private static bool Fits(ChatRequest request)
    {
        var budget = ContextBudget.For(request.Model);
        return TokenEstimator.Request(request.Turns.Select(t => t.Content)) + (request.Model.MaxOutputTokens ?? budget.OutputReserve) <= budget.Capacity - budget.Margin;
    }

    private static string Size(ChatRequest r) =>
        $"{TokenEstimator.Request(r.Turns.Select(t => t.Content))} + {r.Model.MaxOutputTokens} over {r.Model.Capabilities.ContextWindowTokens}";

    private static void EnqueueFullContextSummaries(ChatHarness h)
    {
        for (var i = 0; i < 400; i++)
        {
            h.Client.ContextSummaries.Replies.Enqueue(FullContextSummary);
        }
    }

    /// <summary>Written on the default capacity, every context summary as long as allowed.</summary>
    private static async Task<ConversationId> LongConversationAsync(ChatHarness h, int turns)
    {
        EnqueueFullContextSummaries(h);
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
}
