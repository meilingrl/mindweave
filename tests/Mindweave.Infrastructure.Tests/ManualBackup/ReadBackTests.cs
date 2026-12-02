using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Exchange;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Share;
using Mindweave.Infrastructure.Export;
using Mindweave.Infrastructure.Share;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Infrastructure.Tests.Share;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.ManualBackup;

/// <summary>
/// Health check C4-3 with D-050: the app's own reader reads back what a manual backup or a share writes, before the file is
/// moved into place. A refusal keeps the file, and the save says why.
/// </summary>
public sealed class ReadBackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-read-back", Guid.NewGuid().ToString("N"));

    public ReadBackTests() => Directory.CreateDirectory(_dir);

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
    public async Task A_manual_backup_is_read_back_and_says_nothing_when_it_reads()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.RootWithAnswerAsync("How did trains begin?");
        string? seen = null;
        var real = ManualBackupFlowTests.Backups(h, async (temp, ct) =>
        {
            seen = temp;
            Assert.True(File.Exists(temp));
            return await Infrastructure.ManualBackup.ManualBackupReader.ReadBackAsync(temp, ct);
        });
        var path = Path.Combine(_dir, "a.mwbackup");

        var saved = await real.SaveAsync(await AllAsync(h), new ExportDestination("a", path, null), null, Ct);

        Assert.Null(saved.NotReadBack);
        Assert.NotNull(seen);
        Assert.NotEqual(path, seen); // read before it was moved into place
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task A_manual_backup_its_reader_refuses_is_kept_and_says_why()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.RootWithAnswerAsync("How did trains begin?");
        var refusing = ManualBackupFlowTests.Backups(h, (_, _) => Task.FromResult(ManualBackupReading.Refused(ImportRefusal.Damaged, "a rule")));
        var path = Path.Combine(_dir, "b.mwbackup");

        var saved = await refusing.SaveAsync(await AllAsync(h), new ExportDestination("b", path, null), null, Ct);

        Assert.Equal((ImportRefusal.Damaged, "a rule"), (saved.NotReadBack, saved.ReadBackReason));
        Assert.True(File.Exists(path));
        Assert.Null((await ManualBackupImportFlowTests.Importer(h).ReadAsync(path, Ct)).Refusal); // the file itself is whole
    }

    [Fact]
    public async Task A_share_is_read_back_and_says_nothing_when_it_reads()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, _) = await h.RootWithAnswerAsync("How did trains begin?");
        var path = Path.Combine(_dir, "a.html");

        var saved = await Shares(h, new SharePageWriter(new PlainMarkdown())).SaveAsync(await ShareAsync(h, root), new ExportDestination("a", path, null), Ct);

        Assert.Null(saved.NotReadBack);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task A_share_its_reader_refuses_is_kept_and_says_why()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, _) = await h.RootWithAnswerAsync("How did trains begin?");
        var path = Path.Combine(_dir, "b.html");

        var saved = await Shares(h, new Refusing(new SharePageWriter(new PlainMarkdown()))).SaveAsync(await ShareAsync(h, root), new ExportDestination("b", path, null), Ct);

        Assert.Equal(ImportRefusal.Damaged, saved.NotReadBack);
        Assert.True(File.Exists(path));
    }

    /// <summary>The real read-back finds what the real reader finds: an encoded share cut short is refused.</summary>
    [Fact]
    public async Task The_shares_read_back_is_the_import_reader()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, _) = await h.RootWithAnswerAsync("How did trains begin?");
        var writer = new SharePageWriter(new PlainMarkdown());
        var encoded = writer.Encode(await ShareAsync(h, root));

        Assert.Null(((ISharePageWriter)writer).ReadBack(encoded)!.Refusal);
        var block = encoded.AsSpan().IndexOf("id=\"mindweave-export\""u8);
        Assert.True(block > 0);
        var cut = ((ISharePageWriter)writer).ReadBack(encoded[..(block + 200)])!; // cut inside the data block
        Assert.NotNull(cut.Refusal);
        Assert.NotNull(cut.Reason);
    }

    private static async Task<List<Core.Workspaces.WorkspaceId>> AllAsync(ChatHarness h) => [.. (await h.Workspaces.ListAsync(Ct)).Select(w => w.Id)];

    private static async Task<ExchangeDocument> ShareAsync(ChatHarness h, Core.Conversations.ConversationId root)
    {
        var shares = Shares(h, new SharePageWriter(new PlainMarkdown()));
        var source = await shares.ReadAsync(h.Workspace, Ct);
        return await ShareContentFlowTests.Contents(h).BuildAsync("Trains", h.Workspace, source, ShareSelection.Exploration(source.Parents, root), SharedParts.Day, "0.7.0", Ct);
    }

    private static ShareService Shares(ChatHarness h, ISharePageWriter page) =>
        new(h.Store, h.SummaryNodes, new SqliteSummaryNetworkStore(h.Database), new SqliteSummaryLinkStore(h.Database), page, new AtomicFileWriter(NullLogger<AtomicFileWriter>.Instance), NullLogger<ShareService>.Instance);

    private sealed class Refusing(ISharePageWriter inner) : ISharePageWriter
    {
        public byte[] Encode(ExchangeDocument document) => inner.Encode(document);

        public SharedFileReading? ReadBack(byte[] encoded) => SharedFileReading.Refused(ImportRefusal.Damaged, "a rule");
    }
}
