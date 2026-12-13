using Mindweave.Core.Context;
using Mindweave.Core.Conversations;

namespace Mindweave.Core.Branches;

/// <summary>
/// One conversation's share of a branch's context: its messages (already cut to the frozen range for an
/// ancestor) and, if it is itself a branch, the quote it was created from.
/// </summary>
public sealed record ContextSegment(ConversationId Conversation, string? Quote, IReadOnlyList<Message> Messages)
{
    /// <summary>It arrived by import: someone else wrote it, so an address in it is not one the user gave (decision I3).</summary>
    public bool IsReceived { get; init; }

    /// <summary>
    /// For an ancestor: when its range was frozen, the time the next level was made. A question taken back since then still
    /// goes with its turn (<see cref="ConversationRules.Standing"/>). Null: every question taken back is out.
    /// </summary>
    public DateTimeOffset? FrozenAt { get; init; }
}

/// <summary>A message as it is sent: the stored message and the text that goes out for it.</summary>
public sealed record ContextItem(Message Message, string Text);

/// <summary>Assembles what a conversation sends as history, across its frozen ancestor chain (§6, §4.1).</summary>
public static class BranchContext
{
    /// <summary>
    /// Ancestors from root to parent, then the conversation itself. Each segment keeps the latest attempt with text per
    /// question (<see cref="ConversationRules.SelectContext"/>), of the messages that stand (<see cref="Standing"/>). So an
    /// ancestor's last message, the next level's source answer, is kept with its question even if that question was taken
    /// back after the branch was made, and a turn taken back before it is not sent at all. An answer that did
    /// not complete is followed by a line saying it was cut off. The first question of every branch segment is prefixed
    /// with its quote, so the model knows which passage the follow-up refers to; a branch with no question that stands hands
    /// its quote on (<see cref="Carry"/>).
    /// </summary>
    /// <param name="phrases">The model-facing phrases of the language the request is built in.</param>
    public static IReadOnlyList<ContextItem> Assemble(IReadOnlyList<ContextSegment> ancestors, ContextSegment own, IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(phrases);
        var (carried, last) = Carry(ancestors, own);
        var items = new List<ContextItem>();
        foreach (var segment in carried.Append(last))
        {
            AddSegment(items, segment, phrases);
        }

        return items;
    }

    /// <summary>
    /// The chain with each quote on the segment whose first question that stands it goes with. A branch with nothing standing
    /// (every question taken back, or none asked) hands its quote to the next level, so a 新建分支 continuation of it sends
    /// what the branch would: the quote goes with the first question after it in the chain. A level that only carried a
    /// quote (<see cref="ContextSegment.Messages"/> empty) is left out. A level's own quote goes before one handed to it.
    /// Applying it twice changes nothing.
    /// </summary>
    public static (IReadOnlyList<ContextSegment> Ancestors, ContextSegment Own) Carry(IReadOnlyList<ContextSegment> ancestors, ContextSegment own)
    {
        ArgumentNullException.ThrowIfNull(ancestors);
        ArgumentNullException.ThrowIfNull(own);
        string? handed = null;
        var kept = new List<ContextSegment>(ancestors.Count);
        foreach (var segment in ancestors)
        {
            var quote = segment.Quote ?? handed;
            if (quote is not null && !ConversationRules.SelectContext(segment.Messages, segment.FrozenAt).Any(m => m.Role == MessageRole.User))
            {
                handed = quote;
                if (segment.Messages.Count > 0)
                {
                    kept.Add(segment with { Quote = null });
                }

                continue;
            }

            handed = null;
            kept.Add(segment.Quote == quote ? segment : segment with { Quote = quote });
        }

        return (kept, handed is null || own.Quote is not null ? own : own with { Quote = handed });
    }

    /// <summary>
    /// The messages of the chain that stand, segment by segment, ancestors first (requirements §6.2): what the context is
    /// assembled from, and all that a run may reach or a search may be told. Questions taken back and their attempts are out,
    /// except that an ancestor keeps a turn taken back after its range was frozen (<see cref="ContextSegment.FrozenAt"/>).
    /// </summary>
    public static IEnumerable<(ContextSegment Segment, IReadOnlyList<Message> Messages)> Standing(IReadOnlyList<ContextSegment> ancestors, ContextSegment own)
    {
        ArgumentNullException.ThrowIfNull(ancestors);
        ArgumentNullException.ThrowIfNull(own);
        return ancestors.Append(own).Select(s => (s, ConversationRules.Standing(s.Messages, s.FrozenAt)));
    }

    /// <summary>The text sent for a branch's first question: the quoted passage, then the question.</summary>
    public static string QuotedQuestion(string quote, string question, IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(phrases);
        return phrases.QuotedQuestion(Quoted(quote), question);
    }

    /// <summary>A quoted passage, whole, each line marked as quoted (“&gt; ”).</summary>
    public static string Quoted(string quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return string.Join('\n', quote.Split('\n').Select(line => "> " + line.TrimEnd('\r')));
    }

    /// <summary>
    /// The text sent for a message other than a branch's first question: its blocks as context text (a question's quotes and
    /// notes, its attachments, an answer's sources list), and after an answer that did not complete, a line saying so.
    /// </summary>
    public static string MessageText(Message message, IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(phrases);
        var text = ContentBlocks.ContextTextOf(message.Blocks, phrases);
        return message.IsCutOff ? text + "\n\n" + phrases.AnswerCutOff : text;
    }

    private static void AddSegment(List<ContextItem> items, ContextSegment segment, IModelPhrases phrases)
    {
        var selected = ConversationRules.SelectContext(segment.Messages, segment.FrozenAt);
        var firstQuestion = segment.Quote is null ? null : selected.FirstOrDefault(m => m.Role == MessageRole.User);
        foreach (var message in selected)
        {
            items.Add(new ContextItem(message, message == firstQuestion
                ? QuotedQuestion(segment.Quote!, ContentBlocks.TextOf(message.Blocks, phrases), phrases)
                : MessageText(message, phrases)));
        }
    }
}
