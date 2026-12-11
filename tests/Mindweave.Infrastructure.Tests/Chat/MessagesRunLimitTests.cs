using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P4-1 and its 1.0 follow-up: every request of a run on a Messages connection that offers no tool while its
/// history holds the run's calls, the one after a limit and the one after every tool was withdrawn (requirements §10.4.4,
/// how a run proceeds, item 3: "the model answers from the results it has"; item 4: a tool that errors 3 times in a row is
/// no longer offered). The real store, coordinator, tools and Messages adapter, against a stand-in for the Messages service
/// that applies one rule of that service: a request whose history has <c>tool_use</c> or <c>tool_result</c> blocks must
/// define <c>tools</c>, or it is refused with HTTP 400.
/// </summary>
public class MessagesRunLimitTests
{
    private const string Material = "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明：瓦特改良了蒸汽机。\n\n第三段讲信号灯。";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSettingsInput Claude = new(
        "claude", "https://api.anthropic.com/v1", "claude-opus-5-5", "sk-ant-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.Messages) with { ToolCalls = true })
    {
        Protocol = ChatProtocol.Messages,
    };

    /// <summary>Control: the same service and the same run, ending before any limit. It passes, so the stand-in and the harness are sound.</summary>
    [Fact]
    public async Task Control_a_run_on_Messages_that_ends_before_its_limits_is_answered()
    {
        var service = new MessagesService { AnswersAfterResults = 1 };
        using var http = new HttpClient(service);
        await using var h = await ChatHarness.StartAsync(client: Client(http), model: Claude);

        var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}\n{service.Log()}");
        Assert.Equal("瓦特改良了蒸汽机。", answer.Text);
        Assert.Equal(2, service.Runs.Count);
        Assert.All(service.Runs, r => Assert.True(r.DefinesTools));
    }

    /// <summary>The request after the limit keeps the tool history, so it defines the tools with none to call; the service answers it.</summary>
    [Fact]
    public async Task A_run_on_Messages_that_reaches_its_request_limit_answers_from_the_results_it_has()
    {
        var service = new MessagesService();
        using var http = new HttpClient(service);
        await using var h = await ChatHarness.StartAsync(client: Client(http), model: Claude);
        await h.ToolSettings.SetLimitsAsync(RunLimits.Default with { ModelRequests = 2 }, Ct);

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        // What the user would do next if the answer failed: retry.
        var retried = "not retried";
        if (answer.State == MessageState.Failed)
        {
            var retry = await h.Conversations.RetryAsync(conversation, answer.Id, Ct);
            Assert.True(retry.Accepted, retry.Rejection?.ToString());
            var second = await h.WaitForAnswerAsync(retry.Answer!.Value);
            retried = $"{second.State}: {second.ErrorKind} {second.ErrorDetail}";
        }

        Assert.True(
            answer.State == MessageState.Complete,
            $"The answer ended as {answer.State}: {answer.ErrorKind} {answer.ErrorDetail}\nThe retry ended as {retried}\nRequests of the run, in order:\n{service.Log()}");
        Assert.Equal("瓦特改良了蒸汽机。", answer.Text);
    }

    /// <summary>Every tool of the run is withdrawn after three failures in a row and no limit is reached; the next request still keeps the tool history.</summary>
    [Fact]
    public async Task A_run_on_Messages_whose_every_tool_is_withdrawn_answers_from_the_results_it_has()
    {
        // {"part": 1} has no query, so search_attachments fails each time and is withdrawn after the third call.
        var service = new MessagesService { ToolInput = "{\"part\": 1}" };
        using var http = new HttpClient(service);
        await using var h = await ChatHarness.StartAsync(client: Client(http), model: Claude);

        var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.True(
            answer.State == MessageState.Complete,
            $"The answer ended as {answer.State}: {answer.ErrorKind} {answer.ErrorDetail}\nRequests of the run, in order:\n{service.Log()}");
        Assert.Equal("瓦特改良了蒸汽机。", answer.Text);
        Assert.DoesNotContain(service.Runs, r => r.Status == 400);

        // Request 4 offers no tool, so it carries no allowance line (agent-loop.md L2): nothing after the results says tools may still be called.
        Assert.True(service.Runs.Count == 4, service.Log());
        Assert.DoesNotContain("[Allowance]", service.Runs[3].LastText, StringComparison.Ordinal);
        Assert.DoesNotContain("【额度】", service.Runs[3].LastText, StringComparison.Ordinal);
    }

    private static ProtocolChatClient Client(HttpClient http) =>
        new(new ChatCompletionsClient(http, new ChatClientOptions()), new MessagesClient(http, new ChatClientOptions()));

    private static async Task<(ConversationId Conversation, Message Answer)> AskWithAttachmentAsync(ChatHarness h, string question)
    {
        var resource = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), Material, Ct)).Resource!.Resource.Id;
        var sent = await h.Conversations.StartAsync(h.Workspace, question, [resource], null, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return (sent.Conversation, await h.WaitForAnswerAsync(sent.Answer!.Value));
    }

    /// <summary>
    /// A stand-in for the Messages service. It refuses a request with tool blocks and no tools, as the real service is reported
    /// to. Otherwise the "model" searches the attachments while it may call tools (until it has seen
    /// <see cref="AnswersAfterResults"/> results, when set), and answers in text when none are.
    /// </summary>
    private sealed class MessagesService : HttpMessageHandler
    {
        private int _calls;

        /// <summary>The model answers once the request carries this many tool results; null: it searches whenever it may.</summary>
        public int? AnswersAfterResults { get; init; }

        /// <summary>The input of each tool call the model makes.</summary>
        public string ToolInput { get; init; } = "{\"query\":\"蒸汽机\"}";

        /// <summary>
        /// The requests that belong to a run (they define tools or carry tool blocks), in order, with the text of the last message:
        /// what the request adds after the results.
        /// </summary>
        public List<(bool DefinesTools, int ToolUses, int ToolResults, int Status, string LastText)> Runs { get; } = [];

        public string Log() => string.Join("\n", Runs.Select((r, i) =>
            $"  {i + 1}. tools defined: {r.DefinesTools}, tool_use blocks: {r.ToolUses}, tool_result blocks: {r.ToolResults} -> HTTP {r.Status}"));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.EndsWith("/messages", request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            var blocks = body["messages"]!.AsArray()
                .SelectMany(m => m!["content"] as JsonArray ?? [])
                .Select(b => b?["type"]?.GetValue<string>())
                .ToList();
            var uses = blocks.Count(t => t == "tool_use");
            var results = blocks.Count(t => t == "tool_result");
            var definesTools = body["tools"] is JsonArray { Count: > 0 };
            var last = body["messages"]!.AsArray()[^1]!["content"];
            var lastText = last is JsonArray parts
                ? string.Concat(parts.Where(b => b?["type"]?.GetValue<string>() == "text").Select(b => b!["text"]!.GetValue<string>()))
                : last?.GetValue<string>() ?? string.Empty;

            if (uses + results > 0 && !definesTools)
            {
                lock (Runs)
                {
                    Runs.Add((definesTools, uses, results, 400, lastText));
                }

                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent(
                        """{"type":"error","error":{"type":"invalid_request_error","message":"Requests which include `tool_use` or `tool_result` blocks must define tools."}}""",
                        Encoding.UTF8,
                        "application/json"),
                    Headers = { { "request-id", "req_refused" } },
                };
            }

            if (definesTools || uses + results > 0)
            {
                lock (Runs)
                {
                    Runs.Add((definesTools, uses, results, 200, lastText));
                }
            }

            // tool_choice "none": the model cannot call the tools it is shown.
            var mayCall = definesTools && body["tool_choice"]?["type"]?.GetValue<string>() != "none";
            if (mayCall && (AnswersAfterResults is not { } enough || results < enough))
            {
                var id = Interlocked.Increment(ref _calls);
                return Stream(
                    """{"type":"message_start","message":{"usage":{"input_tokens":10,"output_tokens":1}}}""",
                    "{\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"tool_use\",\"id\":\"toolu_" + id + "\",\"name\":\"search_attachments\",\"input\":{}}}",
                    "{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"input_json_delta\",\"partial_json\":" + JsonValue.Create(ToolInput).ToJsonString() + "}}",
                    """{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}""",
                    """{"type":"message_stop"}""");
            }

            return Stream(
                """{"type":"message_start","message":{"usage":{"input_tokens":10,"output_tokens":1}}}""",
                """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
                """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"瓦特改良了蒸汽机。"}}""",
                """{"type":"content_block_stop","index":0}""",
                """{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":12}}""",
                """{"type":"message_stop"}""");
        }

        private static HttpResponseMessage Stream(params string[] events) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Concat(events.Select(e => $"event: x\ndata: {e}\n\n")), Encoding.UTF8, "text/event-stream"),
                Headers = { { "request-id", "req_ok" } },
            };
    }
}
