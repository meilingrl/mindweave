using System.Net;
using System.Text;
using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.MeaningSearch;

/// <summary>
/// The embeddings endpoint (requirements §10.11.3; architecture §18.4): what is sent, what is read, and every answer that is
/// not one vector per text becomes a failure with its reason, never a partial result.
/// </summary>
public class EmbeddingsClientTests
{
    private static readonly ModelSnapshot Model = new("cfg", "https://embed.example/v1/", ChatProtocol.ChatCompletions, "bge-m3", "ref", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Texts_are_sent_to_the_embeddings_endpoint_and_vectors_read_by_index()
    {
        var handler = new StubHandler(_ => Json("""
            {"data":[{"index":1,"embedding":[0,1]},{"index":0,"embedding":[1,0.5]}],"usage":{"prompt_tokens":7}}
            """));

        var result = await new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(Model, ["甲", "乙"], "sk-e", Ct);

        var (uri, auth, body) = Assert.Single(handler.Requests);
        Assert.Equal(("https://embed.example/v1/embeddings", "Bearer sk-e"), (uri, auth));
        using var sent = JsonDocument.Parse(body);
        Assert.Equal("bge-m3", sent.RootElement.GetProperty("model").GetString());
        Assert.Equal(["甲", "乙"], sent.RootElement.GetProperty("input").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal([1f, 0.5f], result.Vectors[0]);
        Assert.Equal([0f, 1f], result.Vectors[1]);
        Assert.Equal((7, 200), (result.PromptTokens, result.HttpStatus));
    }

    [Fact]
    public async Task A_server_on_this_machine_is_asked_without_a_key()
    {
        var handler = new StubHandler(_ => Json("""{"data":[{"index":0,"embedding":[1]}]}"""));
        var local = Model with { BaseUrl = "http://localhost:11434/v1" };

        var result = await new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(local, ["甲"], string.Empty, Ct);

        Assert.Null(Assert.Single(handler.Requests).Authorization);
        Assert.Null(result.PromptTokens);
    }

    [Theory]
    [InlineData("""{"data":[{"index":0,"embedding":[1]}]}""", "1 vectors for 2 texts")]
    [InlineData("""{"data":[{"index":0,"embedding":[1]},{"index":0,"embedding":[2]}]}""", "order")]
    [InlineData("""{"data":[{"index":0,"embedding":[1,2]},{"index":1,"embedding":[2]}]}""", "differ in length")]
    [InlineData("""{"data":[{"index":0,"embedding":[1]},{"index":1,"embedding":["x"]}]}""", "other than numbers")]
    [InlineData("""{"data":[{"index":0,"embedding":[]},{"index":1,"embedding":[1]}]}""", "missing")]
    [InlineData("""{"object":"list"}""", "no list")]
    [InlineData("<html>", "not JSON")]
    public void An_answer_that_is_not_one_vector_per_text_is_invalid(string body, string reason)
    {
        var error = Assert.Throws<ChatClientException>(() => EmbeddingsClient.Parse(body, 2, 200, "req-1"));

        Assert.Equal(GenerationErrorKind.InvalidResponse, error.Kind);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        Assert.Equal("req-1", error.ProviderRequestId);
    }

    [Fact]
    public async Task A_service_that_asks_to_slow_down_says_how_long()
    {
        var handler = new StubHandler(_ =>
        {
            var response = Json("""{"error":{"message":"rate limited"}}""", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
            return response;
        });

        var error = await Assert.ThrowsAsync<ChatClientException>(() =>
            new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(Model, ["甲"], "sk-e", Ct));

        Assert.Equal((GenerationErrorKind.QuotaOrRateLimited, 429, TimeSpan.FromSeconds(12)), (error.Kind, error.HttpStatus, error.RetryAfter));
    }

    [Fact]
    public async Task A_refused_key_is_reported_without_the_key()
    {
        var handler = new StubHandler(_ => Json("""{"error":{"message":"invalid key sk-secret-123"}}""", HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsAsync<ChatClientException>(() =>
            new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(Model, ["甲"], "sk-secret-123", Ct));

        Assert.Equal(GenerationErrorKind.Unauthorized, error.Kind);
        Assert.DoesNotContain("sk-secret-123", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_that_cannot_be_reached_is_a_network_failure()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("Connection refused"));

        var error = await Assert.ThrowsAsync<ChatClientException>(() =>
            new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(Model, ["甲"], "sk-e", Ct));

        Assert.Equal(GenerationErrorKind.Network, error.Kind);
    }

    [Fact]
    public async Task A_model_on_a_Messages_connection_is_refused_with_the_reason_and_nothing_is_sent()
    {
        var handler = new StubHandler(_ => Json("{}"));

        var error = await Assert.ThrowsAsync<ChatClientException>(() =>
            new EmbeddingsClient(new HttpClient(handler), new ChatClientOptions()).EmbedAsync(Model with { Protocol = ChatProtocol.Messages }, ["甲"], "sk-e", Ct));

        Assert.Equal(GenerationErrorKind.InvalidResponse, error.Kind);
        Assert.Contains("Messages protocol has no embeddings", error.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Uri, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            return respond(request);
        }
    }
}
