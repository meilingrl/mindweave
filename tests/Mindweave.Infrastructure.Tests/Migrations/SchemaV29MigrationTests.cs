using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Version 29 (D-038): the saved node positions of the earlier summary-only network view are dropped. Version-28 data with
/// positions upgrades; the table and its index are gone, and every other table, index and row is as it was.
/// </summary>
public sealed class SchemaV29MigrationTests : IDisposable
{
    private const int Version = 29;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_28_positions_are_dropped_and_nothing_else_changes()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        List<string> before;
        using (var seed = _dir.Raw())
        using (var transaction = seed.BeginTransaction())
        {
            SqliteConnections.Execute(seed, """
                INSERT INTO workspace VALUES ('w', 'Rails', 1);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c', 'w', 'Gauge', 'manual', 1, 2);
                INSERT INTO message (id, conversation_id, seq, role, state, created_at) VALUES ('m', 'c', 0, 'user', 'complete', 2);
                INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, base_title, display_name, name_source, created_at, updated_at)
                    VALUES ('n', 'w', 'c', 'v', 'Gauge', 'Gauge', 'base', 3, 3);
                INSERT INTO summary_version (id, node_id, seq, title, body, to_seq, origin, created_at)
                    VALUES ('v', 'n', 1, 'Standard gauge', 'Body', 0, 'generated', 3);
                INSERT INTO node_layout VALUES ('n', 'w', 10.5, 20.5, 4);
                """, transaction);
            transaction.Commit();
            Assert.Equal(1, SqliteConnections.Scalar<long>(seed, "SELECT count(*) FROM node_layout;"));
            before = Snapshot(seed);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal(0, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM sqlite_schema WHERE name LIKE 'node_layout%' OR tbl_name = 'node_layout';"));
        Assert.Equal(before, Snapshot(raw));
        Assert.Null(SqliteConnections.ForeignKeyViolation(raw));
    }

    /// <summary>Every table, index and trigger but the dropped ones, with its SQL, and every row of every table.</summary>
    private static List<string> Snapshot(SqliteConnection connection)
    {
        var lines = new List<string>();
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT type, name, tbl_name, coalesce(sql, '') FROM sqlite_schema
                WHERE name NOT LIKE 'sqlite_%' AND tbl_name <> 'node_layout' ORDER BY type, name;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                lines.Add($"{reader.GetString(0)} {reader.GetString(1)}: {reader.GetString(3)}");
                if (reader.GetString(0) == "table")
                {
                    tables.Add(reader.GetString(1));
                }
            }
        }

        foreach (var table in tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\";";
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "")));
            }

            rows.Sort(StringComparer.Ordinal);
            lines.AddRange(rows.Select(r => $"{table}: {r}"));
        }

        return lines;
    }
}
