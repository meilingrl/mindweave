namespace Mindweave.Core.Conversations;

public enum MessageRole
{
    User,
    Assistant,
}

/// <summary>
/// Lifecycle of a message. User messages are always <see cref="Complete"/>. An answer moves
/// Pending → Streaming → one terminal state; terminal bodies never change again.
/// </summary>
public enum MessageState
{
    Complete,
    Pending,
    Streaming,
    Stopped,
    Failed,
    Interrupted,
    Cancelled,
}

public enum GenerationErrorKind
{
    Unauthorized,
    QuotaOrRateLimited,
    ContextTooLong,
    ServerError,
    Network,
    Timeout,
    InvalidResponse,
    CredentialUnavailable,
    NotConfigured,
    StorageUnavailable,

    /// <summary>Older context had to be summarized to fit and summarizing failed; the question is kept for retry.</summary>
    CompressionFailed,

    /// <summary>The service stopped the answer at its output limit (health check 2026-11-12); what came is kept, marked incomplete.</summary>
    OutputLimit,

    /// <summary>The service's content filter stopped the answer; what came is kept, marked incomplete.</summary>
    ContentFiltered,

    /// <summary>
    /// The service has no such model, or no such address (HTTP 404, or its own "model not found" code): the model name or the
    /// address in the model connection is wrong (owner's decision 2026-12-06). A second try does not change it.
    /// </summary>
    ModelNotFound,
}

public sealed record Message(
    MessageId Id,
    ConversationId ConversationId,
    int Seq,
    MessageRole Role,
    IReadOnlyList<ContentBlock> Blocks,
    MessageState State,
    long Revision,
    MessageId? Supersedes,
    GenerationErrorKind? ErrorKind,
    string? ErrorDetail,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt)
{
    /// <summary>
    /// The text blocks as one Markdown string, without attachments (<see cref="ContentBlocks.TypedTextOf"/>). An answer is
    /// only text; a question's text as it is sent, with a marker per attachment, is <see cref="ContentBlocks.TextOf"/>,
    /// which takes the phrases of the language the request is built in.
    /// </summary>
    public string Text => ContentBlocks.TypedTextOf(Blocks);

    public bool IsFinished => State is not (MessageState.Pending or MessageState.Streaming);

    /// <summary>
    /// Usable as conversation context: any user message, or a finished answer with text, however it ended. The model gets
    /// the text the user sees under the question (decision D-051); one that did not complete goes out marked as cut off
    /// (<see cref="IsCutOff"/>).
    /// </summary>
    public bool CountsAsContext =>
        Role == MessageRole.User
        || (IsFinished && !string.IsNullOrWhiteSpace(Text));

    /// <summary>A finished answer that did not complete: stopped, failed or interrupted, its text ends where it stopped.</summary>
    public bool IsCutOff => Role == MessageRole.Assistant && IsFinished && State != MessageState.Complete;

    /// <summary>
    /// When the user took this question back to edit and send it again (requirements v0.50 §6.2, D-061); null for any
    /// other message. The question and its attempts stay, folded, and leave the history (<see cref="ConversationRules.Standing"/>).
    /// </summary>
    public DateTimeOffset? TakenBackAt { get; init; }

    public bool IsTakenBack => TakenBackAt is not null;
}
