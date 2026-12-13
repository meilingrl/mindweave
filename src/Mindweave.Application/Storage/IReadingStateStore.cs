using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;

namespace Mindweave.Application.Storage;

/// <summary>Reading positions and unsent drafts per conversation and viewer slot. Pure page state: never content.</summary>
public interface IReadingStateStore
{
    Task<ReadingPosition?> GetPositionAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken);

    /// <summary>Stores the position; ignored if the message does not belong to the conversation.</summary>
    Task SavePositionAsync(ConversationId conversation, ViewerSlotKey slot, ReadingPosition position, DateTimeOffset at, CancellationToken cancellationToken);

    Task<string?> GetDraftAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken);

    /// <summary>Stores the draft; an empty draft removes the row.</summary>
    Task SaveDraftAsync(ConversationId conversation, ViewerSlotKey slot, string text, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The quotes of the unsent draft in the composer's order, numbered from 1 (requirements §10.11.1, D-054).</summary>
    Task<IReadOnlyList<QuoteBlock>> GetDraftQuotesAsync(ConversationId conversation, ViewerSlotKey slot, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the draft's quotes with <paramref name="quotes"/>, in order; none removes them. Ignored when the conversation is
    /// gone. A quote whose picture is gone is left out: a picture stays a resource of the workspace it was taken in until it is
    /// sent, and goes when that workspace is deleted.
    /// </summary>
    Task SaveDraftQuotesAsync(ConversationId conversation, ViewerSlotKey slot, IReadOnlyList<QuoteBlock> quotes, DateTimeOffset at, CancellationToken cancellationToken);
}
