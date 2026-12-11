using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// The Messages adapter (requirements §10.11.2, item 6; architecture §7.5; design ask-anywhere.md, acceptance scenario 9) against
/// recorded shapes of the protocol: the request it writes and the stream it reads.
/// </summary>
public class MessagesClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSnapshot Claude = new(
        "cfg", "https://api.anthropic.com/v1", ChatProtocol.Messages, "claude-opus-5-5", "ref", null,
        ModelCapabilities.DefaultsFor(ChatProtocol.Messages) with { ToolCalls = true, ImageInput = true, ReasoningOutput = true, PromptCaching = true });

    private static string Sse(params string[] events) => string.Concat(events.Select(e => $"event: x\ndata: {e}\n\n"));

    private static HttpResponseMessage Stream(string text) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/event-stream"), Headers = { { "request-id", "req_123" } } };

    private static async Task<List<ChatStreamEvent>> CollectAsync(MessagesClient client, ChatRequest request)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var item in client.StreamAsync(request, "sk-ant-test", Ct))
        {
            events.Add(item);
        }

        return events;
    }

    private static readonly string[] AnswerStream =
    [
        """{"type":"message_start","message":{"id":"msg_1","usage":{"input_tokens":20,"cache_read_input_tokens":1000,"cache_creation_input_tokens":300,"output_tokens":1}}}""",
        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"先想想。"}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"sig=="}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
        """{"type":"ping"}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"蒸汽"}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"机车。"}}""",
        """{"type":"content_block_stop","index":1}""",
        """{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":42}}""",
        """{"type":"message_stop"}""",
    ];

    [Fact]
    public async Task A_streamed_answer_gives_its_reasoning_text_completion_and_the_whole_input_with_the_cached_part()
    {
        var handler = new FakeHandler(_ => Stream(Sse(AnswerStream)));
        var client = new MessagesClient(new HttpClient(handler), new ChatClientOptions());

        var events = await CollectAsync(client, new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "火车从哪里来？")]));

        Assert.Equal(new ChatStreamEvent.ResponseStarted(200, "req_123"), events[0]);
        Assert.Equal("先想想。", Assert.Single(events.OfType<ChatStreamEvent.ReasoningDelta>()).Text);
        Assert.Equal("蒸汽机车。", string.Concat(events.OfType<ChatStreamEvent.TextDelta>().Select(t => t.Text)));
        Assert.Equal(new ChatStreamEvent.Completed(Truncated: false), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
        Assert.Equal(new ChatStreamEvent.Usage(1320, 42, 1000, 300), events[^1]);
        Assert.Empty(events.OfType<ChatStreamEvent.ToolCalls>());

        var (uri, headers, body) = (handler.Requests[0].Uri.ToString(), handler.Requests[0].Headers, handler.Requests[0].Json);
        Assert.Equal("https://api.anthropic.com/v1/messages", uri);
        Assert.Equal("sk-ant-test", headers["x-api-key"]);
        Assert.Equal("2023-06-01", headers["anthropic-version"]);
        Assert.False(headers.ContainsKey("Authorization"));
        Assert.Equal("adaptive", body["thinking"]!["type"]!.GetValue<string>());
        Assert.Equal(MessagesClient.DefaultOutputTokens, body["max_tokens"]!.GetValue<int>());
        Assert.True(body["stream"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Tool_calls_come_whole_with_the_thinking_that_led_to_them()
    {
        var handler = new FakeHandler(_ => Stream(Sse(
            """{"type":"message_start","message":{"usage":{"input_tokens":10,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"要查一下。"}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"abc"}}""",
            """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"search_summaries","input":{}}}""",
            """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":"}}""",
            """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"\"蒸汽\"}"}}""",
            """{"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_2","name":"now","input":{}}}""",
            """{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}""",
            """{"type":"message_stop"}""")));
        var client = new MessagesClient(new HttpClient(handler), new ChatClientOptions());

        var request = new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "查")]) { Tools = [new ChatTool("search_summaries", "搜索", """{"type":"object","properties":{"query":{"type":"string"}}}""")] };
        var events = await CollectAsync(client, request);

        var calls = Assert.Single(events.OfType<ChatStreamEvent.ToolCalls>());
        Assert.Equal([new ChatToolCall("toolu_1", "search_summaries", """{"query":"蒸汽"}"""), new ChatToolCall("toolu_2", "now", "{}")], calls.Calls);
        Assert.Equal("要查一下。", calls.Reasoning);
        var state = JsonNode.Parse(calls.ReasoningState!)!.AsObject();
        MessagesClient.Body(request, out var conversation);
        Assert.Equal(conversation, state["conversation"]!.GetValue<string>());
        var thinking = Assert.Single(state["blocks"]!.AsArray());
        Assert.Equal(("thinking", "要查一下。", "abc"), (thinking!["type"]!.GetValue<string>(), thinking["thinking"]!.GetValue<string>(), thinking["signature"]!.GetValue<string>()));
        var tools = handler.Requests[0].Json["tools"]!.AsArray();
        Assert.Equal("search_summaries", tools[0]!["name"]!.GetValue<string>());
        Assert.Equal("object", tools[0]!["input_schema"]!["type"]!.GetValue<string>());
        Assert.Equal("auto", handler.Requests[0].Json["tool_choice"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void A_run_sends_system_first_the_thinking_back_with_its_calls_and_every_result_in_one_user_turn()
    {
        var calls = new[] { new ChatToolCall("toolu_1", "a", """{"x":1}"""), new ChatToolCall("toolu_2", "b", "not json", ArgumentsValid: false) };
        var request = new ChatRequest(Claude,
        [
            new ChatTurn(ChatRole.System, "你是助手。"),
            new ChatTurn(ChatRole.System, "第二段。"),
            new ChatTurn(ChatRole.User, "看图", [new ChatImage("image/png", [1, 2, 3])]),
            new ChatTurn(ChatRole.Assistant, "我查一下。") { ToolCalls = calls, ReasoningState = """[{"type":"thinking","thinking":"想","signature":"s"}]""" },
            new ChatTurn(ChatRole.Tool, "结果一") { ToolCallId = "toolu_1" },
            new ChatTurn(ChatRole.Tool, "结果二") { ToolCallId = "toolu_2" },
            new ChatTurn(ChatRole.User, "<app-notes>还剩 3 轮</app-notes>"),
        ]);

        var body = MessagesClient.Body(request);

        Assert.Equal("你是助手。\n\n第二段。", body["system"]!.GetValue<string>());
        var messages = body["messages"]!.AsArray();
        Assert.Equal(["user", "assistant", "user"], messages.Select(m => m!["role"]!.GetValue<string>()));
        var first = messages[0]!["content"]!.AsArray();
        Assert.Equal(["text", "image"], first.Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal("AQID", first[1]!["source"]!["data"]!.GetValue<string>());
        var assistant = messages[1]!["content"]!.AsArray();
        Assert.Equal(["thinking", "text", "tool_use", "tool_use"], assistant.Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal("s", assistant[0]!["signature"]!.GetValue<string>());
        Assert.Equal(1, assistant[2]!["input"]!["x"]!.GetValue<int>());
        Assert.Empty(assistant[3]!["input"]!.AsObject());
        var results = messages[2]!["content"]!.AsArray();
        Assert.Equal(["tool_result", "tool_result", "text"], results.Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal(["toolu_1", "toolu_2"], results.Take(2).Select(b => b!["tool_use_id"]!.GetValue<string>()));
    }

    /// <summary>
    /// Defect F13: thinking goes back only to the conversation it was written in. A block written before the tools changed is
    /// left out, and so is every block before it; one written after the change still goes back.
    /// </summary>
    [Fact]
    public void Thinking_written_before_the_tools_changed_is_left_out_and_later_thinking_goes_back()
    {
        ChatTool[] one = [new("a", "A", "{}")], two = [new("a", "A", "{}"), new("b", "B", "{}")];
        List<ChatTurn> turns = [new(ChatRole.System, "你是助手。"), new(ChatRole.User, "问")];
        MessagesClient.Body(new ChatRequest(Claude, turns) { Tools = one }, out var first);
        turns.Add(Reply("toolu_1", "s1", first));
        turns.Add(new ChatTurn(ChatRole.Tool, "结果一") { ToolCallId = "toolu_1" });
        MessagesClient.Body(new ChatRequest(Claude, turns) { Tools = two }, out var second);
        turns.Add(Reply("toolu_2", "s2", second));
        turns.Add(new ChatTurn(ChatRole.Tool, "结果二") { ToolCallId = "toolu_2" });

        var body = MessagesClient.Body(new ChatRequest(Claude, turns) { Tools = two, CachePoints = [0, 1, 3, 5] });

        var messages = body["messages"]!.AsArray();
        Assert.Equal(["tool_use"], messages[1]!["content"]!.AsArray().Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal(["thinking", "tool_use"], messages[3]!["content"]!.AsArray().Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal("s2", messages[3]!["content"]![0]!["signature"]!.GetValue<string>());
        Assert.DoesNotContain("__", body.ToJsonString(), StringComparison.Ordinal);

        // Back to one tool: the conversation of the second block is gone too, so neither goes back.
        var neither = MessagesClient.Body(new ChatRequest(Claude, turns) { Tools = one })["messages"]!.AsArray();
        Assert.DoesNotContain(neither.SelectMany(m => m!["content"]!.AsArray()), b => b!["type"]!.GetValue<string>() == "thinking");

        static ChatTurn Reply(string id, string signature, string conversation) => new(ChatRole.Assistant, string.Empty)
        {
            ToolCalls = [new ChatToolCall(id, "a", "{}")],
            ReasoningState = new JsonObject
            {
                ["conversation"] = conversation,
                ["blocks"] = new JsonArray(new JsonObject { ["type"] = "thinking", ["thinking"] = "想", ["signature"] = signature }),
            }.ToJsonString(),
        };
    }

    [Fact]
    public void A_later_system_turn_goes_before_the_question_that_follows_it()
    {
        // Low finding ai-client-8 (health check P5): the summary of a parent conversation stood after the current question.
        var request = new ChatRequest(Claude,
        [
            new ChatTurn(ChatRole.System, "指令"),
            new ChatTurn(ChatRole.User, "第一问"),
            new ChatTurn(ChatRole.Assistant, "第一答"),
            new ChatTurn(ChatRole.System, "上一个会话的总结"),
            new ChatTurn(ChatRole.User, "看图", [new ChatImage("image/png", [1, 2, 3])]),
        ]);

        var messages = MessagesClient.Body(request)["messages"]!.AsArray();

        var last = messages[^1]!["content"]!.AsArray();
        Assert.Equal(["text", "text", "image"], last.Select(b => b!["type"]!.GetValue<string>()));
        Assert.Equal(["上一个会话的总结", "看图"], last.Take(2).Select(b => b!["text"]!.GetValue<string>()));
    }

    [Fact]
    public void A_model_that_does_not_declare_reasoning_is_not_asked_to_think_and_tools_go_only_to_a_model_that_calls_them()
    {
        var plain = Claude with { Capabilities = ModelCapabilities.DefaultsFor(ChatProtocol.Messages), MaxOutputTokens = 2048 };

        var body = MessagesClient.Body(new ChatRequest(plain, [new ChatTurn(ChatRole.User, "你好")]) { Tools = [new ChatTool("a", "b", "{}")] });

        Assert.Null(body["thinking"]);
        Assert.Null(body["tools"]);
        Assert.Equal(2048, body["max_tokens"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("max_tokens", true, false)]
    [InlineData("refusal", true, true)]
    [InlineData("model_context_window_exceeded", true, false)]
    [InlineData("end_turn", false, false)]
    public async Task How_the_reply_stopped_is_told_as_cut_off_or_filtered(string stop, bool truncated, bool filtered)
    {
        var handler = new FakeHandler(_ => Stream(Sse(
            """{"type":"message_start","message":{"usage":{"input_tokens":5,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"半"}}""",
            "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"" + stop + "\"},\"usage\":{\"output_tokens\":2}}",
            """{"type":"message_stop"}""")));

        var events = await CollectAsync(new MessagesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")]));

        Assert.Equal(new ChatStreamEvent.Completed(truncated, filtered), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
    }

    [Fact]
    public async Task A_call_cut_off_at_the_limit_is_not_handed_on_and_the_completion_says_one_had_started()
    {
        // The contract the run loop's L6 relies on (health check P4-4): a line, then a call cut off at the limit.
        var handler = new FakeHandler(_ => Stream(Sse(
            """{"type":"message_start","message":{"usage":{"input_tokens":5,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"我来查一下。"}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"search_attachments","input":{}}}""",
            """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"信"}}""",
            """{"type":"message_delta","delta":{"stop_reason":"max_tokens"},"usage":{"output_tokens":2}}""",
            """{"type":"message_stop"}""")));

        var events = await CollectAsync(new MessagesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")]));

        Assert.Empty(events.OfType<ChatStreamEvent.ToolCalls>());
        Assert.Equal(new ChatStreamEvent.Completed(true, CallCutOff: true), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
    }

    [Fact]
    public void The_last_request_of_a_run_sends_its_tools_with_none_to_call_and_a_request_without_calls_sends_none()
    {
        // Health check P4-1: the service refuses tool_use and tool_result blocks in a request that defines no tools.
        var withheld = new[] { new ChatTool("search_attachments", "检索附件", """{"type":"object","properties":{"query":{"type":"string"}}}""") };
        var history = new ChatTurn[]
        {
            new(ChatRole.User, "问"),
            new(ChatRole.Assistant, string.Empty) { ToolCalls = [new ChatToolCall("toolu_1", "search_attachments", """{"query":"q"}""")] },
            new(ChatRole.Tool, "结果") { ToolCallId = "toolu_1" },
            new(ChatRole.User, "<app-notes>请直接回答</app-notes>"),
        };

        var last = MessagesClient.Body(new ChatRequest(Claude, history) { WithheldTools = withheld });
        var offered = MessagesClient.Body(new ChatRequest(Claude, history) { Tools = withheld });
        var plain = MessagesClient.Body(new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")]) { WithheldTools = withheld });

        Assert.Equal("none", last["tool_choice"]!["type"]!.GetValue<string>());
        Assert.Equal(offered["tools"]!.ToJsonString(), last["tools"]!.ToJsonString());
        Assert.Equal("auto", offered["tool_choice"]!["type"]!.GetValue<string>());
        Assert.Null(plain["tools"]);
        Assert.Null(plain["tool_choice"]);
    }

    [Theory]
    [InlineData(401, """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}""", GenerationErrorKind.Unauthorized)]
    [InlineData(429, """{"type":"error","error":{"type":"rate_limit_error","message":"slow down"}}""", GenerationErrorKind.QuotaOrRateLimited)]
    [InlineData(529, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""", GenerationErrorKind.ServerError)]
    [InlineData(404, """{"type":"error","error":{"type":"not_found_error","message":"model: claude-9"}}""", GenerationErrorKind.ModelNotFound)]
    public async Task A_refused_request_fails_with_the_services_reason_and_its_request_id(int status, string error, GenerationErrorKind kind)
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(error, Encoding.UTF8, "application/json"),
            Headers = { { "request-id", "req_err" } },
        });

        var ex = await Assert.ThrowsAsync<ChatClientException>(() => CollectAsync(new MessagesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")])));

        Assert.Equal((kind, status, "req_err"), (ex.Kind, ex.HttpStatus, ex.ProviderRequestId));
        Assert.Contains(JsonNode.Parse(error)!["error"]!["message"]!.GetValue<string>(), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_in_the_middle_of_the_stream_fails_the_request()
    {
        var handler = new FakeHandler(_ => Stream(Sse(
            """{"type":"message_start","message":{"usage":{"input_tokens":5,"output_tokens":1}}}""",
            """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""")));

        var ex = await Assert.ThrowsAsync<ChatClientException>(() => CollectAsync(new MessagesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")])));

        Assert.Equal(GenerationErrorKind.ServerError, ex.Kind);
    }

    [Fact]
    public async Task A_missing_model_named_in_the_stream_is_told_as_not_found()
    {
        var handler = new FakeHandler(_ => Stream(Sse(
            """{"type":"message_start","message":{"usage":{"input_tokens":5,"output_tokens":1}}}""",
            """{"type":"error","error":{"type":"not_found_error","message":"model: claude-9"}}""")));

        var ex = await Assert.ThrowsAsync<ChatClientException>(() => CollectAsync(new MessagesClient(new HttpClient(handler), new ChatClientOptions()), new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "问")])));

        Assert.Equal(GenerationErrorKind.ModelNotFound, ex.Kind);
    }

    [Fact]
    public async Task The_protocol_client_sends_each_request_to_the_adapter_of_its_model()
    {
        var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/messages", StringComparison.Ordinal)
            ? Stream(Sse(AnswerStream))
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: {\"choices\":[{\"delta\":{\"content\":\"好\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n", Encoding.UTF8, "text/event-stream") });
        var client = new ProtocolChatClient(new ChatCompletionsClient(new HttpClient(handler), new ChatClientOptions()), new MessagesClient(new HttpClient(handler), new ChatClientOptions()));
        var compatible = Claude with { Protocol = ChatProtocol.ChatCompletions, BaseUrl = "https://api.example.com/v1" };

        await foreach (var _ in client.StreamAsync(new ChatRequest(Claude, [new ChatTurn(ChatRole.User, "a")]), "k", Ct))
        {
        }

        await foreach (var _ in client.StreamAsync(new ChatRequest(compatible, [new ChatTurn(ChatRole.User, "b")]), "k", Ct))
        {
        }

        Assert.Equal(["https://api.anthropic.com/v1/messages", "https://api.example.com/v1/chat/completions"], handler.Requests.Select(r => r.Uri.ToString()));
    }

    /// <summary>Caching step 3 (architecture §18.5): the request's points become marks, with the connection's lifetime.</summary>
    [Fact]
    public void Cache_points_mark_the_instructions_and_the_ends_of_the_marked_turns_for_an_hour()
    {
        var request = new ChatRequest(Claude,
        [
            new ChatTurn(ChatRole.System, "指令"),
            new ChatTurn(ChatRole.User, "祖先问"),
            new ChatTurn(ChatRole.Assistant, "祖先答"),
            new ChatTurn(ChatRole.User, "本会话问"),
            new ChatTurn(ChatRole.Assistant, "本会话答"),
            new ChatTurn(ChatRole.User, "<app-notes>…</app-notes>\n\n新问题"),
        ])
        { CachePoints = [0, 2, 4] };

        var body = MessagesClient.Body(request);

        var system = body["system"]!.AsArray();
        Assert.Equal("指令", system[0]!["text"]!.GetValue<string>());
        Assert.Equal("1h", system[0]!["cache_control"]!["ttl"]!.GetValue<string>());
        var marked = body["messages"]!.AsArray().Select(m => m!["content"]!.AsArray().Any(b => b!["cache_control"] is not null)).ToList();
        Assert.Equal([false, true, false, true, false], marked);
        Assert.DoesNotContain("__turn", body.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void In_a_run_the_mark_of_a_joined_turn_lands_on_its_own_last_block()
    {
        var request = new ChatRequest(Claude,
        [
            new ChatTurn(ChatRole.System, "指令"),
            new ChatTurn(ChatRole.User, "问"),
            new ChatTurn(ChatRole.Assistant, string.Empty) { ToolCalls = [new ChatToolCall("t1", "a", "{}")] },
            new ChatTurn(ChatRole.Tool, "结果") { ToolCallId = "t1" },
            new ChatTurn(ChatRole.User, "<app-notes>还剩 2 轮</app-notes>"),
        ])
        { CachePoints = [0, 3, 4] };

        var last = MessagesClient.Body(request)["messages"]!.AsArray()[^1]!["content"]!.AsArray();

        Assert.Equal(["tool_result", "text"], last.Select(b => b!["type"]!.GetValue<string>()));
        Assert.NotNull(last[0]!["cache_control"]);
        Assert.NotNull(last[1]!["cache_control"]);
    }

    /// <summary>
    /// D-052: a request that sends tool_choice none (R8) misses the messages cache, which the change of tool_choice drops, so
    /// a mark there would only write the messages again at the writing price (twice the input price for an hour). Only the
    /// instructions, which the tools open, are marked.
    /// </summary>
    [Fact]
    public void A_request_with_none_to_call_marks_only_the_instructions()
    {
        var tools = new[] { new ChatTool("search_attachments", "检索附件", """{"type":"object","properties":{"query":{"type":"string"}}}""") };
        ChatTurn[] turns =
        [
            new(ChatRole.System, "指令"),
            new(ChatRole.User, "问"),
            new(ChatRole.Assistant, string.Empty) { ToolCalls = [new ChatToolCall("t1", "search_attachments", """{"query":"q"}""")] },
            new(ChatRole.Tool, "结果") { ToolCallId = "t1" },
            new(ChatRole.User, "<app-notes>请直接回答</app-notes>"),
        ];

        var none = MessagesClient.Body(new ChatRequest(Claude, turns) { WithheldTools = tools, CachePoints = [0, 3, 4] });
        var auto = MessagesClient.Body(new ChatRequest(Claude, turns) { Tools = tools, CachePoints = [0, 3, 4] });

        Assert.Equal("none", none["tool_choice"]!["type"]!.GetValue<string>());
        Assert.NotNull(none["system"]!.AsArray()[0]!["cache_control"]);
        Assert.DoesNotContain("cache_control", none["messages"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("cache_control", auto["messages"]!.ToJsonString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CacheLifetime.FiveMinutes, true, true, false)]
    [InlineData(CacheLifetime.Off, true, false, false)]
    [InlineData(CacheLifetime.OneHour, false, false, false)]
    public void Five_minutes_is_the_protocols_default_and_off_or_a_model_without_caching_sends_no_marks(CacheLifetime lifetime, bool caching, bool marked, bool hour)
    {
        var model = Claude with { Capabilities = Claude.Capabilities with { PromptCaching = caching } };
        var request = new ChatRequest(model with { CacheLifetime = lifetime }, [new ChatTurn(ChatRole.System, "指令"), new ChatTurn(ChatRole.User, "问")]) { CachePoints = [0] };

        var json = MessagesClient.Body(request).ToJsonString();

        Assert.Equal(marked, json.Contains("cache_control", StringComparison.Ordinal));
        Assert.Equal(hour, json.Contains("\"ttl\"", StringComparison.Ordinal));
    }
}
