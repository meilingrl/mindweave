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
/// The Responses adapter against a real server (design ask-anywhere.md, "Several connections and local models", acceptance
/// scenario 10; step 4 of the first increment): a local server, or the owner's relay within a budget. Opt-in: a profile whose
/// protocol is <c>responses</c>, <c>scripts/real-api.sh test &lt;profile&gt; RealResponses</c>. Two short requests and one run
/// of about three. A local server is free; a relay may bill.
/// </summary>
[Trait("Category", "RealApi")]
public class RealResponsesTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");
    private static readonly string? Protocol = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_PROTOCOL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ModelSnapshot Snapshot() => new(
        "real", Url!, ChatProtocol.Responses, Model!, "real", 4_096,
        ModelCapabilities.DefaultsFor(ChatProtocol.Responses) with { ToolCalls = true, ImageInput = true, ReasoningOutput = true });

    private static ResponsesClient Client() =>
        new(new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan }, new ChatClientOptions());

    private static void Gate() =>
        Assert.SkipWhen(Key is null || Url is null || Model is null || Protocol != "responses", "Run through scripts/real-api.sh test with a profile whose protocol is responses.");

    [Fact]
    public async Task An_answer_streams_with_its_reasoning_and_reports_its_tokens()
    {
        Gate();
        var events = new List<ChatStreamEvent>();
        await foreach (var item in Client().StreamAsync(new ChatRequest(Snapshot(), [new ChatTurn(ChatRole.User, "In two sentences: why did early railways use steam?")]), Key!, Ct))
        {
            events.Add(item);
        }

        Assert.Equal(200, Assert.IsType<ChatStreamEvent.ResponseStarted>(events[0]).HttpStatus);
        Assert.True(events.OfType<ChatStreamEvent.TextDelta>().Count() > 1, "The text did not stream.");
        Assert.Equal(new ChatStreamEvent.Completed(false), Assert.Single(events.OfType<ChatStreamEvent.Completed>()));
        var usage = events.OfType<ChatStreamEvent.Usage>().SingleOrDefault();
        Assert.True(usage is null || (usage.PromptTokens > 0 && usage.CompletionTokens > 0), $"{usage}");
        Report(
            $"reasoning deltas {events.OfType<ChatStreamEvent.ReasoningDelta>().Count()}, text {string.Concat(events.OfType<ChatStreamEvent.TextDelta>().Select(t => t.Text)).Length} chars, usage {usage}");
    }

    [Fact]
    public async Task An_image_is_seen()
    {
        Gate();
        Assert.SkipWhen(Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_IMAGES") != "1", "Set MINDWEAVE_REAL_API_IMAGES=1 for a model that sees images.");
        var text = new System.Text.StringBuilder();
        var request = new ChatRequest(Snapshot(), [new ChatTurn(ChatRole.User, "What single colour fills this image? Answer with one English word.", [new ChatImage("image/png", RedSquare())])]);
        await foreach (var item in Client().StreamAsync(request, Key!, Ct))
        {
            if (item is ChatStreamEvent.TextDelta delta)
            {
                text.Append(delta.Text);
            }
        }

        Assert.Contains("red", text.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A whole run: the model asks for the tool, gets its result with its thinking handed back, and answers.</summary>
    [Fact]
    public async Task A_run_calls_a_tool_and_answers_from_its_result()
    {
        Gate();
        var recorder = new Recorder(new ProtocolChatClient(new ChatCompletionsClient(new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan }, new ChatClientOptions()), new MessagesClient(new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan }, new ChatClientOptions()), Client()));
        var tool = new YearTool();
        await using var h = await ChatHarness.StartAsync(
            client: recorder,
            tools: [tool],
            model: new ModelSettingsInput("real", Url!, Model!, Key!, Capabilities: Snapshot().Capabilities) { Protocol = ChatProtocol.Responses });

        var sent = await h.Conversations.StartAsync(h.Workspace, "Use the lookup_year tool to find the year of the first steam locomotive run, then answer with that year only.", Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 180_000);

        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        Assert.True(tool.Calls > 0, "The tool was not called.");
        Assert.Contains("1804", answer.Text, StringComparison.Ordinal);
        var later = recorder.Requests.Where(Testing.FakeChatClient.IsAnswer).Skip(1).ToList();
        Assert.NotEmpty(later);
        Report(
            $"{recorder.Requests.Count(Testing.FakeChatClient.IsAnswer)} answer requests; thinking handed back: {later.Any(r => r.Turns.Any(t => t.ReasoningState is not null))}");
    }

    /// <summary>A 64×64 red PNG, written here so the test carries no binary file (GPT-6 names a 16×16 square at random, 2026-12-07).</summary>
    private static byte[] RedSquare()
    {
        const int size = 64;
        var raw = new MemoryStream();
        for (var y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < size; x++)
            {
                raw.Write([0xE0, 0x10, 0x10]);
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

    private sealed class YearTool : ITool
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

    /// <summary>What a check saw also goes to the file <c>MINDWEAVE_REAL_REPORT</c> names, to state what it spent.</summary>
    private static void Report(string line)
    {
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
