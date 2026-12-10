using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.MeaningSearch;

/// <summary>How a search by meaning went.</summary>
public enum MeaningOutcome
{
    /// <summary>No model for search by meaning, or nothing in reach has a vector yet: keyword search alone, and nothing was sent.</summary>
    NotUsed,

    /// <summary>The words were embedded and compared; <see cref="MeaningResult.Hits"/> holds what came closest.</summary>
    Used,

    /// <summary>The embedding request for the words failed: keyword search alone, said with a line (requirements §10.11.3, item 9).</summary>
    Unavailable,
}

/// <summary>One piece found by meaning: its owner and part, its characters in the owner's text, and the cosine.</summary>
public sealed record MeaningHit(EmbeddedKind Kind, string Owner, int Part, int Start, int End, double Score);

/// <summary>The pieces found by meaning, best first, or why there are none.</summary>
public sealed record MeaningResult(MeaningOutcome Outcome, IReadOnlyList<MeaningHit> Hits, string? Problem = null)
{
    public static MeaningResult NotUsed { get; } = new(MeaningOutcome.NotUsed, []);

    /// <summary>
    /// The content the words were compared with (<see cref="ContentOf"/>). Compared content that is not among
    /// <see cref="Hits"/> was further in meaning than the last of them; content not compared (not indexed yet, or set aside)
    /// may be as close as any.
    /// </summary>
    public IReadOnlySet<(EmbeddedKind Kind, string Owner, int Part)> Compared { get; init; } = new HashSet<(EmbeddedKind, string, int)>();

    /// <summary>Whether this content was compared with the words; the part counts for an attachment's chunk only.</summary>
    public bool WasCompared(EmbeddedKind kind, string owner, int part = 0) => Compared.Contains(ContentOf(kind, owner, part));

    /// <summary>One content: an attachment's chunk by its ordinal, a summary version or a message by its owner alone.</summary>
    public static (EmbeddedKind Kind, string Owner, int Part) ContentOf(EmbeddedKind kind, string owner, int part) =>
        (kind, owner, kind == EmbeddedKind.Chunk ? part : 0);
}

/// <summary>Timings of a search's embedding request; tests shorten them.</summary>
public sealed class MeaningSearchOptions
{
    /// <summary>
    /// How long the words may take to embed. Shorter than a tool's own limit, so that keyword results still arrive when the
    /// embedding service is slow.
    /// </summary>
    public TimeSpan QueryTimeout { get; init; } = TimeSpan.FromSeconds(6);
}

/// <summary>
/// Search by meaning inside one workspace (requirements §10.11.3, items 5 and 7; architecture §18.4): the words are embedded
/// with one request to the model for search by meaning, recorded for the workspace, and compared in memory with the stored
/// vectors in reach. Keyword search is the caller's; the two rankings are merged by rank (<see cref="RankFusion"/>). A
/// vector that does not fit the model or is damaged is deleted, so its content is indexed again.
/// </summary>
public sealed partial class MeaningSearchService(
    IEmbeddingStore store,
    ModelSettingsService models,
    EmbeddingRequests requests,
    MeaningSearchOptions options,
    ILogger<MeaningSearchService> logger,
    MeaningIndex index)
{
    /// <summary>The parts of the workspace's current summaries closest to <paramref name="query"/> (owner: the summary version).</summary>
    public Task<MeaningResult> SummariesAsync(WorkspaceId workspace, string query, int limit, CancellationToken cancellationToken) =>
        SearchAsync(workspace, query, limit, (model, stop) => store.SummaryVectorsAsync(workspace, model, stop), cancellationToken);

    /// <summary>The chunks of these resources closest to <paramref name="query"/> (owner: the resource; part: the chunk's ordinal).</summary>
    public Task<MeaningResult> ChunksAsync(WorkspaceId workspace, IReadOnlyCollection<ResourceId> resources, string query, int limit, CancellationToken cancellationToken) =>
        SearchAsync(workspace, query, limit, (model, stop) => store.ChunkVectorsAsync(resources, model, stop), cancellationToken);

    /// <summary>
    /// Everything of the workspace closest to <paramref name="query"/>: parts of its current summaries, of its questions and
    /// answers (owner: the message), and its attachments' chunks (the user's search, requirements §10.11.3, item 6).
    /// </summary>
    public Task<MeaningResult> PassagesAsync(WorkspaceId workspace, string query, int limit, CancellationToken cancellationToken) =>
        SearchAsync(workspace, query, limit, (model, stop) => store.WorkspaceVectorsAsync(workspace, model, stop), cancellationToken);

    /// <summary>
    /// The questions and answers of the workspace closest to <paramref name="query"/> (owner: the message; part: its part),
    /// leaving out <paramref name="excluded"/>: what the model already has in its context (requirements §10.11.3, item 7).
    /// </summary>
    public Task<MeaningResult> MessagesAsync(WorkspaceId workspace, string query, int limit, IReadOnlySet<string> excluded, CancellationToken cancellationToken) =>
        SearchAsync(
            workspace,
            query,
            limit,
            async (model, stop) => [.. (await store.WorkspaceVectorsAsync(workspace, model, stop).ConfigureAwait(false)).Where(e => e.Kind == EmbeddedKind.Message && !excluded.Contains(e.Owner))],
            cancellationToken);

    private async Task<MeaningResult> SearchAsync(
        WorkspaceId workspace, string query, int limit, Func<string, CancellationToken, Task<IReadOnlyList<StoredEmbedding>>> load, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || await models.GetEmbeddingAsync(cancellationToken).ConfigureAwait(false) is null)
        {
            return MeaningResult.NotUsed;
        }

        if (await models.GetSnapshotAsync(ModelRole.Embedding, cancellationToken).ConfigureAwait(false) is not { } model)
        {
            // Chosen, but its connection's key was removed.
            return new MeaningResult(MeaningOutcome.Unavailable, [], "The API key of the embedding model's connection is missing.");
        }

        // Nothing in reach has a vector yet: the words are not sent, and keywords find what there is.
        var stored = await load(EmbeddingRequests.IdentityOf(model), cancellationToken).ConfigureAwait(false);
        if (stored.Count == 0)
        {
            return MeaningResult.NotUsed;
        }

        float[] vector;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.QueryTimeout);
            try
            {
                vector = (await requests.EmbedAsync(model, workspace, [query.Trim()], timeout.Token).ConfigureAwait(false))[0];
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ChatClientException(Core.Conversations.GenerationErrorKind.Timeout, "The embedding service did not answer in time.");
            }
        }
        catch (ChatClientException ex)
        {
            LogUnavailable(logger, ex.Kind);
            return new MeaningResult(MeaningOutcome.Unavailable, [], ex.Message);
        }

        var hits = new List<MeaningHit>();
        var unfit = new HashSet<(EmbeddedKind, string)>();
        foreach (var piece in stored)
        {
            if (Vectors.Decode(piece.Vector, vector.Length) is { } other)
            {
                hits.Add(new MeaningHit(piece.Kind, piece.Owner, piece.Part, piece.Start, piece.End, Vectors.Dot(vector, other)));
            }
            else
            {
                unfit.Add((piece.Kind, piece.Owner));
            }
        }

        if (unfit.Count > 0)
        {
            LogUnfit(logger, unfit.Count);
            await store.DeleteAsync(unfit, cancellationToken).ConfigureAwait(false);
            index.Notice();
        }

        var compared = hits.Where(h => !unfit.Contains((h.Kind, h.Owner))).ToList();
        return new MeaningResult(MeaningOutcome.Used, [.. compared.OrderByDescending(h => h.Score).Take(limit)])
        {
            Compared = compared.Select(h => MeaningResult.ContentOf(h.Kind, h.Owner, h.Part)).ToHashSet(),
        };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Search by meaning was not available for a search ({Error}); keyword results only")]
    private static partial void LogUnavailable(ILogger logger, Core.Conversations.GenerationErrorKind error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} stored vectors did not fit the embedding model; their content is indexed again")]
    private static partial void LogUnfit(ILogger logger, int count);
}
