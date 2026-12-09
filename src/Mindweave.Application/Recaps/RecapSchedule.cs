using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Recaps;

/// <summary>
/// What the schedule knows of one conversation, read from stored times and counts; no model is asked.
/// </summary>
/// <param name="OwnQuestions">The questions asked in the conversation itself.</param>
/// <param name="Weight">The questions asked in it and in its branches, as the summary network draws dot size (requirements §7.3): it breaks ties.</param>
/// <param name="Archived">Archived or hidden by an archive: no new recap.</param>
/// <param name="LastAnswerAt">When its last answer finished, in any final state; null while none has.</param>
/// <param name="LastReadAt">When its reading position last moved; null when it was never read.</param>
/// <param name="LastCompleteSeq">The sequence number of its last complete answer that stands (§6.2); null when there is none.</param>
/// <param name="RecapCoversSeq">The last message its recap covers; null when it has no recap.</param>
/// <param name="Actions">What the user did with it (D-060): what makes it due and orders it.</param>
public sealed record RecapCandidate(
    ConversationId Conversation,
    WorkspaceId Workspace,
    int OwnQuestions,
    int Weight,
    bool Archived,
    DateTimeOffset? LastAnswerAt,
    DateTimeOffset? LastReadAt,
    int? LastCompleteSeq,
    int? RecapCoversSeq,
    RecapActions Actions)
{
    /// <summary>The later of the last answer and the last read: what "most recently active" orders by.</summary>
    public DateTimeOffset? ActiveAt => LastReadAt is { } read && (LastAnswerAt is not { } answer || read > answer) ? read : LastAnswerAt;
}

/// <summary>
/// When a recap is due (requirements §10.10.1; return-and-review.md R2, changed 2026-12-05 by D-060): a pure rule over stored
/// times and the user's actions. The check that uses it runs at start and once an hour and makes no request itself.
/// </summary>
public static class RecapSchedule
{
    /// <summary>How long a conversation rests, since both its last answer and its last read, before it is due.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromHours(36);

    /// <summary>A question asked at least this long after the message before it counts as coming back to the conversation.</summary>
    public static readonly TimeSpan ComeBackGap = TimeSpan.FromHours(12);

    /// <summary>The count of actions (<see cref="RecapActions.Count"/>) that makes a conversation one that matters: a summary alone, or two of the others.</summary>
    public const int DueAt = 2;

    /// <summary>Recaps written by one check at most.</summary>
    public const int PerCheck = 3;

    /// <summary>Recaps written in any 24 hours at most.</summary>
    public const int PerDay = 10;

    /// <summary>
    /// The conversations to write a recap for now, the highest count of actions first, then the most questions (the weight),
    /// then the most recently active: at most <see cref="PerCheck"/>, and no more than leaves <paramref name="writtenToday"/>
    /// (recaps written in the last 24 hours) within <see cref="PerDay"/>.
    /// </summary>
    public static IReadOnlyList<RecapCandidate> Due(IReadOnlyCollection<RecapCandidate> conversations, DateTimeOffset now, int writtenToday)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        var room = Math.Min(PerCheck, PerDay - writtenToday);
        if (room <= 0)
        {
            return [];
        }

        return
        [
            .. conversations
                .Where(c => IsDue(c, now))
                .OrderByDescending(c => c.Actions.Count)
                .ThenByDescending(c => c.Weight)
                .ThenByDescending(c => c.ActiveAt)
                .ThenBy(c => c.Conversation.Value)
                .Take(room),
        ];
    }

    private static bool IsDue(RecapCandidate c, DateTimeOffset now)
    {
        if (c.Archived || c.OwnQuestions <= 1 || c.LastAnswerAt is null || c.LastCompleteSeq is not { } last)
        {
            return false;
        }

        // No new messages, no new recap: only finished answers after what the recap covers make it due again.
        if (c.RecapCoversSeq is { } covered && last <= covered)
        {
            return false;
        }

        return now - c.ActiveAt >= Rest && c.Actions.Count >= DueAt;
    }
}
