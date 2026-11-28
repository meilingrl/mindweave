using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Startup;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// The storage steps of erasing deleted content for good (architecture §17.3): which copies still hold deleted content,
/// the space the erase needs, the rewrite of the database file, and deleting old copies with what lies beside them.
/// </summary>
public sealed partial class SqliteDatabase : IDeletedContentStore
{
    /// <summary>The tables whose IDs decide whether a copy holds deleted content (architecture §17.3).</summary>
    private static readonly string[] ContentTables = ["conversation", "summary_version", "resource"];

    /// <summary>How often the final checkpoint is tried while a reader still holds the write-ahead log.</summary>
    private const int CheckpointAttempts = 20;

    /// <summary>Test seam: the free bytes on the disk holding the given folder, in place of the system's answer.</summary>
    internal Func<string, long?>? FreeSpaceForTests { get; set; }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ErasableCopy>> FindCopiesWithDeletedContentAsync(CancellationToken cancellationToken)
    {
        var current = await ReadAsync(ContentIds, cancellationToken).ConfigureAwait(false);
        return await Task.Run<IReadOnlyList<ErasableCopy>>(
                () =>
                {
                    var found = new List<ErasableCopy>();
                    foreach (var backup in _backups.List())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (HoldsDeleted(backup.Path, current) is var holds && holds is not false)
                        {
                            found.Add(new ErasableCopy(backup, null, Unreadable: holds is null));
                        }
                    }

                    foreach (var leftover in _backups.ListLeftovers())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var holds = leftover.AsBackup() is { } database ? HoldsDeleted(database.Path, current) : null;
                        if (holds is not false)
                        {
                            found.Add(new ErasableCopy(null, leftover, Unreadable: holds is null));
                        }
                    }

                    return [.. found.OrderByDescending(c => c.At)];
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The rewrite needs room for a rebuilt copy and for the write-ahead log that carries it into the file; the fresh
    /// backup needs a third. Each is about the size of the data in use.
    /// </summary>
    public async Task<EraseSpace> MeasureSpaceAsync(CancellationToken cancellationToken)
    {
        var inUse = await ReadAsync(
                c => (SqliteConnections.Scalar<long>(c, "PRAGMA page_count;") - SqliteConnections.Scalar<long>(c, "PRAGMA freelist_count;"))
                     * SqliteConnections.Scalar<long>(c, "PRAGMA page_size;"),
                cancellationToken)
            .ConfigureAwait(false);
        return new EraseSpace(3 * inUse, FreeSpaceForTests is { } free ? free(_paths.DataDirectory) : FreeSpaceOf(_paths.DataDirectory));
    }

    /// <summary>
    /// On the single writer, between two transactions: the log is folded into the file, the search indexes are merged so
    /// they keep no deleted terms, the file is rebuilt (no free pages are left), and the log is emptied. A reader still
    /// holding the log is waited for; when it does not let go, this throws and running it again finishes the work.
    /// </summary>
    public Task RewriteAsync(CancellationToken cancellationToken)
    {
        var writer = Volatile.Read(ref _writer) ?? throw new InvalidOperationException("The database is not open.");
        return writer.EnqueueWithoutTransactionAsync(
            connection =>
            {
                Checkpoint(connection, _busyTimeoutMs);
                foreach (var table in FullTextTables(connection))
                {
                    SqliteConnections.Execute(connection, $"INSERT INTO \"{table}\" (\"{table}\") VALUES ('optimize');");
                }

                SqliteConnections.Execute(connection, "VACUUM;");
                Checkpoint(connection, _busyTimeoutMs);
                LogRewritten(_logger);
                return 0;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public void Delete(ErasableCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (copy.Backup is { } backup)
        {
            Delete(backup);
        }
        else if (copy.Leftover is { } leftover)
        {
            _backups.Delete(leftover);
        }
    }

    /// <inheritdoc />
    public void DeleteStrayPieces() => _backups.DeleteStrayPieces();

    private static ContentIdSet ContentIds(SqliteConnection connection)
    {
        var ids = new ContentIdSet();
        foreach (var table in ContentTables)
        {
            var set = ids.For(table);
            foreach (var id in IdsOf(connection, table))
            {
                set.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// True when the copy has an ID the current data lacks, false when it has none, null when it cannot be read (or is not
    /// Mindweave's). A table the copy does not have (an older schema) counts as empty.
    /// </summary>
    private bool? HoldsDeleted(string path, ContentIdSet current)
    {
        try
        {
            using var connection = SqliteConnections.OpenReadOnly(path);
            if (SqliteConnections.Scalar<int>(connection, "PRAGMA application_id;") != SqliteConnections.ApplicationId)
            {
                return null;
            }

            return ContentTables.Any(table => IdsOf(connection, table).Any(id => !current.For(table).Contains(id)));
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            LogCopyUnreadable(_logger, ex, path);
            return null;
        }
    }

    private static IEnumerable<string> IdsOf(SqliteConnection connection, string table)
    {
        if (SqliteConnections.Scalar<long>(connection, $"SELECT count(*) FROM sqlite_schema WHERE type = 'table' AND name = '{table}';") == 0)
        {
            yield break;
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT id FROM \"{table}\";";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            yield return reader.GetString(0);
        }
    }

    private static List<string> FullTextTables(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table' AND sql LIKE 'CREATE VIRTUAL TABLE%USING fts5%' ORDER BY name;";
        using var reader = command.ExecuteReader();
        var tables = new List<string>();
        while (reader.Read())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    /// <summary>
    /// Folds the whole log into the file and empties it; throws when a reader keeps part of it past the waits. Each try
    /// waits only briefly for readers (as the exit's checkpoint does), so a reader that holds on cannot keep the single
    /// writer, and every write queued behind it, waiting long: about six seconds in all.
    /// </summary>
    private static void Checkpoint(SqliteConnection connection, int busyTimeoutMs)
    {
        SqliteConnections.Execute(connection, $"PRAGMA busy_timeout = {(int)CheckpointWait.TotalMilliseconds};");
        try
        {
            CheckpointCore(connection);
        }
        finally
        {
            SqliteConnections.Execute(connection, $"PRAGMA busy_timeout = {busyTimeoutMs};");
        }
    }

    private static void CheckpointCore(SqliteConnection connection)
    {
        for (var attempt = 1; ; attempt++)
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                using var reader = command.ExecuteReader();
                reader.Read();
                if (reader.GetInt32(0) == 0)
                {
                    return;
                }
            }

            if (attempt == CheckpointAttempts)
            {
                throw new IOException("The write-ahead log could not be emptied: another reader still holds it.");
            }

            Thread.Sleep(100);
        }
    }

    private static long? FreeSpaceOf(string folder)
    {
        try
        {
            return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Erase: the database file was rewritten and its log emptied")]
    private static partial void LogRewritten(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase: the copy {Path} could not be read; it is counted as holding deleted content")]
    private static partial void LogCopyUnreadable(ILogger logger, Exception exception, string path);

    /// <summary>The IDs of the current data, per content table.</summary>
    private sealed class ContentIdSet
    {
        private readonly Dictionary<string, HashSet<string>> _sets = new(StringComparer.Ordinal);

        public HashSet<string> For(string table) =>
            _sets.TryGetValue(table, out var set) ? set : _sets[table] = new HashSet<string>(StringComparer.Ordinal);
    }
}
