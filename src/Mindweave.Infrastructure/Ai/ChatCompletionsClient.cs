using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Ai;

public sealed class ChatClientOptions
{
    /// <summary>Until response headers arrive. Reasoning models can take a while before the first byte.</summary>
    public TimeSpan FirstByteTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>Longest silence allowed between two stream events.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(120);

    public TimeSpan ModelListTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// OpenAI-compatible Chat Completions over HTTP + SSE. The HttpClient must not follow redirects, so the
/// API key is never sent to a host the user did not configure.
/// </summary>
public sealed class ChatCompletionsClient(HttpClient http, ChatClientOptions options) : IChatClient
{
    /// <summary>
    /// Servers on this computer, by address and model, that refused <c>chat_template_kwargs</c> and answered without it:
    /// background work to them goes without it from then on, not twice each time (review of V05, 2026-12-11).
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _refusesTemplateArguments = new(StringComparer.OrdinalIgnoreCase);

    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        // The environment's proxy, but never for a server on this machine (P3-5).
        UseProxy = true,
        Proxy = new LoopbackDirectProxy(HttpClient.DefaultProxy),
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(30),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.All,
    };

    public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AiHttp.Guarded(StreamCoreAsync(request, apiKey, cancellationToken), apiKey, cancellationToken);
    }

    private async IAsyncEnumerable<ChatStreamEvent> StreamCoreAsync(ChatRequest request, string apiKey, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var response = await SendAsync(request, apiKey, cancellationToken).ConfigureAwait(false);
        yield return new ChatStreamEvent.ResponseStarted((int)response.StatusCode, AiHttp.ProviderRequestId(response));

        // A 200 that is not a stream (health check 2026-11-12, ai-client-5): a relay's error, or an endpoint that ignored
        // stream=true and sent the whole answer. Read it instead of reporting a stream that ended without finishing.
        using var events = await AiHttp.Events.OpenAsync(response, options.IdleTimeout, cancellationToken).ConfigureAwait(false);
        if (events.Whole is { } whole)
        {
            foreach (var item in ParseWhole(whole))
            {
                yield return item;
            }

            yield break;
        }

        var completed = false;

        // Tool calls arrive as fragments across many chunks (phase 2); they and the reasoning text are kept until the reply
        // finishes and then handed on whole, once.
        var calls = new ToolCallAccumulator();
        var reasoning = new ReasoningAccumulator();
        while (true)
        {
            var data = await events.NextAsync(completed).ConfigureAwait(false);
            if (data is null || data == "[DONE]")
            {
                if (!completed && calls.Any)
                {
                    // Calls the service made without saying why it stopped: handed on, as at a clean finish. A stream that
                    // ended without [DONE] still yields no completion, so callers keep treating it as unfinished.
                    yield return calls.Build(reasoning);
                }

                if (data == "[DONE]" && !completed)
                {
                    // Some compatible services end with [DONE] and no finish_reason; that is still a clean finish.
                    yield return new ChatStreamEvent.Completed(Truncated: false);
                }

                yield break;
            }

            var chunk = Parse(data);
            if (chunk.Reasoning is { Length: > 0 } thought)
            {
                if (!completed)
                {
                    reasoning.Append(thought, chunk.ReasoningField);
                }

                yield return new ChatStreamEvent.ReasoningDelta(thought);
            }

            if (chunk.Text is { Length: > 0 } text)
            {
                yield return new ChatStreamEvent.TextDelta(text);
            }

            if (chunk.ToolCalls is { } fragments && !completed)
            {
                calls.Add(fragments);
            }

            if (chunk.FinishReason is { } reason && !completed)
            {
                completed = true;
                foreach (var item in Finish(reason, calls, reasoning))
                {
                    yield return item;
                }
            }

            if (chunk.Usage is { } usage)
            {
                yield return usage;
            }
        }
    }

    /// <summary>
    /// The events of a finish: the tool calls made, if any, then the completion. A filtered answer is cut off too: internal
    /// requests reject it like one cut at the limit. Calls cut off at the limit (or by the filter) are not handed on: their
    /// arguments are not whole; the completion says one had started.
    /// </summary>
    private static IEnumerable<ChatStreamEvent> Finish(string reason, ToolCallAccumulator calls, ReasoningAccumulator reasoning)
    {
        var cut = reason is "length" or "content_filter";
        if (calls.Any && !cut)
        {
            yield return calls.Build(reasoning);
        }

        yield return new ChatStreamEvent.Completed(Truncated: cut, Filtered: reason == "content_filter", CallCutOff: cut && calls.Any);
    }

    /// <summary>What a server on this machine says about a model (<see cref="LocalModelDetails"/>); nothing for any other server.</summary>
    public Task<ModelDetails?> DescribeModelAsync(string baseUrl, string apiKey, string model, CancellationToken cancellationToken) =>
        LocalModelDetails.ReadAsync(http, baseUrl, apiKey, model, options.ModelListTimeout, cancellationToken);

    public async Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken)
    {
        try
        {
            return await ListModelsCoreAsync(baseUrl, apiKey, cancellationToken).ConfigureAwait(false);
        }
        catch (ChatClientException ex)
        {
            throw AiHttp.Redacted(ex, apiKey);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw AiHttp.Unexpected(ex, apiKey);
        }
    }

    private async Task<IReadOnlyList<string>> ListModelsCoreAsync(string baseUrl, string apiKey, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.ModelListTimeout);
        var anthropic = IsAnthropic(baseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl.TrimEnd('/')}/models{(anthropic ? "?limit=1000" : string.Empty)}"));
        if (anthropic)
        {
            // Anthropic's OpenAI-compatible layer covers chat completions only; its model list is Anthropic's own API, which
            // takes the key and a version header of its own and lists 20 models a page unless asked for more (2026-11-28).
            request.Headers.Add("x-api-key", apiKey);
            request.Headers.Add("anthropic-version", MessagesClient.Version);
        }
        else
        {
            if (apiKey.Length > 0)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }
        }

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            await AiHttp.ThrowIfFailedAsync(response, timeout.Token).ConfigureAwait(false);
            // Read within a limit like every other body (low finding security-4).
            var (listing, cut) = await AiHttp.ReadAtMostAsync(response.Content, AiHttp.MaxErrorBodyBytes * 16, timeout.Token).ConfigureAwait(false);
            var json = cut ? throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The model list is larger than any list could be.") : JsonNode.Parse(listing);
            return ((json as JsonObject)?["data"] as JsonArray)?
                .Select(m => (m as JsonObject)?["id"] is JsonValue id && id.TryGetValue<string>(out var s) ? s : null)
                .OfType<string>()
                .Where(id => id.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray() ?? [];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatClientException(GenerationErrorKind.Timeout, "Listing models timed out.");
        }
        catch (HttpRequestException ex)
        {
            throw new ChatClientException(GenerationErrorKind.Network, AiHttp.Unreachable(baseUrl, ex), ex);
        }
        catch (JsonException ex)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The model list is not valid JSON.", ex);
        }
    }

    /// <summary>Anthropic's own service (its OpenAI-compatible layer lives under the same host).</summary>
    private static bool IsAnthropic(string baseUrl) =>
        Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) && string.Equals(uri.Host, "api.anthropic.com", StringComparison.OrdinalIgnoreCase);

    private async Task<HttpResponseMessage> SendAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
    {
        var max = request.Model.MaxOutputTokens;
        var usage = true;
        var server = $"{request.Model.BaseUrl.Trim().TrimEnd('/')} {request.Model.Model}";
        var noReasoning = request.ForBackgroundWork && Application.Models.ServiceAddress.IsOnThisMachine(request.Model.BaseUrl)
            && !_refusesTemplateArguments.ContainsKey(server);
        var dropped = false;
        var limitLowered = false;
        while (true)
        {
            try
            {
                var response = await SendOnceAsync(request, apiKey, max, usage, noReasoning, cancellationToken).ConfigureAwait(false);
                if (dropped)
                {
                    _refusesTemplateArguments.TryAdd(server, 0);
                }

                return response;
            }
            catch (ChatClientException ex) when (ex.HttpStatus is 400 or 422 && noReasoning && ex.Message.Contains("chat_template_kwargs", StringComparison.OrdinalIgnoreCase))
            {
                // Local finding 1: a server on this computer that does not take the field is asked again without it.
                noReasoning = false;
                dropped = true;
            }
            catch (ChatClientException ex) when (ex.HttpStatus == 400 && usage && ex.Message.Contains("stream_options", StringComparison.OrdinalIgnoreCase))
            {
                // Usage is asked for (health check 2026-11-12): statistics and token calibration depend on it. A service
                // that does not know the option refuses the request before answering; it is sent again without it.
                usage = false;
            }
            catch (ChatClientException ex) when (!limitLowered && AiHttp.RefusesOutputLimit(ex, max))
            {
                // Health check 2026-11-12, item 8: internal requests ask for a large output allowance (D-015). A service
                // whose limit is lower, or that does not take the parameter, refuses the request before answering
                // anything; it is sent once more within the limit the service states, or without the parameter.
                limitLowered = true;
                max = AiHttp.StatedLimit(ex.Message, max!.Value);
            }
            catch (ChatClientException ex) when (noReasoning && ex.HttpStatus is not null && ex.Kind is GenerationErrorKind.InvalidResponse or GenerationErrorKind.ServerError)
            {
                // A local relay may refuse the field without naming it, or as a server error (review of V05, 2026-12-11).
                // A refusal not about the key, the quota, the model or the context's length is asked again without it.
                noReasoning = false;
                dropped = true;
            }
        }
    }

    private async Task<HttpResponseMessage> SendOnceAsync(ChatRequest request, string apiKey, int? maxOutputTokens, bool includeUsage, bool noReasoning, CancellationToken cancellationToken)
    {
        var body = new JsonObject
        {
            ["model"] = request.Model.Model,
            ["stream"] = true,
            ["messages"] = new JsonArray([.. SystemFirst(request.Turns).Select(MessageOf)]),
        };
        if (request.HasTools)
        {
            AddTools(body, request);
        }

        if (maxOutputTokens is { } max)
        {
            body["max_tokens"] = max;
        }

        if (includeUsage)
        {
            body["stream_options"] = new JsonObject { ["include_usage"] = true };
        }

        if (noReasoning)
        {
            // Local finding 1 (2026-12-10): a local reasoning model spent background requests' whole limits on reasoning.
            // Background work to a server on this computer asks it not to reason: llama.cpp passes these to the chat
            // template, and Qwen's then skips reasoning; LM Studio and Ollama take the field and ignore it (checked on this
            // Mac, 2026-12-10). An answer, and any server elsewhere, never get it.
            body["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false };
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{request.Model.BaseUrl.TrimEnd('/')}/chat/completions"))
        {
            Content = JsonContent.Create(body),
        };
        if (apiKey.Length > 0)
        {
            // A server on this machine saved without a key is asked without one (requirements §10.11.2, item 5).
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        return await AiHttp.SendAsync(http, message, request.Model.BaseUrl, options.FirstByteTimeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The turns with one system message, first: the leading system turns joined, and a later one (a summary of older context)
    /// put before the text of the next user turn, or sent as a user turn of its own when none follows. Strict chat templates
    /// (llama.cpp with <c>--jinja</c>, LM Studio, some vLLM templates) refuse a system message anywhere else (low finding
    /// ai-client-8); the Messages adapter places a later one the same way.
    /// </summary>
    internal static List<ChatTurn> SystemFirst(IReadOnlyList<ChatTurn> turns)
    {
        var sent = new List<ChatTurn>(turns.Count);
        var leading = 0;
        while (leading < turns.Count && turns[leading].Role == ChatRole.System)
        {
            leading++;
        }

        if (leading > 0)
        {
            sent.Add(new ChatTurn(ChatRole.System, string.Join("\n\n", turns.Take(leading).Select(t => t.Content))));
        }

        string? pending = null;
        foreach (var turn in turns.Skip(leading))
        {
            if (turn.Role == ChatRole.System)
            {
                pending = pending is null ? turn.Content : pending + "\n\n" + turn.Content;
            }
            else if (pending is not null && turn.Role == ChatRole.User)
            {
                sent.Add(turn with { Content = pending + "\n\n" + turn.Content });
                pending = null;
            }
            else
            {
                sent.Add(turn);
            }
        }

        if (pending is not null)
        {
            sent.Add(new ChatTurn(ChatRole.User, pending));
        }

        return sent;
    }

    private static JsonNode MessageOf(ChatTurn turn)
    {
        var message = new JsonObject
        {
            ["role"] = turn.Role switch
            {
                ChatRole.System => "system",
                ChatRole.User => "user",
                ChatRole.Tool => "tool",
                _ => "assistant",
            },
        };
        if (turn.Role == ChatRole.Tool)
        {
            message["tool_call_id"] = turn.ToolCallId ?? string.Empty;
            message["content"] = turn.Content;
            return message;
        }

        if (turn.Role == ChatRole.Assistant && turn.ToolCalls is { Count: > 0 } calls)
        {
            // An assistant turn that only called tools has no text; services expect null rather than "" there.
            message["content"] = turn.Content.Length > 0 ? turn.Content : null;
            message["tool_calls"] = new JsonArray(calls.Select(c => (JsonNode)new JsonObject
            {
                ["id"] = c.Id,
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = c.Name,

                    // Services reject history whose arguments are not JSON; the run already handed the error back.
                    ["arguments"] = c.ArgumentsValid ? c.Arguments : "{}",
                },
            }).ToArray());
        }
        else
        {
            message["content"] = ContentOf(turn);
        }

        // DeepSeek and Kimi refuse a tool loop whose earlier replies come back without their reasoning; OpenAI never
        // returns any, so it never gets this field. It goes back in the field it came in (ReasoningAccumulator).
        if (turn.Role == ChatRole.Assistant && turn.Reasoning is { Length: > 0 } reasoning)
        {
            message[turn.ReasoningState == ReasoningField ? ReasoningField : ReasoningContentField] = reasoning;
        }

        return message;
    }

    /// <summary>
    /// The tools offered, always with the service choosing (several services reject any other <c>tool_choice</c>), and what
    /// some services need besides: OpenRouter silently drops the tools when it routes to a provider without them unless
    /// told to require them; GLM streams tool calls only when asked to (model-capabilities §3.3).
    /// </summary>
    private static void AddTools(JsonObject body, ChatRequest request)
    {
        body["tools"] = new JsonArray(request.Tools!.Select(t => (JsonNode)new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["parameters"] = ToolSchema.Of(t),
            },
        }).ToArray());
        body["tool_choice"] = "auto";
        var host = Uri.TryCreate(request.Model.BaseUrl, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
        if (IsHost(host, "openrouter.ai"))
        {
            body["provider"] = new JsonObject { ["require_parameters"] = true };
        }

        if (IsHost(host, "bigmodel.cn") || IsHost(host, "z.ai"))
        {
            body["tool_stream"] = true;
        }

        static bool IsHost(string host, string domain) =>
            host.Equals(domain, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A whole JSON answer: an error, or a non-streamed completion turned into the events a stream would have sent.</summary>
    private static List<ChatStreamEvent> ParseWhole(string body)
    {
        var obj = AiHttp.WholeJson(body);
        if ((obj["choices"] as JsonArray)?.FirstOrDefault() is not JsonObject choice || choice["message"] is not JsonObject message)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"The service answered with JSON that is neither a stream nor an answer: {AiHttp.Limit(body)}");
        }

        var events = new List<ChatStreamEvent>();
        var reasoning = new ReasoningAccumulator();
        var (thought, field) = ReasoningOf(message);
        if (thought is { Length: > 0 })
        {
            reasoning.Append(thought, field);
            events.Add(new ChatStreamEvent.ReasoningDelta(thought));
        }

        if (message["content"] is JsonValue content && content.TryGetValue<string>(out var text) && text.Length > 0)
        {
            events.Add(new ChatStreamEvent.TextDelta(text));
        }

        var calls = new ToolCallAccumulator();
        if (ToolCallFragments(message["tool_calls"]) is { } fragments)
        {
            // A whole answer lists each call once; its position stands in for a missing index.
            calls.Add(fragments.Select((c, i) => c.Index is null ? c with { Index = i } : c).ToList());
        }

        var reason = choice["finish_reason"] is JsonValue r && r.TryGetValue<string>(out var f) ? f : "stop";
        events.AddRange(Finish(reason, calls, reasoning));
        if (obj["usage"] is JsonObject counts)
        {
            events.Add(UsageOf(counts));
        }

        return events;
    }

    /// <summary>
    /// The counts of a <c>usage</c> object. Cached input (requirements §10.11.4) comes in several shapes, all already inside
    /// <c>prompt_tokens</c>: <c>prompt_tokens_details.cached_tokens</c> (OpenAI, GLM, Qwen, OpenRouter),
    /// <c>prompt_cache_hit_tokens</c> (DeepSeek) and a top-level <c>cached_tokens</c> (Kimi) for what was read;
    /// <c>prompt_tokens_details.cache_write_tokens</c> (OpenRouter) and <c>cache_creation_input_tokens</c> (Qwen's explicit
    /// cache) for what was written. A count the service leaves out stays null: not reported is not zero.
    /// </summary>
    private static ChatStreamEvent.Usage UsageOf(JsonObject counts)
    {
        var details = counts["prompt_tokens_details"] as JsonObject;
        return new ChatStreamEvent.Usage(
            Count(counts["prompt_tokens"]),
            Count(counts["completion_tokens"]),
            Count(details?["cached_tokens"]) ?? Count(counts["prompt_cache_hit_tokens"]) ?? Count(counts["cached_tokens"]),
            Count(details?["cache_write_tokens"]) ?? Count(details?["cache_creation_input_tokens"]));

        static int? Count(JsonNode? value) => value is JsonValue number && number.TryGetValue<int>(out var n) && n >= 0 ? n : null;
    }

    private static Chunk Parse(string data)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(data);
        }
        catch (JsonException ex)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, "A stream event is not valid JSON.", ex);
        }

        // Every shape is checked rather than assumed (health check 2026-11-12): relays answer in their own shapes, and the
        // indexers throw on a node of the wrong kind.
        if (node is not JsonObject obj)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, "A stream event is not a JSON object.");
        }

        if (obj["error"] is { } error)
        {
            throw AiHttp.StreamError(error);
        }

        JsonObject? choice = null;
        if (obj["choices"] is { } choices)
        {
            choice = choices is JsonArray list && (list.Count == 0 || list[0] is null or JsonObject)
                ? list.FirstOrDefault() as JsonObject
                : throw new ChatClientException(GenerationErrorKind.InvalidResponse, "A stream event has choices of an unexpected shape.");
        }

        var delta = choice?["delta"] as JsonObject;
        var text = delta?["content"] is JsonValue content && content.TryGetValue<string>(out var s) ? s : null;

        // Reasoning models (Kimi, GLM; 2026-11-05) stream reasoning_content long before any content. It is passed on as it
        // arrives and kept for the tool calls of the reply, which some services need it back with.
        var (reasoning, reasoningField) = ReasoningOf(delta);
        var tools = ToolCallFragments(delta?["tool_calls"]);
        var finish = choice?["finish_reason"] is JsonValue reason && reason.TryGetValue<string>(out var r) ? r : null;

        // Usage comes on the last chunk (or a final chunk without choices); it is requested with stream_options.
        // Moonshot (Kimi) puts it inside the final choice instead (2026-11-05, real service).
        var usage = (obj["usage"] as JsonObject ?? choice?["usage"] as JsonObject) is { } counts ? UsageOf(counts) : null;
        return new Chunk(text, reasoning, reasoningField, finish, usage, tools);
    }

    /// <summary>
    /// The tool call fragments of a delta, or the calls of a whole message: <c>{index, id, type, function: {name, arguments}}</c>.
    /// Null when there are none; a list of any other shape is a failed response.
    /// </summary>
    private static List<ToolCallFragment>? ToolCallFragments(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node is not JsonArray list)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The service sent tool calls of an unexpected shape.");
        }

        var fragments = new List<ToolCallFragment>(list.Count);
        foreach (var item in list)
        {
            if (item is not JsonObject call || call["function"] is not (null or JsonObject))
            {
                throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The service sent a tool call of an unexpected shape.");
            }

            var function = call["function"] as JsonObject;
            int? index = call["index"] is JsonValue i && i.TryGetValue<int>(out var n) && n >= 0 ? n : null;
            var arguments = function?["arguments"] switch
            {
                null => null,
                JsonValue v when v.TryGetValue<string>(out var a) => a,

                // Some relays send the arguments as an object rather than as JSON text.
                JsonObject o => o.ToJsonString(),
                _ => throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The service sent tool call arguments of an unexpected shape."),
            };
            fragments.Add(new ToolCallFragment(index, Text(call["id"]), Text(function?["name"]), arguments));
        }

        return fragments;

        static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    /// <summary>What one stream event carries.</summary>
    private readonly record struct Chunk(string? Text, string? Reasoning, string ReasoningField, string? FinishReason, ChatStreamEvent.Usage? Usage, IReadOnlyList<ToolCallFragment>? ToolCalls);

    /// <summary>The usual field for reasoning (DeepSeek, Kimi, GLM, Qwen).</summary>
    private const string ReasoningContentField = "reasoning_content";

    /// <summary>The field Ollama's compatibility layer and OpenRouter use instead.</summary>
    private const string ReasoningField = "reasoning";

    /// <summary>
    /// The reasoning of a delta or a whole message, and the field it came in: <c>reasoning_content</c> when it has any,
    /// otherwise <c>reasoning</c>. Never both: a relay that fills both with the same text would double it.
    /// </summary>
    private static (string? Text, string Field) ReasoningOf(JsonObject? holder)
    {
        var content = Text(holder?[ReasoningContentField]);
        if (content is { Length: > 0 })
        {
            return (content, ReasoningContentField);
        }

        return Text(holder?[ReasoningField]) is { Length: > 0 } other ? (other, ReasoningField) : (content, ReasoningContentField);

        static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    /// <summary>
    /// The reasoning of one reply, kept for its tool calls, and the field it first came in. A reply whose reasoning came in
    /// <c>reasoning</c> says so in <see cref="ChatStreamEvent.ToolCalls.ReasoningState"/>, so it goes back in that field;
    /// <c>reasoning_content</c>, the usual one, needs no state.
    /// </summary>
    private sealed class ReasoningAccumulator
    {
        private readonly System.Text.StringBuilder _text = new();
        private string? _field;

        public void Append(string text, string field)
        {
            _field ??= field;
            _text.Append(text);
        }

        public string? Text => _text.Length > 0 ? _text.ToString() : null;

        public string? State => _field == ReasoningField ? ReasoningField : null;
    }

    /// <summary>One piece of a tool call; <paramref name="Index"/> is null when the service gave none.</summary>
    private sealed record ToolCallFragment(int? Index, string? Id, string? Name, string? Arguments);

    /// <summary>
    /// Joins tool call fragments per index into whole calls. The first non-empty ID wins (some services repeat it in every
    /// fragment), names and arguments are joined in order. A fragment without an index continues the last call unless it
    /// brings an ID of its own, which starts a new one.
    /// </summary>
    private sealed class ToolCallAccumulator
    {
        private readonly SortedDictionary<int, (string? Id, System.Text.StringBuilder Name, System.Text.StringBuilder Arguments)> _calls = [];
        private int? _last;

        public bool Any => _calls.Count > 0;

        public void Add(IReadOnlyList<ToolCallFragment> fragments)
        {
            foreach (var fragment in fragments)
            {
                Add(fragment);
            }
        }

        public ChatStreamEvent.ToolCalls Build(ReasoningAccumulator reasoning)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            var calls = new List<ChatToolCall>(_calls.Count);
            foreach (var (index, call) in _calls)
            {
                // IDs the service did not give are generated; every ID is unique within the reply, as results name them.
                var id = call.Id is { Length: > 0 } given ? given : $"call_{index + 1}";
                var unique = id;
                for (var n = 2; !used.Add(unique); n++)
                {
                    unique = $"{id}_{n}";
                }

                var arguments = call.Arguments.ToString();
                calls.Add(string.IsNullOrWhiteSpace(arguments)
                    ? new ChatToolCall(unique, call.Name.ToString(), "{}")
                    : new ChatToolCall(unique, call.Name.ToString(), arguments, IsObject(arguments)));
            }

            return new ChatStreamEvent.ToolCalls(calls, reasoning.Text) { ReasoningState = reasoning.State };
        }

        private void Add(ToolCallFragment fragment)
        {
            int index;
            if (fragment.Index is { } given)
            {
                index = given;
            }
            else if (_last is { } last && !(fragment.Id is { Length: > 0 } id && _calls[last].Id is { Length: > 0 } have && have != id))
            {
                index = last;
            }
            else
            {
                index = _calls.Count == 0 ? 0 : _calls.Keys.Max() + 1;
            }

            if (!_calls.TryGetValue(index, out var call))
            {
                call = (null, new System.Text.StringBuilder(), new System.Text.StringBuilder());
            }

            if (call.Id is not { Length: > 0 } && fragment.Id is { Length: > 0 })
            {
                call.Id = fragment.Id;
            }

            // Some services send the whole name in every fragment instead of pieces of it.
            if (fragment.Name is { Length: > 0 } name && !(name.Length > 1 && call.Name.Equals(name.AsSpan())))
            {
                call.Name.Append(name);
            }

            call.Arguments.Append(fragment.Arguments);
            _calls[index] = call;
            _last = index;
        }

        private static bool IsObject(string arguments)
        {
            try
            {
                return JsonNode.Parse(arguments) is JsonObject;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// A turn's content: its text, or, with images (a model declaring image input, architecture §15.4), the text part followed
    /// by one <c>image_url</c> part per image as a base64 data URL (public URLs are refused by some services).
    /// </summary>
    private static JsonNode ContentOf(ChatTurn turn)
    {
        if (!turn.HasImages)
        {
            return JsonValue.Create(turn.Content);
        }

        var parts = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = turn.Content } };
        foreach (var image in turn.Images!)
        {
            parts.Add(new JsonObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JsonObject { ["url"] = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Data)}" },
            });
        }

        return parts;
    }
}
