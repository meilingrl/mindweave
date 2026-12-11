using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Version 31 (owner, 2026-12-07): nothing changes shape; the version rises so that a failure stored with the error kind
/// 'model_not_found' is never opened by a build that cannot read it. Version-30 data is kept as it was.
/// </summary>
public sealed class SchemaV31MigrationTests : IDisposable
{
    private const int Version = 31;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_30_failures_are_kept_and_one_may_be_a_model_not_found()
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
                INSERT INTO message (id, conversation_id, seq, role, state, error_kind, error_detail, created_at)
                    VALUES ('m', 'c', 0, 'assistant', 'failed', 'invalid_response', 'HTTP 404: model not found', 2);
                """);
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("invalid_response|HTTP 404: model not found", SqliteConnections.Scalar<string>(raw, "SELECT error_kind || '|' || error_detail FROM message;"));
        SqliteConnections.Execute(raw, "UPDATE message SET error_kind = 'model_not_found';");
        Assert.Equal("model_not_found", SqliteConnections.Scalar<string>(raw, "SELECT error_kind FROM message;"));
    }
}
