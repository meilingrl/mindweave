using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// The migration of return and review increment 5 (requirements §10.10.6): the branches a summary version covers. Data of the
/// version before is kept and its versions cover their conversation alone; a row goes with its version, while the branch it
/// names may go without it.
/// </summary>
public sealed class SummaryBranchCoverageMigrationTests : IDisposable
{
    /// <summary>The migration's number; it follows whatever merged before it.</summary>
    private const int Version = 30;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Earlier_summaries_cover_their_conversation_alone_and_a_covered_branch_may_go_while_its_row_stays()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using (var seed = _dir.Raw())
        {
            SqliteConnections.Execute(seed, """
                PRAGMA foreign_keys = ON;
                BEGIN;
                INSERT INTO workspace VALUES ('w', 'Rails', 1);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('root', 'w', 'Gauge', 'manual', 1, 2);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('branch', 'w', 'Width', 'manual', 1, 2);
                INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, pending_version_id, base_title, display_name, name_source, created_at, updated_at)
                VALUES ('n', 'w', 'root', 'v1', NULL, 'Gauge', 'Gauge', 'base', 3, 3);
                INSERT INTO summary_version (id, node_id, seq, title, body, to_seq, origin, baseline_id, task_id, model, created_at, short_title)
                VALUES ('v1', 'n', 1, 'Gauge', 'Why 1435 mm.', 1, 'generated', NULL, NULL, 'm', 3, NULL);
                COMMIT;
                """);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("Why 1435 mm.", SqliteConnections.Scalar<string>(raw, "SELECT body FROM summary_version WHERE id = 'v1';"));
        Assert.Equal(0, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM summary_version_branch;"));

        SqliteConnections.Execute(raw, """
            PRAGMA foreign_keys = ON;
            INSERT INTO summary_version_branch VALUES ('v1', 'branch', 3, 0);
            INSERT INTO summary_version_branch VALUES ('v1', 'empty', NULL, 1);
            """);

        // A range is never below 0, shortened is 0 or 1, and a row needs a version.
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO summary_version_branch VALUES ('v1', 'x', -1, 0);"));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO summary_version_branch VALUES ('v1', 'y', 1, 2);"));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; INSERT INTO summary_version_branch VALUES ('none', 'z', 1, 0);"));

        // The covered branch goes and its row stays; the version goes and takes its rows.
        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; DELETE FROM conversation WHERE id = 'branch';");
        Assert.Equal(2, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM summary_version_branch;"));
        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; BEGIN; DELETE FROM summary_node WHERE id = 'n'; DELETE FROM summary_version WHERE id = 'v1'; COMMIT;");
        Assert.Equal(0, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM summary_version_branch;"));
    }
}
