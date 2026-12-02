using Mindweave.Core.Branches;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;

namespace Mindweave.Core.Tests;

/// <summary>
/// The attachment layer of a plan (architecture §15.4, requirements §10.4.3): whole when it fits; then older attachments as
/// summaries, older conversation summarized, the current attachment as summary and relevant parts; refused, never cut silently.
/// </summary>
public class ResourceLayerTests
{
    private static readonly ConversationId Conversation = ConversationId.New();

    [Fact]
    public void Attachments_that_fit_are_sent_whole_and_a_message_counts_only_their_names()
    {
        var (own, candidates) = Conversation1(older: 0, currentText: new string('文', 3_000));

        var plan = ContextPlanner.Plan([], own, budget: 10_000, _ => null, candidates, TestPhrases.Chinese).Plan!;

        var placement = Assert.Single(plan.Resources);
        Assert.Equal(ResourceForm.Whole, placement.Form);
        Assert.False(plan.IsResourceReduced);
        Assert.Equal("[附件：doc.txt]\n\n这讲了什么", plan.RawItems.Last().Text);
        Assert.True(plan.EstimatedTokens > 3_000);
    }

    [Fact]
    public void A_current_attachment_too_large_is_sent_as_its_summary_and_the_most_relevant_parts_in_text_order()
    {
        var text = string.Concat(Enumerable.Range(0, 20).Select(i => new string('文', 790) + "。\n\n"));
        var (own, candidates) = Conversation1(older: 0, currentText: text, ranking: [7, 3, 12]);

        var plan = ContextPlanner.Plan([], own, budget: 3_000, _ => null, candidates, TestPhrases.Chinese).Plan!;

        var placement = Assert.Single(plan.Resources);
        Assert.Equal(ResourceForm.Parts, placement.Form);
        Assert.True(placement.NeedsSummary);
        Assert.Equal(20, placement.ChunkCount);
        Assert.Equal([3, 7], placement.Chunks); // the two best fit; sent in the text's order
        Assert.True(plan.EstimatedTokens <= 3_000);
    }

    [Fact]
    public void Older_attachments_switch_to_their_summaries_before_older_conversation_is_summarized()
    {
        var (own, candidates) = Conversation1(older: 2, currentText: "短的", olderText: new string('旧', 3_000));

        var plan = ContextPlanner.Plan([], own, budget: 5_000, _ => null, candidates, TestPhrases.Chinese).Plan!;

        // Oldest first, and only as many as needed.
        Assert.Equal([ResourceForm.Summary, ResourceForm.Whole, ResourceForm.Whole], plan.Resources.Select(r => r.Form));
        Assert.False(plan.IsCompressed); // the conversation itself still fits once the older attachments are summaries
    }

    [Fact]
    public void A_stored_summary_counts_with_its_real_size_and_is_not_asked_for_again()
    {
        var (own, candidates) = Conversation1(older: 1, currentText: "短的", olderText: new string('旧', 3_000), olderSummaryTokens: 120);

        var plan = ContextPlanner.Plan([], own, budget: 1_500, _ => null, candidates, TestPhrases.Chinese).Plan!;

        var older = plan.Resources[0];
        Assert.Equal((ResourceForm.Summary, false), (older.Form, older.NeedsSummary));
    }

    [Fact]
    public void A_question_whose_attachments_cannot_fit_even_as_summary_and_one_part_is_refused()
    {
        var (own, candidates) = Conversation1(older: 0, currentText: new string('文', 9_000));

        var outcome = ContextPlanner.Plan([], own, budget: 900, _ => null, candidates, TestPhrases.Chinese);

        Assert.Null(outcome.Plan);
        Assert.Equal(ContextRejection.QuestionTooLarge, outcome.Rejection);
    }

    [Fact]
    public void Images_cost_a_fixed_amount_and_older_ones_are_left_out_for_room()
    {
        var question = Message(0, MessageRole.User, null, "图里是什么", image: true);
        var answer = Message(1, MessageRole.Assistant, null, new string('答', 2_000));
        var current = Message(2, MessageRole.User, null, "再看这张", image: true);
        var own = new ContextSegment(Conversation, null, [question, answer, current]);
        ResourceCandidate Image(Message m) => new(Attachment(m)!, m.Id, ResourceKind.Image, ResourceMaterial.ImageTokens + 10, null, []);

        var plan = ContextPlanner.Plan([], own, budget: 4_200, _ => null, [Image(question), Image(current)], TestPhrases.Chinese).Plan!;

        Assert.Equal([ResourceForm.ImageOmitted, ResourceForm.Image], plan.Resources.Select(r => r.Form));
        Assert.True(plan.IsResourceReduced);
    }

    // ---- Finding P5-4 (health check before 0.7.0): the first two failed before the fix ----

    /// <summary>
    /// Three short turns, then a question with an attachment far over the budget. Only cutting the attachment can make the
    /// request fit, and the turns fit beside its parts, so the turns should go out as they are.
    /// </summary>
    [Fact]
    public void P5_4_a_short_conversation_stays_raw_when_only_the_current_attachment_is_over_the_budget()
    {
        var (own, candidates) = ShortTurnsThenLargeAttachment();
        var olderRaw = own.Messages.SkipLast(1).Sum(m => TokenEstimator.Message(m.Text));
        Assert.InRange(olderRaw, 400, 700); // the three turns are small: about 550 tokens

        var plan = ContextPlanner.Plan([], own, budget: 6_000, _ => null, candidates, TestPhrases.Chinese).Plan!;

        Assert.Equal(ResourceForm.Parts, Assert.Single(plan.Resources).Form); // the attachment is cut, as it must be
        var summarized = plan.Summaries.ToList();
        var summaryCost = summarized.Sum(c => ContextPlanner.TokensOf(c, _ => null, TestPhrases.Chinese));
        Assert.True(
            !plan.IsCompressed,
            $"The {summarized.Sum(c => c.Items.Count)} older messages ({olderRaw} tokens raw) are sent as {summarized.Count} context summary counted at {summaryCost} tokens, "
            + "which needs one more model request and saves nothing.");
    }

    /// <summary>
    /// The same question with a budget that holds the raw turns, the attachment's summary and four of its parts, with 100
    /// tokens to spare. The attachment should get those four parts.
    /// </summary>
    [Fact]
    public void P5_4_the_current_attachment_gets_the_room_the_raw_conversation_leaves()
    {
        var (own, candidates) = ShortTurnsThenLargeAttachment();
        var whole = ContextPlanner.Plan([], own, budget: int.MaxValue, _ => null, candidates, TestPhrases.Chinese).Plan!;
        var rest = TokenEstimator.PerRequest + whole.RawItems.Sum(i => TokenEstimator.Message(i.Text));
        var fourParts = candidates[^1].RankedChunks.Take(4).Sum(c => ResourceMaterial.ChunkTokens(c, TestPhrases.Chinese));
        var budget = rest + ResourceCandidate.UnknownSummaryTokens + ResourceMaterial.PartsOverheadTokens + fourParts + 100;

        var plan = ContextPlanner.Plan([], own, budget, _ => null, candidates, TestPhrases.Chinese).Plan!;

        var placement = Assert.Single(plan.Resources);
        Assert.Equal(ResourceForm.Parts, placement.Form);
        Assert.Equal(4, placement.Chunks.Count);
    }

    /// <summary>
    /// Step 1 in the same situation. Until 0.6.56 this test recorded that an older attachment barely longer than its assumed
    /// summary and an older image were both reduced, and the two short turns summarized, though none of it could make the
    /// request fit. Since the fix of P5-4 the older material is reduced only as far as the current attachment's smallest form
    /// needs: here not at all, and the current attachment takes the room left.
    /// </summary>
    [Fact]
    public void P5_4_older_attachments_stay_as_they_are_when_only_the_current_attachment_is_over_the_budget()
    {
        var older = Message(0, MessageRole.User, new string('旧', 1_000), "先看这份");
        var image = Message(2, MessageRole.User, null, "再看这张图", image: true);
        var text = string.Concat(Enumerable.Range(0, 20).Select(i => new string('文', 790) + "。\n\n"));
        var current = Message(4, MessageRole.User, text, "结合前面说的，这份讲了什么");
        var own = new ContextSegment(Conversation, null, [older, Message(1, MessageRole.Assistant, null, "好的"), image, Message(3, MessageRole.Assistant, null, "好的"), current]);
        List<ResourceCandidate> candidates =
        [
            Candidate(older, null, null),
            new(Attachment(image)!, image.Id, ResourceKind.Image, ResourceMaterial.ImageTokens + 10, null, []),
            Candidate(current, null, null),
        ];

        var plan = ContextPlanner.Plan([], own, budget: 8_000, _ => null, candidates, TestPhrases.Chinese).Plan!;

        Assert.Equal([ResourceForm.Whole, ResourceForm.Image, ResourceForm.Parts], plan.Resources.Select(r => r.Form));
        Assert.False(plan.IsCompressed);
        Assert.InRange(plan.EstimatedTokens, 7_000, 8_000); // the parts fill the room the rest leaves
    }

    /// <summary>
    /// The order of architecture §15.4 still holds when the current attachment can go whole once older material is reduced:
    /// a 3,000-token attachment after a long conversation is sent whole, and the conversation is summarized for it.
    /// </summary>
    [Fact]
    public void P5_4_older_conversation_is_still_summarized_first_when_the_current_attachment_can_then_go_whole()
    {
        var messages = new List<Message>();
        for (var i = 0; i < 8; i++)
        {
            messages.Add(Message(messages.Count, MessageRole.User, null, $"第 {i} 个问题"));
            messages.Add(Message(messages.Count, MessageRole.Assistant, null, new string('答', 1_000)));
        }

        var text = string.Concat(Enumerable.Range(0, 4).Select(i => new string('文', 740) + "。\n\n"));
        var question = Message(messages.Count, MessageRole.User, text, "这份讲了什么");
        messages.Add(question);

        var plan = ContextPlanner.Plan([], new ContextSegment(Conversation, null, messages), budget: 6_000, _ => null, [Candidate(question, null, null)], TestPhrases.Chinese).Plan!;

        Assert.Equal(ResourceForm.Whole, Assert.Single(plan.Resources).Form);
        Assert.True(plan.IsCompressed);
    }

    private static (ContextSegment Own, List<ResourceCandidate> Candidates) ShortTurnsThenLargeAttachment()
    {
        var messages = new List<Message>();
        for (var i = 0; i < 3; i++)
        {
            messages.Add(Message(messages.Count, MessageRole.User, null, $"第 {i} 个问题：" + new string('问', 24)));
            messages.Add(Message(messages.Count, MessageRole.Assistant, null, $"第 {i} 个回答：" + new string('答', 144)));
        }

        // Twenty chunks of about 800 tokens: some 16,000 tokens, far over either budget used here.
        var text = string.Concat(Enumerable.Range(0, 20).Select(i => new string('文', 790) + "。\n\n"));
        var question = Message(messages.Count, MessageRole.User, text, "结合前面说的，这份讲了什么");
        messages.Add(question);
        return (new ContextSegment(Conversation, null, messages), [Candidate(question, null, null)]);
    }

    [Fact]
    public void Chunks_are_about_800_tokens_cut_at_paragraphs_and_cover_the_text()
    {
        var text = string.Concat(Enumerable.Range(0, 30).Select(i => $"第{i}段。" + new string('字', 300) + "\n\n"));

        var chunks = ResourceChunker.Split(text);

        Assert.Equal(0, chunks[0].Start);
        Assert.Equal(text.Length, chunks[^1].End);
        Assert.All(chunks.Zip(chunks.Skip(1)), p => Assert.Equal(p.First.End, p.Second.Start));
        Assert.All(chunks, c => Assert.InRange(c.EstimatedTokens, 1, ResourceChunker.TargetTokens));
        Assert.All(chunks.SkipLast(1), c => Assert.EndsWith("\n\n", text[c.Start..c.End], StringComparison.Ordinal));
        Assert.Equal(chunks, ResourceChunker.Split(text)); // boundaries depend only on the text

        // One endless line still ends up in bounded chunks.
        Assert.All(ResourceChunker.Split(new string('x', 10_000)), c => Assert.InRange(c.EstimatedTokens, 1, ResourceChunker.TargetTokens));
    }

    [Fact]
    public void Search_terms_split_cjk_into_pairs_and_words_by_letters()
    {
        Assert.Equal("机器 器学 学习 is fun", SearchTerms.Of("机器学习 is FUN!"));
        Assert.Equal("\"蒸汽\" OR \"汽机\" OR \"watt\"", SearchTerms.Query("蒸汽机 Watt?"));
        Assert.Null(SearchTerms.Query("？！ 。"));
    }

    private static (ContextSegment Own, List<ResourceCandidate> Candidates) Conversation1(
        int older, string currentText, string? olderText = null, int[]? ranking = null, int? olderSummaryTokens = null)
    {
        var messages = new List<Message>();
        var candidates = new List<ResourceCandidate>();
        for (var i = 0; i < older; i++)
        {
            var q = Message(messages.Count, MessageRole.User, olderText, $"旧问题 {i}");
            messages.Add(q);
            messages.Add(Message(messages.Count, MessageRole.Assistant, null, "旧回答"));
            candidates.Add(Candidate(q, olderSummaryTokens, null));
        }

        var question = Message(messages.Count, MessageRole.User, currentText, "这讲了什么");
        messages.Add(question);
        candidates.Add(Candidate(question, null, ranking));
        return (new ContextSegment(Conversation, null, messages), candidates);
    }

    private static ResourceCandidate Candidate(Message message, int? summaryTokens, int[]? ranking)
    {
        var attachment = Attachment(message)!;
        var chunks = ResourceChunker.Split(attachment.Text!);
        var order = ranking ?? [];
        IReadOnlyList<ResourceChunk> ranked = [.. order.Select(o => chunks[o]), .. chunks.Where(c => !order.Contains(c.Ordinal))];
        return new ResourceCandidate(attachment, message.Id, ResourceKind.Text, TokenEstimator.Estimate(ResourceMaterial.Whole(attachment, TestPhrases.Chinese)), summaryTokens, ranked);
    }

    private static AttachmentBlock? Attachment(Message message) => message.Blocks.OfType<AttachmentBlock>().FirstOrDefault();

    private static Message Message(int seq, MessageRole role, string? attached, string text, bool image = false)
    {
        IReadOnlyList<ContentBlock> blocks = image
            ? [new AttachmentBlock(ResourceId.New(), "a.png", MediaTypes.Png, 10, null), new TextBlock(text)]
            : attached is null ? [new TextBlock(text)] : [new AttachmentBlock(ResourceId.New(), "doc.txt", MediaTypes.PlainText, attached.Length, attached), new TextBlock(text)];
        return new(MessageId.New(), Conversation, seq, role, blocks, MessageState.Complete, 0, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
    }
}
