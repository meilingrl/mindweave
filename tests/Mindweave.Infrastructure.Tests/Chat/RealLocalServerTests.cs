using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// A model server on this machine (Ollama, LM Studio), the way the product talks to one: no key, the address the
/// "Add a server on this computer" entry fills in, and the capabilities and context the server itself reports. Opt-in:
/// <c>MINDWEAVE_REAL_API_URL=http://localhost:11434/v1 MINDWEAVE_REAL_API_MODEL=qwen3:4b dotnet test --filter
/// "Category=RealApi&amp;FullyQualifiedName~RealLocalServer"</c>. A local server is free; no key is read or sent.
/// Checks of the unverified sweep of 2026-12-08: connections-0.6.42-2, reasoning-0.8.21-1 and -2, and which protocols the
/// server speaks.
/// </summary>
[Trait("Category", "RealApi")]
public class RealLocalServerTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Gate() =>
        Assert.SkipWhen(
            Url is null || Model is null || !Uri.TryCreate(Url, UriKind.Absolute, out var uri) || !uri.IsLoopback,
            "Set MINDWEAVE_REAL_API_URL to a server on this machine and MINDWEAVE_REAL_API_MODEL to one of its models.");

    private static HttpClient Http(Capture? capture = null) =>
        new(capture ?? (HttpMessageHandler)ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };

    private static ProtocolChatClient ProductClient() =>
        new(new ChatCompletionsClient(Http(), new ChatClientOptions()), new MessagesClient(Http(), new ChatClientOptions()), new ResponsesClient(Http(), new ChatClientOptions()));

    private static readonly ChatTool YearTool = new(
        "lookup_year",
        "Looks up the year of one railway event. Takes one event per call.",
        """{"type":"object","properties":{"event":{"type":"string"}},"required":["event"]}""");

    /// <summary>
    /// connections-0.6.42-2: the whole way through the product's services. The models are listed and the chosen one is
    /// described by the server (capabilities, context) with no key, the connection is saved with what the server said, and a
    /// question gets an answer through a run with one tool step.
    /// </summary>
    [Fact]
    public async Task A_connection_to_the_local_server_lists_describes_and_answers_with_a_tool_step()
    {
        Gate();
        var tool = new RecordingYearTool();
        var recorder = new Recorder(ProductClient());
        await using var h = await ChatHarness.StartAsync(configure: false, client: recorder, tools: [tool]);

        var models = await h.Models.DiscoverModelsAsync(null, Url!, null, Ct);
        var details = await h.Models.DescribeModelAsync(null, Url!, null, Model!, Ct);
        Report($"listed {models.Count} models: {string.Join(", ", models)}");
        Report($"described: {details?.Capabilities}, context {details?.ContextWindowTokens}");
        Assert.Contains(Model!, models);
        Assert.NotNull(details?.Capabilities);
        Assert.True(details.Capabilities.ToolCalls, "The server did not say the model takes tools.");

        await h.Models.SaveAsync(new ModelSettingsInput("local", Url!, Model!, null, details.ContextWindowTokens, details.Capabilities), Ct);
        var sent = await h.Conversations.StartAsync(h.Workspace, "Use the lookup_year tool to find the year of the first steam locomotive run, then answer with that year only.", Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 300_000);

        var asked = recorder.Requests.Where(Testing.FakeChatClient.IsAnswer).ToList();
        Report($"run: {answer.State}, {asked.Count} answer requests, tool calls {tool.Calls}, key sent {recorder.KeysSent.Any(k => k.Length > 0)}; '{Short(answer.Text)}' {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.True(tool.Calls > 0, "The tool was not called.");
        Assert.Contains("1804", answer.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(recorder.KeysSent, k => k.Length > 0);
    }

    /// <summary>
    /// reasoning-0.8.21-2: a reply's reasoning that came in <c>reasoning</c> goes back with its tool calls in that field, and
    /// the server takes the request and answers from the tool's result. The bodies on the wire are read, not the turns.
    /// </summary>
    [Fact]
    public async Task Reasoning_sent_back_with_tool_calls_is_accepted()
    {
        Gate();
        var capture = new Capture();
        var client = new ChatCompletionsClient(Http(capture), new ChatClientOptions());
        var user = new ChatTurn(ChatRole.User, "Use lookup_year to find the year of the first steam locomotive run, then answer with that year only.");
        var first = await SendAsync(client, new ChatRequest(Snapshot(), [user]) { Tools = [YearTool] });
        Report($"first reply: {first.Calls.Count} calls ({string.Join("; ", first.Calls.Select(c => c.Arguments))}), streamed reasoning {first.Reasoning.Length} chars, reasoning with the calls {first.ToolReasoning?.Length ?? 0} chars in field '{first.ReasoningState ?? "reasoning_content"}'");
        Assert.NotEmpty(first.Calls);
        Assert.False(string.IsNullOrEmpty(first.ToolReasoning), "The reply with the calls brought no reasoning to send back.");

        var turns = new List<ChatTurn>
        {
            user,
            new(ChatRole.Assistant, first.Text) { ToolCalls = first.Calls, Reasoning = first.ToolReasoning, ReasoningState = first.ReasoningState },
        };
        turns.AddRange(first.Calls.Select(c => new ChatTurn(ChatRole.Tool, "The first steam locomotive ran in 1804 (Trevithick, Penydarren).") { ToolCallId = c.Id }));
        var second = await SendAsync(client, new ChatRequest(Snapshot(), turns) { Tools = [YearTool] });

        var body = JsonNode.Parse(capture.Bodies[^1])!;
        var assistant = body["messages"]!.AsArray().OfType<JsonObject>().Single(m => (string?)m["role"] == "assistant");
        var fields = string.Join(", ", assistant.Select(p => p.Key));
        Report($"second request: HTTP {(int)capture.Statuses[^1]}, assistant message fields [{fields}]; reply '{Short(second.Text)}', {second.Calls.Count} calls, completed {second.Completed}");
        Assert.Equal(System.Net.HttpStatusCode.OK, capture.Statuses[^1]);
        Assert.True(assistant.ContainsKey(first.ReasoningState ?? "reasoning_content"), fields);
        Assert.True(second.Completed, "The second request did not finish.");
        Assert.Contains("1804", second.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// reasoning-0.8.21-1: what the thinking fold shows, through a whole answer in the product's services. Reasoning arrives
    /// in the answer in progress (<see cref="LiveAnswer"/>) apart from the text, the stage goes through thinking before
    /// writing, and when the answer ends the reasoning is gone: not in the text, not in the saved message.
    /// </summary>
    [Fact]
    public async Task Reasoning_reaches_the_answer_in_progress_apart_from_its_text_and_is_not_kept()
    {
        Gate();
        await using var h = await ChatHarness.StartAsync(
            client: ProductClient(),
            model: new ModelSettingsInput("local", Url!, Model!, null, Capabilities: Snapshot().Capabilities));

        var sent = await h.Conversations.StartAsync(h.Workspace, "In two sentences: why did early railways use steam?", Ct);
        var live = h.Conversations.Observe(sent.Answer!.Value);
        Assert.NotNull(live);
        var stages = new List<AnswerStage>();
        var mostReasoning = string.Empty;
        var textWhileReasoning = string.Empty;
        var gate = new Lock();
        void Seen(object? sender, EventArgs e)
        {
            var now = live.Snapshot();
            lock (gate)
            {
                if (stages.Count == 0 || stages[^1] != now.Stage)
                {
                    stages.Add(now.Stage);
                }

                if (now.Reasoning.Length > mostReasoning.Length)
                {
                    mostReasoning = now.Reasoning;
                    textWhileReasoning = now.Text;
                }
            }
        }

        live.Changed += Seen;
        Seen(null, EventArgs.Empty);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 300_000);
        live.Changed -= Seen;
        var after = live.Snapshot();

        string[] probes;
        lock (gate)
        {
            probes = [.. mostReasoning.Split(['.', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(s => s.Length >= 25).Take(3)];
            Report($"stages {string.Join(" > ", stages)}; reasoning seen {mostReasoning.Length} chars ('{Short(mostReasoning)}'); answer {answer.State}, {answer.Text.Length} chars ('{Short(answer.Text)}'); reasoning after the end {after.Reasoning.Length} chars");
        }

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.NotEmpty(mostReasoning);
        Assert.Contains(AnswerStage.Thinking, stages);
        Assert.Contains(AnswerStage.Writing, stages);
        Assert.True(stages.IndexOf(AnswerStage.Thinking) < stages.IndexOf(AnswerStage.Writing), string.Join(" > ", stages));
        Assert.Empty(after.Reasoning);
        Assert.DoesNotContain("<think", answer.Text, StringComparison.OrdinalIgnoreCase);
        var saved = JsonSerializer.Serialize(answer.Blocks);
        Assert.All(probes, p => Assert.DoesNotContain(p, answer.Text, StringComparison.Ordinal));
        Assert.All(probes, p => Assert.DoesNotContain(JsonEncodedText.Encode(p).ToString(), saved, StringComparison.Ordinal));
        Report($"text while the reasoning was longest: {textWhileReasoning.Length} chars; {probes.Length} reasoning sentences looked for in the saved answer, none found");
    }

    /// <summary>
    /// Which of the three protocols the server speaks, each through the product's own adapter at the same address: a short
    /// streamed answer, its reasoning, and one tool call. Reports every protocol; passes when Chat Completions, the one the
    /// "Add a server on this computer" entry chooses, works.
    /// </summary>
    [Fact]
    public async Task Which_protocols_the_server_speaks()
    {
        Gate();
        var outcomes = new Dictionary<ChatProtocol, bool>();
        foreach (var protocol in new[] { ChatProtocol.ChatCompletions, ChatProtocol.Responses, ChatProtocol.Messages })
        {
            var client = ProductClient();
            try
            {
                var plain = await SendAsync(client, new ChatRequest(Snapshot(protocol), [new ChatTurn(ChatRole.User, "Say hello in five words.")]));
                var tool = await SendAsync(client, new ChatRequest(Snapshot(protocol), [new ChatTurn(ChatRole.User, "Use lookup_year to find the year of the first steam locomotive run.")]) { Tools = [YearTool] });
                outcomes[protocol] = plain.Completed && plain.Text.Length > 0;
                Report($"{protocol}: answer '{Short(plain.Text)}' (completed {plain.Completed}, reasoning {plain.Reasoning.Length} chars, {plain.Usage}); tool request: {tool.Calls.Count} calls ({string.Join("; ", tool.Calls.Select(c => $"{c.Name} {c.Arguments}"))}), reasoning with them {tool.ToolReasoning?.Length ?? 0} chars, state {(tool.ReasoningState is null ? "none" : tool.ReasoningState.Length + " chars")}");
            }
            catch (ChatClientException ex)
            {
                outcomes[protocol] = false;
                Report($"{protocol}: failed, {ex.Kind}: {Short(ex.Message)}");
            }
        }

        Assert.True(outcomes[ChatProtocol.ChatCompletions], "Chat Completions did not answer.");
    }

    private static ModelSnapshot Snapshot(ChatProtocol protocol = ChatProtocol.ChatCompletions) => new(
        "local", Url!, protocol, Model!, "local", 8_192,
        ModelCapabilities.DefaultsFor(protocol) with { ToolCalls = true, ReasoningOutput = true });

    private sealed record Reply(string Text, string Reasoning, IReadOnlyList<ChatToolCall> Calls, string? ToolReasoning, string? ReasoningState, bool Completed, ChatStreamEvent.Usage? Usage);

    private static async Task<Reply> SendAsync(IChatClient client, ChatRequest request)
    {
        var text = new System.Text.StringBuilder();
        var reasoning = new System.Text.StringBuilder();
        var calls = new List<ChatToolCall>();
        string? toolReasoning = null;
        string? state = null;
        var completed = false;
        ChatStreamEvent.Usage? usage = null;
        await foreach (var item in client.StreamAsync(request, string.Empty, Ct))
        {
            switch (item)
            {
                case ChatStreamEvent.TextDelta d:
                    text.Append(d.Text);
                    break;
                case ChatStreamEvent.ReasoningDelta r:
                    reasoning.Append(r.Text);
                    break;
                case ChatStreamEvent.ToolCalls t:
                    calls.AddRange(t.Calls);
                    toolReasoning = t.Reasoning;
                    state = t.ReasoningState;
                    break;
                case ChatStreamEvent.Completed c:
                    completed = !c.Truncated;
                    break;
                case ChatStreamEvent.Usage u:
                    usage = u;
                    break;
            }
        }

        return new Reply(text.ToString(), reasoning.ToString(), calls, toolReasoning, state, completed, usage);
    }

    private static string Short(string text) => text.Length <= 160 ? text.ReplaceLineEndings(" ") : text[..160].ReplaceLineEndings(" ") + "…";

    private static void Report(string line)
    {
        line = $"[{Model}] {line}";
        TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }

    /// <summary>Keeps each request body and response status as they cross the wire.</summary>
    private sealed class Capture() : DelegatingHandler(ChatCompletionsClient.CreateHandler())
    {
        public List<string> Bodies { get; } = [];

        public List<System.Net.HttpStatusCode> Statuses { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            var response = await base.SendAsync(request, cancellationToken);
            Statuses.Add(response.StatusCode);
            return response;
        }
    }

    private sealed class Recorder(IChatClient inner) : IChatClient
    {
        public System.Collections.Concurrent.ConcurrentQueue<ChatRequest> Requests { get; } = new();

        public System.Collections.Concurrent.ConcurrentQueue<string> KeysSent { get; } = new();

        public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            KeysSent.Enqueue(apiKey);
            return inner.StreamAsync(request, apiKey, cancellationToken);
        }

        public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) => inner.ListModelsAsync(baseUrl, apiKey, cancellationToken);

        public Task<ModelDetails?> DescribeModelAsync(string baseUrl, string apiKey, string model, CancellationToken cancellationToken) => inner.DescribeModelAsync(baseUrl, apiKey, model, cancellationToken);
    }

    private sealed class RecordingYearTool : ITool
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public string Name => "lookup_year";

        public string DisplayName => "lookup_year";

        public string Description => "Looks up the year of a railway event.";

        public string ParametersSchema => """{"type":"object","properties":{"event":{"type":"string"}},"required":["event"]}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => arguments.TryGetProperty("event", out var e) ? e.ToString() : string.Empty;

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new ToolOutput("The first steam locomotive ran in 1804 (Trevithick, Penydarren).", "1804", ResourceProvenance.Workspace, []));
        }
    }
}
