using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// The OpenAI-compatible embeddings endpoint (<c>POST {base}/embeddings</c>), which OpenAI, most compatible services and a
/// local server such as Ollama speak (requirements §10.11.3; architecture §18.4). A connection that speaks Chat Completions or
/// Responses is asked there; the Messages protocol has no embeddings, so a model on such a connection is refused with the
/// reason. The HttpClient must not follow redirects, as for chat.
/// </summary>
public sealed class EmbeddingsClient(HttpClient http, ChatClientOptions options) : IEmbeddingClient
{
    /// <summary>The largest response read: a batch of vectors is far smaller.</summary>
    private const int MaxBodyBytes = 32 * 1024 * 1024;

    public async Task<EmbeddingResult> EmbedAsync(ModelSnapshot model, IReadOnlyList<string> inputs, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(apiKey);
        try
        {
            return await EmbedCoreAsync(model, inputs, apiKey, cancellationToken).ConfigureAwait(false);
        }
        catch (ChatClientException ex)
        {
            throw ChatCompletionsClient.Redacted(ex, apiKey);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ChatCompletionsClient.Unexpected(ex, apiKey);
        }
    }

    private async Task<EmbeddingResult> EmbedCoreAsync(ModelSnapshot model, IReadOnlyList<string> inputs, string apiKey, CancellationToken cancellationToken)
    {
        if (model.Protocol == ChatProtocol.Messages)
        {
            throw new ChatClientException(
                GenerationErrorKind.InvalidResponse,
                "The Messages protocol has no embeddings. Choose an embedding model on a connection that speaks Chat Completions or Responses.");
        }

        if (inputs.Count == 0)
        {
            return new EmbeddingResult([], null, 200, null);
        }

        var body = new JsonObject
        {
            ["model"] = model.Model,
            ["input"] = new JsonArray([.. inputs.Select(i => (JsonNode)JsonValue.Create(i))]),
            ["encoding_format"] = "float",
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{model.BaseUrl.TrimEnd('/')}/embeddings"))
        {
            Content = JsonContent.Create(body),
        };
        if (apiKey.Length > 0)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.FirstByteTimeout);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatClientException(GenerationErrorKind.Timeout, "The service did not answer in time.");
        }
        catch (HttpRequestException ex)
        {
            throw new ChatClientException(GenerationErrorKind.Network, ChatCompletionsClient.Unreachable(model.BaseUrl, ex), ex);
        }

        using (response)
        {
            string text;
            bool cut;
            try
            {
                await ChatCompletionsClient.ThrowIfFailedAsync(response, timeout.Token).ConfigureAwait(false);
                (text, cut) = await ChatCompletionsClient.ReadAtMostAsync(response.Content, MaxBodyBytes, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ChatClientException(GenerationErrorKind.Timeout, "The service did not finish answering in time.");
            }

            var status = (int)response.StatusCode;
            var id = ChatCompletionsClient.ProviderRequestId(response);
            if (cut)
            {
                throw Invalid("The response is larger than any batch of vectors.", status, id);
            }

            return Parse(text, inputs.Count, status, id);
        }
    }

    /// <summary>
    /// Reads <c>{"data": [{"index": i, "embedding": [...]}], "usage": {"prompt_tokens": n}}</c>: one vector per input, by
    /// index, all of one length and finite. Anything else is an invalid response, never a partial result.
    /// </summary>
    internal static EmbeddingResult Parse(string text, int expected, int status, string? id)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            throw Invalid("The response is not JSON.", status, id);
        }

        if (root is not JsonObject body || body["data"] is not JsonArray data)
        {
            throw Invalid("The response has no list of vectors.", status, id);
        }

        if (data.Count != expected)
        {
            throw Invalid($"The service returned {data.Count} vectors for {expected} texts.", status, id);
        }

        var vectors = new float[expected][];
        for (var i = 0; i < data.Count; i++)
        {
            if (data[i] is not JsonObject item || item["embedding"] is not JsonArray values || values.Count == 0)
            {
                throw Invalid("A vector is missing.", status, id);
            }

            var index = item["index"] is JsonValue at && at.TryGetValue<int>(out var n) ? n : i;
            if (index < 0 || index >= expected || vectors[index] is not null)
            {
                throw Invalid("The vectors' order cannot be read.", status, id);
            }

            var vector = new float[values.Count];
            for (var j = 0; j < values.Count; j++)
            {
                if (values[j] is not JsonValue value || !value.TryGetValue<double>(out var d) || !double.IsFinite(d))
                {
                    throw Invalid("A vector holds something other than numbers.", status, id);
                }

                vector[j] = (float)d;
            }

            vectors[index] = vector;
        }

        if (vectors.Any(v => v.Length != vectors[0].Length))
        {
            throw Invalid("The vectors differ in length.", status, id);
        }

        int? tokens = body["usage"] is JsonObject usage && usage["prompt_tokens"] is JsonValue p && p.TryGetValue<int>(out var t) ? t : null;
        return new EmbeddingResult(vectors, tokens, status, id);
    }

    private static ChatClientException Invalid(string detail, int status, string? id) =>
        new(GenerationErrorKind.InvalidResponse, detail, httpStatus: status) { ProviderRequestId = id };
}
