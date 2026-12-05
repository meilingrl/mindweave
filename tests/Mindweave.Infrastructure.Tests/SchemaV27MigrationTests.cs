using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// Version 27 (recaps chosen by actions, D-060): each recap keeps why it was written. A recap of version-26 data keeps
/// everything and has no reason; a reason is a JSON object or nothing.
/// </summary>
public sealed class SchemaV27MigrationTests : IDisposable
{
    private const int Version = 27;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task A_recap_written_before_keeps_everything_and_has_no_reason()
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
                INSERT INTO recap VALUES ('c', '["铁轨的间距来自马车"]', 3, 'g', 4);
                """);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("[\"铁轨的间距来自马车\"]|3|g|4|", SqliteConnections.Scalar<string>(raw, "SELECT key_points || '|' || covers_seq || '|' || generation_id || '|' || generated_at || '|' || coalesce(reason, '') FROM recap;"));

        SqliteConnections.Execute(raw, """UPDATE recap SET reason = '{"asked":true}';""");
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "UPDATE recap SET reason = '[1]';"));
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "UPDATE recap SET reason = 'asked';"));
    }
}
