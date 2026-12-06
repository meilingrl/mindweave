using System.Net;
using System.Text;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check C2-3: the transport every protocol needs (time limits, error mapping, key scrubbing, the stream's reader),
/// checked through all three adapters, not only through the Chat Completions one.
/// </summary>
public class TransportTests
{
    private const string Key = "sk-transport-secret-0123456789";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<ChatProtocol> Protocols => [ChatProtocol.ChatCompletions, ChatProtocol.Messages, ChatProtocol.Responses];

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_refused_request_names_its_status_and_reason_without_the_key(ChatProtocol protocol)
    {
        var handler = new Recorder(_ => Json(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"Incorrect API key provided: " + Key + "\"}}"));

        var failure = await FailureAsync(Client(protocol, handler), Request(protocol));

        Assert.Equal(GenerationErrorKind.Unauthorized, failure.Kind);
        Assert.Equal(401, failure.HttpStatus);
        Assert.Contains("Incorrect API key provided", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_redirect_is_not_followed(ChatProtocol protocol)
    {
        var handler = new Recorder(_ => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://elsewhere.example/v1") } });

        var failure = await FailureAsync(Client(protocol, handler), Request(protocol));

        Assert.Equal(GenerationErrorKind.InvalidResponse, failure.Kind);
        Assert.Contains("redirects are not followed", failure.Message, StringComparison.Ordinal);
        Assert.Single(handler.Bodies);
    }

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_service_that_does_not_start_answering_times_out(ChatProtocol protocol)
    {
        var client = Client(protocol, new Silent(), new ChatClientOptions { FirstByteTimeout = TimeSpan.FromMilliseconds(200) });

        var failure = await FailureAsync(client, Request(protocol));

        Assert.Equal(GenerationErrorKind.Timeout, failure.Kind);
    }

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_stream_that_stalls_times_out(ChatProtocol protocol)
    {
        var handler = new Recorder(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Endless()) { Headers = { ContentType = new("text/event-stream") } } });
        var client = Client(protocol, handler, new ChatClientOptions { IdleTimeout = TimeSpan.FromMilliseconds(200) });

        var failure = await FailureAsync(client, Request(protocol));

        Assert.Equal(GenerationErrorKind.Timeout, failure.Kind);
        Assert.Contains("stalled", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_service_that_cannot_be_reached_fails_as_the_network(ChatProtocol protocol)
    {
        var failure = await FailureAsync(Client(protocol, new Unreachable()), Request(protocol));

        Assert.Equal(GenerationErrorKind.Network, failure.Kind);
    }

    [Theory]
    [MemberData(nameof(Protocols))]
    public async Task A_relays_error_sent_whole_with_a_200_fails_with_its_message(ChatProtocol protocol)
    {
        // C2-3, the first gap: the Messages and Responses adapters read such a body as a stream, found no event, and ended
        // as a stream closed without finishing, with the relay's message lost.
        var handler = new Recorder(_ => Json(HttpStatusCode.OK, """{"error":{"message":"上游余额不足","type":"insufficient_quota"}}"""));

        var failure = await FailureAsync(Client(protocol, handler), Request(protocol));

        Assert.Equal(GenerationErrorKind.ServerError, failure.Kind);
        Assert.Contains("上游余额不足", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChatProtocol.Messages)]
    [InlineData(ChatProtocol.Responses)]
    public async Task A_whole_body_without_an_error_where_a_stream_was_asked_for_fails_and_shows_what_came(ChatProtocol protocol)
    {
        var handler = new Recorder(_ => Json(HttpStatusCode.OK, """{"id":"x","note":"streaming is off on this relay"}"""));

        var failure = await FailureAsync(Client(protocol, handler), Request(protocol));

        Assert.Equal(GenerationErrorKind.InvalidResponse, failure.Kind);
        Assert.Contains("instead of a stream", failure.Message, StringComparison.Ordinal);
        Assert.Contains("streaming is off on this relay", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChatProtocol.ChatCompletions, "max_tokens", "Invalid max_tokens value, the valid range of max_tokens is [1, 8192]", 8_192)]
    [InlineData(ChatProtocol.Messages, "max_tokens", "max_tokens: 65536 > 32000, which is the maximum allowed number of output tokens for m", 32_000)]
    [InlineData(ChatProtocol.Responses, "max_output_tokens", "max_output_tokens must be at most 8192 for this model", 8_192)]
    public async Task An_output_limit_the_service_refuses_is_sent_once_more_within_the_limit_it_states(ChatProtocol protocol, string field, string refusal, int expected)
    {
        // C2-3, the second gap: only the Chat Completions adapter had the second try (health check 2026-11-12, item 8).
        var handler = Refusing(refusal);

        await AnswerAsync(Client(protocol, handler), Request(protocol, maxOutputTokens: 65_536));

        Assert.Equal(2, handler.Bodies.Count);
        Assert.Equal(65_536, System.Text.Json.Nodes.JsonNode.Parse(handler.Bodies[0])![field]!.GetValue<int>());
        Assert.Equal(expected, System.Text.Json.Nodes.JsonNode.Parse(handler.Bodies[1])![field]!.GetValue<int>());
    }

    [Fact]
    public async Task An_output_parameter_refused_without_a_stated_limit_is_left_out_where_the_protocol_allows()
    {
        var responses = Refusing("Unsupported parameter: 'max_output_tokens' is not supported with this model.");
        await AnswerAsync(Client(ChatProtocol.Responses, responses), Request(ChatProtocol.Responses, maxOutputTokens: 65_536));

        // The Messages protocol requires a limit: with none stated, the refusal stands.
        var messages = Refusing("max_tokens: Input should be a valid integer");
        var failure = await FailureAsync(Client(ChatProtocol.Messages, messages), Request(ChatProtocol.Messages, maxOutputTokens: 65_536));

        Assert.Equal(2, responses.Bodies.Count);
        Assert.Null(System.Text.Json.Nodes.JsonNode.Parse(responses.Bodies[1])!["max_output_tokens"]);
        Assert.Equal(400, failure.HttpStatus);
        Assert.Single(messages.Bodies);
    }

    /// <summary>Refuses the first request with <paramref name="message"/>, then answers with an empty stream.</summary>
    private static Recorder Refusing(string message)
    {
        var sent = 0;
        return new Recorder(_ => sent++ == 0
            ? Json(HttpStatusCode.BadRequest, new System.Text.Json.Nodes.JsonObject { ["error"] = new System.Text.Json.Nodes.JsonObject { ["message"] = message } }.ToJsonString())
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty, Encoding.UTF8, "text/event-stream") });
    }

    private static async Task AnswerAsync(IChatClient client, ChatRequest request)
    {
        await foreach (var _ in client.StreamAsync(request, Key, Ct))
        {
        }
    }

    internal static IChatClient Client(ChatProtocol protocol, HttpMessageHandler handler, ChatClientOptions? options = null)
    {
        var http = new HttpClient(handler);
        options ??= new ChatClientOptions();
        return protocol switch
        {
            ChatProtocol.Messages => new MessagesClient(http, options),
            ChatProtocol.Responses => new ResponsesClient(http, options),
            _ => new ChatCompletionsClient(http, options),
        };
    }

    internal static ChatRequest Request(ChatProtocol protocol, int? maxOutputTokens = null) =>
        new(new ModelSnapshot("cfg", "https://service.example/v1", protocol, "m", "ref", maxOutputTokens, ModelCapabilities.DefaultsFor(protocol)), [new ChatTurn(ChatRole.User, "问")]);

    internal static async Task<ChatClientException> FailureAsync(IChatClient client, ChatRequest request)
    {
        var failure = await Record.ExceptionAsync(async () =>
        {
            await foreach (var _ in client.StreamAsync(request, Key, Ct))
            {
            }
        });

        return Assert.IsType<ChatClientException>(failure);
    }

    internal static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    internal sealed class Recorder(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }

    /// <summary>Never sends the response headers.</summary>
    private sealed class Silent : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Not reached.");
        }
    }

    /// <summary>Fails to connect, as a closed port does.</summary>
    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused (service.example:443)", new System.Net.Sockets.SocketException(61));
    }

    /// <summary>A body that sends nothing and never ends.</summary>
    private sealed class Endless : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
