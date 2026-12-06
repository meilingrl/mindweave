using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Startup;
using Mindweave.Infrastructure.Hosting;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// The files of erasing all data (requirements v0.38 §10.8, architecture §17.5, design diagnostics-and-upkeep.md §2.4.1):
/// every file the app wrote for its data moves into one folder by rename, a failure moves everything back, and opening the
/// data deletes what an interrupted reset left before anything is read. What the app did not write stays.
/// </summary>
public sealed class DataFolderResetTests : IDisposable
{
    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    private string Data => _dir.Paths.DataDirectory;

    [Fact]
    public async Task Every_file_the_app_wrote_moves_into_one_folder_and_the_rest_stays()
    {
        await SeedAsync();
        var reset = Reset();

        reset.MoveDataAside();

        Assert.Equal(["instance.lock", "language", "notes.txt", "text-size", "zoom"], Directory.GetFiles(Data).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        var aside = Assert.Single(Directory.GetDirectories(Data));
        Assert.StartsWith("erasing-", Path.GetFileName(aside), StringComparison.Ordinal);
        Assert.Equal(
            ["backups", "logs", "mcp", "mindweave.db", "mindweave.db-shm", "mindweave.db-wal", "mindweave.db.replaced-20261120T080000000Z", "resources"],
            Directory.GetFileSystemEntries(aside).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_file_that_cannot_be_moved_puts_back_every_one_moved_and_names_it()
    {
        await SeedAsync();
        var before = Snapshot();
        var reset = Reset();
        reset.BeforeMoveForTests = path =>
        {
            if (Path.GetFileName(path) == "resources")
            {
                throw new IOException("in use");
            }
        };

        var failure = Assert.Throws<DataResetException>(reset.MoveDataAside);

        Assert.Equal(Path.Combine(Data, "resources"), failure.Path);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task A_log_folder_that_cannot_be_moved_is_emptied_and_the_reset_goes_on()
    {
        await SeedAsync();
        var reset = Reset();
        reset.BeforeMoveForTests = path =>
        {
            if (Path.GetFileName(path) == "logs")
            {
                throw new IOException("today's log is open");
            }
        };

        reset.MoveDataAside();

        Assert.False(File.Exists(Path.Combine(Data, "mindweave.db")));
        Assert.Empty(Directory.GetFiles(Path.Combine(Data, "logs")));
    }

    [Fact]
    public async Task Opening_the_data_first_finishes_an_interrupted_reset()
    {
        var aside = Path.Combine(Data, "erasing-20261130T080000000Z");
        Directory.CreateDirectory(Path.Combine(aside, "backups"));
        await File.WriteAllTextAsync(Path.Combine(aside, "mindweave.db"), "old data", Ct);
        await File.WriteAllTextAsync(Path.Combine(Data, "erasing-notes.txt"), "not the app's folder", Ct);
        await using var database = _dir.Database();

        var opened = await database.OpenAsync(Ct);

        Assert.True(opened.IsReady);
        Assert.False(Directory.Exists(aside));
        Assert.True(File.Exists(Path.Combine(Data, "erasing-notes.txt")));
    }

    [Fact]
    public async Task Measuring_counts_the_database_backups_with_replaced_data_attachments_and_log()
    {
        await SeedAsync();

        var contents = Reset().Measure();

        Assert.Equal(new DataFolderContents(DatabaseBytes: 3 + 4 + 5, Backups: 2, BackupBytes: 6 + 7 + 8, AttachmentBytes: 9, LogBytes: 10), contents);
    }

    private DataFolderReset Reset() => new(_dir.Paths, TimeProvider.System, NullLogger<DataFolderReset>.Instance);

    /// <summary>
    /// A data folder as the app leaves it, with sizes that add up: the database with its log files (3, 4, 5), a replaced
    /// database (6), a backup with its attachment copies (7, 8), an original (9), a log (10), an MCP server's folder; and
    /// what the app does not erase: the language, zoom and text size, the lock and a file of the user's.
    /// </summary>
    private async Task SeedAsync()
    {
        await Write("mindweave.db", 3);
        await Write("mindweave.db-wal", 4);
        await Write("mindweave.db-shm", 5);
        await Write("mindweave.db.replaced-20261120T080000000Z", 6);
        await Write("backups/mindweave-v22-20261101T090000000Z-before-conversation-delete.db", 7);
        await Write("backups/mindweave-v22-20261101T090000000Z-before-conversation-delete.db.resources/" + new string('a', 64), 8);
        await Write("resources/aa/" + new string('a', 64), 9);
        await Write("logs/mindweave-20261130.log", 10);
        await Write("mcp/server-1/state.json", 2);
        await Write("language", 2);
        await Write("zoom", 3);
        await Write("text-size", 2);
        await Write("instance.lock", 1);
        await Write("notes.txt", 1);

        async Task Write(string relative, int bytes)
        {
            var path = Path.Combine(Data, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, new byte[bytes], Ct);
        }
    }

    private List<string> Snapshot() =>
        [.. Directory.GetFiles(Data, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Data, f)).Order(StringComparer.Ordinal)];
}
