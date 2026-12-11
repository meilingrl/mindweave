using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Infrastructure.Tests.Migrations;

/// <summary>
/// Upgrading version-21 data with a connection's cache lifetime (prompt caching step 3, requirements §10.11.4, architecture
/// §18.5): existing connections keep every field and get the default (NULL, one hour); only off, 5m and 1h are accepted.
/// </summary>
public sealed class SchemaV22MigrationTests : IDisposable
{
    private const int Version = 22;

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Version_21_connections_are_kept_with_the_default_lifetime()
    {
        await using (var old = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version < Version))))
        {
            Assert.True((await old.OpenAsync(Ct)).IsReady);
        }

        using (var seed = _dir.Raw())
        {
            SqliteConnections.Execute(seed, "INSERT INTO service_connection VALUES ('a', 'Anthropic', 'https://api.anthropic.com/v1', 'messages', 'a/k', 1, 2);");
        }

        await using var database = _dir.Database(new MigrationCatalog(MigrationCatalog.Default.Migrations.Where(m => m.Version <= Version)));
        var result = await database.OpenAsync(Ct);
        Assert.True(result.IsReady, $"{result.Status}: {result.ErrorDetail}");
        await database.CloseAsync();

        using var raw = _dir.Raw();
        Assert.Equal(Version, SqliteConnections.Scalar<long>(raw, "PRAGMA user_version;"));
        Assert.Equal("a|messages|a/k|NULL", SqliteConnections.Scalar<string>(raw, "SELECT id || '|' || protocol || '|' || credential_ref || '|' || coalesce(cache_lifetime, 'NULL') FROM service_connection;"));
        SqliteConnections.Execute(raw, "UPDATE service_connection SET cache_lifetime = '5m';");
        SqliteConnections.Execute(raw, "UPDATE service_connection SET cache_lifetime = 'off';");
        Assert.Throws<SqliteException>(() => SqliteConnections.Execute(raw, "UPDATE service_connection SET cache_lifetime = '24h';"));
    }
}
