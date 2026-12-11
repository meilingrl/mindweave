using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Version 24 (quoting, D-054): the table of quotes that wait to be sent. Version-23 data is kept as it was; a quote belongs to
/// a composer (a conversation and its slot) or to none, never half of each, and is never empty unless a resource stands for it.
/// </summary>
public sealed class SchemaV24MigrationTests : IDisposable
{
    private const int Version = 24;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_23_data_is_kept_and_pending_quotes_keep_their_rules()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using (var seed = _dir.Raw())
        {
            SqliteConnections.Execute(seed, """
                INSERT INTO workspace VALUES ('w', 'Rails', 1);
                INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES ('c', 'w', 'Gauge', 'manual', 1, 2);
                INSERT INTO draft VALUES ('c', 'primary', 'Why 1435?', 3);
                """);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("Why 1435?", SqliteConnections.Scalar<string>(raw, "SELECT text FROM draft WHERE conversation_id = 'c';"));

        SqliteConnections.Execute(raw, """
            PRAGMA foreign_keys = ON;
            INSERT INTO pending_quote VALUES ('q1', 'c', 'primary', 0, 'a gauge of 1435 mm', '{"number":1,"note":"odd"}', NULL, 4);
            INSERT INTO pending_quote VALUES ('q2', NULL, NULL, 0, 'from another app', NULL, NULL, 5);
            """);
        Assert.Equal(2, SqliteConnections.Scalar<long>(raw, "SELECT count(*) FROM pending_quote;"));

        // Half an owner, or an empty quote with no resource, is refused.
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO pending_quote VALUES ('q3', 'c', NULL, 1, 'x', NULL, NULL, 6);"));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO pending_quote VALUES ('q4', NULL, 'primary', 1, 'x', NULL, NULL, 6);"));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO pending_quote VALUES ('q5', NULL, NULL, 1, '', NULL, NULL, 6);"));

        // A composer's quotes go with their conversation; those of no conversation stay.
        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON; DELETE FROM draft WHERE conversation_id = 'c'; DELETE FROM conversation WHERE id = 'c';");
        Assert.Equal("q2", SqliteConnections.Scalar<string>(raw, "SELECT group_concat(id) FROM pending_quote;"));
    }
}
