using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Storage;

/// <summary>
/// A version without its body: what lists, the network and the conversation header show. Bodies are not read to draw
/// the network (architecture §11.2); the few callers that need text ask for bounded excerpts by version.
/// </summary>
public sealed record SummaryVersionHead(SummaryVersionId Id, int Seq, string Title, string? ShortTitle, int ToSeq, SummaryOrigin Origin, DateTimeOffset CreatedAt);

/// <summary>
/// A node with its current version's head and what its markers need, for lists and the conversation header.
/// <paramref name="SourceArchived"/>: the source conversation is hidden by an archive (the node stays, marked).
/// </summary>
public sealed record SummaryEntry(SummaryNode Node, SummaryVersionHead Current, SummaryMarkers Markers, bool SourceArchived = false)
{
    /// <summary>
    /// The branches the current version covers (requirements §10.10.6); empty for a version of the conversation alone. Their
    /// new content can turn on the later-content marker, so a page that shows it follows them.
    /// </summary>
    public IReadOnlyList<ConversationId> CoveredBranches { get; init; } = [];
}

/// <summary>Everything a summary page shows for one node.</summary>
public sealed record SummaryDetail(
    SummaryNode Node,
    IReadOnlyList<SummaryVersion> Versions,
    IReadOnlyDictionary<SummaryVersionId, SummaryReadState> ReadStates,
    SummaryEditDraft? Draft,
    int? LastFinishedSeq,
    bool HasUnfinishedTask)
{
    /// <summary>The versions, each made with branches, that have later content in them (requirements §10.10.6).</summary>
    public IReadOnlySet<SummaryVersionId> LaterInBranches { get; init; } = new HashSet<SummaryVersionId>();

    public SummaryVersion Current => Versions.Single(v => v.Id == Node.Current);

    public SummaryVersion? Pending => Node.Pending is { } id ? Versions.Single(v => v.Id == id) : null;

    /// <summary>Saved versions in creation order; the candidate is not a saved version.</summary>
    public IReadOnlyList<SummaryVersion> Saved => [.. Versions.Where(v => v.Id != Node.Pending).OrderBy(v => v.Seq)];

    public SummaryReadState ReadState(SummaryVersionId version) => ReadStates.GetValueOrDefault(version) ?? SummaryReadState.Unread(version);

    public SummaryMarkers Markers => SummaryRules.Markers(Node, Current, ReadStates.GetValueOrDefault(Node.Current), LastFinishedSeq, LaterInBranches.Contains(Node.Current));

    /// <summary>
    /// Whether this version misses later content, as the node's mark asks of the current one (<see cref="SummaryRules.HasLaterContent"/>):
    /// what the summary page's note says of the version on screen, the candidate or one from the history included.
    /// </summary>
    public bool HasLaterContent(SummaryVersionId version) =>
        SummaryRules.HasLaterContent(Versions.Single(v => v.Id == version).ToSeq, LastFinishedSeq, LaterInBranches.Contains(version));
}

/// <summary>
/// Where a successful summary went: a new node (first version) or a candidate of an existing node. A new node of a
/// conversation started from a recommendation may come with <see cref="RecommendedLink"/>, its link to the basis summary
/// (requirements §10.3.5), made in the same transaction.
/// </summary>
public sealed record SummarySaved(SummaryNodeId Node, SummaryVersionId Version, bool IsCandidate)
{
    public SummaryLinks.SummaryLink? RecommendedLink { get; init; }
}

/// <summary>Why a version operation was refused; nothing was changed.</summary>
public enum SummaryRefusal
{
    /// <summary>The node, or a version it was asked about, no longer is what the caller saw.</summary>
    Changed,

    /// <summary>An unsaved edit exists and must be saved or discarded first.</summary>
    HasDraft,

    /// <summary>A summary task for this conversation has not finished.</summary>
    TaskRunning,

    /// <summary>Deleting every saved version while a candidate waits; it must be adopted or discarded first.</summary>
    HasCandidate,

    /// <summary>The candidate cannot be deleted as a version; it is discarded instead.</summary>
    IsCandidate,

    /// <summary>An edit with a blank title or body; a version needs both (health check 2026-11-12).</summary>
    Empty,
}

public sealed class SummaryRefusedException(SummaryRefusal reason) : Exception(reason.ToString())
{
    public SummaryRefusal Reason { get; } = reason;
}

/// <summary>Result of deleting versions: the new current version, or null when the node itself was deleted.</summary>
public sealed record VersionsDeleted(SummaryVersionId? NewCurrent);

/// <summary>Expected state of one node when committing a naming result; any difference discards that node's name.</summary>
public sealed record NamingExpectation(SummaryNodeId Node, SummaryVersionId Current, string DisplayName);

/// <summary>
/// Summary persistence (architecture §8.2). Every method is one transaction; operations re-check their
/// preconditions inside it and throw <see cref="SummaryRefusedException"/> without changing anything.
/// </summary>
public interface ISummaryStore
{
    Task<IReadOnlyList<SummaryEntry>> ListAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    Task<SummaryEntry?> ForConversationAsync(ConversationId conversation, CancellationToken cancellationToken);

    Task<SummaryDetail?> GetAsync(SummaryNodeId node, CancellationToken cancellationToken);

    /// <summary>
    /// The first <paramref name="maxCodePoints"/> characters (Unicode code points, so a pair is never split) of each
    /// listed version's body that still exists. By version, not node: what was read as current earlier stays consistent.
    /// </summary>
    Task<IReadOnlyDictionary<SummaryVersionId, string>> ExcerptsAsync(IReadOnlyCollection<SummaryVersionId> versions, int maxCodePoints, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a successful summary and completes its task together (MW-C06): the first version of a new node, or a
    /// candidate of the existing one. Null when the task is no longer running (stopped or interrupted meanwhile). A new
    /// node of a conversation started from a recommendation is linked to its basis summary when that still exists, once
    /// (requirements §10.3.5). <paramref name="branches"/> are the branches covered with the conversation (§10.10.6), empty
    /// for the conversation alone.
    /// </summary>
    Task<SummarySaved?> SaveGeneratedAsync(
        GenerationTaskId task, ConversationId conversation, GeneratedSummary summary, int toSeq, IReadOnlyList<SummaryCoveredBranch> branches, SummaryVersionId? baseline, string model, DateTimeOffset at, CancellationToken cancellationToken);

    Task AdoptAsync(SummaryNodeId node, SummaryVersionId candidate, DateTimeOffset at, CancellationToken cancellationToken);

    Task DiscardAsync(SummaryNodeId node, SummaryVersionId candidate, DateTimeOffset at, CancellationToken cancellationToken);

    Task SetCurrentAsync(SummaryNodeId node, SummaryVersionId version, DateTimeOffset at, CancellationToken cancellationToken);

    Task<VersionsDeleted> DeleteVersionsAsync(SummaryNodeId node, IReadOnlySet<SummaryVersionId> versions, DateTimeOffset at, CancellationToken cancellationToken);

    Task SaveDraftAsync(SummaryEditDraft draft, CancellationToken cancellationToken);

    Task DeleteDraftAsync(SummaryNodeId node, CancellationToken cancellationToken);

    /// <summary>Saves an edit of <paramref name="baseline"/> as the new current version, read; removes the draft. Null when nothing changed.</summary>
    Task<SummaryVersionId?> SaveEditAsync(SummaryNodeId node, SummaryVersionId baseline, string title, string body, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Sets or clears the read mark of a version; clearing keeps the reached progress.</summary>
    Task SetReadAsync(SummaryVersionId version, ReadSource? source, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Records reading progress and position; never lowers the maximum, never clears a read mark.</summary>
    Task RecordProgressAsync(SummaryVersionId version, double progress, string? locator, bool markRead, DateTimeOffset at, CancellationToken cancellationToken);

    Task RenameAsync(SummaryNodeId node, string displayName, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Applies automatic names to nodes whose state still matches; manual names are never changed. Returns the
    /// nodes that were renamed.
    /// </summary>
    Task<IReadOnlyList<SummaryNodeId>> ApplyNamesAsync(IReadOnlyList<(NamingExpectation Expected, string DisplayName)> names, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Resets the base title and (unless manual) the display name after the current version changed.</summary>
    Task UpdateBaseTitleAsync(SummaryNodeId node, SummaryVersionId current, string baseTitle, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The latest summary task of a conversation, to show progress or the last failure.</summary>
    Task<SummaryTaskStatus?> LatestTaskAsync(ConversationId conversation, CancellationToken cancellationToken);
}

public sealed record SummaryTaskStatus(GenerationTaskId Id, GenerationTaskState State, GenerationErrorKind? Error, string? Detail, DateTimeOffset CreatedAt);
