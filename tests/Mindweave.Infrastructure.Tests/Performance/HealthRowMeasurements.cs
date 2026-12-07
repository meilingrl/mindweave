using System.Diagnostics;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// The measurements behind the open performance rows of the health check (docs/reviews/claude-auto-health-20261112,
/// performance-4, -7, -9), reported in docs/reviews/perf-20261207. Run by hand (MINDWEAVE_PERF_ROWS=1); they print numbers
/// and check nothing about time.
/// </summary>
public class HealthRowMeasurements
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSnapshot Model = new("perf", "https://perf.example/v1", ChatProtocol.ChatCompletions, "perf-model", "perf/key", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));

    /// <summary>
    /// performance-4: 1,000 conversations each opened with a pasted document of 30,000 characters. The list as it reads now
    /// (the whole first question), against the same read cut to its first 1,000 characters.
    /// </summary>
    [Fact]
    public async Task List_with_long_first_questions()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF_ROWS") == "1", "By hand: MINDWEAVE_PERF_ROWS=1.");
        await using var h = await ChatHarness.StartAsync(configure: false);
        var pasted = string.Concat(Enumerable.Repeat("蒸汽机改变了交通，铁路连接了城市。", 30_000 / 10))[..30_000];
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 1_000; i++)
        {
            await StartAsync(h, at.AddMinutes(i), $"{i} {pasted}", "回答。");
        }

        var whole = await MeasureAsync(async () => Assert.Equal(1_000, (await h.Store.ListAsync(h.Workspace, Ct)).Count));
        var cut = await MeasureAsync(() => h.Database.ReadAsync(c => FirstQuestions(c, h.Workspace.ToString(), "substr(b.text, 1, 1000)"), Ct));
        var raw = await MeasureAsync(() => h.Database.ReadAsync(c => FirstQuestions(c, h.Workspace.ToString(), "b.text"), Ct));
        var size = new FileInfo(h.Paths.DatabasePath).Length;
        Report($"performance-4: list of 1,000 with 30,000-character first questions ({size / 1_048_576.0:F0} MB): ListAsync {whole}; first questions alone, whole {raw}; cut to 1,000 {cut}");

        var backup = await MeasureAsync(async () => h.Database.Discard(await h.Database.BackupAsync(Application.Startup.BackupReason.BeforeConversationDelete, Ct)));
        Report($"performance-7: backup before a delete of a {size / 1_048_576.0:F0} MB database: {backup}");
    }

    /// <summary>
    /// performance-9: a 100,000-character answer streamed in 600 checkpoints (one a second for ten minutes), each written as
    /// the answer runner writes it.
    /// </summary>
    [Fact]
    public async Task Checkpoints_of_a_long_answer()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF_ROWS") == "1", "By hand: MINDWEAVE_PERF_ROWS=1.");
        await using var h = await ChatHarness.StartAsync(configure: false);
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var conversation = new Conversation(ConversationId.New(), h.Workspace, null, TitleSource.None, at, at);
        var question = NewMessage(conversation.Id, MessageRole.User, "问题", MessageState.Complete, at);
        var answer = NewMessage(conversation.Id, MessageRole.Assistant, string.Empty, MessageState.Pending, at);
        var task = new GenerationTaskRecord(GenerationTaskId.New(), GenerationTaskKind.Answer, conversation.Id, answer.Id, Model, [], at);
        await h.Store.CreateAsync(conversation, question, answer, task, null, Ct);
        await h.Store.MarkRunningAsync(task.Id, answer.Id, at, Ct);

        var text = string.Concat(Enumerable.Repeat("瓦特改良的蒸汽机让动力摆脱了水力和畜力的限制。\n\n", 100_000 / 20))[..100_000];
        var wal = h.Paths.DatabasePath + "-wal";
        var times = new List<double>();
        long bytes = 0;
        for (var i = 1; i <= 600; i++)
        {
            var part = text[..(text.Length * i / 600)];
            bytes += System.Text.Encoding.UTF8.GetByteCount(part);
            var watch = Stopwatch.StartNew();
            Assert.True(await h.Store.CheckpointAsync(answer.Id, ContentBlocks.FromText(part), i, Ct));
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        var last = times.Skip(540).Order().ToList();
        Report($"performance-9: 600 checkpoints of a 100,000-character answer: {times.Sum():F0} ms on the writer in all, the last minute's median {last[last.Count / 2]:F2} ms, longest {times.Max():F1} ms; {bytes / 1_048_576.0:F0} MB of text written; WAL now {(File.Exists(wal) ? new FileInfo(wal).Length / 1_048_576.0 : 0):F1} MB");
    }

    private static int FirstQuestions(Microsoft.Data.Sqlite.SqliteConnection connection, string workspace, string column)
    {
        using var command = connection.Command(null, $"""
            SELECT c.id, (SELECT {column} FROM message m JOIN message_block b ON b.message_id = m.id AND b.ordinal = 0
                          WHERE m.conversation_id = c.id AND m.role = 'user' ORDER BY m.taken_back_at IS NOT NULL, m.seq LIMIT 1)
            FROM conversation c WHERE c.workspace_id = $ws;
            """, ("$ws", workspace));
        using var reader = command.ExecuteReader();
        var count = 0;
        while (reader.Read())
        {
            _ = reader.GetString(1);
            count++;
        }

        return count;
    }

    private static async Task StartAsync(ChatHarness h, DateTimeOffset at, string question, string text)
    {
        var conversation = new Conversation(ConversationId.New(), h.Workspace, null, TitleSource.None, at, at);
        var q = NewMessage(conversation.Id, MessageRole.User, question, MessageState.Complete, at);
        var a = NewMessage(conversation.Id, MessageRole.Assistant, string.Empty, MessageState.Pending, at);
        var task = new GenerationTaskRecord(GenerationTaskId.New(), GenerationTaskKind.Answer, conversation.Id, a.Id, Model, [], at);
        await h.Store.CreateAsync(conversation, q, a, task, null, Ct);
        await h.Store.MarkRunningAsync(task.Id, a.Id, at, Ct);
        await h.Store.FinishAnswerAsync(task.Id, a.Id, ContentBlocks.FromText(text), 1, MessageState.Complete, null, null, at, Ct);
    }

    private static Message NewMessage(ConversationId conversation, MessageRole role, string text, MessageState state, DateTimeOffset at) =>
        new(MessageId.New(), conversation, 0, role, ContentBlocks.FromText(text), state, 0, null, null, null, at, state == MessageState.Complete ? at : null);

    /// <summary>One warm-up, then the median of five runs, and the bytes allocated by one run.</summary>
    private static async Task<string> MeasureAsync(Func<Task> action)
    {
        await action();
        var samples = new List<double>();
        long allocated = 0;
        for (var i = 0; i < 5; i++)
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var watch = Stopwatch.StartNew();
            await action();
            samples.Add(watch.Elapsed.TotalMilliseconds);
            allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        }

        samples.Sort();
        return $"{samples[2]:F1} ms ({allocated / 1_048_576.0:F0} MB allocated)";
    }

    private static void Report(string line) => TestContext.Current.TestOutputHelper?.WriteLine(line);
}
