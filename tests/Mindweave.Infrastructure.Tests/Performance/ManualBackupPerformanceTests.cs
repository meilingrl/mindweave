using System.Diagnostics;
using System.Text;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Storage;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Infrastructure.Tests.ManualBackup;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// A very large manual backup (docs/design/sharing-backup.md), saved and imported into an empty folder, each a case of the
/// performance run (D-051, PerfCase): the heavy year of <see cref="PerfShape.Full"/> and three attached text files of 10 MB.
/// The full-size run is opt-in (MINDWEAVE_PERF=1, see scripts/perf.sh); the smoke run keeps the seed and the round trip
/// working on every pass and asserts nothing about time.
/// </summary>
public sealed class ManualBackupPerformanceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-backup-perf", Guid.NewGuid().ToString("N"));

    public ManualBackupPerformanceTests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public Task Smoke() => RunAsync(PerfShape.Smoke, files: 1, fileBytes: 100_000, enforce: false);

    [Fact]
    [Trait("Category", "Performance")]
    public Task A_very_large_backup_is_saved_and_imported()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_PERF") == "1", "Run through scripts/perf.sh.");
        return RunAsync(PerfShape.Full, files: 3, fileBytes: 10_000_000, enforce: true);
    }

    private async Task RunAsync(PerfShape shape, int files, int fileBytes, bool enforce)
    {
        await using var a = await ChatHarness.StartAsync();
        var seeding = Stopwatch.StartNew();
        var root = await PerfSeed.FillAsync(a.Store, a.Workspace, shape, Ct);
        await PerfSeed.FillBranchChainAsync(a.Store, a.Branches, root, shape, Ct);
        for (var i = 0; i < files; i++)
        {
            var path = Path.Combine(_dir, $"notes-{i}.txt");
            await File.WriteAllTextAsync(path, Notes(i, fileBytes), Ct);
            var file = (await a.ResourceService.AttachFileAsync(DraftSlot.NewExploration(a.Workspace), path, Ct)).Resource!;
            var sent = await a.Conversations.StartAsync(a.Workspace, "这份笔记讲了什么？", [file.Resource.Id], null, new SendOptions(WebSearchMode.Off), Ct);
            await a.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 20_000);
            await a.TitleEndedAsync(sent.Conversation);
        }

        seeding.Stop();
        var conversations = shape.Conversations + shape.BranchDepth + files;

        // Saving: every conversation read, the document and the readable page built, the originals copied, the package read back.
        var package = Path.Combine(_dir, "Mindweave.mwbackup");
        var saving = Stopwatch.StartNew();
        var saved = await ManualBackupFlowTests.Backups(a).SaveAsync([a.Workspace], new ExportDestination("backup", package, null), null, Ct);
        saving.Stop();
        Assert.Equal((1, conversations, files, 0, null), (saved.Workspaces, saved.Conversations, saved.Originals, saved.MissingOriginals, saved.NotReadBack));

        // Importing into an empty folder, as the dialog does: read with every original hashed, planned, then written.
        await using var b = await ChatHarness.StartAsync();
        var importer = ManualBackupImportFlowTests.Importer(b);
        var importing = Stopwatch.StartNew();
        var read = await ManualBackupImportFlowTests.ReadAsync(b, package);
        var plan = await importer.PlanAsync(read, Ct);
        var imported = await importer.ImportAsync(read, Ct);
        importing.Stop();
        Assert.False(plan.IsBlocked);
        Assert.Equal((ManualBackupImportStatus.Imported, 0), (imported.Status, imported.MissingOriginals));
        Assert.Equal(conversations, Assert.Single(imported.Workspaces).New);
        Assert.Equal(conversations, (await b.Store.ListAsync(a.Workspace, Ct)).Count);
        Assert.Equal(shape.TurnsInLongConversation * 2, (await b.Store.GetMessagesAsync(root, Ct)).Count);

        var size = new FileInfo(package).Length;
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{shape} and {files} files of {fileBytes:N0} bytes: seed {seeding.Elapsed.TotalSeconds:F1} s, save {saving.Elapsed.TotalSeconds:F2} s, import {importing.Elapsed.TotalSeconds:F2} s ({size / 1_048_576.0:F1} MB)");
        if (enforce)
        {
            // Both show progress in their dialogs, so only the baseline guards them.
            Assert.Null(PerfCase.Check("manual backup: save a heavy year", saving.Elapsed, PerfMoment.Progress));
            Assert.Null(PerfCase.Check("manual backup: import a heavy year into an empty folder", importing.Elapsed, PerfMoment.Progress));
        }
    }

    /// <summary>Text that compresses about as well as notes do: words drawn from a fixed seed, so the same file each time.</summary>
    private static string Notes(int seed, int bytes)
    {
        var random = new Random(seed);
        var text = new StringBuilder(bytes + 100);
        while (text.Length < bytes)
        {
            for (var word = 0; word < 12; word++)
            {
                for (var letter = random.Next(2, 9); letter > 0; letter--)
                {
                    text.Append((char)('a' + random.Next(26)));
                }

                text.Append(' ');
            }

            text.Append('\n');
        }

        return text.ToString(0, bytes);
    }
}
