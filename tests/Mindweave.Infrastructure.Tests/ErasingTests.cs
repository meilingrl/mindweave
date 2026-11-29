using System.Text;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Startup;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// The storage steps of erasing deleted content for good (requirements §10.8, architecture §17.3, design
/// diagnostics-and-upkeep.md §2.4): which copies still hold deleted content, the rewrite of the database file, the space it
/// needs, the fresh backup and deleting old copies with what lies beside them.
/// </summary>
public sealed class ErasingTests : IDisposable
{
    private const string Marker = "ZQXV-erase-marker-7731";

    /// <summary>One token as the search index stores it (lowercase, not split), so the index's own copy can be found.</summary>
    private const string IndexMarker = "zqxvindexmarker7731";
    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task A_backup_with_a_conversation_gone_from_the_current_data_holds_deleted_content()
    {
        await using var database = await OpenAsync();
        await WriteAsync(database, "INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c2', 'w', 'gone', 'auto', 2, 2);");
        var before = await database.BackupAsync(BackupReason.BeforeConversationDelete, Ct);
        await WriteAsync(database, "DELETE FROM conversation WHERE id = 'c2';");
        await database.BackupAsync(BackupReason.BeforeRestore, Ct);

        var found = await database.FindCopiesWithDeletedContentAsync(Ct);

        var copy = Assert.Single(found);
        Assert.Equal(before, copy.Backup!.Path);
        Assert.False(copy.Unreadable);
    }

    [Fact]
    public async Task A_backup_holding_only_what_is_still_there_is_not_found()
    {
        await using var database = await OpenAsync();
        await database.BackupAsync(BackupReason.Migration, Ct);
        await WriteAsync(database, "INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c2', 'w', 'later', 'auto', 2, 2);");

        Assert.Empty(await database.FindCopiesWithDeletedContentAsync(Ct));
    }

    [Fact]
    public async Task A_deleted_summary_version_or_resource_counts_as_deleted_content()
    {
        await using var database = await OpenAsync();
        await WriteAsync(database, SummaryVersion("v1") + Resource("r1"));
        var withBoth = await database.BackupAsync(BackupReason.Migration, Ct);
        await WriteAsync(database, "DELETE FROM summary_version WHERE id = 'v1';");
        var withResource = await database.BackupAsync(BackupReason.Migration, Ct);
        await WriteAsync(database, "DELETE FROM resource WHERE id = 'r1';");

        var found = await database.FindCopiesWithDeletedContentAsync(Ct);

        Assert.Equal([withResource, withBoth], found.Select(c => c.Backup!.Path));
    }

    [Fact]
    public async Task A_replaced_database_with_content_not_in_the_current_data_is_found()
    {
        await using var database = await OpenAsync();
        await WriteAsync(database, "INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c2', 'w', 'newer', 'auto', 2, 2);");
        var copy = await database.BackupAsync(BackupReason.BeforeRestore, Ct);
        var replaced = $"{_dir.Paths.DatabasePath}.replaced-20261120T080000000Z";
        File.Move(copy, replaced);
        await WriteAsync(database, "DELETE FROM conversation WHERE id = 'c2';");

        var found = Assert.Single(await database.FindCopiesWithDeletedContentAsync(Ct));

        Assert.True(found.IsReplaced);
        Assert.Contains(replaced, found.Leftover!.Files);
    }

    [Fact]
    public async Task A_copy_that_cannot_be_read_is_found_as_unreadable()
    {
        await using var database = await OpenAsync();
        Directory.CreateDirectory(_dir.Paths.BackupDirectory);
        var broken = Path.Combine(_dir.Paths.BackupDirectory, "mindweave-v20-20261101T090000000Z.db");
        await File.WriteAllBytesAsync(broken, Encoding.UTF8.GetBytes("not a database " + Marker), Ct);

        var found = Assert.Single(await database.FindCopiesWithDeletedContentAsync(Ct));

        Assert.Equal(broken, found.Backup!.Path);
        Assert.True(found.Unreadable);
    }

    [Fact]
    public async Task An_older_copy_without_one_of_the_tables_is_read_as_having_none_of_it()
    {
        await using var database = await OpenAsync();
        var backup = await database.BackupAsync(BackupReason.Migration, Ct);
        using (var raw = SqliteConnections.OpenReadWrite(backup))
        {
            SqliteConnections.Execute(raw, "PRAGMA foreign_keys = OFF; DROP TABLE resource_chunk_fts; DROP TABLE draft_attachment; DROP TABLE resource_derivative; DROP TABLE resource_chunk; DROP TABLE message_block; DROP TABLE resource;");
        }

        Assert.Empty(await database.FindCopiesWithDeletedContentAsync(Ct));
    }

    [Fact]
    public async Task Rewriting_leaves_no_deleted_text_in_the_database_file_its_log_or_the_search_index()
    {
        await using var database = await OpenAsync();
        await WriteAsync(
            database,
            $"INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c2', 'w', '{Marker} title', 'auto', 2, 2);"
            + $"INSERT INTO resource_chunk_fts (rowid, terms) VALUES (4242, '{IndexMarker} in the index');");
        await database.DrainAsync(); // Part of it reaches the file, part stays in the log after the next writes.
        await WriteAsync(database, "DELETE FROM conversation WHERE id = 'c2'; DELETE FROM resource_chunk_fts WHERE rowid = 4242;");
        Assert.True(MarkerInDataFolder(Marker), "The marker is in a file before the rewrite, or the test proves nothing.");
        Assert.True(MarkerInDataFolder(IndexMarker), "The index keeps the deleted term before the rewrite, or the test proves nothing.");

        await database.RewriteAsync(Ct);

        Assert.False(MarkerInDataFolder(Marker));
        Assert.False(MarkerInDataFolder(IndexMarker));
        Assert.Equal(0, new FileInfo(_dir.Paths.DatabasePath + "-wal").Length);
        var kept = await database.ReadAsync(c => SqliteConnections.Scalar<string>(c, "SELECT title FROM conversation WHERE id = 'c1';"), Ct);
        Assert.Equal("kept", kept);
        Assert.Null(await database.ReadAsync(c => SqliteConnections.QuickCheck(c), Ct));
        await WriteAsync(database, "INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c3', 'w', 'after', 'auto', 3, 3);");
    }

    [Fact]
    public async Task A_reader_holding_the_log_fails_the_rewrite_within_seconds_and_nothing_changes()
    {
        await using var database = await OpenAsync();
        await WriteAsync(database, "UPDATE conversation SET title = 'in the log' WHERE id = 'c1';");
        using var reader = SqliteConnections.OpenReadOnly(_dir.Paths.DatabasePath);
        SqliteConnections.Execute(reader, "BEGIN;");
        Assert.Equal(1, SqliteConnections.Scalar<long>(reader, "SELECT count(*) FROM conversation;"));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        await Assert.ThrowsAsync<IOException>(() => database.RewriteAsync(Ct));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"took {clock.Elapsed}");
        SqliteConnections.Execute(reader, "ROLLBACK;");
        Assert.Equal("in the log", await database.ReadAsync(c => SqliteConnections.Scalar<string>(c, "SELECT title FROM conversation WHERE id = 'c1';"), Ct));
        await WriteAsync(database, "UPDATE conversation SET title = 'after' WHERE id = 'c1';");
    }

    [Fact]
    public async Task The_space_needed_is_three_times_the_data_in_use_and_the_free_space_is_read_from_the_disk()
    {
        await using var database = await OpenAsync();
        var inUse = await database.ReadAsync(
            c => (SqliteConnections.Scalar<long>(c, "PRAGMA page_count;") - SqliteConnections.Scalar<long>(c, "PRAGMA freelist_count;")) * SqliteConnections.Scalar<long>(c, "PRAGMA page_size;"),
            Ct);

        var space = await database.MeasureSpaceAsync(Ct);

        Assert.Equal(3 * inUse, space.Needed);
        Assert.True(space.Available > 0);
        Assert.True(space.IsEnough);

        database.FreeSpaceForTests = _ => space.Needed - 1;
        Assert.False((await database.MeasureSpaceAsync(Ct)).IsEnough);
    }

    [Fact]
    public async Task The_fresh_backup_is_listed_as_made_after_erasing()
    {
        await using var database = await OpenAsync();

        var path = await database.BackupAsync(BackupReason.AfterErase, Ct);

        Assert.EndsWith("-after-erase.db", path, StringComparison.Ordinal);
        var backup = Assert.Single(database.ListBackups());
        Assert.Equal((path, BackupReason.AfterErase), (backup.Path, backup.Reason));
        Assert.Equal(BackupProblem.None, database.Check(backup));
    }

    [Fact]
    public async Task Deleting_a_copy_takes_the_attachment_copies_beside_it_and_a_replaced_databases_log_files()
    {
        await using var database = await OpenAsync();
        var backup = await database.BackupAsync(BackupReason.BeforeConversationDelete, Ct);
        Directory.CreateDirectory(backup + ".resources");
        await File.WriteAllTextAsync(Path.Combine(backup + ".resources", new string('a', 64)), Marker, Ct);
        var replaced = $"{_dir.Paths.DatabasePath}.replaced-20261120T080000000Z";
        File.Copy(backup, replaced);
        await File.WriteAllTextAsync(replaced + "-wal", string.Empty, Ct);

        foreach (var copy in database.ListBackups().Select(b => new ErasableCopy(b, null)).Concat(database.ListLeftovers().Select(l => new ErasableCopy(null, l))))
        {
            database.Delete(copy);
        }

        Assert.False(File.Exists(backup));
        Assert.False(Directory.Exists(backup + ".resources"));
        Assert.Empty(Directory.GetFiles(_dir.Paths.DataDirectory, "mindweave.db.replaced-*"));
    }

    [Fact]
    public async Task Stray_pieces_of_earlier_copies_are_removed_and_nothing_else()
    {
        await using var database = await OpenAsync();
        var backup = await database.BackupAsync(BackupReason.BeforeConversationDelete, Ct);
        Directory.CreateDirectory(backup + ".resources");
        var stray = Path.Combine(_dir.Paths.BackupDirectory, "mindweave-v20-20261101T090000000Z-before-conversation-delete.db.resources");
        Directory.CreateDirectory(stray);
        await File.WriteAllTextAsync(Path.Combine(stray, new string('b', 64)), Marker, Ct);
        var partial = Path.Combine(_dir.Paths.BackupDirectory, "mindweave-v20-20261101T090000000Z.db.partial");
        await File.WriteAllTextAsync(partial, Marker, Ct);
        var other = Path.Combine(_dir.Paths.BackupDirectory, "notes.txt");
        await File.WriteAllTextAsync(other, "mine", Ct);

        database.DeleteStrayPieces();

        Assert.False(Directory.Exists(stray));
        Assert.False(File.Exists(partial));
        Assert.True(Directory.Exists(backup + ".resources"));
        Assert.True(File.Exists(other));
    }

    private async Task<SqliteDatabase> OpenAsync()
    {
        var database = _dir.Database();
        Assert.True((await database.OpenAsync(Ct)).IsReady);
        await WriteAsync(
            database,
            "INSERT INTO workspace (id, name, created_at) VALUES ('w', 'trains', 1);"
            + "INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c1', 'w', 'kept', 'auto', 1, 1);");
        return database;
    }

    private static Task<int> WriteAsync(SqliteDatabase database, string sql) =>
        database.WriteAsync((c, t) => { SqliteConnections.Execute(c, sql, t); return 0; }, Ct);

    /// <summary>A summary node whose current version is "current", with an older version <paramref name="id"/> that can be deleted alone.</summary>
    private static string SummaryVersion(string id) =>
        "INSERT INTO summary_node (id, workspace_id, conversation_id, base_title, display_name, name_source, current_version_id, pending_version_id, created_at, updated_at) VALUES ('n1', 'w', 'c1', 'kept', 'kept', 'auto', 'current', NULL, 1, 1);"
        + "INSERT INTO summary_version (id, node_id, seq, to_seq, title, body, origin, created_at) VALUES ('current', 'n1', 2, 1, 't', 'body', 'generated', 2);"
        + $"INSERT INTO summary_version (id, node_id, seq, to_seq, title, body, origin, created_at) VALUES ('{id}', 'n1', 1, 1, 't', 'body', 'generated', 1);";

    private static string Resource(string id) =>
        $"INSERT INTO resource (id, workspace_id, conversation_id, sha256, media_type, byte_size, origin, name, source_url, provenance, created_at) VALUES ('{id}', 'w', 'c1', '{new string('c', 64)}', 'text/plain', 6, 'paste', NULL, NULL, 'user', 1);";

    /// <summary>
    /// Whether any file under the data folder holds the marker, as UTF-8 bytes. The write-ahead log's shared-memory index
    /// ("-shm") is left out: it holds only page numbers and checksums, never row content, and while the database is open
    /// .NET's own file lock on macOS can refuse to open it. A busy file is tried again for a moment.
    /// </summary>
    private bool MarkerInDataFolder(string marker)
    {
        var needle = Encoding.UTF8.GetBytes(marker);
        foreach (var file in Directory.EnumerateFiles(_dir.Paths.DataDirectory, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith("-shm", StringComparison.Ordinal))
            {
                continue;
            }

            if (ReadWhileOpen(file).AsSpan().IndexOf(needle) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] ReadWhileOpen(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            }
            catch (IOException) when (attempt < 20 && File.Exists(file))
            {
                Thread.Sleep(50);
            }
        }
    }
}
