using Mindweave.Application.Ai;
using Mindweave.Core.Models;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// The one client above the adapters (architecture §7.5): a request goes to the adapter of its model's protocol, frozen with the
/// task. Listing and describing models are asked with the Chat Completions adapter, which knows the hosts that list models in
/// their own way.
/// </summary>
public sealed class ProtocolChatClient(ChatCompletionsClient chatCompletions, MessagesClient messages, ResponsesClient? responses = null) : IChatClient
{
    public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Model.Protocol switch
        {
            ChatProtocol.Messages => messages.StreamAsync(request, apiKey, cancellationToken),
            ChatProtocol.Responses when responses is not null => responses.StreamAsync(request, apiKey, cancellationToken),
            ChatProtocol.Responses => throw new ChatClientException(Core.Conversations.GenerationErrorKind.InvalidResponse, "This build has no Responses adapter."),
            _ => chatCompletions.StreamAsync(request, apiKey, cancellationToken),
        };
    }

    public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) =>
        chatCompletions.ListModelsAsync(baseUrl, apiKey, cancellationToken);

    public Task<ModelDetails?> DescribeModelAsync(string baseUrl, string apiKey, string model, CancellationToken cancellationToken) =>
        chatCompletions.DescribeModelAsync(baseUrl, apiKey, model, cancellationToken);
}
