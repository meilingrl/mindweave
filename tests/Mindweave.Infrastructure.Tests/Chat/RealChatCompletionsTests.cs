using System.IO.Compression;
using System.Text.Json;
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
/// The capability presets on Chat Completions against real services (docs/design/model-capabilities.md §4 and
/// runs-and-tools.md §7): an image sent as a base64 data URL, an image and a tool in one request with the reasoning handed
/// back, independent calls in one streamed reply, and a whole run. Opt-in, a few short requests per profile:
/// <c>scripts/real-api.sh test &lt;profile&gt; RealChatCompletions</c>; the image checks need
/// <c>MINDWEAVE_REAL_API_IMAGES=1</c>. What each check saw (calls per reply, reasoning, tokens) is reported, and also
/// appended to the file <c>MINDWEAVE_REAL_REPORT</c> names.
/// </summary>
[Trait("Category", "RealApi")]
public class RealChatCompletionsTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");
    private static readonly string? Protocol = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_PROTOCOL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ModelSnapshot Snapshot() => new(
        "real", Url!, ChatProtocol.ChatCompletions, Model!, "real", 16_000,
        ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true, ImageInput = true, ReasoningOutput = true });

    private static ChatCompletionsClient Client() =>
        new(new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan }, new ChatClientOptions());

    private static void Gate() =>
        Assert.SkipWhen(
            Key is null || Url is null || Model is null || (Protocol is { Length: > 0 } p && p != "chat_completions"),
            "Run through scripts/real-api.sh test with a profile whose protocol is chat_completions.");

    private static void ImagesGate() =>
        Assert.SkipWhen(Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_IMAGES") != "1", "Set MINDWEAVE_REAL_API_IMAGES=1 for a model that sees images.");

    private static readonly ChatTool ColourTool = new(
        "record_colour",
        "Records the colour the user's image shows.",
        """{"type":"object","properties":{"colour":{"type":"string","description":"One English colour word"}},"required":["colour"]}""");

    private static readonly ChatTool YearTool = new(
        "lookup_year",
        "Looks up the year of one railway event. Takes one event per call.",
        """{"type":"object","properties":{"event":{"type":"string"}},"required":["event"]}""");

    /// <summary>The image goes as a base64 data URL, the only form Kimi K3 and Ollama take (model-capabilities §5).</summary>
    [Fact]
    public async Task An_image_sent_as_base64_is_seen()
    {
        Gate();
        ImagesGate();
        // Blue, not red: a model that never got the image tends to guess red.
        var reply = await SendAsync(new ChatRequest(Snapshot(), [new ChatTurn(ChatRole.User, "What single colour fills this image? Answer with one English word.", [new ChatImage("image/png", Square(0x10, 0x30, 0xE0))])]));

        Report($"image: '{Short(reply.Text)}', reasoning {reply.Reasoning.Length} chars, {reply.Usage}");
        Assert.Contains("blue", reply.Text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An image and a tool in the same request (DeepSeek: model-capabilities §4 item 1), then the call's result handed back
    /// with the reply's reasoning (runs-and-tools §7 items 1 and 2: DeepSeek and Kimi refuse a tool loop without it).
    /// </summary>
    [Fact]
    public async Task An_image_and_a_tool_in_one_request_and_the_result_handed_back_with_the_reasoning()
    {
        Gate();
        ImagesGate();
        var user = new ChatTurn(ChatRole.User, "Record the colour that fills this image with the record_colour tool, then tell me in one short sentence what you recorded.", [new ChatImage("image/png", RedSquare())]);
        var first = await SendAsync(new ChatRequest(Snapshot(), [user]) { Tools = [ColourTool] });

        var call = Assert.Single(first.Calls);
        Assert.Equal("record_colour", call.Name);
        Assert.True(call.ArgumentsValid, call.Arguments);
        Assert.Contains("red", call.Arguments, StringComparison.OrdinalIgnoreCase);

        var second = await SendAsync(new ChatRequest(Snapshot(),
        [
            user,
            new ChatTurn(ChatRole.Assistant, first.Text) { ToolCalls = first.Calls, Reasoning = first.ToolReasoning },
            new ChatTurn(ChatRole.Tool, "Recorded: red.") { ToolCallId = call.Id },
        ])
        { Tools = [ColourTool] });

        Report($"image+tool: call {call.Arguments}, reasoning with the call {first.ToolReasoning?.Length ?? 0} chars; then '{Short(second.Text)}', {first.Usage} / {second.Usage}");
        Assert.True(second.Completed, "The second request did not finish.");
        Assert.Empty(second.Calls);
        Assert.Contains("red", second.Text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Two independent calls asked for at once, streamed: every call comes out whole, with its own ID, whether the service
    /// sent them in one reply (with or without <c>index</c>) or one after another (runs-and-tools §7 items 2 and 4).
    /// </summary>
    [Fact]
    public async Task Independent_calls_stream_out_whole_with_their_own_ids()
    {
        Gate();
        var reply = await SendAsync(new ChatRequest(Snapshot(),
        [
            new ChatTurn(ChatRole.User, "Using lookup_year, find both the year of the first steam locomotive run and the year the Liverpool and Manchester Railway opened. The two lookups do not depend on each other: ask for both now, in this reply."),
        ])
        { Tools = [YearTool] });

        Report($"independent calls: {reply.Calls.Count} in the first reply ({string.Join("; ", reply.Calls.Select(c => c.Arguments))}), deltas {reply.Deltas}, {reply.Usage}");
        Assert.NotEmpty(reply.Calls);
        Assert.All(reply.Calls, c => Assert.True(c.ArgumentsValid && c.Name == "lookup_year", $"{c.Name} {c.Arguments}"));
        Assert.Equal(reply.Calls.Count, reply.Calls.Select(c => c.Id).Distinct().Count());
    }

    /// <summary>A whole run through the app: the model calls the tool, gets its result with its reasoning handed back, and answers.</summary>
    [Fact]
    public async Task A_run_calls_a_tool_and_answers_from_its_result()
    {
        Gate();
        var recorder = new Recorder(Client());
        var tool = new RecordingYearTool();
        await using var h = await ChatHarness.StartAsync(
            client: recorder,
            tools: [tool],
            model: new ModelSettingsInput("real", Url!, Model!, Key!, Capabilities: Snapshot().Capabilities) { Protocol = ChatProtocol.ChatCompletions });

        var sent = await h.Conversations.StartAsync(h.Workspace, "Use the lookup_year tool to find the year of the first steam locomotive run, then answer with that year only.", Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 180_000);

        var answers = recorder.Requests.Where(Testing.FakeChatClient.IsAnswer).ToList();
        Report($"run: {answer.State}, {answers.Count} answer requests, tool calls {tool.Calls}, reasoning handed back {answers.Skip(1).Any(r => r.Turns.Any(t => t.Reasoning is { Length: > 0 }))}; '{Short(answer.Text)}' {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.True(tool.Calls > 0, "The tool was not called.");
        Assert.Contains("1804", answer.Text, StringComparison.Ordinal);
    }

    private sealed record Reply(string Text, string Reasoning, IReadOnlyList<ChatToolCall> Calls, string? ToolReasoning, bool Completed, int Deltas, ChatStreamEvent.Usage? Usage);

    private static async Task<Reply> SendAsync(ChatRequest request)
    {
        var text = new System.Text.StringBuilder();
        var reasoning = new System.Text.StringBuilder();
        var calls = new List<ChatToolCall>();
        string? toolReasoning = null;
        var completed = false;
        var deltas = 0;
        ChatStreamEvent.Usage? usage = null;
        await foreach (var item in Client().StreamAsync(request, Key!, Ct))
        {
            switch (item)
            {
                case ChatStreamEvent.TextDelta d:
                    text.Append(d.Text);
                    deltas++;
                    break;
                case ChatStreamEvent.ReasoningDelta r:
                    reasoning.Append(r.Text);
                    break;
                case ChatStreamEvent.ToolCalls t:
                    calls.AddRange(t.Calls);
                    toolReasoning = t.Reasoning;
                    break;
                case ChatStreamEvent.Completed c:
                    completed = !c.Truncated;
                    break;
                case ChatStreamEvent.Usage u:
                    usage = u;
                    break;
            }
        }

        return new Reply(text.ToString(), reasoning.ToString(), calls, toolReasoning, completed, deltas, usage);
    }

    private static string Short(string text) => text.Length <= 120 ? text.ReplaceLineEndings(" ") : text[..120].ReplaceLineEndings(" ") + "…";

    private static byte[] RedSquare() => Square(0xE0, 0x10, 0x10);

    /// <summary>
    /// A 64×64 PNG of one colour, written here so the test carries no binary file. GPT-6 named a 16×16 square at random
    /// (blue, white, lavender for the same bytes; 2026-12-07); 256×256 it named right every time.
    /// </summary>
    private static byte[] Square(byte red, byte green, byte blue)
    {
        const int size = 64;
        var raw = new MemoryStream();
        for (var y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < size; x++)
            {
                raw.Write([red, green, blue]);
            }
        }

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", [0, 0, 0, size, 0, 0, 0, size, 8, 2, 0, 0, 0]);
        var data = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(raw.ToArray());
        }

        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();

        static void Chunk(MemoryStream png, string type, byte[] body)
        {
            var typed = System.Text.Encoding.ASCII.GetBytes(type).Concat(body).ToArray();
            png.Write(BigEndian((uint)body.Length));
            png.Write(typed);
            png.Write(BigEndian(Crc(typed)));
        }

        static uint Crc(byte[] bytes)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in bytes)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                }
            }

            return ~crc;
        }

        static byte[] BigEndian(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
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

    private static void Report(string line)
    {
        line = $"[{Model}] {line}";
        TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }

    private sealed class Recorder(IChatClient inner) : IChatClient
    {
        public System.Collections.Concurrent.ConcurrentQueue<ChatRequest> Requests { get; } = new();

        public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return inner.StreamAsync(request, apiKey, cancellationToken);
        }

        public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) => inner.ListModelsAsync(baseUrl, apiKey, cancellationToken);
    }
}
