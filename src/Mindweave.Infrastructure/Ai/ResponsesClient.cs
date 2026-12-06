using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// The adapter for the Responses protocol (requirements §10.11.2, item 6; architecture §7.5): streaming text, tool calls,
/// images, reasoning and token counts, as the other adapters give them. Written against the HTTP interface like them, sharing
/// their reader, time limits and error handling.
/// <list type="bullet">
/// <item>Stateless: every request carries the whole conversation, with <c>store: false</c> and no
/// <c>previous_response_id</c>; no tool runs on the provider's side. Mindweave keeps the conversation itself.</item>
/// <item>Leading system turns become <c>instructions</c>; a later one is a developer message. Turns become input items: user
/// and assistant messages, <c>function_call</c> and <c>function_call_output</c>.</item>
/// <item>Reasoning: a model that declares reasoning output is asked for a reasoning summary, which streams as reasoning (as
/// does reasoning text from a server that sends it). Reasoning items that come with encrypted content travel with the tool
/// calls (<see cref="ChatStreamEvent.ToolCalls.ReasoningState"/>) and go back unchanged in the same run only; with nothing
/// stored on the provider, an item without that content cannot be referred to and is left out.</item>
/// <item>Usage: the input count includes the cached part, which is reported as read from the cache; the protocol reports no
/// cache writes.</item>
/// </list>
/// </summary>
public sealed class ResponsesClient(HttpClient http, ChatClientOptions options) : IChatClient
{
    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var events = StreamCoreAsync(request, apiKey, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            ChatStreamEvent item;
            try
            {
                if (!await events.MoveNextAsync().ConfigureAwait(false))
                {
                    yield break;
                }

                item = events.Current;
            }
            catch (ChatClientException ex)
            {
                throw ChatCompletionsClient.Redacted(ex, apiKey);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw ChatCompletionsClient.Unexpected(ex, apiKey);
            }

            yield return item;
        }
    }

    /// <summary>The service's model list, as for Chat Completions (the same <c>/models</c>).</summary>
    public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) =>
        new ChatCompletionsClient(http, options).ListModelsAsync(baseUrl, apiKey, cancellationToken);

    private async IAsyncEnumerable<ChatStreamEvent> StreamCoreAsync(ChatRequest request, string apiKey, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var response = await SendAsync(request, apiKey, cancellationToken).ConfigureAwait(false);
        yield return new ChatStreamEvent.ResponseStarted((int)response.StatusCode, ChatCompletionsClient.ProviderRequestId(response));

        var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new SseReader(source);
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        reader.LineRead = () => idle.CancelAfter(options.IdleTimeout);

        // Calls and reasoning items by their item ID (or, for a server that sends none, by their place in the output).
        var calls = new Dictionary<string, Call>(StringComparer.Ordinal);
        var order = new List<string>();
        var reasoningItems = new List<JsonObject>();
        var reasoning = new StringBuilder();
        var completed = false;
        while (true)
        {
            idle.CancelAfter(options.IdleTimeout);
            var data = await ChatCompletionsClient.ReadAsync(reader, completed, idle.Token, cancellationToken).ConfigureAwait(false);
            if (data is null || data == "[DONE]")
            {
                yield break;
            }

            if (JsonNode.Parse(data) is not JsonObject item)
            {
                continue;
            }

            switch (Str(item["type"]))
            {
                case "response.output_text.delta" when Str(item["delta"]) is { Length: > 0 } text:
                    yield return new ChatStreamEvent.TextDelta(text);
                    break;
                case "response.reasoning_summary_text.delta" or "response.reasoning_text.delta" when Str(item["delta"]) is { Length: > 0 } thought:
                    reasoning.Append(thought);
                    yield return new ChatStreamEvent.ReasoningDelta(thought);
                    break;
                case "response.output_item.added" when item["item"] is JsonObject added && Str(added["type"]) == "function_call":
                    Track(calls, order, KeyOf(added, item)).Start(added);
                    break;
                case "response.function_call_arguments.delta" when Str(item["delta"]) is { } part:
                    Track(calls, order, KeyOf(null, item)).Arguments.Append(part);
                    break;
                case "response.output_item.done" when item["item"] is JsonObject done:
                    if (Str(done["type"]) == "function_call")
                    {
                        Track(calls, order, KeyOf(done, item)).Finish(done);
                    }
                    else if (Str(done["type"]) == "reasoning" && done["encrypted_content"] is not null)
                    {
                        reasoningItems.Add((JsonObject)done.DeepClone());
                    }

                    break;
                case "response.completed" or "response.incomplete" when !completed:
                    completed = true;
                    var whole = item["response"] as JsonObject;
                    var cut = Str(item["type"]) == "response.incomplete" || Str(whole?["status"]) == "incomplete";
                    var reason = Str(whole?["incomplete_details"]?["reason"]);
                    if (calls.Count > 0 && !cut)
                    {
                        yield return new ChatStreamEvent.ToolCalls(
                            [.. order.Select(k => calls[k].Build())],
                            reasoning.Length == 0 ? null : reasoning.ToString())
                        {
                            ReasoningState = reasoningItems.Count == 0 ? null : new JsonArray([.. reasoningItems]).ToJsonString(),
                        };
                    }

                    yield return new ChatStreamEvent.Completed(Truncated: cut, Filtered: reason == "content_filter", CallCutOff: cut && calls.Count > 0);
                    if (whole?["usage"] is JsonObject usage)
                    {
                        yield return new ChatStreamEvent.Usage(Int(usage["input_tokens"]), Int(usage["output_tokens"]), Int(usage["input_tokens_details"]?["cached_tokens"]));
                    }

                    break;
                case "response.failed" or "error":
                    var error = (item["response"]?["error"] ?? item["error"] ?? item) as JsonObject;
                    var code = Str(error?["code"]) ?? Str(error?["type"]);
                    throw new ChatClientException(
                        code switch
                        {
                            "rate_limit_exceeded" or "insufficient_quota" => GenerationErrorKind.QuotaOrRateLimited,
                            "server_error" or "server_is_overloaded" => GenerationErrorKind.ServerError,
                            "context_length_exceeded" => GenerationErrorKind.ContextTooLong,
                            _ when ChatCompletionsClient.IsModelNotFound(code) => GenerationErrorKind.ModelNotFound,
                            _ => GenerationErrorKind.InvalidResponse,
                        },
                        $"Stream error: {Str(error?["message"]) ?? data}");
            }
        }
    }

    private async Task<HttpResponseMessage> SendAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{request.Model.BaseUrl.TrimEnd('/')}/responses"))
        {
            Content = JsonContent.Create(Body(request)),
        };
        if (apiKey.Length > 0)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var firstByte = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        firstByte.CancelAfter(options.FirstByteTimeout);
        HttpResponseMessage? response = null;
        try
        {
            response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, firstByte.Token).ConfigureAwait(false);
            await ChatCompletionsClient.ThrowIfFailedAsync(response, firstByte.Token).ConfigureAwait(false);
            return response;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();
            throw new ChatClientException(GenerationErrorKind.Timeout, "The service did not start answering in time.");
        }
        catch (HttpRequestException ex)
        {
            response?.Dispose();
            throw new ChatClientException(GenerationErrorKind.Network, ChatCompletionsClient.Unreachable(request.Model.BaseUrl, ex), ex);
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    /// <summary>The request body (internal for tests).</summary>
    internal static JsonObject Body(ChatRequest request)
    {
        var instructions = new StringBuilder();
        var input = new JsonArray();
        var leading = true;
        foreach (var turn in request.Turns)
        {
            switch (turn.Role)
            {
                case ChatRole.System when leading:
                    instructions.Append(instructions.Length > 0 ? "\n\n" : string.Empty).Append(turn.Content);
                    continue;
                case ChatRole.System:
                    input.Add(new JsonObject { ["role"] = "developer", ["content"] = turn.Content });
                    break;
                case ChatRole.User:
                    input.Add(new JsonObject { ["role"] = "user", ["content"] = UserContent(turn) });
                    break;
                case ChatRole.Assistant:
                    if (turn.ToolCalls is { Count: > 0 } && turn.ReasoningState is { } state && JsonNode.Parse(state) is JsonArray thinking)
                    {
                        // The reasoning that led to the calls, unchanged, before them.
                        foreach (var reasoningItem in thinking.ToList())
                        {
                            thinking.Remove(reasoningItem);
                            input.Add(reasoningItem);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(turn.Content))
                    {
                        input.Add(new JsonObject { ["role"] = "assistant", ["content"] = turn.Content });
                    }

                    foreach (var call in turn.ToolCalls ?? [])
                    {
                        input.Add(new JsonObject
                        {
                            ["type"] = "function_call",
                            ["call_id"] = call.Id,
                            ["name"] = call.Name,
                            ["arguments"] = call.ArgumentsValid ? call.Arguments : "{}",
                        });
                    }

                    break;
                case ChatRole.Tool:
                    input.Add(new JsonObject { ["type"] = "function_call_output", ["call_id"] = turn.ToolCallId, ["output"] = turn.Content });
                    break;
            }

            leading = false;
        }

        var body = new JsonObject
        {
            ["model"] = request.Model.Model,
            ["input"] = input,
            ["stream"] = true,

            // Nothing is kept on the provider's side (architecture §7.5); each request carries the whole conversation.
            ["store"] = false,
        };
        if (instructions.Length > 0)
        {
            body["instructions"] = instructions.ToString();
        }

        if (request.Model.MaxOutputTokens is { } limit)
        {
            body["max_output_tokens"] = limit;
        }

        if (request.Model.Capabilities.Has(ModelCapability.ReasoningOutput))
        {
            // A readable summary of the reasoning, shown while the answer is written; with nothing stored, the reasoning
            // itself comes back encrypted so a run can hand it back with its calls.
            body["reasoning"] = new JsonObject { ["summary"] = "auto" };
            body["include"] = new JsonArray("reasoning.encrypted_content");
        }

        if (request.HasTools && request.Model.Capabilities.Has(ModelCapability.ToolCalls))
        {
            body["tools"] = new JsonArray([.. request.Tools!.Select(t => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["parameters"] = ChatCompletionsClient.SchemaOf(t),
            })]);
            body["tool_choice"] = "auto";
        }

        return body;
    }

    /// <summary>A user turn's content: its text alone, or its text and images as parts (images as data URLs).</summary>
    private static JsonNode UserContent(ChatTurn turn)
    {
        if (!turn.HasImages)
        {
            return JsonValue.Create(turn.Content);
        }

        var parts = new JsonArray { new JsonObject { ["type"] = "input_text", ["text"] = turn.Content } };
        foreach (var image in turn.Images!)
        {
            parts.Add(new JsonObject { ["type"] = "input_image", ["image_url"] = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Data)}" });
        }

        return parts;
    }

    private static string KeyOf(JsonObject? item, JsonObject envelope) =>
        Str(item?["id"]) ?? Str(envelope["item_id"]) ?? $"#{Int(envelope["output_index"]) ?? 0}";

    private static Call Track(Dictionary<string, Call> calls, List<string> order, string key)
    {
        if (!calls.TryGetValue(key, out var call))
        {
            calls[key] = call = new Call();
            order.Add(key);
        }

        return call;
    }

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int? Int(JsonNode? node) => node is JsonValue v && v.TryGetValue<int>(out var n) ? n : null;

    /// <summary>One function call as it streams: its call ID and name from the item, its arguments from the deltas or the done item.</summary>
    private sealed class Call
    {
        private string? _callId;
        private string? _name;
        private string? _final;

        public StringBuilder Arguments { get; } = new();

        public void Start(JsonObject item)
        {
            _callId ??= Str(item["call_id"]);
            _name ??= Str(item["name"]);
        }

        public void Finish(JsonObject item)
        {
            Start(item);
            _final = Str(item["arguments"]);
        }

        public ChatToolCall Build()
        {
            var arguments = _final ?? (Arguments.Length == 0 ? "{}" : Arguments.ToString());
            return new ChatToolCall(_callId ?? $"call_{Guid.NewGuid():N}", _name ?? string.Empty, arguments, IsObject(arguments));
        }

        private static bool IsObject(string arguments)
        {
            try
            {
                return JsonNode.Parse(arguments.Length == 0 ? "{}" : arguments) is JsonObject;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
