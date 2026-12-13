using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Application.Diagnostics;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// The HTTP transport every protocol adapter uses (health check C2-3): the send within the first-byte limit, the mapping of a
/// refused request, the guard that scrubs every failure of the key, the reader of a stream's events within the idle limit,
/// and the second try after a refused output limit. What a body or an event means is each protocol's own.
/// </summary>
internal static partial class AiHttp
{
    private const int MaxErrorDetail = 500;

    /// <summary>Most of an error body worth reading; a larger one is cut (low finding security-4: bodies were read in full).</summary>
    internal const int MaxErrorBodyBytes = 64 * 1024;

    /// <summary>The largest whole JSON answer read (a non-streamed completion of a very long answer stays well below).</summary>
    private const int MaxWholeBodyBytes = 16 * 1024 * 1024;

    /// <summary>Numbers below this in an error message are not taken for an output limit.</summary>
    private const int MinStatedLimit = 1024;

    /// <summary>
    /// Sends the request and waits for the start of an answer within <paramref name="firstByteTimeout"/>; a refused one is
    /// read within the same limit and thrown as a <see cref="ChatClientException"/>.
    /// </summary>
    internal static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage message, string baseUrl, TimeSpan firstByteTimeout, CancellationToken cancellationToken)
    {
        using var firstByte = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        firstByte.CancelAfter(firstByteTimeout);
        HttpResponseMessage? response = null;
        try
        {
            response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, firstByte.Token).ConfigureAwait(false);
            await ThrowIfFailedAsync(response, firstByte.Token).ConfigureAwait(false);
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
            throw new ChatClientException(GenerationErrorKind.Network, Unreachable(baseUrl, ex), ex);
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The events of <paramref name="source"/>, with every failure leaving as a <see cref="ChatClientException"/> scrubbed of
    /// the key. Health check 2026-11-12: anything else (a response shape nobody foresaw, a defect in an adapter) would escape
    /// the callers' failure handling and leave the answer streaming; it leaves as a failed response.
    /// </summary>
    internal static async IAsyncEnumerable<ChatStreamEvent> Guarded(IAsyncEnumerable<ChatStreamEvent> source, string apiKey, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var events = source.GetAsyncEnumerator(cancellationToken);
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
                throw Redacted(ex, apiKey);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw Unexpected(ex, apiKey);
            }

            yield return item;
        }
    }

    /// <summary>
    /// The reason a connection failed. For a server on this machine it says that nothing answers there (requirements §10.11.2,
    /// the local server not running): the usual cause, and the fix is on this machine.
    /// </summary>
    internal static string Unreachable(string baseUrl, HttpRequestException ex) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.IsLoopback && ex.InnerException is System.Net.Sockets.SocketException
            ? $"Nothing answers at {uri.Authority} on this computer; is the model server running? ({ex.Message})"
            : ex.Message;

    internal static async Task ThrowIfFailedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (status is >= 200 and < 300)
        {
            return;
        }

        if (status is >= 300 and < 400)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"HTTP {status}: redirects are not followed; check the service address.", httpStatus: status)
            {
                ProviderRequestId = ProviderRequestId(response),
            };
        }

        var (text, _) = await ReadAtMostAsync(response.Content, MaxErrorBodyBytes, cancellationToken).ConfigureAwait(false);
        string detail;
        string? code = null;
        try
        {
            if (JsonNode.Parse(text) is JsonObject body && body["error"] is { } error)
            {
                detail = ErrorMessage(error);
                code = ErrorCode(error);
            }
            else
            {
                detail = text;
            }
        }
        catch (JsonException)
        {
            detail = text;
        }

        detail = $"HTTP {status}: {Limit(detail)}";

        // A service's own code before any reading of its text, and the text only as far as it is shown: an echoed input past
        // that is not what the service says.
        var shown = detail.Length > MaxErrorDetail ? detail[..MaxErrorDetail] : detail;
        var kind = status switch
        {
            401 or 403 => GenerationErrorKind.Unauthorized,
            402 or 429 => GenerationErrorKind.QuotaOrRateLimited,
            404 => GenerationErrorKind.ModelNotFound,
            400 when IsModelNotFound(code) => GenerationErrorKind.ModelNotFound,
            400 or 413 when code is "context_length_exceeded" => GenerationErrorKind.ContextTooLong,
            >= 400 and < 500 when SaysModelNotFound(shown) => GenerationErrorKind.ModelNotFound,
            400 or 413 when LooksLikeContextLimit(shown) => GenerationErrorKind.ContextTooLong,
            >= 500 => GenerationErrorKind.ServerError,
            _ => GenerationErrorKind.InvalidResponse,
        };
        var wait = response.Headers.RetryAfter is { } retry
            ? retry.Delta ?? (retry.Date is { } date ? date - DateTimeOffset.UtcNow : null)
            : null;
        throw new ChatClientException(kind, detail, httpStatus: status)
        {
            RetryAfter = wait is { } w && w > TimeSpan.Zero ? w : null,
            ProviderRequestId = ProviderRequestId(response),
        };
    }

    /// <summary>
    /// A whole JSON body where a stream was asked for (health check 2026-11-12, ai-client-5): a relay's error, or an endpoint
    /// that ignored <c>stream</c>. An error in it is thrown with its message; otherwise the object is the protocol's to read.
    /// </summary>
    internal static JsonObject WholeJson(string body)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"The service answered with invalid JSON instead of a stream: {Limit(body)}", ex);
        }

        if (node is not JsonObject obj)
        {
            throw new ChatClientException(GenerationErrorKind.InvalidResponse, $"The service answered with JSON instead of a stream: {Limit(body)}");
        }

        if (obj["error"] is { } error)
        {
            throw StreamError(error);
        }

        return obj;
    }

    /// <summary>
    /// The failure for a whole JSON body where the protocol has no whole answer to read: the error in it, or the body as it
    /// came.
    /// </summary>
    internal static ChatClientException NotAStream(string body)
    {
        WholeJson(body);
        return new ChatClientException(GenerationErrorKind.InvalidResponse, $"The service answered with JSON instead of a stream: {Limit(body)}");
    }

    /// <summary>The message of an error node: OpenAI's <c>{"message": …}</c> object, or whatever else a relay sent, as text.</summary>
    internal static string ErrorMessage(JsonNode error) =>
        error switch
        {
            JsonObject o when o["message"] is { } message => message is JsonValue v && v.TryGetValue<string>(out var s) ? s : message.ToJsonString(),
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            _ => error.ToJsonString(),
        };

    /// <summary>
    /// A service's own code for a model it does not have (owner's decision 2026-12-06): "model_not_found" (OpenAI and the
    /// services that follow it), "not_found_error" (Anthropic). The address being wrong shows as HTTP 404 instead.
    /// </summary>
    internal static bool IsModelNotFound(string? code) => code is "model_not_found" or "not_found_error";

    /// <summary>
    /// A refusal whose text says the model does not exist, for services that send no code for it (real-service check F3,
    /// 2026-12-08): DeepSeek's "The supported API model names are …, but you passed …" and GLM's 模型不存在, both with HTTP
    /// 400; OpenRouter's "x is not a valid model ID" and Mistral's "Invalid model: x"; also "The model `x` does not exist",
    /// "Model x not found", "unknown model" and 模型 x 不存在. The model and its being missing are read within one sentence,
    /// which a dot inside a name (glm-5.3) does not end. A model that lacks a feature ("this model does not support …") is
    /// not a missing model, and neither is a tool or function the model called: a sentence that names one before it says
    /// what is missing is passed over.
    /// </summary>
    internal static bool SaysModelNotFound(string detail) => ModelNotFoundText().IsMatch(detail);

    private const string ModelNotFoundPattern =
        // A sentence starts the text or follows a full stop and a space, a Chinese mark ending a clause, or a line break;
        @"(?:^|(?<=\.\s|[。！？；，\n]))"
        // in it, with no tool or function named before, the model, and within 100 characters that it is missing.
        + @"(?:(?!\b(?:tool|function)|工具|函数)(?:[^.\n。！？；，]|\.(?=\S)))*?(?:\bmodel\b|模型)"
        + @"(?:(?!\b(?:tool|function)|工具|函数)(?:[^.\n。！？；，]|\.(?=\S))){0,100}?"
        + @"(?:\b(?:does not exist|doesn't exist|not exist|not found)|不存在|未找到|找不到)"
        // Or a wording that says it on its own.
        + @"|\b(?:unknown|no such|invalid) model\b|\bnot a valid model\b|\bsupported (?:API )?model names\b|(?:未找到|找不到)模型";

    [System.Text.RegularExpressions.GeneratedRegex(ModelNotFoundPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ModelNotFoundText();

    /// <summary>The machine-readable code of an error node (<c>code</c>, else <c>type</c>), when it has one.</summary>
    private static string? ErrorCode(JsonNode error) =>
        error is JsonObject o
            ? (o["code"] is JsonValue c && c.TryGetValue<string>(out var code) ? code : o["type"] is JsonValue t && t.TryGetValue<string>(out var type) ? type : null)
            : null;

    /// <summary>
    /// An error the service sent inside a stream or as a whole JSON answer, after a success status (low finding ai-client-10):
    /// its code says when it is the context limit or a used-up quota, neither of which a second try changes. Anything else
    /// stays a service failure, which may well pass on a second try (a rate limit included).
    /// </summary>
    internal static ChatClientException StreamError(JsonNode error) =>
        new(
            ErrorCode(error) switch
            {
                "context_length_exceeded" => GenerationErrorKind.ContextTooLong,
                "insufficient_quota" => GenerationErrorKind.QuotaOrRateLimited,
                var code when IsModelNotFound(code) => GenerationErrorKind.ModelNotFound,
                _ => GenerationErrorKind.ServerError,
            },
            Limit(ErrorMessage(error)));

    internal static ChatClientException Unexpected(Exception ex, string apiKey) =>
        new(GenerationErrorKind.InvalidResponse, ScrubbedAndShort($"Unexpected failure reading the response: {ex.Message}", apiKey), ex);

    /// <summary>Every failure leaving an adapter is scrubbed of the key it was called with (services echo keys).</summary>
    internal static ChatClientException Redacted(ChatClientException ex, string apiKey) =>
        new(ex.Kind, ScrubbedAndShort(ex.Message, apiKey), ex.InnerException, ex.HttpStatus) { RetryAfter = ex.RetryAfter, ProviderRequestId = ex.ProviderRequestId };

    internal static string? ProviderRequestId(HttpResponseMessage response) =>
        response.Headers.TryGetValues("x-request-id", out var values) || response.Headers.TryGetValues("request-id", out values)
            ? values.FirstOrDefault() is { } id ? (id.Length > 128 ? id[..128] : id) : null
            : null;

    /// <summary>A refused request that names the output limit, when one was sent.</summary>
    internal static bool RefusesOutputLimit(ChatClientException ex, int? sent) =>
        ex.HttpStatus == 400 && sent is not null && NamesOutputLimit(ex.Message);

    private static bool NamesOutputLimit(string detail) =>
        detail.Contains("max_tokens", StringComparison.OrdinalIgnoreCase)
        || detail.Contains("max_completion_tokens", StringComparison.OrdinalIgnoreCase)
        || detail.Contains("max_output_tokens", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sends with the output limit <paramref name="asked"/>, and once more when the service refuses it: within the limit
    /// the service states, or, where the protocol allows a request without one (<paramref name="required"/> false), with
    /// none. Health check 2026-11-12, item 8: internal requests ask for a large allowance (D-015), and a service whose limit
    /// is lower refuses the request before answering anything. Each protocol builds its own body for the limit given.
    /// </summary>
    internal static async Task<HttpResponseMessage> WithinOutputLimitAsync(int? asked, bool required, Func<int?, Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send(asked).ConfigureAwait(false);
        }
        catch (ChatClientException ex) when (RefusesOutputLimit(ex, asked) && (!required || StatedLimit(ex.Message, asked!.Value) is not null))
        {
            return await send(StatedLimit(ex.Message, asked!.Value)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The largest plausible limit named in the service's message below what was asked for, or null (leave the parameter
    /// out). Output limits are multiples of 1,024; other numbers in such messages (model versions such as 1106, token
    /// counts of the input) are not taken for one (review 2026-11-13). A limit stated against the one asked for
    /// ("65536 &gt; 32000", as Anthropic writes it) is taken whatever its size.
    /// </summary>
    internal static int? StatedLimit(string detail, int asked)
    {
        // The status prefix ("HTTP 400: ") is not a limit.
        var message = detail.IndexOf(": ", StringComparison.Ordinal) is var colon and >= 0 ? detail[(colon + 2)..] : detail;
        var against = System.Text.RegularExpressions.Regex.Match(message, $"(?<![0-9]){asked} ?> ?([0-9]{{3,7}})(?![0-9])");
        if (against.Success && int.TryParse(against.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var stated)
            && stated >= MinStatedLimit && stated < asked)
        {
            return stated;
        }

        var limits = System.Text.RegularExpressions.Regex.Matches(message, "[0-9]{3,7}")
            .Select(m => int.TryParse(m.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n >= MinStatedLimit && n < asked && n % 1024 == 0)
            .ToList();
        return limits.Count > 0 ? limits.Max() : null;
    }

    /// <summary>
    /// A refusal whose text names the context limit, for services that send no code. "Maximum" alone is not enough (low
    /// finding ai-client-10): "max_tokens exceeds the maximum allowed value" or "maximum number of messages" name a
    /// parameter, not the context; a maximum number of tokens that is not the output limit is.
    /// </summary>
    private static bool LooksLikeContextLimit(string detail) =>
        detail.Contains("context", StringComparison.OrdinalIgnoreCase)
        || detail.Contains("too long", StringComparison.OrdinalIgnoreCase)
        || (detail.Contains("maximum", StringComparison.OrdinalIgnoreCase) && detail.Contains("token", StringComparison.OrdinalIgnoreCase) && !NamesOutputLimit(detail));

    /// <summary>
    /// The text as it goes into a failure. Not cut here: a key straddling the cut would survive in part, since the scrub
    /// matches whole keys (low finding security-3); failures are cut after scrubbing, as they leave an adapter.
    /// </summary>
    internal static string Limit(string text) => text.Trim();

    /// <summary>The failure's text, scrubbed of the key first and only then cut to a readable length.</summary>
    private static string ScrubbedAndShort(string text, string apiKey)
    {
        var scrubbed = Redaction.Scrub(text, apiKey);
        return scrubbed.Length > MaxErrorDetail + 40 ? scrubbed[..(MaxErrorDetail + 40)] + "…" : scrubbed;
    }

    /// <summary>Reads at most <paramref name="maxBytes"/> of the body as UTF-8; <c>Cut</c> says whether more was there.</summary>
    internal static async Task<(string Text, bool Cut)> ReadAtMostAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[Math.Min(maxBytes + 1, 81920)];
        using var collected = new MemoryStream();
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            collected.Write(buffer, 0, read);
            if (collected.Length > maxBytes)
            {
                return (Decode(content, collected.GetBuffer(), maxBytes), true);
            }
        }

        return (Decode(content, collected.GetBuffer(), (int)collected.Length), false);
    }

    /// <summary>As ReadAsStringAsync does (review 2026-11-14): the declared charset, else UTF-8, and a byte-order mark dropped.</summary>
    private static string Decode(HttpContent content, byte[] bytes, int length)
    {
        System.Text.Encoding encoding;
        try
        {
            encoding = content.Headers.ContentType?.CharSet is { Length: > 0 } charset ? System.Text.Encoding.GetEncoding(charset.Trim('"')) : System.Text.Encoding.UTF8;
        }
        catch (ArgumentException)
        {
            encoding = System.Text.Encoding.UTF8;
        }

        using var reader = new StreamReader(new MemoryStream(bytes, 0, length, writable: false), encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The body of an answer that started: a stream of events read one at a time within the idle limit, or, when the service
    /// sent a whole JSON body instead, that body (<see cref="Whole"/>).
    /// </summary>
    internal sealed class Events : IDisposable
    {
        private readonly SseReader? _reader;
        private readonly CancellationTokenSource _idle;
        private readonly TimeSpan _idleTimeout;
        private readonly CancellationToken _user;

        private Events(SseReader? reader, string? whole, TimeSpan idleTimeout, CancellationToken user)
        {
            _reader = reader;
            Whole = whole;
            _idleTimeout = idleTimeout;
            _user = user;
            _idle = CancellationTokenSource.CreateLinkedTokenSource(user);
            if (reader is not null)
            {
                // Any line, a keep-alive comment included, shows the service is alive (health check 2026-11-12, ai-client-4).
                reader.LineRead = () => _idle.CancelAfter(_idleTimeout);
            }
        }

        /// <summary>A whole JSON body sent where a stream was asked for; null for a stream.</summary>
        public string? Whole { get; }

        public static async Task<Events> OpenAsync(HttpResponseMessage response, TimeSpan idleTimeout, CancellationToken cancellationToken)
        {
            if (response.Content.Headers.ContentType?.MediaType is { } media && media.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                var body = await ReadWholeAsync(response, idleTimeout, cancellationToken).ConfigureAwait(false);

                // Some relays stream events but label them as JSON (review 2026-11-13): those are read as a stream.
                return LooksLikeEvents(body)
                    ? new Events(new SseReader(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body))), null, idleTimeout, cancellationToken)
                    : new Events(null, body, idleTimeout, cancellationToken);
            }

            var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new Events(new SseReader(source), null, idleTimeout, cancellationToken);
        }

        /// <summary>
        /// The data of the next event, or null at the end of the stream. Silence after the answer finished (<paramref name="afterCompletion"/>)
        /// ends the stream; before that it is a stall.
        /// </summary>
        public async Task<string?> NextAsync(bool afterCompletion)
        {
            var reader = _reader ?? throw new InvalidOperationException("A whole body has no events.");
            _idle.CancelAfter(_idleTimeout);
            try
            {
                return await reader.ReadEventAsync(_idle.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_user.IsCancellationRequested)
            {
                return afterCompletion ? null : throw new ChatClientException(GenerationErrorKind.Timeout, "The stream stalled.");
            }
            catch (IOException ex)
            {
                // A dropped connection after the service said the answer is finished loses nothing (low finding ai-client-6).
                return afterCompletion ? null : throw new ChatClientException(GenerationErrorKind.Network, ex.Message, ex);
            }
            catch (HttpRequestException ex)
            {
                return afterCompletion ? null : throw new ChatClientException(GenerationErrorKind.Network, ex.Message, ex);
            }
            catch (InvalidDataException ex)
            {
                // A line or event larger than any answer could be (low finding security-4).
                throw new ChatClientException(GenerationErrorKind.InvalidResponse, ex.Message, ex);
            }
        }

        public void Dispose()
        {
            _reader?.Dispose();
            _idle.Dispose();
        }

        /// <summary>The whole body of a JSON answer, within the idle limit: a body that stalls after the headers is a timeout.</summary>
        private static async Task<string> ReadWholeAsync(HttpResponseMessage response, TimeSpan idleTimeout, CancellationToken cancellationToken)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(idleTimeout);
            try
            {
                var (body, cut) = await ReadAtMostAsync(response.Content, MaxWholeBodyBytes, limit.Token).ConfigureAwait(false);
                return cut ? throw new ChatClientException(GenerationErrorKind.InvalidResponse, "The response is larger than any answer could be.") : body;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ChatClientException(GenerationErrorKind.Timeout, "The response stalled.");
            }
        }

        private static bool LooksLikeEvents(string body)
        {
            var start = body.TrimStart();
            return start.StartsWith("data:", StringComparison.Ordinal) || start.StartsWith(':') || start.StartsWith("event:", StringComparison.Ordinal);
        }
    }
}
