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
/// The adapter for the Messages protocol (requirements §10.11.2, item 6; architecture §7.5): streaming text, tool calls,
/// images, reasoning and token counts, as the Chat Completions adapter gives them. Written against the protocol's HTTP
/// interface like that adapter, sharing its reader, time limits and error handling; nothing above it knows the protocol.
/// <list type="bullet">
/// <item>The service address is the base before <c>/messages</c> (<c>https://api.anthropic.com/v1</c>); the key goes in
/// <c>x-api-key</c>.</item>
/// <item>Leading system turns become <c>system</c>; a later one joins the user turn after it as text, before the question. Turns of one role in a
/// row are joined, and every tool result goes back in one user turn, before any text of that turn.</item>
/// <item>Reasoning: a model that declares reasoning output is asked to think adaptively with a readable summary, which is
/// streamed as reasoning. The thinking blocks of a reply that asked for tools, with their signatures, travel with the calls
/// (<see cref="ChatStreamEvent.ToolCalls.ReasoningState"/>) and are sent back unchanged with them, only to the same model in
/// the same run; never stored.</item>
/// <item>Usage: the protocol counts cached input apart; the whole input is their sum (<see cref="ChatStreamEvent.Usage"/>).</item>
/// </list>
/// </summary>
public sealed class MessagesClient(HttpClient http, ChatClientOptions options) : IChatClient
{
    /// <summary>The protocol version asked for.</summary>
    internal const string Version = ChatCompletionsClient.AnthropicVersion;

    /// <summary>The output limit sent when a request names none (the protocol requires one).</summary>
    internal const int DefaultOutputTokens = 32_000;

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

    /// <summary>The service's model list, as for Chat Completions on the same host.</summary>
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

        var blocks = new Dictionary<int, Block>();
        int? input = null, cacheRead = null, cacheWrite = null, output = null;
        string? stop = null;
        var completed = false;
        while (true)
        {
            idle.CancelAfter(options.IdleTimeout);
            var data = await ChatCompletionsClient.ReadAsync(reader, completed, idle.Token, cancellationToken).ConfigureAwait(false);
            if (data is null)
            {
                yield break;
            }

            if (JsonNode.Parse(data) is not JsonObject item)
            {
                continue;
            }

            switch (item["type"]?.GetValue<string>())
            {
                case "message_start":
                    if (item["message"]?["usage"] is JsonObject started)
                    {
                        (input, cacheRead, cacheWrite, output) = (Int(started["input_tokens"]), Int(started["cache_read_input_tokens"]), Int(started["cache_creation_input_tokens"]), Int(started["output_tokens"]));
                    }

                    break;
                case "content_block_start" when item["content_block"] is JsonObject start && Int(item["index"]) is { } at:
                    blocks[at] = new Block(start);
                    if (start["type"]?.GetValue<string>() == "text" && start["text"]?.GetValue<string>() is { Length: > 0 } first)
                    {
                        yield return new ChatStreamEvent.TextDelta(first);
                    }

                    break;
                case "content_block_delta" when item["delta"] is JsonObject delta && Int(item["index"]) is { } at && blocks.TryGetValue(at, out var block):
                    switch (delta["type"]?.GetValue<string>())
                    {
                        case "text_delta" when delta["text"]?.GetValue<string>() is { Length: > 0 } text:
                            yield return new ChatStreamEvent.TextDelta(text);
                            break;
                        case "thinking_delta" when delta["thinking"]?.GetValue<string>() is { Length: > 0 } thought:
                            block.Text.Append(thought);
                            yield return new ChatStreamEvent.ReasoningDelta(thought);
                            break;
                        case "signature_delta" when delta["signature"]?.GetValue<string>() is { } signature:
                            block.Signature.Append(signature);
                            break;
                        case "input_json_delta" when delta["partial_json"]?.GetValue<string>() is { } part:
                            block.Text.Append(part);
                            break;
                    }

                    break;
                case "message_delta":
                    stop = item["delta"]?["stop_reason"]?.GetValue<string>() ?? stop;
                    if (item["usage"] is JsonObject ended)
                    {
                        output = Int(ended["output_tokens"]) ?? output;
                        input = Int(ended["input_tokens"]) ?? input;
                        cacheRead = Int(ended["cache_read_input_tokens"]) ?? cacheRead;
                        cacheWrite = Int(ended["cache_creation_input_tokens"]) ?? cacheWrite;
                    }

                    break;
                case "message_stop" when !completed:
                    completed = true;
                    foreach (var finish in Finish(stop, blocks))
                    {
                        yield return finish;
                    }

                    if (input is not null || output is not null)
                    {
                        // The protocol counts cached input apart; the whole input is the sum (requirements §10.11.4).
                        yield return new ChatStreamEvent.Usage(input is null ? null : input + (cacheRead ?? 0) + (cacheWrite ?? 0), output, cacheRead, cacheWrite);
                    }

                    break;
                case "error":
                    var error = item["error"] as JsonObject;
                    var message = error?["message"]?.GetValue<string>() ?? data;
                    throw new ChatClientException(
                        error?["type"]?.GetValue<string>() switch
                        {
                            "overloaded_error" or "api_error" => GenerationErrorKind.ServerError,
                            "rate_limit_error" => GenerationErrorKind.QuotaOrRateLimited,
                            "authentication_error" or "permission_error" => GenerationErrorKind.Unauthorized,
                            _ => GenerationErrorKind.InvalidResponse,
                        },
                        $"Stream error: {message}");
            }
        }
    }

    /// <summary>
    /// The events of a finish: the tool calls asked for, with the thinking that came with them, then the completion. A reply
    /// cut at its limit, or refused by the service's safeguards, is cut off; calls in it are not handed on, and the completion
    /// says one had started.
    /// </summary>
    private static IEnumerable<ChatStreamEvent> Finish(string? stop, Dictionary<int, Block> blocks)
    {
        var cut = stop is "max_tokens" or "model_context_window_exceeded" or "refusal" or "pause_turn";
        var ordered = blocks.OrderBy(b => b.Key).Select(b => b.Value).ToList();
        var calls = ordered.Where(b => b.Type == "tool_use").ToList();
        if (calls.Count > 0 && !cut)
        {
            var thinking = new JsonArray([.. ordered.Where(b => b.Type is "thinking" or "redacted_thinking").Select(b => (JsonNode)b.Replayed())]);
            var reasoning = string.Concat(ordered.Where(b => b.Type == "thinking").Select(b => b.Text.ToString()));
            yield return new ChatStreamEvent.ToolCalls(
                [.. calls.Select(c => new ChatToolCall(c.Id ?? $"call_{Guid.NewGuid():N}", c.Name ?? string.Empty, c.Arguments, IsObject(c.Arguments)))],
                reasoning.Length == 0 ? null : reasoning)
            {
                ReasoningState = thinking.Count == 0 ? null : thinking.ToJsonString(),
            };
        }

        yield return new ChatStreamEvent.Completed(Truncated: cut, Filtered: stop == "refusal", CallCutOff: cut && calls.Count > 0);
    }

    private async Task<HttpResponseMessage> SendAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{request.Model.BaseUrl.TrimEnd('/')}/messages"))
        {
            Content = JsonContent.Create(Body(request)),
        };
        if (apiKey.Length > 0)
        {
            message.Headers.Add("x-api-key", apiKey);
        }

        message.Headers.Add("anthropic-version", Version);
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
        var system = new StringBuilder();
        var messages = new JsonArray();
        var leading = true;
        var leadingSystem = -1;
        string? pendingSystem = null;
        for (var index = 0; index < request.Turns.Count; index++)
        {
            var turn = request.Turns[index];
            if (turn.Role == ChatRole.System)
            {
                if (leading)
                {
                    system.Append(system.Length > 0 ? "\n\n" : string.Empty).Append(turn.Content);
                    leadingSystem = index;
                }
                else
                {
                    pendingSystem = pendingSystem is null ? turn.Content : pendingSystem + "\n\n" + turn.Content;
                }

                continue;
            }

            leading = false;
            var role = turn.Role == ChatRole.Assistant ? "assistant" : "user";
            var content = Content(turn);
            if (pendingSystem is not null && turn.Role == ChatRole.User)
            {
                // Before the question, where it stood (low finding ai-client-8): after it, a parent's summary read as
                // the last thing asked.
                content.Insert(0, Text(pendingSystem));
                pendingSystem = null;
            }

            if (content.Count == 0)
            {
                continue;
            }

            // Which turn each block came from, for the cache points (removed before sending).
            foreach (var block in content)
            {
                block![TurnTag] = index;
            }

            if (messages.Count > 0 && messages[^1]!["role"]!.GetValue<string>() == role)
            {
                // Turns of one role in a row are one message; tool results lead it, before any text (the protocol asks so).
                var joined = ((JsonArray)messages[^1]!["content"]!).Select(b => b!.DeepClone()).Concat(content.Select(b => b!.DeepClone())).ToList();
                messages[^1]!["content"] = new JsonArray([.. joined.Where(IsResult), .. joined.Where(b => !IsResult(b))]);
                continue;
            }

            messages.Add(new JsonObject { ["role"] = role, ["content"] = new JsonArray([.. content]) });
        }

        if (pendingSystem is not null)
        {
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = new JsonArray(Text(pendingSystem)) });
        }

        var body = new JsonObject
        {
            ["model"] = request.Model.Model,
            ["max_tokens"] = request.Model.MaxOutputTokens ?? DefaultOutputTokens,
            ["stream"] = true,
            ["messages"] = messages,
        };
        if (system.Length > 0)
        {
            body["system"] = system.ToString();
        }

        MarkCachePoints(request, body, messages, leadingSystem);

        if (request.Model.Capabilities.Has(ModelCapability.ReasoningOutput))
        {
            // Reasoning shown while the answer is written: adaptive thinking with a readable summary.
            body["thinking"] = new JsonObject { ["type"] = "adaptive", ["display"] = "summarized" };
        }

        // The service refuses tool_use and tool_result blocks in a request that defines no tools. A request that may call
        // none but carries a run's calls (decision R8, the last request of a run) sends the same tools with "none": the
        // model cannot call them, and the start of the request stays what the run's earlier requests cached (P4-1).
        var withheld = !request.HasTools && request.WithheldTools is { Count: > 0 } && request.Turns.Any(t => t.Role == ChatRole.Tool || t.ToolCalls is { Count: > 0 });
        if ((request.HasTools || withheld) && request.Model.Capabilities.Has(ModelCapability.ToolCalls))
        {
            body["tools"] = new JsonArray([.. (request.HasTools ? request.Tools! : request.WithheldTools!).Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = ChatCompletionsClient.SchemaOf(t),
            })]);
            body["tool_choice"] = new JsonObject { ["type"] = request.HasTools ? "auto" : "none" };
        }

        return body;
    }

    private static List<JsonNode?> Content(ChatTurn turn)
    {
        var content = new List<JsonNode?>();
        if (turn.Role == ChatRole.Tool)
        {
            content.Add(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = turn.ToolCallId, ["content"] = turn.Content });
            return content;
        }

        if (turn.Role == ChatRole.Assistant && turn.ToolCalls is { Count: > 0 } && turn.ReasoningState is { } state
            && JsonNode.Parse(state) is JsonArray thinking)
        {
            // The thinking that led to the calls, unchanged, first (the protocol checks it).
            foreach (var block in thinking.ToList())
            {
                thinking.Remove(block);
                content.Add(block);
            }
        }

        if (!string.IsNullOrWhiteSpace(turn.Content))
        {
            content.Add(Text(turn.Content));
        }

        if (turn.Role == ChatRole.User && turn.Images is { } images)
        {
            content.AddRange(images.Select(i => (JsonNode)new JsonObject
            {
                ["type"] = "image",
                ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = i.MediaType, ["data"] = Convert.ToBase64String(i.Data) },
            }));
        }

        if (turn.Role == ChatRole.Assistant && turn.ToolCalls is { } calls)
        {
            content.AddRange(calls.Select(c => (JsonNode)new JsonObject
            {
                ["type"] = "tool_use",
                ["id"] = c.Id,
                ["name"] = c.Name,
                ["input"] = c.ArgumentsValid && JsonNode.Parse(c.Arguments) is JsonObject input ? input : new JsonObject(),
            }));
        }

        return content;
    }

    /// <summary>The temporary property that tells which turn a block came from.</summary>
    private const string TurnTag = "__turn";

    /// <summary>
    /// The request's cache points (architecture §18.5) as the protocol's marks, for a model that declares prompt caching and a
    /// connection whose lifetime is not off: on the instructions (tools render before them, so they are included), and on the
    /// last block of each other marked turn. Five minutes is the protocol's default; an hour is asked for by name.
    /// </summary>
    private static void MarkCachePoints(ChatRequest request, JsonObject body, JsonArray messages, int leadingSystem)
    {
        var blocks = messages.SelectMany(m => ((JsonArray)m!["content"]!).OfType<JsonObject>()).ToList();
        var points = request.CachePoints ?? [];
        if (request.Model.Capabilities.Has(ModelCapability.PromptCaching) && request.Model.CacheLifetime != CacheLifetime.Off && points.Count > 0)
        {
            foreach (var point in points.Distinct().Take(4))
            {
                var mark = request.Model.CacheLifetime == CacheLifetime.OneHour
                    ? new JsonObject { ["type"] = "ephemeral", ["ttl"] = "1h" }
                    : new JsonObject { ["type"] = "ephemeral" };
                if (point <= leadingSystem && body["system"]?.GetValue<string>() is { } instructions)
                {
                    body["system"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = instructions, ["cache_control"] = mark });
                    continue;
                }

                // The end of the turn as sent: its last block, or that of the nearest turn before it that sent one.
                if ((blocks.LastOrDefault(b => Turn(b) == point) ?? blocks.LastOrDefault(b => Turn(b) < point)) is { } end)
                {
                    end["cache_control"] = mark;
                }
            }
        }

        foreach (var block in blocks)
        {
            block.Remove(TurnTag);
        }
    }

    private static int Turn(JsonObject block) => block[TurnTag] is JsonValue v && v.TryGetValue<int>(out var turn) ? turn : -1;

    private static bool IsResult(JsonNode? block) => block?["type"]?.GetValue<string>() == "tool_result";

    private static JsonObject Text(string text) => new() { ["type"] = "text", ["text"] = text };

    private static int? Int(JsonNode? node) => node is JsonValue v && v.TryGetValue<int>(out var n) ? n : null;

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

    /// <summary>One content block as it streams: its kind, the text or arguments so far, and a thinking block's signature.</summary>
    private sealed class Block(JsonObject start)
    {
        public string? Type { get; } = start["type"]?.GetValue<string>();

        public string? Id { get; } = start["id"]?.GetValue<string>();

        public string? Name { get; } = start["name"]?.GetValue<string>();

        public JsonObject Start { get; } = start;

        public StringBuilder Text { get; } = new();

        public StringBuilder Signature { get; } = new();

        /// <summary>A tool call's arguments as JSON text; a call without any takes an empty object.</summary>
        public string Arguments => Text.Length == 0 ? "{}" : Text.ToString();

        /// <summary>The block as it is sent back: thinking with its whole text and signature; redacted thinking as it came.</summary>
        public JsonObject Replayed() => Type == "thinking"
            ? new JsonObject { ["type"] = "thinking", ["thinking"] = (Start["thinking"]?.GetValue<string>() ?? string.Empty) + Text, ["signature"] = (Start["signature"]?.GetValue<string>() ?? string.Empty) + Signature }
            : (JsonObject)Start.DeepClone();
    }
}
