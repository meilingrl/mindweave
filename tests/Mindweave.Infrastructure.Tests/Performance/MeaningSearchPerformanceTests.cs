using System.Diagnostics;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// Search by meaning over a large index (docs/evolution.md D4, E6), each a case of the performance run (D-051, PerfCase):
/// 1,000 conversations whose 16,000-character answers the index cuts into some 14,000 parts, embedded at 1,024 dimensions by the app's
/// own index builder with a fake embedding service. The full-size run is opt-in (MINDWEAVE_PERF=1, see scripts/perf.sh);
/// the smoke run keeps the seed and the measured paths working on every pass and asserts nothing about time.
/// </summary>
public class MeaningSearchPerformanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public Task Smoke() => RunAsync(conversations: 10, answerCharacters: 3_000, dimensions: 64, enforce: false);

    [Fact]
    [Trait("Category", "Performance")]
    public Task Searching_a_large_index_stays_within_budget()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(conversations: 1_000, answerCharacters: 16_000, dimensions: 1_024, enforce: true);
    }

    private static async Task RunAsync(int conversations, int answerCharacters, int dimensions, bool enforce)
    {
        await using var h = await ChatHarness.StartAsync();
        h.Embeddings.Dimensions = dimensions;
        var seeding = Stopwatch.StartNew();
        await PerfSeed.FillAsync(h.Store, h.Workspace, new PerfShape(conversations, 1, answerCharacters, 0, 0), Ct);
        seeding.Stop();

        var (saved, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", "http://localhost:11434/v1", "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, Ct);
        await h.Models.SetEmbeddingAsync(saved.ModelConfigId, Ct);
        var building = Stopwatch.StartNew();
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));
        building.Stop();
        var vectors = await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding;"), Ct);

        var model = EmbeddingRequests.IdentityOf((await h.Models.GetSnapshotAsync(ModelRole.Embedding, Ct))!);
        var read = await MedianAsync(async () => Assert.Equal(vectors, (await h.EmbeddingStore.WorkspaceVectorsAsync(h.Workspace, model, Ct)).Count));
        var search = await MedianAsync(async () =>
        {
            var result = await h.MeaningSearch.PassagesAsync(h.Workspace, "蒸汽机与铁路", 8, Ct);
            Assert.Equal(MeaningOutcome.Used, result.Outcome);
            Assert.Equal(8, result.Hits.Count);
        });

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{conversations} conversations of {answerCharacters} characters: seed {seeding.Elapsed.TotalSeconds:F1} s, index built in {building.Elapsed.TotalSeconds:F1} s ({vectors} vectors of {dimensions}); read the vectors {read.TotalMilliseconds:F1} ms, search {search.TotalMilliseconds:F1} ms");
        if (enforce)
        {
            // The words are compared with every vector in reach as the user's search or the model's search tool runs; the
            // embedding request for the words is the service's time and is not counted (the fake answers at once).
            Assert.Null(PerfCase.Check("search by meaning: 1,000 long conversations at 1,024 dimensions", search, PerfMoment.Opening));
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
