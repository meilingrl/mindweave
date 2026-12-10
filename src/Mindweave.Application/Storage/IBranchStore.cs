using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Storage;

/// <summary>One conversation on the way from the root to a branch, with the quote it was branched on.</summary>
public sealed record LineageEntry(Conversation Conversation, BranchSource? Source);

/// <summary>
/// A branch under a conversation at any depth, as a summary with branches lists it (requirements §10.10.6): its parent, the
/// passage it left from (null for a continuation) and its name.
/// </summary>
public sealed record DescendantBranch(ConversationId Id, ConversationId Parent, string? Title, string? Quote, DateTimeOffset CreatedAt);

/// <summary>Branch persistence. Every method is one transaction (writes) or one snapshot (reads).</summary>
public interface IBranchStore
{
    /// <summary>
    /// Creates the child conversation, its source record and its frozen ancestor ranges together, after checking
    /// inside the transaction that the source is a finished answer of <paramref name="parent"/> with saved text.
    /// The child takes the parent's workspace. Throws <see cref="BranchRejectedException"/> otherwise.
    /// </summary>
    Task<Conversation> CreateAsync(ConversationId parent, ConversationId child, BranchSelection selection, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Creates a continuation of <paramref name="parent"/>: a child that left from its last message that stands (not in a turn
    /// taken back) with no sentence, and may use all of it (with its own frozen ancestor ranges). Of a parent with no message
    /// that stands it left from no message and uses the parent's frozen ranges only; of an empty received one, nothing of any
    /// ancestor. Throws <see cref="BranchRejectedException"/> when the parent is missing or hidden, or an answer in it has not
    /// finished.
    /// </summary>
    Task<Conversation> ContinueAsync(ConversationId parent, ConversationId child, DateTimeOffset at, CancellationToken cancellationToken);

    Task<BranchSource?> GetSourceAsync(ConversationId child, CancellationToken cancellationToken);

    /// <summary>Branches created from <paramref name="parent"/>, oldest first: the entries shown under its answers.</summary>
    Task<IReadOnlyList<BranchSource>> ListChildrenAsync(ConversationId parent, CancellationToken cancellationToken);

    /// <summary>
    /// The branches under <paramref name="conversation"/> at any depth that are not hidden by an archive, each after its
    /// parent and siblings oldest first.
    /// </summary>
    Task<IReadOnlyList<DescendantBranch>> ListVisibleDescendantsAsync(ConversationId conversation, CancellationToken cancellationToken);

    /// <summary>
    /// The ancestors' frozen context, root first, each cut to its range and with the time it was frozen
    /// (<see cref="ContextSegment.FrozenAt"/>); empty for a root conversation.
    /// </summary>
    Task<IReadOnlyList<ContextSegment>> GetAncestorContextAsync(ConversationId conversation, CancellationToken cancellationToken);

    /// <summary>The conversation and its ancestors, root first, for showing where a branch sits.</summary>
    Task<IReadOnlyList<LineageEntry>> GetLineageAsync(ConversationId conversation, CancellationToken cancellationToken);
}

public sealed class BranchRejectedException : Exception
{
    public BranchRejectedException()
        : this(BranchRejection.SourceNotFound)
    {
    }

    public BranchRejectedException(BranchRejection reason)
        : base($"The branch cannot be created: {reason}.") => Reason = reason;

    public BranchRejectedException(string message)
        : base(message)
    {
    }

    public BranchRejectedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public BranchRejection Reason { get; }
}
