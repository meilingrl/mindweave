using Microsoft.Data.Sqlite;
using Mindweave.Application.Startup;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Upgrading version-20 data so a connection may speak Messages (requirements §10.11.2, item 1; architecture §7.5): the
/// connections and their models are kept as they were, the current model stays current, and only the three protocols are
/// accepted. A failing later step leaves version 20 as it was.
/// </summary>
public sealed class SchemaV21MigrationTests : IDisposable
{
    private const int Version = 21;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_20_connections_and_models_are_kept_and_a_connection_may_speak_messages()
    {
        await SeedPreviousAsync();

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal(0, Scalar<long>(raw, "SELECT count(*) FROM pragma_foreign_key_check;"));
        Assert.Equal("c|fake|https://fake.example/v1|chat_completions|c/k|1|2", Scalar<string>(raw, "SELECT id || '|' || name || '|' || base_url || '|' || protocol || '|' || credential_ref || '|' || created_at || '|' || updated_at FROM service_connection;"));
        Assert.Equal("m|c", Scalar<string>(raw, "SELECT id || '|' || connection_id FROM model_config;"));
        Assert.Equal("m", Scalar<string>(raw, "SELECT value FROM app_state WHERE key = 'active_model_config_id';"));

        SqliteConnections.Execute(raw, "PRAGMA foreign_keys = ON;");
        SqliteConnections.Execute(raw, "INSERT INTO service_connection VALUES ('a', 'Anthropic', 'https://api.anthropic.com/v1', 'messages', 'a/k', 3, 3);");
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "INSERT INTO service_connection VALUES ('x', 'x', 'https://x', 'websocket', 'x/k', 3, 3);"));

        // The model's reference still points at the rebuilt table: a connection with models is not deleted under them.
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "DELETE FROM service_connection WHERE id = 'c';"));
    }

    [Fact]
    public async Task A_failing_upgrade_after_this_step_leaves_version_20_as_it_was()
    {
        await SeedPreviousAsync();

        await using (var failing = _dir.Database(new MigrationCatalog([.. MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version), new Migration(Version + 1, "broken", (_, _) => throw new InvalidOperationException("simulated failure"))])))
        {
            Assert.Equal(DatabaseOpenStatus.MigrationFailed, (await failing.OpenAsync(Ct)).Status);
        }

        using var raw = _dir.Raw();
        Assert.Equal(Version - 1, Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Contains("'chat_completions')", Scalar<string>(raw, "SELECT sql FROM sqlite_master WHERE name = 'service_connection';"), StringComparison.Ordinal);
        Assert.Equal(1, Scalar<long>(raw, "SELECT count(*) FROM model_config;"));
    }

    private static T? Scalar<T>(SqliteConnection connection, string sql) => SqliteConnections.Scalar<T>(connection, sql);

    /// <summary>The one configuration as the first release saved it.</summary>
    private async Task SeedPreviousAsync()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using var seed = _dir.Raw();
        SqliteConnections.Execute(seed, """
            BEGIN;
            INSERT INTO service_connection VALUES ('c', 'fake', 'https://fake.example/v1', 'chat_completions', 'c/k', 1, 2);
            INSERT INTO model_config (id, connection_id, model, created_at, updated_at) VALUES ('m', 'c', 'fake-model', 1, 1);
            INSERT INTO app_state VALUES ('active_model_config_id', 'm');
            COMMIT;
            """);
    }
}
