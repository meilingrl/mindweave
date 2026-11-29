using Mindweave.Application.Ai;

namespace Mindweave.Application.Conversations;

/// <summary>
/// Where an answer request may be cached (requirements §10.11.4, item 3; architecture §18.5; design ask-anywhere.md, "Prompt
/// caching for branch trees", step 3). The request is ordered so its start repeats (§15.5); the points are the ends of the
/// parts that repeat:
/// <list type="number">
/// <item>the instructions (and the tools, which a protocol puts before them): the same for every conversation;</item>
/// <item>the ancestors: what sibling branches share;</item>
/// <item>the conversation before this question, or, in a later step of a run, the whole previous request, which the step
/// repeats exactly;</item>
/// <item>the whole request: the next step of a run begins with it, the note included, and the next question begins with it
/// as long as the question carried no note (a note is not sent again, so the mark then buys nothing). Without it a first
/// question would cache only the instructions, which are shorter than a provider's least cacheable start (real service,
/// 2026-11-30: a second question read nothing).</item>
/// </list>
/// The previous request's end in a run is the further mark the protocol's look-back needs when a step adds many blocks.
/// </summary>
public static class CachePoints
{
    /// <summary>The most a request carries (the Messages protocol takes four).</summary>
    public const int Most = 4;

    /// <param name="turns">The request's turns as sent.</param>
    /// <param name="ancestorTurns">How many turns after the instructions come from the ancestors.</param>
    /// <param name="previousEnd">In a later step of a run, the index of the last turn the previous request sent.</param>
    public static IReadOnlyList<int> For(IReadOnlyList<ChatTurn> turns, int ancestorTurns, int? previousEnd = null)
    {
        ArgumentNullException.ThrowIfNull(turns);
        var last = turns.Count - 1;
        if (last < 0)
        {
            return [];
        }

        var lead = 0;
        while (lead < turns.Count && turns[lead].Role == ChatRole.System)
        {
            lead++;
        }

        var points = new SortedSet<int>();
        if (lead > 0)
        {
            points.Add(lead - 1);
        }

        if (ancestorTurns > 0)
        {
            points.Add(Math.Min(lead + ancestorTurns - 1, last));
        }

        if (previousEnd is { } previous && previous >= lead && previous <= last)
        {
            points.Add(previous);
        }
        else if (last - 1 >= lead)
        {
            points.Add(last - 1);
        }

        points.Add(last);
        return [.. points.Take(Most)];
    }

    /// <summary>How many turns of <paramref name="plan"/> come from conversations above <paramref name="own"/>.</summary>
    internal static int AncestorTurns(Core.Context.ContextPlan? plan, Core.Conversations.ConversationId own) =>
        plan?.RawItems.Count(i => i.Message.ConversationId != own) ?? 0;
}
