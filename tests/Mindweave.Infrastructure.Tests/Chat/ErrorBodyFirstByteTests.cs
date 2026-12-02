using System.Net;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check C2-3, the first-byte slip: a service that answers an error status and then never finishes its body is under
/// the first-byte limit, as the Chat Completions adapter has been since its first commit. The two other adapters read that
/// body with the caller's token and waited for as long as the caller let them.
/// </summary>
public class ErrorBodyFirstByteTests
{
    [Theory]
    [InlineData(ChatProtocol.ChatCompletions)]
    [InlineData(ChatProtocol.Messages)]
    [InlineData(ChatProtocol.Responses)]
    public async Task An_error_body_that_never_finishes_ends_at_the_first_byte_limit(ChatProtocol protocol)
    {
        using var http = new HttpClient(new StalledError());
        var options = new ChatClientOptions { FirstByteTimeout = TimeSpan.FromMilliseconds(300) };
        IChatClient client = protocol switch
        {
            ChatProtocol.Messages => new MessagesClient(http, options),
            ChatProtocol.Responses => new ResponsesClient(http, options),
            _ => new ChatCompletionsClient(http, options),
        };
        var model = new ModelSnapshot("cfg", "https://service.example/v1", protocol, "m", "ref", null, ModelCapabilities.DefaultsFor(protocol));

        // The caller gives up much later; the adapter's own limit must end it first.
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        caller.CancelAfter(TimeSpan.FromSeconds(10));
        var started = DateTime.UtcNow;
        var failure = await Record.ExceptionAsync(async () =>
        {
            await foreach (var _ in client.StreamAsync(new ChatRequest(model, [new ChatTurn(ChatRole.User, "问")]), "sk-test", caller.Token))
            {
            }
        });

        var ended = Assert.IsType<ChatClientException>(failure);
        Assert.Equal(GenerationErrorKind.Timeout, ended.Kind);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5), $"Took {DateTime.UtcNow - started}.");
    }

    /// <summary>Answers 500 with a body that sends nothing and never ends.</summary>
    private sealed class StalledError : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StreamContent(new Endless()) });
    }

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
