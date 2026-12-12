using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Ai;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// What the real-service probes of 2026-12-09 share (docs/reviews/unverified-20261208/real-plan.md): the profile from the
/// environment <c>scripts/real-api.sh</c> sets, a harness on the real client, a report line, and the tokens every request of
/// a harness used, for the cost ledger. Probes observe and report; their assertions are only what the check is about.
/// </summary>
internal static class RealProbe
{
    public static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    public static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    public static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");
    public static readonly string? ProtocolName = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_PROTOCOL");

    public static ChatProtocol Protocol => ProtocolName switch
    {
        "messages" => ChatProtocol.Messages,
        "responses" => ChatProtocol.Responses,
        _ => ChatProtocol.ChatCompletions,
    };

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static void Gate(string? protocol = null) =>
        Assert.SkipWhen(
            Key is null || Url is null || Model is null || (protocol is not null && (ProtocolName ?? "chat_completions") != protocol),
            $"Run through scripts/real-api.sh test{(protocol is null ? string.Empty : $" with a profile whose protocol is {protocol}")}.");

    /// <summary>Billed cases of a probe that also has free ones run only when asked for.</summary>
    public static bool Billed => Environment.GetEnvironmentVariable("MINDWEAVE_REAL_PROBE_BILLED") == "1";

    public static IChatClient Client()
    {
        var http = new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        return new ProtocolChatClient(new ChatCompletionsClient(http, new ChatClientOptions()), new MessagesClient(http, new ChatClientOptions()), new ResponsesClient(http, new ChatClientOptions()));
    }

    /// <summary>The capabilities the probes declare: tools and reasoning on, as Settings would set them for these models.</summary>
    public static ModelCapabilities Capabilities(bool caching = false) =>
        ModelCapabilities.DefaultsFor(Protocol) with { ToolCalls = true, ReasoningOutput = true, PromptCaching = caching };

    public static async Task<ChatHarness> StartAsync(
        IChatClient? client = null,
        ModelCapabilities? capabilities = null,
        int? maxOutputTokens = null,
        int? contextWindow = null,
        IReadOnlyList<ITool>? tools = null,
        RunLimits? runLimits = null,
        CacheLifetime? cacheLifetime = null,
        string? key = null,
        string? model = null,
        IEmbeddingClient? embeddings = null)
    {
        Gate();
        return await ChatHarness.StartAsync(
            client: client ?? Client(),
            tools: tools,
            runLimits: runLimits,
            embeddings: embeddings,
            model: new ModelSettingsInput("real", Url!, model ?? Model!, key ?? Key!, contextWindow, capabilities ?? Capabilities(), maxOutputTokens)
            {
                Protocol = Protocol,
                CacheLifetime = cacheLifetime ?? CacheLifetime.OneHour,
            });
    }

    public static async Task<(ConversationId Conversation, Message Answer)> AskAsync(ChatHarness h, ConversationId? conversation, string question, bool mustComplete = true)
    {
        var sent = conversation is { } id
            ? await h.Conversations.AskAsync(id, question, Ct)
            : await h.Conversations.StartAsync(h.Workspace, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 240_000);
        if (mustComplete)
        {
            Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        }

        return (sent.Conversation, answer);
    }

    /// <summary>A summary written straight into the schema, as the existing link-suggestion check does: no request.</summary>
    public static async Task<Core.Summaries.SummaryNodeId> SeedSummaryAsync(ChatHarness h, ConversationId conversation, string title, string body)
    {
        var node = Core.Summaries.SummaryNodeId.New();
        var version = Guid.NewGuid().ToString("D");
        var at = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds();
        await h.Database.WriteAsync(
            (c, t) =>
            {
                c.Execute(t, """
                    INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, base_title, display_name, name_source, created_at, updated_at)
                    VALUES ($id, $ws, $conv, $version, $title, $title, 'base', $at, $at);
                    """, ("$id", node.ToString()), ("$ws", h.Workspace.ToString()), ("$conv", conversation.ToString()), ("$version", version), ("$title", title), ("$at", at));
                return c.Execute(t, """
                    INSERT INTO summary_version (id, node_id, seq, title, body, to_seq, origin, created_at)
                    VALUES ($id, $node, 1, $title, $body, 0, 'generated', $at);
                    """, ("$id", version), ("$node", node.ToString()), ("$title", title), ("$body", body), ("$at", at));
            },
            Ct);
        return node;
    }

    /// <summary>Summarizes and waits as long as a real service takes; returns the task as it ended (completed or failed).</summary>
    public static async Task<Application.Storage.SummaryTaskStatus> SummarizeAsync(ChatHarness h, ConversationId conversation)
    {
        var outcome = await h.SummaryService.SummarizeAsync(conversation, Ct);
        Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
        Application.Storage.SummaryTaskStatus? task = null;
        await ChatHarness.UntilAsync(
            async () => (task = await h.SummaryService.LatestTaskAsync(conversation, Ct)) is { State: not (Application.Storage.GenerationTaskState.Queued or Application.Storage.GenerationTaskState.Running) } done && done.Id == outcome.Task,
            300_000);
        return task!;
    }

    /// <summary>A line for the run's record: the test output and the file <c>MINDWEAVE_REAL_REPORT</c> names.</summary>
    public static void Report(string line)
    {
        line = $"[{Model}] {line}";
        TestContext.Current.SendDiagnosticMessage(line);
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            lock (typeof(RealProbe))
            {
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
    }

    public static string Short(string text, int length = 160) =>
        (text.Length <= length ? text : text[..length] + "…").ReplaceLineEndings(" ");

    /// <summary>
    /// Every request the harness recorded, summed for the ledger: count, input and output tokens as the service reported them,
    /// the cache's part, and how many requests reported nothing. Waits until background work (titles) has ended and the
    /// records stop changing.
    /// </summary>
    public static async Task UsageAsync(ChatHarness h, string label)
    {
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0, 240_000);
        Task<string> ReadAsync() => h.Database.ReadAsync(
            c =>
            {
                using var command = Sqlite.SqliteCommands.Command(c, null, """
                    SELECT count(*), coalesce(sum(prompt_tokens), 0), coalesce(sum(completion_tokens), 0),
                           coalesce(sum(cache_read_tokens), 0), coalesce(sum(cache_write_tokens), 0),
                           coalesce(sum(prompt_tokens IS NULL), 0), coalesce(group_concat(outcome, ','), '')
                    FROM ai_request;
                    """);
                using var reader = command.ExecuteReader();
                reader.Read();
                var outcomes = reader.GetString(6).Split(',', StringSplitOptions.RemoveEmptyEntries).GroupBy(o => o).Select(g => $"{g.Key} {g.Count()}");
                return $"requests {reader.GetInt64(0)}, in {reader.GetInt64(1)}, out {reader.GetInt64(2)}, cache read {reader.GetInt64(3)}, cache written {reader.GetInt64(4)}, unreported {reader.GetInt64(5)}; {string.Join(", ", outcomes)}";
            },
            CancellationToken.None);
        var last = await ReadAsync();
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(250);
            var now = await ReadAsync();
            if (now == last && i >= 3)
            {
                break;
            }

            last = now;
        }

        Report($"USAGE {label}: {last}");
    }

    /// <summary>Passes requests through and keeps them, to see what the app sent.</summary>
    public sealed class Recorder(IChatClient inner) : IChatClient
    {
        public System.Collections.Concurrent.ConcurrentQueue<ChatRequest> Requests { get; } = new();

        public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return inner.StreamAsync(request, apiKey, cancellationToken);
        }

        public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) => inner.ListModelsAsync(baseUrl, apiKey, cancellationToken);
    }

    /// <summary>A red square (see <see cref="Square"/>).</summary>
    public static byte[] RedSquare() => Square(0xE0, 0x10, 0x10);

    /// <summary>
    /// A 64×64 PNG of one colour, written here so the test carries no binary file. GPT-6 named a 16×16 square at random
    /// (blue, white, lavender for the same bytes; 2026-12-07); 256×256 it named right every time.
    /// </summary>
    public static byte[] Square(byte red, byte green, byte blue)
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

    /// <summary>
    /// Returns one volume of numbered entries: 60 by default, about 1,770 tokens by the app's estimate, under the 2,000-token
    /// cut, so each is sent whole (RealCacheRunProbe); 75 (about 2,210) are cut (RealThinkingBindingProbe).
    /// </summary>
    internal sealed class LedgerTool(int entries = 60) : ITool
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public string Name => "read_ledger";

        public string DisplayName => "read_ledger";

        public string Description => "Reads one volume (1, 2 or 3) of the railway station ledger.";

        public string ParametersSchema => """{"type":"object","properties":{"volume":{"type":"integer"}},"required":["volume"]}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => arguments.TryGetProperty("volume", out var v) ? v.ToString() : string.Empty;

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            var volume = arguments.TryGetProperty("volume", out var v) && v.TryGetInt32(out var n) ? n : 1;
            var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"Ledger volume {volume}\n"));
            for (var i = 1; i <= entries; i++)
            {
                text.Append(CultureInfo.InvariantCulture, $"Entry {volume}-{i}: in year {1820 + ((i * volume) % 90)} the train from station {(i * 7 * volume) % 41} to station {(i * 11 + volume) % 37} carried {(i * 37 * volume) % 900} passengers.\n");
            }

            return Task.FromResult(new ToolOutput(text.ToString(), $"volume {volume}", ResourceProvenance.Workspace, []));
        }
    }
}
