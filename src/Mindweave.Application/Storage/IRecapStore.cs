using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Storage;

/// <summary>
/// The stored times of one conversation that the recap schedule needs (<see cref="RecapSchedule"/>). Archive state and
/// weight come from the conversation list and the question counts, as for the summary network.
/// </summary>
/// <param name="LastAnswerAt">When its last answer finished, in any final state; null while none has.</param>
/// <param name="LastReadAt">When its reading position last moved; null when it was never read.</param>
/// <param name="LastCompleteSeq">The sequence number of its last complete answer that stands (§6.2); null when there is none.</param>
/// <param name="RecapCoversSeq">The last message its recap covers; null when it has no recap.</param>
public sealed record RecapTimes(
    ConversationId Conversation,
    DateTimeOffset? LastAnswerAt,
    DateTimeOffset? LastReadAt,
    int? LastCompleteSeq,
    int? RecapCoversSeq);

/// <summary>A recap as the model wrote it, before it is stored: its key points and the questions it left open.</summary>
public sealed record RecapDraft(IReadOnlyList<string> KeyPoints, IReadOnlyList<string> Questions);

/// <summary>Recaps and their questions left open (requirements v0.33 §10.10; architecture "ConversationRecap").</summary>
public interface IRecapStore
{
    /// <summary>The times of every conversation of the workspace that has at least one message.</summary>
    Task<IReadOnlyList<RecapTimes>> TimesAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>
    /// What the user did with each conversation of the workspace that has done anything (requirements §10.10.1, D-060), read from
    /// what is stored: its summary, its branches (archived ones included), its questions asked at least
    /// <paramref name="comeBackGap"/> after the message before them, and questions elsewhere that quote a passage of it.
    /// </summary>
    Task<IReadOnlyDictionary<ConversationId, RecapActions>> ActionsAsync(WorkspaceId workspace, TimeSpan comeBackGap, CancellationToken cancellationToken);

    /// <summary>How many recaps were written at or after <paramref name="since"/> (the limit per day).</summary>
    Task<int> CountWrittenSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// The conversation's recap with its open questions; null when it has none. When it is older than the conversation
    /// (<see cref="ConversationRecap.IsOlder"/>), each of its questions may have been answered since.
    /// </summary>
    Task<ConversationRecap?> GetAsync(ConversationId conversation, CancellationToken cancellationToken);

    /// <summary>The recaps of those of <paramref name="conversations"/> that have one (the branch entries of a page).</summary>
    Task<IReadOnlyDictionary<ConversationId, ConversationRecap>> GetManyAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="limit"/> open questions of the workspace, newest recap first and each recap's in the order
    /// written; those of an archived conversation, or one under an archived one, are left out. Each says whether it
    /// may have been answered since (<see cref="OpenQuestion.MayBeAnswered"/>): its recap is older than its conversation.
    /// </summary>
    Task<IReadOnlyList<WaitingQuestion>> OpenQuestionsAsync(WorkspaceId workspace, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// The key points of every recap of the workspace, with its conversation's title, for the search before an answer
    /// (requirements §10.10.7). As with summaries, those of archived conversations are included.
    /// </summary>
    Task<IReadOnlyList<RecapPoints>> KeyPointsAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>For each conversation of the workspace that has a recap, how many of its questions are open.</summary>
    Task<IReadOnlyDictionary<ConversationId, RecapMark>> MarksAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>The conversation's dismissed questions, as written: a newer recap does not bring them back.</summary>
    Task<IReadOnlyList<string>> DismissedAsync(ConversationId conversation, CancellationToken cancellationToken);

    /// <summary>
    /// Stores <paramref name="draft"/> as the conversation's recap, covering up to <paramref name="coversSeq"/>, in place of
    /// any earlier one: its open and asked questions go, dismissed ones are remembered, and a new question equal to a
    /// dismissed one (by <see cref="Recommendations.RecommendationText.Normalize"/>) is left out. Nothing is stored, and
    /// false is returned, when the conversation is gone or has a complete answer after <paramref name="coversSeq"/> (it
    /// moved on while the request ran).
    /// </summary>
    Task<bool> SaveAsync(ConversationId conversation, RecapDraft draft, int coversSeq, Guid generationId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>An open question becomes asked or dismissed. Returns its conversation, or null when it was not open (or is gone).</summary>
    Task<ConversationId?> EndQuestionAsync(OpenQuestionId question, OpenQuestionState state, DateTimeOffset at, CancellationToken cancellationToken);
}
