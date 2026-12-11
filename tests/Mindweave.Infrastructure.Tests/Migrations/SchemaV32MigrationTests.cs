using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Version 32 (return and review, increment 4: “延伸” (Extend), requirements §10.10.5): a recommended node may record the dot
/// it was asked for, and its basis may then be that dot's conversation with its recap instead of a summary. Earlier
/// recommendations are kept as they were, in their order; rows asked for on a dot go with its conversation; automatic nodes
/// still need a basis summary, and a question never has a dot.
/// </summary>
public sealed class SchemaV32MigrationTests : IDisposable
{
    private const int Version = 32;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Earlier_recommendations_are_kept_and_a_node_may_extend_a_dot_with_a_recap()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using (var seed = _dir.Raw())
        {
            SqliteConnections.Execute(seed, """
                PRAGMA foreign_keys = ON;
                INSERT INTO workspace VALUES ('w', 'Rails', 1);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c', 'w', 'Gauge', 'manual', 1, 2);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('d', 'w', 'Brakes', 'manual', 1, 2);
                BEGIN;
                INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, base_title, display_name, name_source, created_at, updated_at)
                    VALUES ('n', 'w', 'c', 'v', 'Gauge', 'Gauge', 'base', 1, 1);
                INSERT INTO summary_version (id, node_id, seq, title, body, to_seq, origin, created_at) VALUES ('v', 'n', 1, 'Gauge', 'body', 1, 'generated', 1);
                COMMIT;
                INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, generation_id, generated_at, seq, state, updated_at)
                    VALUES ('r2', 'w', 'node', 'Why 1435 mm?', 'next', 'n', 'g', 5, 0, 'pending', 5);
                INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, generation_id, generated_at, seq, state, updated_at)
                    VALUES ('r1', 'w', 'question', 'who built it', NULL, NULL, 'g', 5, 1, 'ignored', 6);
                """);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal(0, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM pragma_foreign_key_check;"));

        // Kept as they were, in their rowid order, with no dot.
        Assert.Equal("r2,r1", SqliteConnections.Scalar<string>(raw, "SELECT group_concat(id) FROM (SELECT id FROM recommendation ORDER BY rowid);"));
        Assert.Equal("Why 1435 mm?|next|n|pending", SqliteConnections.Scalar<string>(raw, "SELECT question || '|' || reason || '|' || basis_node_id || '|' || state FROM recommendation WHERE id = 'r2';"));
        Assert.Equal(0, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM recommendation WHERE extends_conversation_id IS NOT NULL;"));

        SqliteConnections.Execute(raw, """
            PRAGMA foreign_keys = ON;
            INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, extends_conversation_id, generation_id, generated_at, seq, state, updated_at)
                VALUES ('e1', 'w', 'node', 'How do air brakes work?', 'from the recap', NULL, 'd', 'h', 7, 0, 'pending', 7);
            INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, extends_conversation_id, generation_id, generated_at, seq, state, updated_at)
                VALUES ('e2', 'w', 'node', 'Who chose the gauge?', NULL, 'n', 'c', 'h', 7, 1, 'pending', 7);
            """);

        // An automatic node still needs a basis summary; a question never has a dot.
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, """
            INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, extends_conversation_id, generation_id, generated_at, seq, state, updated_at)
                VALUES ('x1', 'w', 'node', 'q', NULL, NULL, NULL, 'h', 7, 0, 'pending', 7);
            """));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, """
            INSERT INTO recommendation (id, workspace_id, kind, question, reason, basis_node_id, extends_conversation_id, generation_id, generated_at, seq, state, updated_at)
                VALUES ('x2', 'w', 'question', 'q', NULL, NULL, 'd', 'h', 7, 0, 'pending', 7);
            """));

        // The rows asked for on a dot go with its conversation; those on a summary also go with the summary.
        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; DELETE FROM conversation WHERE id = 'd';");
        Assert.Equal("r2,r1,e2", SqliteConnections.Scalar<string>(raw, "SELECT group_concat(id) FROM (SELECT id FROM recommendation ORDER BY rowid);"));
        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; BEGIN; DELETE FROM summary_version WHERE node_id = 'n'; DELETE FROM summary_node WHERE id = 'n'; COMMIT;");
        Assert.Equal("r1", SqliteConnections.Scalar<string>(raw, "SELECT group_concat(id) FROM recommendation;"));
    }
}
