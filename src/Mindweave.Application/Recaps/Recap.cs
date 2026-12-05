using Mindweave.Core.Conversations;

namespace Mindweave.Application.Recaps;

public readonly record struct OpenQuestionId(Guid Value)
{
    public static OpenQuestionId New() => new(Guid.CreateVersion7());

    public static OpenQuestionId Parse(string text) => new(Guid.ParseExact(text, "D"));

    public override string ToString() => Value.ToString("D");
}

/// <summary>How a question left open ended (requirements v0.33 §10.10.3), or that it has not.</summary>
public enum OpenQuestionState
{
    Open,

    /// <summary>A question filled in from it was sent, edited or not.</summary>
    Asked,

    /// <summary>Marked “不感兴趣” (not interested): remembered, so a newer recap does not bring it back unchanged.</summary>
    Dismissed,
}

/// <summary>A question left open (未解决的问题) of a conversation's recap.</summary>
public sealed record OpenQuestion(OpenQuestionId Id, ConversationId Conversation, string Text, OpenQuestionState State);

/// <summary>An open question as the new exploration page lists it: with the title of the conversation it belongs to (null while untitled).</summary>
public sealed record WaitingQuestion(OpenQuestion Question, string? ConversationTitle);

/// <summary>
/// A recap's key points as the search before an answer reads them (requirements §10.10.7): with the title of its conversation
/// (null while untitled) and when it was written.
/// </summary>
public sealed record RecapPoints(ConversationId Conversation, string? ConversationTitle, IReadOnlyList<string> KeyPoints, DateTimeOffset GeneratedAt);

/// <summary>
/// Why a recap was written (requirements §10.10.1, D-060): what the user had done with its conversation when it was written, or
/// that the user asked for it. A recap written before reasons were kept has none (null), and reads as "many questions".
/// </summary>
/// <param name="Summarized">The conversation has a summary (it counts 2).</param>
/// <param name="Branches">Conversations branched from it, archived ones included (1 each).</param>
/// <param name="CameBack">Questions asked in it at least <see cref="RecapSchedule.ComeBackGap"/> after its previous message (1 each).</param>
/// <param name="Quoted">Questions sent in another conversation that quote a passage of it (1 each).</param>
/// <param name="Asked">The user asked for this recap; the counts did not choose it.</param>
public sealed record RecapReason(bool Summarized, int Branches, int CameBack, int Quoted, bool Asked = false)
{
    /// <summary>No action at all: counts 0.</summary>
    public static readonly RecapReason None = new(false, 0, 0, 0);

    /// <summary>A recap the user asked for (写回顾).</summary>
    public static readonly RecapReason AskedFor = new(false, 0, 0, 0, Asked: true);

    /// <summary>What the schedule compares with <see cref="RecapSchedule.DueAt"/>: a summary 2, every other action 1.</summary>
    public int Count => (Summarized ? 2 : 0) + Branches + CameBack + Quoted;
}

/// <summary>
/// A conversation's recap (回顾, requirements v0.33 §10.10; architecture "ConversationRecap"): one or two key points and the
/// questions it left open, written by the model for a conversation that rested and that the user acted on (D-060), and saying
/// why. At most one per conversation, replaced as a whole by a newer one. It is not a summary: no versions, no read state, no
/// ring of its own.
/// </summary>
/// <param name="KeyPoints">One or two key points, each one line.</param>
/// <param name="Questions">Its questions still open, in the order written; asked and dismissed ones are not listed.</param>
/// <param name="CoversSeq">The sequence number of the last message it covers.</param>
/// <param name="GenerationId">The request that wrote it.</param>
public sealed record ConversationRecap(
    ConversationId Conversation,
    IReadOnlyList<string> KeyPoints,
    IReadOnlyList<OpenQuestion> Questions,
    int CoversSeq,
    Guid GenerationId,
    DateTimeOffset GeneratedAt)
{
    public bool HasOpenQuestions => Questions.Count > 0;

    /// <summary>The conversation has complete answers after what the recap covers: the details say it is older (§10.10.1).</summary>
    public bool IsOlder { get; init; }

    /// <summary>Why it was written; null for a recap written before reasons were kept (D-060).</summary>
    public RecapReason? Reason { get; init; }
}

/// <summary>What the summary network needs of a conversation's recap to draw its dot: that it has one, and how many questions are open.</summary>
public readonly record struct RecapMark(int OpenQuestions)
{
    public bool HasOpenQuestions => OpenQuestions > 0;
}
