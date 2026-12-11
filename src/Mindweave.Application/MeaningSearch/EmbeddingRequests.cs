using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Diagnostics;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.MeaningSearch;

/// <summary>
/// Sends one embedding request and records it (requirements §10.11.3, item 8; architecture §18.4): an <c>ai_request</c> row
/// counted for the workspace with the kind <see cref="RequestAttribution.Embedding"/>, so it appears in the diagnostics and
/// the statistics like other AI requests. Vectors come back normalized.
/// </summary>
public sealed class EmbeddingRequests(IEmbeddingClient client, GenerationRequests requests, IClock clock)
{
    /// <summary>The identity of a model's vectors: two models, or one model at two services, make vectors that cannot be compared.</summary>
    public static string IdentityOf(ModelSnapshot model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return $"{model.BaseUrl} {model.Model}";
    }

    /// <summary>
    /// One vector per text, normalized. Throws <see cref="ChatClientException"/> when the key cannot be read, the service fails,
    /// or a vector cannot be used; the failure is recorded first. A cancelled request is recorded as stopped.
    /// </summary>
    public async Task<float[][]> EmbedAsync(ModelSnapshot model, WorkspaceId workspace, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        var key = await ReadKeyAsync(model, cancellationToken).ConfigureAwait(false);
        return await EmbedAsync(model, workspace, texts, key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The key of <paramref name="model"/>. It may wait on the key store, as a keychain prompt waits for the user, for up to
    /// the store's time limit. Throws <see cref="ChatClientException"/> when the key cannot be read.
    /// </summary>
    public async Task<string> ReadKeyAsync(ModelSnapshot model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        var key = await requests.ReadKeyAsync(model, cancellationToken).ConfigureAwait(false);
        return key.Error is { } keyError ? throw new ChatClientException(keyError, key.Detail ?? keyError.ToString()) : key.Secret!;
    }

    /// <summary>As <see cref="EmbedAsync(ModelSnapshot, WorkspaceId, IReadOnlyList{string}, CancellationToken)"/>, with the key read by <see cref="ReadKeyAsync"/>.</summary>
    public async Task<float[][]> EmbedAsync(ModelSnapshot model, WorkspaceId workspace, IReadOnlyList<string> texts, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(key);
        var started = clock.UtcNow;
        var estimate = texts.Sum(Core.Context.TokenEstimator.Estimate);
        EmbeddingResult result;
        try
        {
            result = await client.EmbedAsync(model, texts, key, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await requests.RecordAsync(Record(AiRequestOutcome.Stopped, null, null, null, null, null)).ConfigureAwait(false);
            throw;
        }
        catch (ChatClientException ex)
        {
            await requests.RecordAsync(Record(AiRequestOutcome.Failed, ex.HttpStatus, ex.ProviderRequestId, ex.Kind, ex.Message, null)).ConfigureAwait(false);
            throw;
        }

        var vectors = result.Vectors.Select(Vectors.Normalized).ToArray();
        if (vectors.Length != texts.Count || vectors.Any(v => v is null))
        {
            var invalid = new ChatClientException(
                GenerationErrorKind.InvalidResponse, "The service returned a vector that cannot be compared (all zero or not numbers).", httpStatus: result.HttpStatus)
            {
                ProviderRequestId = result.ProviderRequestId,
            };
            await requests.RecordAsync(Record(AiRequestOutcome.Failed, invalid.HttpStatus, invalid.ProviderRequestId, invalid.Kind, invalid.Message, result.PromptTokens)).ConfigureAwait(false);
            throw invalid;
        }

        await requests.RecordAsync(Record(AiRequestOutcome.Completed, result.HttpStatus, result.ProviderRequestId, null, null, result.PromptTokens)).ConfigureAwait(false);
        return vectors!;

        AiRequestRecord Record(AiRequestOutcome outcome, int? status, string? providerId, GenerationErrorKind? error, string? detail, int? tokens)
        {
            var finished = clock.UtcNow;
            return new AiRequestRecord(
                Guid.CreateVersion7(),
                null,
                started,
                finished,
                status is null ? null : finished - started,
                null,
                outcome,
                status,
                providerId,
                error,
                detail is null ? null : Redaction.Scrub(detail),
                OutputCharacters: 0,
                PromptTokens: tokens,
                CompletionTokens: null,
                EstimatedTokens: estimate,
                Attribution: new RequestAttribution(workspace, RequestAttribution.Embedding),
                Model: model.Model,
                BaseUrl: model.BaseUrl);
        }
    }
}
