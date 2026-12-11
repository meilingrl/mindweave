using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Version 23 (several connections, step 4): nothing changes shape; the version rises so that a connection stored with the
/// protocol 'responses' is never opened by a build that cannot read it. Version-22 data is kept as it was.
/// </summary>
public sealed class SchemaV23MigrationTests : IDisposable
{
    private const int Version = 23;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_22_connections_are_kept_and_one_may_speak_responses()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using (var seed = _dir.Raw())
        {
            SqliteConnections.Execute(seed, "INSERT INTO service_connection VALUES ('c', 'Relay', 'https://relay.example.com/v1', 'chat_completions', 'c/k', 1, 2, '1h');");
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("c|chat_completions|1h", SqliteConnections.Scalar<string>(raw, "SELECT id || '|' || protocol || '|' || cache_lifetime FROM service_connection;"));
        SqliteConnections.Execute(raw, "UPDATE service_connection SET protocol = 'responses';");
        Assert.Equal("responses", SqliteConnections.Scalar<string>(raw, "SELECT protocol FROM service_connection;"));
    }
}
