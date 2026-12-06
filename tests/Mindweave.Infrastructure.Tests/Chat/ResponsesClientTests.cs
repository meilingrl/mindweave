using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// The Responses adapter (requirements §10.11.2, item 6; architecture §7.5; design ask-anywhere.md, "Several connections",
/// step 4 and acceptance scenario 10) against recorded shapes of the protocol: the stateless request it writes, and the stream
/// it reads.
/// </summary>
public class ResponsesClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSnapshot Gpt = new(
        "cfg", "https://relay.example.com/v1", ChatProtocol.Responses, "gpt-6.1-sol", "ref", 2_048,
        ModelCapabilities.DefaultsFor(ChatProtocol.Responses) with { ToolCalls = true, ImageInput = true, ReasoningOutput = true });

    private static string Sse(params string[] events) => string.Concat(events.Select(e =>
        $"event: {JsonNode.Parse(e)!["type"]!.GetValue<string>()}\ndata: {e}\n\n"));

    private static HttpResponseMessage Stream(string text) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/event-stream"), Headers = { { "x-request-id", "req_r1" } } };

    private static async Task<List<ChatStreamEvent>> CollectAsync(ResponsesClient client, ChatRequest request)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var item in client.StreamAsync(request, "sk-test", Ct))
        {
            events.Add(item);
        }

        return events;
    }

    [Fact]
    public async Task A_streamed_answer_gives_its_reasoning_summary_text_completion_and_usage_with_the_cached_part()
    {
        var handler = new Recorder(_ => Stream(Sse(
            """{"type":"response.created","response":{"id":"resp_1","status":"in_progress"}}""",
            """{"type":"response.output_item.added","output_index":0,"item":{"id":"rs_1","type":"reasoning","summary":[]}}""",
            """{"type":"response.reasoning_summary_text.delta","item_id":"rs_1","output_index":0,"summary_index":0,"delta":"Thinking about steam."}""",
            """{"type":"response.output_item.added","output_index":1,"item":{"id":"msg_1","type":"message","role":"assistant","content":[]}}""",
            """{"type":"response.output_text.delta","item_id":"msg_1","output_index":1,"content_index":0,"delta":"Steam "}""",
            """{"type":"response.output_text.delta","item_id":"msg_1","output_index":1,"content_index":0,"delta":"came first."}""",
            """{"type":"response.completed","response":{"id":"resp_1","status":"completed","usage":{"input_tokens":1200,"input_tokens_details":{"cached_tokens":1024},"output_tokens":40}}}""")));

        var events = await CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt, [new ChatTurn(ChatRole.User, "Where did trains come from?")]));

        Assert.Equal(new ChatStreamEvent.ResponseStarted(200, "req_r1"), events[0]);
        Assert.Equal("Thinking about steam.", Assert.Single(events.OfType<ChatStreamEvent.ReasoningDelta>()).Text);
        Assert.Equal("Steam came first.", string.Concat(events.OfType<ChatStreamEvent.TextDelta>().Select(t => t.Text)));
        Assert.Equal(new ChatStreamEvent.Completed(false), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
        Assert.Equal(new ChatStreamEvent.Usage(1200, 40, 1024), events[^1]);

        var (uri, authorization, body) = handler.Requests[0];
        Assert.Equal("https://relay.example.com/v1/responses", uri);
        Assert.Equal("Bearer sk-test", authorization);
        Assert.False(body["store"]!.GetValue<bool>());
        Assert.Null(body["previous_response_id"]);
        Assert.True(body["stream"]!.GetValue<bool>());
        Assert.Equal(2_048, body["max_output_tokens"]!.GetValue<int>());
        Assert.Equal("auto", body["reasoning"]!["summary"]!.GetValue<string>());
        Assert.Equal("reasoning.encrypted_content", body["include"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Tool_calls_come_whole_with_the_encrypted_reasoning_that_led_to_them()
    {
        var handler = new Recorder(_ => Stream(Sse(
            """{"type":"response.output_item.done","output_index":0,"item":{"id":"rs_1","type":"reasoning","summary":[{"type":"summary_text","text":"Look it up."}],"encrypted_content":"gAAA..."}}""",
            """{"type":"response.output_item.added","output_index":1,"item":{"id":"fc_1","type":"function_call","call_id":"call_a","name":"search_summaries","arguments":""}}""",
            """{"type":"response.function_call_arguments.delta","item_id":"fc_1","output_index":1,"delta":"{\"query\":"}""",
            """{"type":"response.function_call_arguments.delta","item_id":"fc_1","output_index":1,"delta":"\"steam\"}"}""",
            """{"type":"response.output_item.done","output_index":1,"item":{"id":"fc_1","type":"function_call","call_id":"call_a","name":"search_summaries","arguments":"{\"query\":\"steam\"}"}}""",
            """{"type":"response.output_item.added","output_index":2,"item":{"id":"fc_2","type":"function_call","call_id":"call_b","name":"now","arguments":""}}""",
            """{"type":"response.output_item.done","output_index":3,"item":{"id":"rs_2","type":"reasoning","summary":[]}}""",
            """{"type":"response.completed","response":{"status":"completed","usage":{"input_tokens":10,"output_tokens":5}}}""")));

        var events = await CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt, [new ChatTurn(ChatRole.User, "Look")]) { Tools = [new ChatTool("search_summaries", "search", """{"type":"object"}""")] });

        var calls = Assert.Single(events.OfType<ChatStreamEvent.ToolCalls>());
        Assert.Equal([new ChatToolCall("call_a", "search_summaries", """{"query":"steam"}"""), new ChatToolCall("call_b", "now", "{}")], calls.Calls);
        var kept = Assert.Single(JsonNode.Parse(calls.ReasoningState!)!.AsArray());
        Assert.Equal(("rs_1", "gAAA..."), (kept!["id"]!.GetValue<string>(), kept["encrypted_content"]!.GetValue<string>()));
        var tools = handler.Requests[0].Body["tools"]!.AsArray();
        Assert.Equal(("function", "search_summaries"), (tools[0]!["type"]!.GetValue<string>(), tools[0]!["name"]!.GetValue<string>()));
        Assert.Equal("auto", handler.Requests[0].Body["tool_choice"]!.GetValue<string>());
    }

    [Fact]
    public void A_run_sends_the_whole_conversation_as_items_with_the_reasoning_back_before_its_calls()
    {
        var request = new ChatRequest(Gpt,
        [
            new ChatTurn(ChatRole.System, "You help."),
            new ChatTurn(ChatRole.User, "Look at this", [new ChatImage("image/png", [1, 2, 3])]),
            new ChatTurn(ChatRole.Assistant, "Let me check.") { ToolCalls = [new ChatToolCall("call_a", "a", """{"x":1}"""), new ChatToolCall("call_b", "b", "bad", ArgumentsValid: false)], ReasoningState = """[{"id":"rs_1","type":"reasoning","summary":[],"encrypted_content":"gAAA"}]""" },
            new ChatTurn(ChatRole.Tool, "result one") { ToolCallId = "call_a" },
            new ChatTurn(ChatRole.Tool, "result two") { ToolCallId = "call_b" },
            new ChatTurn(ChatRole.System, "Late rule."),
            new ChatTurn(ChatRole.User, "<app-notes>2 rounds left</app-notes>"),
        ]);

        var body = ResponsesClient.Body(request);

        Assert.Equal("You help.", body["instructions"]!.GetValue<string>());
        var input = body["input"]!.AsArray();
        Assert.Equal(
            ["user", "reasoning", "assistant", "function_call", "function_call", "function_call_output", "function_call_output", "developer", "user"],
            input.Select(i => i!["type"]?.GetValue<string>() is "message" or null ? i!["role"]!.GetValue<string>() : i!["type"]!.GetValue<string>()));
        var image = input[0]!["content"]!.AsArray();
        Assert.Equal(["input_text", "input_image"], image.Select(p => p!["type"]!.GetValue<string>()));
        Assert.Equal("data:image/png;base64,AQID", image[1]!["image_url"]!.GetValue<string>());
        Assert.Equal("gAAA", input[1]!["encrypted_content"]!.GetValue<string>());
        Assert.Equal(("call_a", "{\"x\":1}"), (input[3]!["call_id"]!.GetValue<string>(), input[3]!["arguments"]!.GetValue<string>()));
        Assert.Equal("{}", input[4]!["arguments"]!.GetValue<string>());
        Assert.Equal(("call_b", "result two"), (input[6]!["call_id"]!.GetValue<string>(), input[6]!["output"]!.GetValue<string>()));
        Assert.Equal("<app-notes>2 rounds left</app-notes>", input[8]!["content"]!.GetValue<string>());
    }

    [Fact]
    public void A_model_without_declared_reasoning_or_tools_is_asked_for_neither()
    {
        var plain = Gpt with { Capabilities = ModelCapabilities.DefaultsFor(ChatProtocol.Responses), MaxOutputTokens = null };

        var body = ResponsesClient.Body(new ChatRequest(plain, [new ChatTurn(ChatRole.User, "Hi")]) { Tools = [new ChatTool("a", "b", "{}")] });

        Assert.Null(body["reasoning"]);
        Assert.Null(body["include"]);
        Assert.Null(body["tools"]);
        Assert.Null(body["max_output_tokens"]);
        Assert.Null(body["instructions"]);
        Assert.Equal("Hi", body["input"]![0]!["content"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("max_output_tokens", true, false)]
    [InlineData("content_filter", true, true)]
    public async Task An_incomplete_reply_is_cut_off_and_its_calls_are_not_handed_on(string reason, bool truncated, bool filtered)
    {
        var handler = new Recorder(_ => Stream(Sse(
            """{"type":"response.output_item.added","output_index":0,"item":{"id":"fc_1","type":"function_call","call_id":"c","name":"a","arguments":""}}""",
            """{"type":"response.function_call_arguments.delta","item_id":"fc_1","output_index":0,"delta":"{\"half\":"}""",
            "{\"type\":\"response.incomplete\",\"response\":{\"status\":\"incomplete\",\"incomplete_details\":{\"reason\":\"" + reason + "\"}}}")));

        var events = await CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt, [new ChatTurn(ChatRole.User, "Q")]));

        Assert.Empty(events.OfType<ChatStreamEvent.ToolCalls>());
        // The completion says a call had started (health check P4-4): the run loop's L6 relies on it.
        Assert.Equal(new ChatStreamEvent.Completed(truncated, filtered, CallCutOff: true), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
    }

    [Fact]
    public async Task Reasoning_text_from_an_open_model_streams_as_reasoning()
    {
        var handler = new Recorder(_ => Stream(Sse(
            """{"type":"response.reasoning_text.delta","item_id":"rs_1","output_index":0,"delta":"hmm"}""",
            """{"type":"response.output_text.delta","item_id":"msg_1","output_index":1,"delta":"ok"}""",
            """{"type":"response.completed","response":{"status":"completed"}}""")));

        var events = await CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt with { BaseUrl = "http://localhost:11434/v1" }, [new ChatTurn(ChatRole.User, "Q")]));

        Assert.Equal("hmm", Assert.Single(events.OfType<ChatStreamEvent.ReasoningDelta>()).Text);
        Assert.Empty(events.OfType<ChatStreamEvent.Usage>()); // A server that reports nothing: not reported, never zero.
    }

    [Theory]
    [InlineData("""{"type":"response.failed","response":{"status":"failed","error":{"code":"server_error","message":"The server had an error"}}}""", GenerationErrorKind.ServerError)]
    [InlineData("""{"type":"error","code":"rate_limit_exceeded","message":"Slow down"}""", GenerationErrorKind.QuotaOrRateLimited)]
    [InlineData("""{"type":"error","code":"model_not_found","message":"The model does not exist"}""", GenerationErrorKind.ModelNotFound)]
    public async Task A_failure_in_the_stream_fails_the_request_with_its_kind(string failure, GenerationErrorKind kind)
    {
        var handler = new Recorder(_ => Stream(Sse("""{"type":"response.created","response":{"status":"in_progress"}}""", failure)));

        var ex = await Assert.ThrowsAsync<ChatClientException>(() => CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt, [new ChatTurn(ChatRole.User, "Q")])));

        Assert.Equal(kind, ex.Kind);
    }

    [Fact]
    public async Task A_refused_request_fails_with_the_services_reason()
    {
        var handler = new Recorder(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("""{"error":{"message":"Incorrect API key provided","type":"invalid_request_error","code":"invalid_api_key"}}""", Encoding.UTF8, "application/json"),
        });

        var ex = await Assert.ThrowsAsync<ChatClientException>(() => CollectAsync(new ResponsesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Gpt, [new ChatTurn(ChatRole.User, "Q")])));

        Assert.Equal((GenerationErrorKind.Unauthorized, 401), (ex.Kind, ex.HttpStatus));
        Assert.Contains("Incorrect API key provided", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_on_this_machine_is_asked_without_a_key_and_the_protocol_client_sends_responses_to_it()
    {
        var handler = new Recorder(_ => Stream(Sse("""{"type":"response.completed","response":{"status":"completed"}}""")));
        var client = new ProtocolChatClient(
            new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions()),
            new MessagesClient(new HttpClient(handler), new ChatClientOptions()),
            new ResponsesClient(new HttpClient(handler), new ChatClientOptions()));

        await foreach (var _ in client.StreamAsync(new ChatRequest(Gpt with { BaseUrl = "http://localhost:11434/v1" }, [new ChatTurn(ChatRole.User, "Q")]), string.Empty, Ct))
        {
        }

        Assert.Equal(("http://localhost:11434/v1/responses", null), (handler.Requests[0].Uri, handler.Requests[0].Authorization));
    }

    private sealed class Recorder(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Uri, string? Authorization, JsonObject Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), JsonNode.Parse(body.Length == 0 ? "{}" : body) as JsonObject ?? []));
            return respond(request);
        }
    }
}
