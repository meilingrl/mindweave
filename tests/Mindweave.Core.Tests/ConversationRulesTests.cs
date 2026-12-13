using Mindweave.Core.Conversations;

namespace Mindweave.Core.Tests;

public class ConversationRulesTests
{
    private static readonly ConversationId Conversation = ConversationId.New();

    /// <summary>
    /// Until 0.6.56 a failed or interrupted answer never counted, whatever text it kept. Decision D-051 (health check P5-3):
    /// the model gets the text the user sees, so the latest attempt with text counts however it ended; the cases with text
    /// that failed or was interrupted were added then.
    /// </summary>
    [Fact]
    public void Context_takes_each_question_and_only_its_latest_attempt_with_text()
    {
        var q1 = User(0, "q1");
        var a1 = Answer(1, "a1", MessageState.Complete);
        var q2 = User(2, "q2");
        var a2Failed = Answer(3, "half", MessageState.Failed);
        var a2Retry = Answer(4, "a2", MessageState.Complete, supersedes: a2Failed.Id);
        var q3 = User(5, "q3");
        var a3Stopped = Answer(6, "partial", MessageState.Stopped);
        var q4 = User(7, "q4");
        var a4Empty = Answer(8, string.Empty, MessageState.Cancelled);
        var q5 = User(9, "q5");
        var a5Failed = Answer(10, "dropped", MessageState.Failed);
        var q6 = User(11, "q6");
        var a6Interrupted = Answer(12, "died", MessageState.Interrupted);

        var context = ConversationRules.SelectContext([q1, a1, q2, a2Failed, a2Retry, q3, a3Stopped, q4, a4Empty, q5, a5Failed, q6, a6Interrupted]);

        Assert.Equal(["q1", "a1", "q2", "a2", "q3", "partial", "q4", "q5", "dropped", "q6", "died"], context.Select(m => m.Text));
        Assert.Equal([false, true, true, true], new[] { a1, a3Stopped, a5Failed, a6Interrupted }.Select(m => m.IsCutOff));
    }

    /// <summary>
    /// Until 0.6.56 a failed latest attempt left the question with no answer, even with the complete one before it still on
    /// the page. Decision D-051 (health check P5-3): a failed attempt with text is sent; one with no text leaves the attempt
    /// before it in place, as a share already shows it.
    /// </summary>
    [Fact]
    public void A_failed_latest_attempt_is_sent_with_its_text_and_without_text_leaves_the_attempt_before_it()
    {
        var q = User(0, "q");
        var ok = Answer(1, "old", MessageState.Complete);
        var failed = Answer(2, "bad", MessageState.Failed, supersedes: ok.Id);
        var empty = Answer(2, string.Empty, MessageState.Failed, supersedes: ok.Id);
        var stoppedEmpty = Answer(2, " ", MessageState.Stopped, supersedes: ok.Id);

        Assert.Equal(["q", "bad"], ConversationRules.SelectContext([q, ok, failed]).Select(m => m.Text));
        Assert.Equal(["q", "old"], ConversationRules.SelectContext([q, ok, empty]).Select(m => m.Text));
        Assert.Equal(["q", "old"], ConversationRules.SelectContext([q, ok, stoppedEmpty]).Select(m => m.Text));
    }

    [Fact]
    public void Only_the_last_finished_answer_can_be_retried()
    {
        var q = User(0, "q");
        var a = Answer(1, "a", MessageState.Complete);
        var q2 = User(2, "q2");
        var running = Answer(3, "…", MessageState.Streaming);

        Assert.True(ConversationRules.CanRetry([q, a], a.Id));
        Assert.False(ConversationRules.CanRetry([q, a, q2, running], a.Id));
        Assert.False(ConversationRules.CanRetry([q, a, q2, running], running.Id));
        Assert.True(ConversationRules.HasUnfinishedAnswer([q, a, q2, running]));
    }

    [Theory]
    [InlineData("“蒸汽机的发明”。", "蒸汽机的发明")]
    [InlineData("标题：火车历史\n解释……", "火车历史")]
    [InlineData("標題: 火車歷史", "火車歷史")]
    [InlineData("**Steam engines**", "Steam engines")]
    [InlineData("题目分析的方法", "题目分析的方法")]
    [InlineData("Title: \"Steam\".", "Steam")]
    [InlineData("   ", null)]
    [InlineData("# 火车历史", "火车历史")]
    [InlineData("**“蒸汽机”**。", "蒸汽机")]
    [InlineData("**標題：火車歷史**", "火車歷史")]
    [InlineData("# 標題：火車歷史", "火車歷史")]
    [InlineData("標題︰火車歷史", "火車歷史")]
    public void Generated_titles_are_cleaned(string raw, string? expected) =>
        Assert.Equal(expected, ConversationRules.CleanGeneratedTitle(raw));

    /// <summary>
    /// Only a pair enclosing the whole title is a wrapper; marks inside the title stay (2026-11-10: “死寂》 电影剧情概括” lost
    /// its 《 because each end was trimmed on its own).
    /// </summary>
    [Theory]
    [InlineData("《死寂》电影剧情概括", "《死寂》电影剧情概括")]
    [InlineData("《死寂》", "死寂")]
    [InlineData("“《死寂》剧情概括”", "《死寂》剧情概括")]
    [InlineData("**《三体》读后感**。", "《三体》读后感")]
    [InlineData("「蒸汽机」与铁路", "「蒸汽机」与铁路")]
    [InlineData("“火箭号”与“机车”", "“火箭号”与“机车”")]
    [InlineData("\"Steam\" engines", "\"Steam\" engines")]
    [InlineData("铁路与《物种起源》", "铁路与《物种起源》")]
    public void Marks_that_belong_to_the_title_are_kept(string raw, string expected) =>
        Assert.Equal(expected, ConversationRules.CleanGeneratedTitle(raw));

    /// <summary>An English title is measured in words (review finding 2026-11-22); a Chinese one is cut at 60 characters as before.</summary>
    [Fact]
    public void A_generated_English_title_is_cut_between_words()
    {
        const string eleven = "Why the thermal efficiency of early steam engines stayed so very low";
        Assert.True(eleven.Length > ConversationRules.MaxTitleLength);
        Assert.Equal(eleven, ConversationRules.CleanGeneratedTitle(eleven));

        var fifteen = string.Join(' ', Enumerable.Range(1, 15).Select(i => "word" + i));
        Assert.Equal(string.Join(' ', Enumerable.Range(1, 12).Select(i => "word" + i)) + "…", ConversationRules.CleanGeneratedTitle(fifteen));

        Assert.Equal(new string('长', 60) + "…", ConversationRules.CleanGeneratedTitle(new string('长', 70)));
    }

    [Fact]
    public void Fallback_titles_are_one_line_and_bounded()
    {
        var title = ConversationRules.FallbackTitle("火车\n是怎么   发明的？" + new string('长', 50));

        Assert.StartsWith("火车 是怎么 发明的？", title, StringComparison.Ordinal);
        Assert.EndsWith("…", title, StringComparison.Ordinal);
        Assert.Equal(ConversationRules.FallbackTitleLength + 1, title.Length);
    }

    /// <summary>
    /// A question taken back (requirements v0.50 §6.2, D-061) and its attempts leave the history and retry; the new question
    /// after them is history as usual.
    /// </summary>
    [Fact]
    public void A_question_taken_back_and_its_attempts_leave_the_history()
    {
        var first = User(1, "一");
        var firstAnswer = Answer(2, "答一", MessageState.Complete);
        var back = User(3, "二") with { TakenBackAt = DateTimeOffset.UnixEpoch };
        var stopped = Answer(4, "答二，停", MessageState.Stopped);
        var retried = Answer(5, "答二，又停", MessageState.Stopped, stopped.Id);
        List<Message> ordered = [first, firstAnswer, back, stopped, retried];

        Assert.Equal([first, firstAnswer], ConversationRules.SelectContext(ordered));
        Assert.Equal([first, firstAnswer], ConversationRules.Standing(ordered));
        Assert.Equal(new HashSet<MessageId> { back.Id, stopped.Id, retried.Id }, ConversationRules.TakenBackTurns(ordered));
        Assert.Null(ConversationRules.LastAnswer(ordered));
        Assert.False(ConversationRules.CanRetry(ordered, retried.Id));
        Assert.False(ConversationRules.CanTakeBack(ordered, back.Id));

        var again = User(6, "二，改过");
        var answer = Answer(7, "答", MessageState.Complete);
        Assert.Equal([first, firstAnswer, again, answer], ConversationRules.SelectContext([.. ordered, again, answer]));
        Assert.Equal(answer, ConversationRules.LastAnswer([.. ordered, again, answer]));
    }

    [Theory]
    [InlineData(MessageState.Stopped, true)]
    [InlineData(MessageState.Failed, true)]
    [InlineData(MessageState.Interrupted, true)]
    [InlineData(MessageState.Cancelled, true)]
    [InlineData(MessageState.Complete, false)]
    [InlineData(MessageState.Streaming, false)]
    [InlineData(MessageState.Pending, false)]
    public void Only_the_last_question_whose_answer_did_not_complete_can_be_taken_back(MessageState state, bool can)
    {
        var first = User(1, "一");
        var firstAnswer = Answer(2, "答一", MessageState.Stopped);
        var last = User(3, "二");
        List<Message> ordered = [first, firstAnswer, last, Answer(4, "答二", state)];

        Assert.Equal(can, ConversationRules.CanTakeBack(ordered, last.Id));
        Assert.False(ConversationRules.CanTakeBack(ordered, first.Id));
    }

    private static Message User(int seq, string body) =>
        new(MessageId.New(), Conversation, seq, MessageRole.User, ContentBlocks.FromText(body), MessageState.Complete, 0, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static Message Answer(int seq, string body, MessageState state, MessageId? supersedes = null) =>
        new(MessageId.New(), Conversation, seq, MessageRole.Assistant, ContentBlocks.FromText(body), state, 0, supersedes, null, null, DateTimeOffset.UnixEpoch, null);

    /// <summary>Health check 2026-11-12: reasoning some models put inside the text is not part of what the program uses.</summary>
    [Theory]
    [InlineData("<think>\nThe user asks about trains.\n</think>\n蒸汽机的发明", "蒸汽机的发明")]
    [InlineData("<THINKING>想一想</THINKING>标题", "标题")]
    [InlineData("<think>只有推理，没有结束", "")]
    [InlineData("没有推理的正文", "没有推理的正文")]
    [InlineData("正文里提到 <think> 这个词", "正文里提到 <think> 这个词")]
    public void Inline_reasoning_is_removed(string raw, string expected) =>
        Assert.Equal(expected, ConversationRules.WithoutInlineReasoning(raw));

    /// <summary>Low finding gap-unprompted-9: invisible control and direction characters never reach a title.</summary>
    [Fact]
    public void Shortening_drops_invisible_control_characters_but_keeps_emoji_joiners()
    {
        Assert.Equal("蒸汽机车", ConversationRules.Shorten("蒸\u202E汽\u200B机\u0007车", 20));
        Assert.Equal("家庭👨\u200D👩\u200D👧", ConversationRules.Shorten("家庭👨\u200D👩\u200D👧", 20));
        Assert.Equal("می\u200Cخواهم", ConversationRules.Shorten("می\u200Cخواهم", 20));
    }

    /// <summary>Low finding gap-summary-10: a cut never ends on half a character.</summary>
    [Fact]
    public void Cutting_keeps_whole_characters()
    {
        Assert.Equal("ab😀", ConversationRules.FirstTextElements("ab😀😀", 3));
        Assert.Equal("ab", ConversationRules.FirstTextElements("ab", 3));
    }
}
