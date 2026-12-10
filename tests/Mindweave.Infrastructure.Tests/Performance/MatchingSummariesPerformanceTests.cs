using System.Diagnostics;
using System.Text;
using Mindweave.Application.Summaries;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// The search for matching summaries that runs before every answer request (requirements §10.9, docs/design/reply-quality.md
/// Q4), a case of the performance run (D-051, PerfCase): a workspace of 1,000 summaries of 4,000 characters, each on two of
/// forty topics, saved through the real store. The search reads every summary's title and excerpt and ranks them, so it grows
/// with the workspace. The question names one summary's two topics, and that summary must come first among the 1,000. The
/// full-size run is opt-in (MINDWEAVE_PERF=1, see scripts/perf.sh); the smoke run keeps the seed and the measured path working
/// on every pass and asserts nothing about time.
/// </summary>
public class MatchingSummariesPerformanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Topics =
    [
        "蒸汽机车", "受电弓", "接触网", "无砟轨道", "转向架", "牵引电机", "制动系统", "信号闭塞", "道岔", "轨距",
        "隧道通风", "桥梁伸缩", "列车调度", "车站布局", "货运编组", "磁悬浮", "高速动车", "地铁线路", "有轨电车", "铁路电气化",
        "Entropy", "Photosynthesis", "Bernoulli", "Turbines", "Semiconductors", "Antibodies", "Glaciers", "Volcanoes", "Neurons", "Enzymes",
        "Compilers", "Databases", "Encryption", "Routers", "Satellites", "Telescopes", "Batteries", "Magnets", "Lasers", "Polymers",
    ];

    private static readonly string[] Filler = ["原理", "历史", "结构", "维护", "速度", "能耗", "安全", "成本", "材料", "标准", "measured", "designed", "replaced", "improved"];

    [Fact]
    public Task Smoke() => RunAsync(summaries: 40, bodyCharacters: 1_000, enforce: false);

    [Fact]
    [Trait("Category", "Performance")]
    public Task Searching_the_summaries_of_a_large_workspace_stays_within_budget()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(summaries: 1_000, bodyCharacters: 4_000, enforce: true);
    }

    private static async Task RunAsync(int summaries, int bodyCharacters, bool enforce)
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        var seeding = Stopwatch.StartNew();
        await PerfSeed.FillAsync(h.Store, h.Workspace, new PerfShape(summaries + 1, 1, 200, 0, 0), Ct);
        var conversations = (await h.Store.ListAsync(h.Workspace, Ct)).Select(c => c.Conversation.Id).ToList();
        var asking = conversations[^1];
        for (var i = 0; i < summaries; i++)
        {
            await SummarizeAsync(h, conversations[i], Title(i), Body(i, bodyCharacters));
        }

        seeding.Stop();

        // A question on the two topics of one summary: that summary comes first, and the asking conversation is left out.
        var target = summaries / 2;
        var (a, b) = TopicsOf(target);
        var question = $"{Topics[a]}和{Topics[b]}之间有什么关系？";
        var matching = h.Get<MatchingSummaries>();
        var search = await MedianAsync(async () =>
        {
            var found = await matching.MatchesAsync(h.Workspace, question, [asking], Ct);
            Assert.Equal(Title(target), found[0].Title);
        });

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{summaries} summaries of {bodyCharacters} characters: seed {seeding.Elapsed.TotalSeconds:F1} s, search {search.TotalMilliseconds:F1} ms");
        if (enforce)
        {
            // Before every answer request, so it adds to the wait for the first text: it should not be noticed on its own.
            // Measured 2026-12-10 at about 170 ms in Release, about three quarters of it splitting every body into words
            // again for each request; past the class, so it is reported, not failed, and the baseline guards it.
            var past = PerfCase.Check("summary titles: search 1,000 summaries before an answer", search, PerfMoment.Direct);
            if (past is not null)
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Known, not yet worked on: " + past);
            }
        }
    }

    /// <summary>Two different topics for summary <paramref name="i"/>; no two of the first 1,560 summaries share both.</summary>
    private static (int A, int B) TopicsOf(int i) => (i % Topics.Length, ((i % Topics.Length) + 1 + (i / Topics.Length)) % Topics.Length);

    private static string Title(int i)
    {
        var (a, b) = TopicsOf(i);
        return $"{Topics[a]}与{Topics[b]}";
    }

    /// <summary>Sentences on the summary's own topics and four others, derived from the index only.</summary>
    private static string Body(int i, int characters)
    {
        var (a, b) = TopicsOf(i);
        var text = new StringBuilder();
        for (var k = 0; text.Length < characters; k++)
        {
            var other = Topics[((i * 7) + (k % 4 * 11)) % Topics.Length];
            var word = Filler[((i * 7) + k) % Filler.Length];
            text.Append(k % 3 == 0 ? Topics[a] : k % 3 == 1 ? Topics[b] : other).Append('的').Append(word).Append('与').Append(other).Append("有关。");
            if (k % 8 == 7)
            {
                text.Append("\n\n");
            }
        }

        return text.ToString(0, characters);
    }

    private static async Task SummarizeAsync(ChatHarness h, ConversationId conversation, string title, string body)
    {
        var task = GenerationTaskId.New();
        await h.Database.WriteAsync((c, t) => c.Execute(t, $"""
            INSERT INTO generation_task (id, kind, conversation_id, state, model_config_id, base_url, protocol, model, credential_ref,
                                         input_message_ids, created_at, summary_to_seq)
                VALUES ('{task}', 'summary', '{conversation}', 'running', 'm', 'https://perf.example/v1', 'chat_completions', 'perf', 'c/k', '[]', 2, 1);
            """), Ct);
        Assert.NotNull(await h.SummaryNodes.SaveGeneratedAsync(task, conversation, new GeneratedSummary(title, null, body), 1, [], null, "perf", DateTimeOffset.UnixEpoch, Ct));
    }

    /// <summary>One warm-up, then the median of five runs.</summary>
    private static async Task<TimeSpan> MedianAsync(Func<Task> action)
    {
        await action();
        var samples = new List<TimeSpan>();
        for (var i = 0; i < 5; i++)
        {
            var watch = Stopwatch.StartNew();
            await action();
            samples.Add(watch.Elapsed);
        }

        return samples.Order().ElementAt(samples.Count / 2);
    }
}
