using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Storage;

/// <summary>
/// A question or answer as the user's search shows it: its conversation, and its searchable text (what was typed or answered,
/// then the text of its quotes, each after a blank line). The typed or answered part is the message's text, so a position in
/// it is a position in what the conversation page shows.
/// </summary>
public sealed record MessagePassageSource(MessageId Message, ConversationId Conversation, string ConversationTitle, MessageRole Role, string Text, DateTimeOffset CreatedAt);

/// <summary>A chunk of an attachment as the user's search shows it: the attachment's name and the chunk's text, from <paramref name="Start"/> of the attachment's text.</summary>
public sealed record ChunkPassageSource(ResourceId Resource, int Ordinal, string Name, string Text, int Start);

/// <summary>
/// The keyword half of the user's search (requirements §10.11.3, items 5 and 6): questions and answers, and attachments' chunks,
/// inside one workspace. A taken-back question and an answer still being written are not searched; only attachments of
/// messages are, not the pages and results a run kept.
/// </summary>
public interface IPassageStore
{
    /// <summary>
    /// Questions and answers holding most of <paramref name="terms"/>, best first, then the newest; never one of
    /// <paramref name="excluded"/>.
    /// </summary>
    Task<IReadOnlyList<MessageId>> FindMessagesAsync(WorkspaceId workspace, IReadOnlyList<string> terms, IReadOnlyCollection<MessageId> excluded, int limit, CancellationToken cancellationToken);

    /// <summary>Chunks of the workspace's attachments matching <paramref name="ftsQuery"/> (see <see cref="SearchTerms.Query"/>), best first.</summary>
    Task<IReadOnlyList<(ResourceId Resource, int Ordinal)>> FindChunksAsync(WorkspaceId workspace, string ftsQuery, int limit, CancellationToken cancellationToken);

    /// <summary>These questions and answers, when they are still searchable.</summary>
    Task<IReadOnlyDictionary<MessageId, MessagePassageSource>> MessagesAsync(IReadOnlyCollection<MessageId> messages, CancellationToken cancellationToken);

    /// <summary>These chunks, when they are still there and their resource is an attachment.</summary>
    Task<IReadOnlyList<ChunkPassageSource>> ChunksAsync(IReadOnlyCollection<(ResourceId Resource, int Ordinal)> chunks, CancellationToken cancellationToken);
}
