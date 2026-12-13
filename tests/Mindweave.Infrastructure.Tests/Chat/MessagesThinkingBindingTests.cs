using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Defect F13 (docs/reviews/f13-20261212): a thinking block sent back in a run on Messages is checked by the service against
/// the conversation it came from: the system prompt, the tools and every message before it must be what they were when it
/// was written, or the request is refused with HTTP 400 ("The block is bound to a different conversation"). A run changes
/// its tools and instructions on purpose: 检索附件 joins once a result is not sent whole (requirements §10.4.4), and a tool
/// that fails three times in a row is no longer offered. The real store, runner, tools and Messages adapter, against a
/// stand-in for the service that applies that check with its own reading of the request.
/// </summary>
public class MessagesThinkingBindingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSettingsInput Claude = new(
        "claude", "https://api.anthropic.com/v1", "claude-opus-5-5", "sk-ant-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.Messages) with { ToolCalls = true, ReasoningOutput = true, PromptCaching = true })
    {
        Protocol = ChatProtocol.Messages,
        CacheLifetime = CacheLifetime.FiveMinutes,
    };

    /// <summary>Control: a result sent whole changes nothing before the thinking, which goes back and is accepted.</summary>
    [Fact]
    public async Task Control_thinking_goes_back_when_nothing_before_it_changed()
    {
        var service = new Service("read_ledger", calls: 1);
        var answer = await AskAsync(service, new Ledger(entries: 3));

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorDetail}\n{service.Log()}");
        Assert.Equal(1, service.Replayed);
    }

    /// <summary>The probe's case: a long result is cut, 检索附件 joins the tools and the instructions, and the run still answers.</summary>
    [Fact]
    public async Task A_run_whose_result_is_cut_answers_after_检索附件_joins()
    {
        var service = new Service("read_ledger", calls: 1);
        var answer = await AskAsync(service, new Ledger(entries: 75));

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorDetail}\n{service.Log()}");
        Assert.Contains(SearchAttachmentsTool.ToolName, service.ToolsOfLast);
    }

    /// <summary>A tool withdrawn after three failures in a row leaves the tools; the run still answers.</summary>
    [Fact]
    public async Task A_run_answers_after_a_tool_is_withdrawn()
    {
        // Three failures in a row withdraw a tool (AnswerRunner.MaxConsecutiveFailures).
        var service = new Service("flaky", calls: 3);
        var answer = await AskAsync(service, new Ledger(entries: 3), new Flaky());

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorDetail}\n{service.Log()}");
        Assert.DoesNotContain("flaky", service.ToolsOfLast);
    }

    private static async Task<Message> AskAsync(Service service, params ITool[] tools)
    {
        using var http = new HttpClient(service);
        var client = new ProtocolChatClient(new ChatCompletionsClient(http, new ChatClientOptions()), new MessagesClient(http, new ChatClientOptions()));
        await using var h = await ChatHarness.StartAsync(client: client, model: Claude, tools: tools);
        var sent = await h.Conversations.StartAsync(h.Workspace, "请用工具读第 1 册，然后回答。", Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 20_000);
    }

    /// <summary>One volume of numbered entries; 75 of them are longer than a result sent whole, as in the probe.</summary>
    private sealed class Ledger(int entries) : ITool
    {
        public string Name => "read_ledger";

        public string DisplayName => "read_ledger";

        public string Description => "Reads one volume of the ledger.";

        public string ParametersSchema => """{"type":"object","properties":{"volume":{"type":"integer"}},"required":["volume"]}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => string.Empty;

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            var text = new StringBuilder("Ledger volume 1\n");
            for (var i = 1; i <= entries; i++)
            {
                text.Append(CultureInfo.InvariantCulture, $"Entry 1-{i}: in year {1820 + (i % 90)} the train from station {i * 7 % 41} to station {(i * 11 + 1) % 37} carried {i * 37 % 900} passengers.\n");
            }

            return Task.FromResult(new ToolOutput(text.ToString(), "volume 1", ResourceProvenance.Workspace, []));
        }
    }

    /// <summary>A tool that always fails.</summary>
    private sealed class Flaky : ITool
    {
        public string Name => "flaky";

        public string DisplayName => "flaky";

        public string Description => "Fails.";

        public string ParametersSchema => """{"type":"object","properties":{}}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => string.Empty;

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken) =>
            throw new ToolFailureException("broken");
    }

    /// <summary>
    /// A stand-in for the Messages service with thinking on. While the request may call <c>tool</c> and carries fewer than
    /// <c>calls</c> results, the "model" thinks and calls it; then it answers in text. Each signature it hands out is bound
    /// to the request's system prompt, tools and messages (thinking blocks and cache marks left out, as the service's check
    /// leaves them out); a thinking block sent back whose conversation before it differs is refused as the service refuses it.
    /// </summary>
    private sealed class Service(string tool, int calls) : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _bound = [];
        private readonly List<string> _log = [];

        public int Replayed { get; private set; }

        public IReadOnlyList<string> ToolsOfLast { get; private set; } = [];

        public string Log() => string.Join("\n", _log);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            if (body["tools"] is not JsonArray { Count: > 0 } tools)
            {
                // A title or other request outside the run.
                return Text("标题");
            }

            lock (_log)
            {
                ToolsOfLast = [.. tools.Select(t => t!["name"]!.GetValue<string>())];
                var messages = body["messages"]!.AsArray();
                for (var i = 0; i < messages.Count; i++)
                {
                    foreach (var block in messages[i]!["content"] as JsonArray ?? [])
                    {
                        if (block?["type"]?.GetValue<string>() != "thinking")
                        {
                            continue;
                        }

                        Replayed++;
                        var signature = block["signature"]!.GetValue<string>();
                        if (!_bound.TryGetValue(signature, out var bound) || bound != Conversation(body, i))
                        {
                            _log.Add($"#{_log.Count + 1} refused: messages.{i} {signature}; tools {string.Join(",", ToolsOfLast)}");
                            return Refused($"messages.{i}.content.0: Invalid `signature` in `thinking` block. The block is bound to a different conversation.");
                        }
                    }
                }

                var results = messages.SelectMany(m => m!["content"] as JsonArray ?? []).Count(b => b?["type"]?.GetValue<string>() == "tool_result");
                var offered = ToolsOfLast.Contains(tool) && body["tool_choice"]?["type"]?.GetValue<string>() == "auto";
                if (offered && results < calls)
                {
                    var issued = $"sig-{_bound.Count + 1}";
                    _bound[issued] = Conversation(body, messages.Count);
                    _log.Add($"#{_log.Count + 1} calls {tool} with {issued}; tools {string.Join(",", ToolsOfLast)}");
                    return Stream(
                        """{"type":"message_start","message":{"usage":{"input_tokens":10,"output_tokens":1}}}""",
                        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
                        """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"读一册。"}}""",
                        "{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"signature_delta\",\"signature\":\"" + issued + "\"}}",
                        """{"type":"content_block_stop","index":0}""",
                        "{\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"tool_use\",\"id\":\"toolu_" + _bound.Count + "\",\"name\":\"" + tool + "\",\"input\":{}}}",
                        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"volume\":1}"}}""",
                        """{"type":"content_block_stop","index":1}""",
                        """{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}""",
                        """{"type":"message_stop"}""");
                }

                _log.Add($"#{_log.Count + 1} answers; tools {string.Join(",", ToolsOfLast)}");
                return Text("站 7。");
            }
        }

        /// <summary>The conversation before message <paramref name="end"/>: system text, tools and messages, without thinking or cache marks.</summary>
        private static string Conversation(JsonObject body, int end)
        {
            static JsonNode? Clean(JsonNode? node)
            {
                switch (node)
                {
                    case JsonObject o:
                        var copy = new JsonObject();
                        foreach (var (key, value) in o.Where(p => p.Key != "cache_control"))
                        {
                            copy[key] = Clean(value);
                        }

                        return copy;
                    case JsonArray a:
                        return new JsonArray([.. a.Where(b => b is not JsonObject { } block || block["type"]?.GetValue<string>() is not ("thinking" or "redacted_thinking")).Select(Clean)]);
                    default:
                        return node?.DeepClone();
                }
            }

            var system = body["system"] switch
            {
                JsonArray parts => string.Concat(parts.Select(p => p!["text"]!.GetValue<string>())),
                JsonValue text => text.GetValue<string>(),
                _ => string.Empty,
            };
            var tools = new JsonArray([.. body["tools"]!.AsArray().OrderBy(t => t!["name"]!.GetValue<string>(), StringComparer.Ordinal).Select(Clean)]);
            var messages = new JsonArray([.. body["messages"]!.AsArray().Take(end).Select(Clean)]);
            return system + "\n" + tools.ToJsonString() + "\n" + messages.ToJsonString();
        }

        private static HttpResponseMessage Text(string text) => Stream(
            """{"type":"message_start","message":{"usage":{"input_tokens":10,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            "{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"" + text + "\"}}",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":12}}""",
            """{"type":"message_stop"}""");

        private static HttpResponseMessage Refused(string message) =>
            new(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["message"] = message } }.ToJsonString(),
                    Encoding.UTF8,
                    "application/json"),
                Headers = { { "request-id", "req_refused" } },
            };

        private static HttpResponseMessage Stream(params string[] events) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Concat(events.Select(e => $"event: x\ndata: {e}\n\n")), Encoding.UTF8, "text/event-stream"),
                Headers = { { "request-id", "req_ok" } },
            };
    }
}
