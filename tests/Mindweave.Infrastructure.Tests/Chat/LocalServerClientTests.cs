using System.Net;
using System.Text;
using Mindweave.Application.Ai;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>A model server on this machine (requirements §10.11.2, item 5): no key header, and what it says about a model.</summary>
public class LocalServerClientTests
{
    private const string Local = "http://localhost:11434/v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Without_a_key_no_authorization_header_is_sent()
    {
        var handler = new Recorder(r => r.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.Ordinal)
            ? Json("""{"data":[{"id":"qwen3:8b"}]}""")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: {\"choices\":[{\"delta\":{\"content\":\"好\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n", Encoding.UTF8, "text/event-stream") });
        var client = new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions());
        var model = new ModelSnapshot("m", Local, ChatProtocol.ChatCompletions, "qwen3:8b", string.Empty, null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));

        Assert.Equal(["qwen3:8b"], await client.ListModelsAsync(Local, string.Empty, Ct));
        await foreach (var _ in client.StreamAsync(new ChatRequest(model, [new ChatTurn(ChatRole.User, "你好")]), string.Empty, Ct))
        {
        }

        Assert.Equal(2, handler.Authorizations.Count);
        Assert.All(handler.Authorizations, Assert.Null);
    }

    [Fact]
    public async Task Ollama_tells_its_capabilities_and_the_context_the_model_runs_with()
    {
        var handler = new Recorder(r => r.RequestUri!.AbsolutePath == "/api/show"
            ? Json("""{"capabilities":["completion","tools","vision"],"parameters":"temperature 0.6\nnum_ctx    8192","model_info":{"qwen3.context_length":40960}}""")
            : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions());

        var details = await client.DescribeModelAsync(Local, string.Empty, "qwen3:8b", Ct);

        Assert.Equal(8192, details!.ContextWindowTokens);
        Assert.True(details.Capabilities!.ToolCalls);
        Assert.True(details.Capabilities.ImageInput);
        Assert.False(details.Capabilities.ReasoningOutput);
        Assert.Contains("\"model\":\"qwen3:8b\"", handler.Bodies[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_its_own_setting_an_Ollama_model_is_taken_to_run_with_the_servers_default_context()
    {
        var handler = new Recorder(_ => Json("""{"capabilities":["completion","thinking"],"model_info":{"llama.context_length":131072}}"""));
        var client = new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions());

        var details = await client.DescribeModelAsync(Local, string.Empty, "deepseek-r1", Ct);

        Assert.Equal(LocalModelDetails.OllamaDefaultContext, details!.ContextWindowTokens);
        Assert.True(details.Capabilities!.ReasoningOutput);
        Assert.False(details.Capabilities.ToolCalls);
    }

    [Fact]
    public async Task LM_Studio_tells_its_capabilities_and_the_loaded_context()
    {
        var handler = new Recorder(r => r.RequestUri!.AbsolutePath.StartsWith("/api/v0/models/", StringComparison.Ordinal)
            ? Json("""{"id":"qwen2-vl","type":"vlm","capabilities":["tool_use"],"max_context_length":32768,"loaded_context_length":16384}""")
            : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions());

        var details = await client.DescribeModelAsync("http://127.0.0.1:1234/v1", string.Empty, "qwen2-vl", Ct);

        Assert.Equal(16384, details!.ContextWindowTokens);
        Assert.True(details.Capabilities!.ToolCalls);
        Assert.True(details.Capabilities.ImageInput);
    }

    [Fact]
    public async Task A_server_elsewhere_or_one_that_does_not_answer_tells_nothing()
    {
        var handler = new Recorder(_ => throw new HttpRequestException("Connection refused"));
        var client = new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions());

        Assert.Null(await client.DescribeModelAsync(Local, string.Empty, "qwen3:8b", Ct));
        Assert.Null(await client.DescribeModelAsync("https://api.example.com/v1", "sk", "m", Ct));
        Assert.Single(handler.Bodies); // A server that does not answer is not asked again; the remote service not at all.
    }

    private sealed class Recorder(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string?> Authorizations { get; } = [];

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorizations.Add(request.Headers.Authorization?.ToString());
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }
}
