using System.Globalization;
using System.Text;

namespace Mindweave.Core.Conversations;

/// <summary>Pure rules over a conversation's ordered messages.</summary>
public static partial class ConversationRules
{
    public const int FallbackTitleLength = 30;

    /// <summary>
    /// How much of a conversation's first question a list of conversations carries (performance-4): enough for every
    /// name made from it and for comparing it with a recommended question, while a pasted document as the first question
    /// is not read in full on every sidebar reload. Where the whole question is shown, it is read on its own.
    /// </summary>
    public const int FirstQuestionExcerptLength = 1000;
    public const int MaxTitleLength = 60;

    /// <summary>
    /// A conversation title's limit: <see cref="MaxTitleLength"/> characters for CJK text, 12 words for other text (the
    /// English prompt asks for about 8; review finding 2026-11-22).
    /// </summary>
    public static readonly Text.TextLimit TitleLimit = new(MaxTitleLength, 12);

    /// <summary>
    /// Labels a model may put before a generated title, stripped from conversation and summary titles alike. A personal
    /// note asking for traditional characters makes the model write "標題：" (real-service check 2026-12-08, F2).
    /// </summary>
    internal static readonly string[] TitlePrefixes = ["标题：", "标题:", "標題：", "標題:", "Title:", "Title："];
    private static readonly char[] TitleTrailing = ['。', '.', '！', '!', '？', '?', '：', ':', '；', ';', '，', ','];

    /// <summary>
    /// The messages that stand: all but the questions taken back and their attempts (requirements v0.50 §6.2). They stay
    /// readable, folded, but nothing that reads the conversation as history takes them: the context, summaries, recaps,
    /// shares.
    /// </summary>
    /// <param name="ordered">The messages, in order.</param>
    /// <param name="frozenRange">
    /// The messages are an ancestor's range frozen for a branch, which ends in the turn the next level left from. That turn
    /// stands, whole, even when its question was taken back after the branch was made: a branch's context is fixed when it
    /// is made (§6.2), so an action in the parent does not change what it sends. No earlier turn of the range can be taken
    /// back after the branch, since only the last question may be.
    /// </param>
    public static IReadOnlyList<Message> Standing(IReadOnlyList<Message> ordered, bool frozenRange = false)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        if (!ordered.Any(m => m.IsTakenBack))
        {
            return ordered;
        }

        var takenBack = TakenBackTurns(ordered);
        var lastTurn = frozenRange ? LastIndexOfQuestion(ordered) : ordered.Count;
        return [.. ordered.Where((m, i) => i >= lastTurn || !takenBack.Contains(m.Id))];
    }

    private static int LastIndexOfQuestion(IReadOnlyList<Message> ordered)
    {
        for (var i = ordered.Count - 1; i >= 0; i--)
        {
            if (ordered[i].Role == MessageRole.User)
            {
                return i;
            }
        }

        return ordered.Count;
    }

    /// <summary>Every message of a turn taken back: the question and the answers after it, until the next question.</summary>
    public static IReadOnlySet<MessageId> TakenBackTurns(IReadOnlyList<Message> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var result = new HashSet<MessageId>();
        var inTurn = false;
        foreach (var message in ordered)
        {
            if (message.Role == MessageRole.User)
            {
                inTurn = message.IsTakenBack;
            }

            if (inTurn)
            {
                result.Add(message.Id);
            }
        }

        return result;
    }

    /// <summary>
    /// The question may be taken back (requirements v0.50 §6.2, D-061): it is the last question, not taken back already, and
    /// its last answer finished without completing (stopped, failed, interrupted, or cancelled while queued). A completed
    /// answer is regenerated instead.
    /// </summary>
    public static bool CanTakeBack(IReadOnlyList<Message> ordered, MessageId question)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var last = ordered.LastOrDefault(m => m.Role == MessageRole.User);
        return last is { IsTakenBack: false } && last.Id == question
            && ordered[^1] is { Role: MessageRole.Assistant, IsFinished: true } answer && answer.State != MessageState.Complete;
    }

    /// <summary>
    /// Messages sent as history: every user question, followed by the latest attempt at answering it that has text,
    /// however it ended (decision D-051: the model gets the text the user sees). An attempt with no text leaves the one
    /// before it in place, as a share shows it; two attempts at one question are never both sent. Only messages that stand
    /// are sent (<see cref="Standing"/>, with <paramref name="frozenRange"/>).
    /// </summary>
    public static IReadOnlyList<Message> SelectContext(IReadOnlyList<Message> ordered, bool frozenRange = false)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var result = new List<Message>(ordered.Count);
        Message? latestAnswer = null;
        foreach (var message in Standing(ordered, frozenRange))
        {
            if (message.Role == MessageRole.User)
            {
                Flush();
                result.Add(message);
            }
            else if (message.CountsAsContext)
            {
                latestAnswer = message;
            }
        }

        Flush();
        return result;

        void Flush()
        {
            if (latestAnswer is not null)
            {
                result.Add(latestAnswer);
            }

            latestAnswer = null;
        }
    }

    /// <summary>
    /// The newest answer, which is the only one that may be retried or regenerated (U4); none when the last question was
    /// taken back, since a new one is on its way.
    /// </summary>
    public static Message? LastAnswer(IReadOnlyList<Message> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        return ordered.Count > 0 && ordered[^1].Role == MessageRole.Assistant && !TakenBackTurns(ordered).Contains(ordered[^1].Id) ? ordered[^1] : null;
    }

    public static bool CanRetry(IReadOnlyList<Message> ordered, MessageId answer) =>
        LastAnswer(ordered) is { IsFinished: true } last && last.Id == answer;

    public static bool HasUnfinishedAnswer(IReadOnlyList<Message> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        return ordered.Any(m => m.Role == MessageRole.Assistant && !m.IsFinished);
    }

    /// <summary>
    /// The last message that a recap or a summary version covering up to <paramref name="seq"/> surely read, after which
    /// what reads on from it starts. A recap ends at an answer when written, and a version nearly always does. One that ends
    /// at a question was moved there when a manual backup joined the line by time, and the question may be one it never
    /// read: coverage never goes below the line's first message (<see cref="JoinedLine.Coverage"/>). So that question is
    /// read again; at worst it is read twice.
    /// </summary>
    /// <param name="ordered">The messages, in order.</param>
    public static int SurelyRead(IReadOnlyList<Message> ordered, int seq)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        return ordered.Any(m => m.Seq == seq && m.Role == MessageRole.User) ? seq - 1 : seq;
    }

    /// <summary>Shown until an automatic or manual title exists; never stored.</summary>
    public static string FallbackTitle(string firstQuestion) => Shorten(firstQuestion, FallbackTitleLength);

    /// <summary>Cleans a generated title: one line, no wrapping quotes or trailing punctuation, bounded length.</summary>
    /// <summary>
    /// Removes reasoning a model wrote into its text (<c>&lt;think&gt;…&lt;/think&gt;</c>, as some reasoning models do when
    /// served without a separate reasoning field) from text the program uses itself: titles, names, summaries (health check 2026-11-12). A reply
    /// that starts reasoning and never closes it has no usable text.
    /// </summary>
    public static string WithoutInlineReasoning(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var cleaned = InlineReasoning().Replace(text, string.Empty).Trim();
        return UnclosedReasoning().IsMatch(cleaned) ? string.Empty : cleaned;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"<(think|thinking)>[\s\S]*?</\1>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex InlineReasoning();

    [System.Text.RegularExpressions.GeneratedRegex(@"^<(think|thinking)>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex UnclosedReasoning();

    public static string? CleanGeneratedTitle(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var line = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        foreach (var prefix in TitlePrefixes)
        {
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                line = line[prefix.Length..];
                break;
            }
        }

        // Headings, wrappers and trailing punctuation can nest in any order ("**“标题”**。"): strip until stable.
        string previous;
        do
        {
            previous = line;
            line = Text.EnclosingMarks.Strip(line.Trim().TrimStart('#').Trim().TrimEnd(TitleTrailing));
        }
        while (line != previous);

        line = Shorten(line, TitleLimit);
        return line.Length == 0 ? null : line;
    }

    private static bool IsInvisibleControl(char ch) =>
        ch is not ('\u200D' or '\u200C') && CharUnicodeInfo.GetUnicodeCategory(ch) is UnicodeCategory.Control or UnicodeCategory.Format;

    /// <summary>
    /// At most <paramref name="maxTextElements"/> whole characters as the reader sees them (low finding
    /// gap-summary-10): cutting by UTF-16 index could end on half of an emoji or a combined character.
    /// </summary>
    public static string FirstTextElements(string text, int maxTextElements)
    {
        ArgumentNullException.ThrowIfNull(text);
        var info = new StringInfo(text);
        return info.LengthInTextElements <= maxTextElements ? text : info.SubstringByTextElements(0, maxTextElements);
    }

    public static string Shorten(string text, int maxTextElements)
    {
        var value = Collapse(text);
        var info = new StringInfo(value);
        return info.LengthInTextElements <= maxTextElements ? value : info.SubstringByTextElements(0, maxTextElements) + "…";
    }

    /// <summary>One line within <paramref name="limit"/> (in characters or words by the text's script), with "…" when cut.</summary>
    public static string Shorten(string text, Text.TextLimit limit)
    {
        var value = Collapse(text);
        var cut = limit.Cut(value);
        return cut.Length == value.Length ? value : cut + "…";
    }

    /// <summary>One line: white space runs collapsed to one space, invisible control characters removed.</summary>
    private static string Collapse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var collapsed = new StringBuilder(text.Length);
        var space = false;
        foreach (var ch in text.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                space = true;
                continue;
            }

            // Invisible control and direction characters a model may emit (low finding gap-unprompted-9): a right-to-left
            // override would show a title backwards. The joiner inside emoji sequences stays.
            if (IsInvisibleControl(ch))
            {
                continue;
            }

            if (space && collapsed.Length > 0)
            {
                collapsed.Append(' ');
            }

            space = false;
            collapsed.Append(ch);
        }

        return collapsed.ToString();
    }
}
