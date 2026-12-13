using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Storage;

/// <summary>What a stored vector belongs to (architecture §18.4).</summary>
public enum EmbeddedKind
{
    /// <summary>A part of a summary version; the owner is the version.</summary>
    Summary,

    /// <summary>A question or answer, or a part of one; the owner is the message.</summary>
    Message,

    /// <summary>A chunk of an attachment's text; the owner is the resource and the part is the chunk's ordinal.</summary>
    Chunk,
}

/// <summary>
/// Content that has no vector of the current model yet. A summary comes whole (<paramref name="Title"/> and its body as
/// <paramref name="Text"/>, <paramref name="Part"/> 0) and is cut into parts by the index, and so does a question or answer
/// (its conversation's title, and its searchable text: what was typed or answered, then the text of its quotes); a chunk comes as its own text, with
/// its ordinal as <paramref name="Part"/> and its first character in the resource's text as <paramref name="Start"/>.
/// </summary>
public sealed record PendingContent(WorkspaceId Workspace, EmbeddedKind Kind, string Owner, string Title, string Text, int Part = 0, int Start = 0)
{
    public PendingKey Key => new(Kind, Owner, Part);
}

/// <summary>One content as the pending list names it: a summary version or a message (<paramref name="Part"/> 0), or an attachment's chunk (its ordinal).</summary>
public readonly record struct PendingKey(EmbeddedKind Kind, string Owner, int Part);

/// <summary>One piece's vector, as written: <paramref name="Start"/> and <paramref name="End"/> are characters of the owner's text.</summary>
public sealed record EmbeddedPiece(EmbeddedKind Kind, string Owner, int Part, int Start, int End, float[] Vector);

/// <summary>A stored vector as read for a search (little-endian float32 bytes, decoded by the caller).</summary>
public sealed record StoredEmbedding(EmbeddedKind Kind, string Owner, int Part, int Start, int End, byte[] Vector);

/// <summary>How much of the indexed content has vectors of the current model: whole summaries, questions and answers, and attachments' chunks.</summary>
public readonly record struct EmbeddingProgress(int Done, int Total);

/// <summary>
/// The vectors of search by meaning (architecture §18.4; migration of the table <c>embedding</c>). One model's vectors at a
/// time: <paramref name="model"/> is its identity. Rows go with their content by cascade.
/// </summary>
public interface IEmbeddingStore
{
    /// <summary>
    /// Deletes every vector not made by <paramref name="model"/> (all of them when null), and those of content no longer
    /// searched: a summary version no longer current, a question taken back and its attempts, a resource that is not an
    /// attachment of a message that stands.
    /// </summary>
    Task<int> DeleteOthersAsync(string? model, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="limit"/> pieces of content without a vector of <paramref name="model"/>: summaries first, then
    /// questions and answers, then attachments' chunks (requirements §10.11.3, item 3: no tool result, no draft not yet sent,
    /// nothing of a question taken back). Content in <paramref name="skip"/> is left out, and the limit is filled with what
    /// comes after it.
    /// </summary>
    Task<IReadOnlyList<PendingContent>> PendingAsync(string model, int limit, IReadOnlyCollection<PendingKey> skip, CancellationToken cancellationToken);

    /// <summary>
    /// Of <paramref name="keys"/>, the content still pending for <paramref name="model"/>: still indexed (a current summary
    /// version, a question or answer that is searched, an attachment's chunk) and without a vector of it. Reads no text.
    /// </summary>
    Task<IReadOnlyList<PendingKey>> StillPendingAsync(string model, IReadOnlyCollection<PendingKey> keys, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the vectors of these pieces in one transaction, replacing any of the same owner and part. A piece whose content
    /// was deleted meanwhile is left out.
    /// </summary>
    Task SaveAsync(string model, WorkspaceId workspace, IReadOnlyList<EmbeddedPiece> pieces, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Deletes the vectors of these owners (a damaged or misfitting vector): their content is indexed again.</summary>
    Task DeleteAsync(IReadOnlyCollection<(EmbeddedKind Kind, string Owner)> owners, CancellationToken cancellationToken);

    Task<EmbeddingProgress> ProgressAsync(string model, CancellationToken cancellationToken);

    /// <summary>Characters of everything the index covers, in all workspaces: what is sent once to build it.</summary>
    Task<long> IndexedCharactersAsync(CancellationToken cancellationToken);

    /// <summary>The vectors of <paramref name="model"/> of the current summary versions in the workspace (owner: the version).</summary>
    Task<IReadOnlyList<StoredEmbedding>> SummaryVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken);

    /// <summary>
    /// Every vector of <paramref name="model"/> in the workspace: its current summaries, its questions and answers (owner: the
    /// message), and its attachments' chunks (owner: the resource; part: the ordinal). Nothing that is no longer searched.
    /// </summary>
    Task<IReadOnlyList<StoredEmbedding>> WorkspaceVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken);

    /// <summary>The vectors of <paramref name="model"/> of these resources' chunks, attachments only (owner: the resource; part: the ordinal).</summary>
    Task<IReadOnlyList<StoredEmbedding>> ChunkVectorsAsync(IReadOnlyCollection<ResourceId> resources, string model, CancellationToken cancellationToken);
}
