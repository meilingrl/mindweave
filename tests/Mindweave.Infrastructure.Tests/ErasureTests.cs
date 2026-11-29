using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Startup;
using Mindweave.Application.Storage;
using Mindweave.Core.Resources;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// The order of erasing and its failure cases (architecture §17.3, design diagnostics-and-upkeep.md §2.4 and §2.6): rewrite,
/// one fresh backup, then the old copies; too little space refuses before anything changes; a failed backup deletes nothing;
/// a copy that cannot be deleted leaves the others deleted and is named; what changed since confirming is asked again.
/// </summary>
public sealed class ErasureTests : IAsyncDisposable
{
    private static readonly ErasableCopy Old = Copy("/data/backups/mindweave-v20-20261101T090000000Z-before-conversation-delete.db", BackupReason.BeforeConversationDelete, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly ErasableCopy Earlier = Copy("/data/backups/mindweave-v20-20261120T090000000Z-after-erase.db", BackupReason.AfterErase, new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));
    private static readonly ErasableCopy Older = Copy("/data/backups/mindweave-v19-20261001T090000000Z.db", BackupReason.Migration, new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));

    private readonly List<string> _steps = [];
    private readonly FakeStore _store;
    private readonly FakeBackup _backup;
    private readonly FakeBackupFiles _files = new();
    private readonly StorageHealth _health = new(new NoProbe(), new StorageHealthOptions(), NullLogger<StorageHealth>.Instance);
    private readonly ErasureService _erasure;

    public ErasureTests()
    {
        _store = new FakeStore(_steps) { Copies = [Old, Older] };
        _backup = new FakeBackup(_steps);
        _erasure = new ErasureService(_store, _backup, _files, new FakeBlobs(_steps), _health, NullLogger<ErasureService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _health.DisposeAsync();

    [Fact]
    public async Task Inspecting_names_the_copies_and_the_space_and_changes_nothing()
    {
        var plan = await _erasure.InspectAsync(Ct);

        Assert.Equal([Old, Older], plan.Copies);
        Assert.Equal(new EraseSpace(300, 1000), plan.Space);
        Assert.Equal(Old.SizeBytes + Older.SizeBytes, plan.CopiesBytes);
        Assert.Empty(_steps);
    }

    [Fact]
    public async Task Erasing_rewrites_then_makes_one_fresh_backup_then_deletes_the_old_copies()
    {
        var plan = await _erasure.InspectAsync(Ct);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.Erased, outcome.Status);
        Assert.Equal("/data/backups/fresh-after-erase.db", outcome.FreshBackup);
        Assert.Equal(["rewrite", "backup AfterErase", "delete " + Old.Key, "delete " + Older.Key, "strays", "sweep"], _steps);
    }

    [Fact]
    public async Task The_backup_an_earlier_erase_made_goes_once_the_fresh_one_exists()
    {
        _files.Backups = [Earlier.Backup!, Old.Backup!, Older.Backup!];
        var plan = await _erasure.InspectAsync(Ct);
        Assert.Equal([Earlier], plan.Superseded);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.Erased, outcome.Status);
        Assert.Equal(["rewrite", "backup AfterErase", "delete " + Old.Key, "delete " + Older.Key, "delete " + Earlier.Key, "strays", "sweep"], _steps);
    }

    [Fact]
    public async Task An_earlier_erase_backup_that_holds_deleted_content_is_deleted_once_as_a_copy()
    {
        _store.Copies = [Earlier, Old];
        _files.Backups = [Earlier.Backup!, Old.Backup!];
        var plan = await _erasure.InspectAsync(Ct);
        Assert.Empty(plan.Superseded);

        await _erasure.EraseAsync(plan, Ct);

        Assert.Single(_steps, s => s == "delete " + Earlier.Key);
    }

    [Fact]
    public async Task Too_little_free_space_refuses_before_anything_changes()
    {
        _store.Space = new EraseSpace(300, 299);
        var plan = await _erasure.InspectAsync(Ct);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.NotEnoughSpace, outcome.Status);
        Assert.Equal(300, outcome.Plan.Space.Needed);
        Assert.Empty(_steps);
    }

    [Fact]
    public async Task A_failed_fresh_backup_deletes_no_old_copy()
    {
        _backup.Fails = true;
        _files.Backups = [Earlier.Backup!];
        var plan = await _erasure.InspectAsync(Ct);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.BackupFailed, outcome.Status);
        Assert.Equal(["rewrite", "backup AfterErase"], _steps);
    }

    [Fact]
    public async Task A_failed_rewrite_stops_before_the_backup()
    {
        _store.RewriteFails = true;
        var plan = await _erasure.InspectAsync(Ct);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.RewriteFailed, outcome.Status);
        Assert.Equal(["rewrite"], _steps);
    }

    [Fact]
    public async Task A_copy_that_cannot_be_deleted_leaves_the_others_deleted_and_is_named()
    {
        _store.Undeletable = Old.Key;
        var plan = await _erasure.InspectAsync(Ct);

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.PartlyErased, outcome.Status);
        Assert.Equal([Old], outcome.Left);
        Assert.Contains("delete " + Older.Key, _steps);
    }

    [Fact]
    public async Task Copies_that_changed_since_confirming_change_nothing_and_come_back_to_be_confirmed()
    {
        var plan = await _erasure.InspectAsync(Ct);
        _store.Copies = [Old];

        var outcome = await _erasure.EraseAsync(plan, Ct);

        Assert.Equal(EraseStatus.Changed, outcome.Status);
        Assert.Equal([Old], outcome.Plan.Copies);
        Assert.Empty(_steps);
    }

    [Fact]
    public async Task While_storage_is_paused_erasing_is_refused_with_nothing_changed()
    {
        var plan = await _erasure.InspectAsync(Ct);
        _health.Report(new StorageWriteException(StorageFailureKind.Full, "full", null));

        await Assert.ThrowsAsync<StorageWriteException>(() => _erasure.EraseAsync(plan, Ct));

        Assert.Empty(_steps);
    }

    private static ErasableCopy Copy(string path, BackupReason reason, DateTimeOffset at) => new(new BackupInfo(path, 20, at, 100, reason), null);

    private sealed class FakeStore(List<string> steps) : IDeletedContentStore
    {
        public IReadOnlyList<ErasableCopy> Copies { get; set; } = [];

        public EraseSpace Space { get; set; } = new(300, 1000);

        public bool RewriteFails { get; set; }

        public string? Undeletable { get; set; }

        public Task<IReadOnlyList<ErasableCopy>> FindCopiesWithDeletedContentAsync(CancellationToken cancellationToken) => Task.FromResult(Copies);

        public Task<EraseSpace> MeasureSpaceAsync(CancellationToken cancellationToken) => Task.FromResult(Space);

        public Task RewriteAsync(CancellationToken cancellationToken)
        {
            steps.Add("rewrite");
            return RewriteFails ? Task.FromException(new Microsoft.Data.Sqlite.SqliteException("disk full", 13)) : Task.CompletedTask;
        }

        public void Delete(ErasableCopy copy)
        {
            if (copy.Key == Undeletable)
            {
                throw new IOException("in use");
            }

            steps.Add("delete " + copy.Key);
        }

        public void DeleteStrayPieces() => steps.Add("strays");
    }

    private sealed class FakeBackup(List<string> steps) : IDatabaseBackup
    {
        public bool Fails { get; set; }

        public Task<string> BackupAsync(BackupReason reason, CancellationToken cancellationToken)
        {
            steps.Add("backup " + reason);
            return Fails ? Task.FromException<string>(new IOException("no space")) : Task.FromResult("/data/backups/fresh-after-erase.db");
        }

        public void Discard(string path) => steps.Add("discard " + path);
    }

    private sealed class FakeBackupFiles : IBackupFiles
    {
        public IReadOnlyList<BackupInfo> Backups { get; set; } = [];

        public IReadOnlyList<BackupInfo> ListBackups() => Backups;

        public IReadOnlyList<LeftoverDatabase> ListLeftovers() => [];

        public BackupProblem Check(BackupInfo backup) => BackupProblem.None;

        public void Delete(BackupInfo backup) => throw new NotSupportedException("Erasing deletes through its store.");

        public void Delete(LeftoverDatabase leftover) => throw new NotSupportedException("Erasing deletes through its store.");
    }

    private sealed class FakeBlobs(List<string> steps) : IResourceBlobStore
    {
        public Task<BlobSweepResult> SweepAsync(CancellationToken cancellationToken)
        {
            steps.Add("sweep");
            return Task.FromResult(new BlobSweepResult(0, 0));
        }

        public Task<BlobWrite> WriteAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Stream? OpenRead(ContentHash hash) => throw new NotSupportedException();

        public bool Exists(ContentHash hash) => throw new NotSupportedException();

        public bool TryRecover(ContentHash hash) => throw new NotSupportedException();

        public Task CopyToBackupAsync(string backupPath, IReadOnlyCollection<ContentHash> hashes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoProbe : IStorageProbe
    {
        public Task ProbeWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
