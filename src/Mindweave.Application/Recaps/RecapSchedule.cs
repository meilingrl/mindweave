using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Recaps;

/// <summary>
/// What the schedule knows of one conversation, read from stored times and counts; no model is asked.
/// </summary>
/// <param name="OwnQuestions">The questions asked in the conversation itself.</param>
/// <param name="Weight">The questions asked in it and in its branches, as the summary network draws dot size (requirements §7.3).</param>
/// <param name="Archived">Archived or hidden by an archive: no new recap.</param>
/// <param name="LastAnswerAt">When its last answer finished, in any final state; null while none has.</param>
/// <param name="LastReadAt">When its reading position last moved; null when it was never read.</param>
/// <param name="LastCompleteSeq">The sequence number of its last complete answer; null when there is none.</param>
/// <param name="RecapCoversSeq">The last message its recap covers; null when it has no recap.</param>
public sealed record RecapCandidate(
    ConversationId Conversation,
    WorkspaceId Workspace,
    int OwnQuestions,
    int Weight,
    bool Archived,
    DateTimeOffset? LastAnswerAt,
    DateTimeOffset? LastReadAt,
    int? LastCompleteSeq,
    int? RecapCoversSeq)
{
    /// <summary>The later of the last answer and the last read: what "most recently active" orders by.</summary>
    public DateTimeOffset? ActiveAt => LastReadAt is { } read && (LastAnswerAt is not { } answer || read > answer) ? read : LastAnswerAt;
}

/// <summary>
/// When a recap is due (requirements v0.33 §10.10.1; return-and-review.md R2): a pure rule over stored times and weights.
/// The check that uses it runs at start and once an hour and makes no request itself.
/// </summary>
public static class RecapSchedule
{
    /// <summary>How long a conversation rests, since both its last answer and its last read, before it is due.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromHours(36);

    /// <summary>Recaps written by one check at most.</summary>
    public const int PerCheck = 3;

    /// <summary>Recaps written in any 24 hours at most.</summary>
    public const int PerDay = 10;

    /// <summary>Below this many conversations a workspace's average says little; the fixed threshold applies instead.</summary>
    public const int SmallWorkspace = 5;

    /// <summary>In a small workspace, the own questions or the weight a conversation needs.</summary>
    public const int SmallThreshold = 3;

    /// <summary>
    /// The conversations to write a recap for now, the most recently active first: at most <see cref="PerCheck"/>, and no
    /// more than leaves <paramref name="writtenToday"/> (recaps written in the last 24 hours) within <see cref="PerDay"/>.
    /// <paramref name="conversations"/> holds every conversation of the workspaces checked, archived ones included, since
    /// each workspace's average is taken over all its dots.
    /// </summary>
    public static IReadOnlyList<ConversationId> Due(IReadOnlyCollection<RecapCandidate> conversations, DateTimeOffset now, int writtenToday)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        var room = Math.Min(PerCheck, PerDay - writtenToday);
        if (room <= 0)
        {
            return [];
        }

        var workspaces = conversations
            .GroupBy(c => c.Workspace)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Average: g.Average(c => c.Weight)));
        return
        [
            .. conversations
                .Where(c => IsDue(c, workspaces[c.Workspace].Count, workspaces[c.Workspace].Average, now))
                .OrderByDescending(c => c.ActiveAt)
                .ThenBy(c => c.Conversation.Value)
                .Take(room)
                .Select(c => c.Conversation),
        ];
    }

    private static bool IsDue(RecapCandidate c, int count, double average, DateTimeOffset now)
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

        if (now - c.ActiveAt < Rest)
        {
            return false;
        }

        return count < SmallWorkspace
            ? c.OwnQuestions >= SmallThreshold || c.Weight >= SmallThreshold
            : c.Weight > average;
    }
}
