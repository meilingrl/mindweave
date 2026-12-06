using Mindweave.Core.Models;

namespace Mindweave.Application.Ai;

/// <summary>
/// What an embedding request returned (architecture §18.4): one vector per input, in the order of the inputs, and the input
/// tokens the service billed when it said. <paramref name="HttpStatus"/> and <paramref name="ProviderRequestId"/> are for the
/// request's record.
/// </summary>
public sealed record EmbeddingResult(IReadOnlyList<float[]> Vectors, int? PromptTokens, int HttpStatus, string? ProviderRequestId);

/// <summary>
/// Turns texts into vectors with an embedding model (requirements §10.11.3). Throws <see cref="ChatClientException"/> for
/// provider and transport failures, already redacted, as <see cref="IChatClient"/> does; a 429 carries its
/// <see cref="ChatClientException.RetryAfter"/>. A protocol without an embedding endpoint throws
/// <see cref="Core.Conversations.GenerationErrorKind.InvalidResponse"/> saying so.
/// </summary>
public interface IEmbeddingClient
{
    Task<EmbeddingResult> EmbedAsync(ModelSnapshot model, IReadOnlyList<string> inputs, string apiKey, CancellationToken cancellationToken);
}
