using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Ai;
using Mindweave.Application.Export;
using Mindweave.Application.Models;
using Mindweave.Application.Summaries;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Export;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check 0.7, finding P5-1: the summary request reserved 16,384 tokens for its output, and that reserve came out
/// of the input space. Each test states what the user should get. The first three are the finding's reproduction (all
/// failed before the fix); the rest are the tests the finding said were missing.
/// </summary>
public class SummaryBudgetTests(ITestOutputHelper output)
{
    /// <summary>About 1,000 estimated tokens.</summary>
    private static readonly string LongAnswer = new('史', 1_000);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Default settings (no capacity declared: 32,000). Thirteen answers of 1,000 characters are about 13,100 estimated
    /// tokens: an answer has 24,704, so the next question would send them whole. The summary should read them whole too.
    /// </summary>
    [Fact]
    public async Task A_conversation_that_an_answer_still_sends_whole_is_summarized_from_its_whole_text()
    {
        await using var h = await ChatHarness.StartAsync();
        var conversation = await LongConversationAsync(h, turns: 13);

        // What the context ring shows: not compressed, and well inside the answer's budget.
        var ring = (await h.Conversations.GetContextUsageAsync(conversation, Ct))!;
        output.WriteLine($"ring: {ring.Tokens} of {ring.Budget} ({100 * ring.Tokens / ring.Budget}%), compressed: {ring.Compressed}");
        Assert.False(ring.Compressed);
        Assert.True(ring.Tokens < ring.Budget * 2 / 3);

        var node = await h.SummarizeAsync(conversation);

        var request = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary);
        var dialogue = request.Turns.Where(t => t.Role != ChatRole.System).ToList();
        var digests = h.Client.Requests.Where(FakeChatClient.IsSummary).ToList();
        var stored = await h.Summaries.ListAsync([conversation], Ct);
        output.WriteLine($"summary request: {dialogue.Count} dialogue turns of 27, {request.Turns.Count(t => t.Role == ChatRole.System)} system turns");
        output.WriteLine($"context digests requested: {digests.Count}; stored: {string.Join(", ", stored.Select(s => $"messages {s.Key.FromSeq + 1}-{s.Key.ToSeq + 1}"))}");
        output.WriteLine($"answers marked as sent with a digest: {(await h.Summaries.CompressedAnswersAsync(conversation, Ct)).Count}");
        output.WriteLine($"summary task input_summary_ids: {await h.Database.ReadAsync(c => Sqlite.SqliteCommands.Scalar<string>(c, null, "SELECT input_summary_ids FROM generation_task WHERE kind = 'summary';"), Ct)}");

        // The summary model read every message (13 questions, 13 answers) and the request line; no digest stood in for any.
        Assert.Empty(digests);
        Assert.Equal(27, dialogue.Count);

        // The output gets what the input leaves, between the floor and the full cap, and the two fit the model together.
        Assert.InRange(request.Model.MaxOutputTokens!.Value, SummaryService.MinimumSummaryOutputTokens, SummaryService.SummaryOutputTokens - 1);
        Assert.True(Fits(request), $"{TokenEstimator.Request(request.Turns.Select(t => t.Content))} + {request.Model.MaxOutputTokens} over {ContextBudget.DefaultCapacity}");
        var version = (await h.SummaryService.GetAsync(node, Ct))!.Versions.Single();
        Assert.False(version.MadeFromContextSummaries);
    }

    /// <summary>
    /// A conversation past what fits beside the least output (about 20,600 estimated tokens on default settings) is still
    /// summarized from context summaries of its earlier part. The version says so, and the request fits the model.
    /// </summary>
    [Fact]
    public async Task A_conversation_too_long_for_the_summary_is_read_partly_from_context_summaries_and_the_version_says_so()
    {
        await using var h = await ChatHarness.StartAsync();
        var conversation = await LongConversationAsync(h, turns: 24);

        var node = await h.SummarizeAsync(conversation);

        var request = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary);
        Assert.Contains(h.Client.Requests, FakeChatClient.IsSummary);
        Assert.Contains(request.Turns, t => t.Role == ChatRole.System && t.Content.Contains("较早一段对话", StringComparison.Ordinal));
        Assert.Equal(SummaryService.MinimumSummaryOutputTokens, request.Model.MaxOutputTokens);
        Assert.True(Fits(request), $"{TokenEstimator.Request(request.Turns.Select(t => t.Content))} + {request.Model.MaxOutputTokens} over {ContextBudget.DefaultCapacity}");

        var detail = (await h.SummaryService.GetAsync(node, Ct))!;
        Assert.True(detail.Versions.Single().MadeFromContextSummaries);

        // An exported file's source note says so too, in the label's words (health check 1.0 P9-2).
        var export = new SummaryExportService(h.SummaryNodes, h.Store, new AtomicFileWriter(NullLogger<AtomicFileWriter>.Instance), NullLogger<SummaryExportService>.Instance);
        var file = SummaryMarkdown.Format(await export.ReadAsync(node, detail.Node.Current, _ => "长对话", Ct));
        Assert.Contains("> 来源会话：长对话 · 覆盖到第 48 条消息 · 较早的对话按压缩摘要读入 · 第 1 版（生成）", file, StringComparison.Ordinal);
    }

    /// <summary>
    /// A conversation of about 20,000 tokens, written on the default model, then summarized after the user declared the
    /// smallest capacity allowed (2,000). Not even one context summary of all its earlier part fits beside the summary's
    /// instructions, so the summary is refused as too long for the model before anything is sent, and no task is stored.
    /// (Until 0.6.61 this held at 8,192 too; there older runs are now summarized together, see VeryLongConversationTests.)
    /// </summary>
    [Fact]
    public async Task A_conversation_too_long_even_compressed_refuses_the_summary_before_anything_is_sent()
    {
        await using var h = await ChatHarness.StartAsync();
        var conversation = await LongConversationAsync(h, turns: 20);
        var settings = (await h.Models.GetActiveSnapshotAsync(Ct))!;
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", settings.Model, null, 2_000), Ct);
        Assert.Empty(await h.Summaries.ListAsync([conversation], Ct));
        var sent = h.Client.Requests.Count;

        var outcome = await h.SummaryService.SummarizeAsync(conversation, Ct);

        Assert.Equal(SummarizeRejection.TooLongForModel, outcome.Rejection);
        Assert.Equal(sent, h.Client.Requests.Count);
        Assert.Null(await h.SummaryService.LatestTaskAsync(conversation, Ct));
    }

    /// <summary>
    /// The owner's hand test of P5-1 (2026-12-03): a conversation written on the default model, then summarized after
    /// declaring a window of 7,000. Each context-summary request held a whole run of about 7,300 estimated tokens and kept
    /// only 2,048 for output, which a reasoning model spent before writing anything, twice; the summary failed. A run too
    /// large for its window is now summarized in pieces, each leaving half the usable window for output, and merged; the
    /// same holds for a single message larger than a piece.
    /// </summary>
    [Theory]
    [InlineData(4, 1_000)]
    [InlineData(1, 5_000)]
    public async Task On_a_small_window_every_context_summary_request_leaves_half_the_window_for_output(int turns, int answerLength)
    {
        await using var h = await ChatHarness.StartAsync();
        h.Client.Reply(new string('史', answerLength));
        var sent = await h.Conversations.StartAsync(h.Workspace, "问题 0", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        for (var i = 1; i < turns; i++)
        {
            h.Client.Reply(new string('史', answerLength));
            await h.AskAsync(sent.Conversation, $"问题 {i}");
        }

        var settings = (await h.Models.GetActiveSnapshotAsync(Ct))!;
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", settings.Model, null, 7_000), Ct);

        var node = await h.SummarizeAsync(sent.Conversation);

        var compression = h.Client.Requests.Where(FakeChatClient.IsSummary).ToList();
        Assert.True(compression.Count >= 3, $"{compression.Count} context-summary requests: the run should go in pieces, then a merge");
        var usable = 7_000 - ContextBudget.For(settings with { Capabilities = settings.Capabilities with { ContextWindowTokens = 7_000 } }).Margin;
        Assert.All(compression, r =>
        {
            Assert.True(r.Model.MaxOutputTokens >= usable / 2, $"output {r.Model.MaxOutputTokens} of {usable}");
            Assert.True(Fits(r), $"{TokenEstimator.Request(r.Turns.Select(t => t.Content))} + {r.Model.MaxOutputTokens} over {usable}");
        });
        Assert.True((await h.SummaryService.GetAsync(node, Ct))!.Versions.Single().MadeFromContextSummaries);
    }

    /// <summary>The estimated input and the output asked for stay within the default capacity, less the margin.</summary>
    private static bool Fits(ChatRequest request)
    {
        var budget = ContextBudget.For(request.Model);
        return TokenEstimator.Request(request.Turns.Select(t => t.Content)) + request.Model.MaxOutputTokens!.Value <= budget.Capacity - budget.Margin;
    }

    /// <summary>
    /// A model with a small declared capacity (a local server's 8,192; 18,204 is the largest that leaves the summary no
    /// input space). A question is answered there since 0.6.53; a two-message conversation should be summarized too.
    /// </summary>
    [Theory]
    [InlineData(4_096)]
    [InlineData(8_192)]
    [InlineData(18_204)]
    public async Task A_short_conversation_is_summarized_on_a_model_with_a_small_context(int capacity)
    {
        var model = new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", ContextWindowTokens: capacity);
        await using var h = await ChatHarness.StartAsync(model: model);
        var (conversation, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        Assert.Equal(MessageState.Complete, answer.State);

        var snapshot = (await h.Models.GetActiveSnapshotAsync(Ct))!;
        output.WriteLine($"answer input space: {ContextBudget.For(snapshot).Available}; summary input space: {ContextBudget.For(snapshot with { MaxOutputTokens = SummaryService.SummaryOutputTokens }).Available}");

        var node = await h.SummarizeAsync(conversation);

        var request = h.Client.Requests.Single(FakeChatClient.IsKnowledgeSummary);
        Assert.True(Fits(request), $"{TokenEstimator.Request(request.Turns.Select(t => t.Content))} + {request.Model.MaxOutputTokens} over {capacity}");
        Assert.False((await h.SummaryService.GetAsync(node, Ct))!.Versions.Single().MadeFromContextSummaries);
    }

    private static async Task<ConversationId> LongConversationAsync(ChatHarness h, int turns)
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
}
