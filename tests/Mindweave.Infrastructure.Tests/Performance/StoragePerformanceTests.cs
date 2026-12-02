using System.Diagnostics;
using Mindweave.Application.Languages;
using Mindweave.Core.Branches;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// Storage reads on generated data (docs/evolution.md E6), each a case of the performance run (D-051, PerfCase). The full-size run is opt-in
/// (MINDWEAVE_PERF=1, see scripts/perf.sh) because seeding takes a while; the smoke run keeps the seed and
/// the measured paths working on every pass and asserts nothing about time.
/// </summary>
public class StoragePerformanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public Task Smoke() => RunAsync(PerfShape.Smoke, enforceBudgets: false);

    [Fact]
    [Trait("Category", "Performance")]
    public Task Full_size_reads_stay_within_budget()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(PerfShape.Full, enforceBudgets: true);
    }

    private static async Task RunAsync(PerfShape shape, bool enforceBudgets)
    {
        await using var h = await ChatHarness.StartAsync(configure: false);
        var seeding = Stopwatch.StartNew();
        var longConversation = await PerfSeed.FillAsync(h.Store, h.Workspace, shape, Ct);
        var deepest = await PerfSeed.FillBranchChainAsync(h.Store, h.Branches, longConversation, shape, Ct);
        seeding.Stop();

        var list = await MedianAsync(async () => Assert.Equal(shape.Conversations + shape.BranchDepth, (await h.Store.ListAsync(h.Workspace, Ct)).Count));
        var load = await MedianAsync(async () => Assert.Equal(shape.TurnsInLongConversation * 2, (await h.Store.GetMessagesAsync(longConversation, Ct)).Count));

        var expectedContext = (shape.TurnsInLongConversation * 2) + ((shape.BranchDepth - 1) * shape.TurnsPerBranch * 2);
        var context = await MedianAsync(async () =>
        {
            var ancestors = await h.Branches.GetAncestorContextAsync(deepest, Ct);
            var own = await h.Store.GetMessagesAsync(deepest, Ct);
            Assert.Equal(expectedContext + own.Count, BranchContext.Assemble(ancestors, new ContextSegment(deepest, "蒸汽机", own), ModelPhrases.Current).Count);
        });

        var backup = await MedianAsync(async () =>
        {
            var path = await h.Database.BackupAsync(Application.Startup.BackupReason.BeforeConversationDelete, Ct);
            h.Database.Discard(path);
        });
        var size = new FileInfo(h.Paths.DatabasePath).Length;

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{shape}: seed {seeding.ElapsedMilliseconds} ms, list {list.TotalMilliseconds:F1} ms, load {load.TotalMilliseconds:F1} ms, deepest branch context {context.TotalMilliseconds:F1} ms, backup before a delete {backup.TotalMilliseconds:F0} ms ({size / 1_048_576.0:F1} MB)");
        if (enforceBudgets)
        {
            // The sidebar of a full workspace and the long conversation are read when they open.
            Assert.Null(PerfCase.Check("storage: list 1,000 conversations", list, PerfMoment.Opening));
            Assert.Null(PerfCase.Check("storage: load 200 turns", load, PerfMoment.Opening));

            // Assembling what the deepest branch sends happens between sending and the request: the question shows at once.
            Assert.Null(PerfCase.Check("storage: deepest branch context", context, PerfMoment.Opening));

            // The verified copy before a cascading delete (performance-7, D-042; D-030 keeps it) grows with the data; the
            // delete dialog shows progress once it passes a second.
            Assert.Null(PerfCase.Check("storage: backup before a delete", backup, PerfMoment.Progress));
        }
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
