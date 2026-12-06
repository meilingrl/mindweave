using Mindweave.Core.Branches;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;

namespace Mindweave.Core.Tests;

public class ContextPlannerTests
{
    private static readonly ConversationId Root = ConversationId.New();
    private static readonly ConversationId Child = ConversationId.New();

    /// <summary>About 1,000 estimated tokens per answer, so four turns close a chunk.</summary>
    private static readonly string Long = new('字', 1000);

    [Theory]
    [InlineData("", 0)]
    [InlineData("abc", 1)]
    [InlineData("abcd", 2)]
    [InlineData("蒸汽机", 3)]
    [InlineData("😀", 1)]
    [InlineData("ok 蒸汽", 3)]
    public void Tokens_are_estimated_high_rather_than_low(string text, int expected) =>
        Assert.Equal(expected, TokenEstimator.Estimate(text));

    [Fact]
    public void The_budget_leaves_room_for_output_and_a_margin()
    {
        var unknown = ContextBudget.For(Model(contextWindow: null, maxOutput: null));
        Assert.Equal(new ContextBudget(32_000, 4_096, 3_200), unknown);
        Assert.Equal(32_000 - 4_096 - 3_200, unknown.Available);

        var small = ContextBudget.For(Model(contextWindow: 8_000, maxOutput: 1_000));
        Assert.Equal(new ContextBudget(8_000, 1_000, 1_000), small);
    }

    /// <summary>
    /// A small context with no output limit set (a local server's 4,096, Windows check of 8613ba6, 2026-12-01): the answer is
    /// reserved at most a quarter of the context, so a question still fits; without that every question was refused.
    /// </summary>
    [Theory]
    [InlineData(4_096, 1_024, 1_000)]
    [InlineData(2_000, 500, 1_000)]
    [InlineData(16_384, 4_096, 1_638)]
    public void A_small_context_without_an_output_limit_still_leaves_room_for_the_question(int window, int reserve, int margin)
    {
        var budget = ContextBudget.For(Model(contextWindow: window, maxOutput: null));

        Assert.Equal(new ContextBudget(window, reserve, margin), budget);
        Assert.True(budget.AvailableTokens > 0, $"{budget}");
    }

    [Fact]
    public void Material_that_fits_is_sent_as_it_is()
    {
        var own = Segment(Root, null, Turns(Root, 3, "短"), "现在的问题");

        var plan = ContextPlanner.Plan([], own, budget: 10_000, _ => null, TestPhrases.Chinese).Plan!;

        Assert.False(plan.IsCompressed);
        Assert.Equal(7, plan.RawItems.Count());
    }

    [Fact]
    public void The_oldest_runs_are_summarized_first_and_recent_turns_stay_raw()
    {
        // Twelve long turns: chunks close every four turns (about 4,000 tokens).
        var own = Segment(Root, null, Turns(Root, 12, Long), "现在的问题");

        var plan = ContextPlanner.Plan([], own, budget: 7_000, _ => null, TestPhrases.Chinese).Plan!;

        var summaries = plan.Summaries.ToList();
        Assert.Equal(2, summaries.Count);
        Assert.True(summaries.All(s => s.Closed));
        Assert.Equal((0, 7), (summaries[0].Key.FromSeq, summaries[0].Key.ToSeq));
        Assert.Equal((8, 15), (summaries[1].Key.FromSeq, summaries[1].Key.ToSeq));
        Assert.Equal("现在的问题", plan.RawItems.Last().Text);
        Assert.Equal(16, plan.RawItems.First().Message.Seq);
        Assert.True(plan.EstimatedTokens <= 7_000);
        Assert.IsType<SummaryPart>(plan.Parts[0]);
    }

    [Fact]
    public void Closed_chunk_boundaries_do_not_move_as_the_conversation_grows()
    {
        var turns = Turns(Root, 13, Long);
        var shorter = ContextPlanner.Plan([], Segment(Root, null, turns[..24], "问"), 9_000, _ => null, TestPhrases.Chinese).Plan!;
        var longer = ContextPlanner.Plan([], Segment(Root, null, turns, "问"), 9_000, _ => null, TestPhrases.Chinese).Plan!;

        Assert.Equal(shorter.Summaries.First().Key, longer.Summaries.First().Key);
    }

    [Fact]
    public void A_stored_summary_counts_with_its_real_size()
    {
        var own = Segment(Root, null, Turns(Root, 12, Long), "问");
        var first = ContextPlanner.Plan([], own, 9_000, _ => null, TestPhrases.Chinese).Plan!.Summaries.First().Key;

        // With a tiny stored summary for the first chunk, compressing it alone is enough.
        var plan = ContextPlanner.Plan([], own, 9_000, key => key == first ? 50 : null, TestPhrases.Chinese).Plan!;

        Assert.Equal([first], plan.Summaries.Select(s => s.Key));
    }

    [Fact]
    public void The_question_quote_and_direct_source_are_never_compressed()
    {
        var parent = Segment(Root, null, Turns(Root, 12, Long), null);
        var own = Segment(Child, "蒸汽机", [], "问");

        var plan = ContextPlanner.Plan([parent], own, 4_000, _ => null, TestPhrases.Chinese).Plan!;

        var raw = plan.RawItems.ToList();
        Assert.Equal("关于上文中的这段内容：\n> 蒸汽机\n\n问", raw[^1].Text);
        Assert.Equal(Root, raw[^2].Message.ConversationId);
        Assert.Equal(MessageRole.Assistant, raw[^2].Message.Role);
        Assert.Equal(23, raw[^2].Message.Seq);
        Assert.Equal(22, raw[^3].Message.Seq);
        Assert.Equal(3, raw.Count);
    }

    [Fact]
    public void A_question_that_cannot_fit_with_its_source_is_refused()
    {
        var own = Segment(Root, null, [], new string('问', 5_000));

        Assert.Equal(ContextRejection.QuestionTooLarge, ContextPlanner.Plan([], own, 4_000, _ => null, TestPhrases.Chinese).Rejection);
    }

    /// <summary>Not even one summary of all the earlier conversation fits beside the question (until 0.6.61 a budget of 2,000 did not fit 40 turns either).</summary>
    [Fact]
    public void History_too_long_even_when_summarized_is_refused_not_truncated()
    {
        var own = Segment(Root, null, Turns(Root, 40, Long), "问");

        Assert.Equal(ContextRejection.HistoryTooLong, ContextPlanner.Plan([], own, 800, _ => null, TestPhrases.Chinese).Rejection);
    }

    /// <summary>
    /// The owner's hand test of P5-1 (2026-12-03): when the summaries of single runs are too many for the budget, older runs
    /// are summarized together, and every earlier message is still sent, raw or inside a summary, in order.
    /// </summary>
    [Theory]
    [InlineData(2_000)]
    [InlineData(4_000)]
    public void When_single_run_summaries_are_too_many_older_runs_are_summarized_together_and_nothing_is_left_out(int budget)
    {
        var own = Segment(Root, null, Turns(Root, 40, Long), "问");

        var plan = ContextPlanner.Plan([], own, budget, _ => null, TestPhrases.Chinese).Plan!;

        Assert.InRange(plan.EstimatedTokens, 0, budget);
        var sent = plan.Parts.SelectMany(p => p switch
        {
            RawPart raw => [raw.Item.Message.Id],
            SummaryPart summary => summary.Chunk.Items.Select(i => i.Message.Id),
            _ => [],
        });
        Assert.Equal(BranchContext.Assemble([], own, TestPhrases.Chinese).Select(i => i.Message.Id), sent);
        Assert.Contains(plan.Summaries, c => c.Items.Sum(i => TokenEstimator.Message(i.Text)) > 2 * ContextPlanner.ChunkTokens);
    }

    /// <summary>
    /// Runs summarized together are blocks counted from the conversation's start, so a conversation that grew by a few
    /// turns reuses the summary of its oldest block.
    /// </summary>
    [Fact]
    public void Runs_summarized_together_keep_their_boundaries_as_the_conversation_grows()
    {
        var turns = Turns(Root, 44, Long);

        var before = ContextPlanner.Plan([], Segment(Root, null, [.. turns.Take(80)], "问"), 6_000, _ => null, TestPhrases.Chinese).Plan!.Summaries.First();
        var after = ContextPlanner.Plan([], Segment(Root, null, turns, "问"), 6_000, _ => null, TestPhrases.Chinese).Plan!.Summaries.First();

        Assert.True(before.Items.Count > 8, $"the oldest summary covers {before.Items.Count} messages");
        Assert.Equal(before.Key, after.Key);
    }

    [Fact]
    public void A_retried_answer_inside_a_range_changes_the_summary_identity()
    {
        var turns = Turns(Root, 12, Long);
        var before = ContextPlanner.Plan([], Segment(Root, null, turns, "问"), 9_000, _ => null, TestPhrases.Chinese).Plan!.Summaries.First().Key;

        // Same range, but the fourth answer has a newer attempt that replaces it in the selection.
        var retried = turns.Take(8).Append(Item(Message(Root, 7, MessageRole.Assistant, Long) with { Supersedes = turns[7].Message.Id })).ToList();
        var after = ContextPlanner.Plan([], Segment(Root, null, [.. retried, .. turns.Skip(8)], "问"), 9_000, _ => null, TestPhrases.Chinese).Plan!.Summaries.First().Key;

        Assert.Equal(before.FromSeq, after.FromSeq);
        Assert.NotEqual(before.InputHash, after.InputHash);
    }

    /// <summary>
    /// Health check P5-4: a run of conversation is never replaced by a summary that is not smaller. A branch whose parent
    /// left one short exchange before the source: that run costs a few tokens raw and about 830 as a summary not written
    /// yet. The branch's own three long turns are summarized and the parent's exchange stays as it is; before, the short run
    /// was summarized first (it comes first in the chain), the request grew, and this budget refused the question.
    /// </summary>
    [Fact]
    public void Older_background_above_is_summarized_before_the_last_exchange_of_the_branch()
    {
        // Low finding requirements-6: the branch's last exchange, a closed run once it reached 4,000 tokens, was summarized
        // before the parent's older turns, so "explain step 2" lost what it referred to.
        var parent = Segment(Root, null, Turns(Root, 3, Long), null);
        var own = Segment(Child, null, Turns(Child, 1, new string('字', 4_200)), "解释第二步");
        var whole = ContextPlanner.Plan([parent], own, budget: int.MaxValue, _ => null, TestPhrases.Chinese).Plan!;

        var plan = ContextPlanner.Plan([parent], own, whole.EstimatedTokens - 600, _ => null, TestPhrases.Chinese).Plan!;

        var summary = Assert.Single(plan.Summaries);
        Assert.Equal(Root, summary.Key.Conversation);
        Assert.Equal(["问题 0", new string('字', 4_200), "解释第二步"], plan.RawItems.Where(i => i.Message.ConversationId == Child).Select(i => i.Text));
    }

    [Fact]
    public void A_run_whose_summary_would_not_be_smaller_stays_raw()
    {
        var root = Segment(Root, null, Turns(Root, 2, "短"), null);
        var own = Segment(Child, "短", Turns(Child, 3, Long), "现在的问题");
        var whole = ContextPlanner.Plan([root], own, budget: int.MaxValue, _ => null, TestPhrases.Chinese).Plan!;
        var ownRaw = whole.RawItems.Where(i => i.Message.ConversationId == Child && i.Message.Seq is > 0 and < 6).Sum(i => TokenEstimator.Message(i.Text));
        var budget = whole.EstimatedTokens - ownRaw + 900;

        var plan = ContextPlanner.Plan([root], own, budget, _ => null, TestPhrases.Chinese).Plan;

        Assert.NotNull(plan);
        var summary = Assert.Single(plan.Summaries);
        Assert.Equal(Child, summary.Key.Conversation);
        Assert.Equal(["问题 0", "短", "问题 1", "短"], plan.RawItems.Where(i => i.Message.ConversationId == Root).Select(i => i.Text));
    }

    private static ContextSegment Segment(ConversationId conversation, string? quote, IReadOnlyList<ContextItem> turns, string? question)
    {
        var messages = turns.Select(t => t.Message).ToList();
        if (question is not null)
        {
            messages.Add(Message(conversation, messages.Count, MessageRole.User, question));
        }

        return new ContextSegment(conversation, quote, messages);
    }

    private static List<ContextItem> Turns(ConversationId conversation, int count, string answer)
    {
        var list = new List<ContextItem>();
        for (var i = 0; i < count; i++)
        {
            list.Add(Item(Message(conversation, i * 2, MessageRole.User, $"问题 {i}")));
            list.Add(Item(Message(conversation, (i * 2) + 1, MessageRole.Assistant, answer)));
        }

        return list;
    }

    private static ContextItem Item(Message message) => new(message, message.Text);

    private static Message Message(ConversationId conversation, int seq, MessageRole role, string text) =>
        new(MessageId.New(), conversation, seq, role, ContentBlocks.FromText(text), MessageState.Complete, 0, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static ModelSnapshot Model(int? contextWindow, int? maxOutput) =>
        new("m", "https://x/v1", ChatProtocol.ChatCompletions, "m", "c", maxOutput, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ContextWindowTokens = contextWindow });
}
