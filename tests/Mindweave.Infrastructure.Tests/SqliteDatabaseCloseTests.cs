using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// Closing the database lets go of its files (found while looking into 0.6.65's Windows failure of erasing all data): a
/// read opens a connection of its own, so closing waits for the reads already admitted and admits no new ones. Until
/// then a read still running, or one admitted just before the close and not yet started, held the database file open
/// after the close returned. If the next session then moves the data aside, Windows refuses for an open file: the data
/// is put back and opened as before, instead of first-launch setup.
/// </summary>
public sealed class SqliteDatabaseCloseTests : IDisposable
{
    private static readonly TimeSpan Wait = TestWaits.Seconds(10);

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Closing_waits_for_a_read_in_progress()
    {
        await using var database = _dir.Database();
        Assert.True((await database.OpenAsync(Ct)).IsReady);
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var read = database.ReadAsync(c =>
        {
            reading.Set();
            Assert.True(release.Wait(Wait));
            return SqliteConnections.Scalar<long>(c, "SELECT count(*) FROM sqlite_master;");
        }, Ct);
        Assert.True(reading.Wait(Wait, Ct));

        var close = database.CloseAsync();
        Assert.NotSame(close, await Task.WhenAny(close, Task.Delay(TimeSpan.FromMilliseconds(300), Ct)));

        release.Set();
        await close.WaitAsync(Wait, Ct);
        Assert.True(read.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Closing_waits_for_a_read_admitted_just_before_it()
    {
        await using var database = _dir.Database();
        Assert.True((await database.OpenAsync(Ct)).IsReady);

        // Admitted while the database is open; its work starts on the thread pool, typically after the close below.
        var read = database.ReadAsync(c =>
        {
            Thread.Sleep(200);
            return SqliteConnections.Scalar<long>(c, "SELECT count(*) FROM sqlite_master;");
        }, Ct);
        await database.CloseAsync().WaitAsync(Wait, Ct);

        Assert.True(read.IsCompleted, "The close returned while an admitted read still held the database open.");
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.ReadAsync(_ => 0, Ct));
    }
}
