using System.Globalization;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Startup;

namespace Mindweave.Infrastructure.Hosting;

/// <summary>
/// The files of erasing all data (architecture §17.5). Every file the app wrote for its data moves into one folder
/// <c>erasing-&lt;time&gt;</c> inside the data folder, by rename on the same disk, so nothing is deleted until all of it is
/// out of the way; opening the data deletes that folder (<see cref="FinishInterrupted"/>), so an interrupted reset finishes
/// at the next start and half-erased data is never opened. The language file, the zoom and text-size files, the
/// single-instance lock and anything the app did not write stay.
/// </summary>
public sealed partial class DataFolderReset(AppPaths paths, TimeProvider time, ILogger<DataFolderReset> logger) : IDataReset
{
    private const string AsidePrefix = "erasing-";
    private const string StampFormat = "yyyyMMdd'T'HHmmssfff'Z'";

    /// <summary>Test seam: runs with each path right before it is moved, so a test can make one fail.</summary>
    internal Action<string>? BeforeMoveForTests { get; set; }

    public DataFolderContents Measure()
    {
        var database = DatabaseFiles().Sum(SizeOf);
        var replaced = ReplacedFiles().ToArray();
        var backups = Directory.Exists(paths.BackupDirectory)
            ? Directory.EnumerateFiles(paths.BackupDirectory, "mindweave-v*.db").Count()
            : 0;
        return new DataFolderContents(
            database,
            backups + replaced.Count(f => !f.EndsWith("-wal", StringComparison.Ordinal) && !f.EndsWith("-shm", StringComparison.Ordinal)),
            replaced.Sum(SizeOf) + SizeOfFolder(paths.BackupDirectory),
            SizeOfFolder(paths.ResourceDirectory),
            SizeOfFolder(paths.LogDirectory));
    }

    public void MoveDataAside()
    {
        var aside = Path.Combine(paths.DataDirectory, AsidePrefix + time.GetUtcNow().UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture));
        Directory.CreateDirectory(aside);
        var moved = new List<(string From, string To)>();
        foreach (var path in WrittenByTheApp())
        {
            var target = Path.Combine(aside, Path.GetFileName(path));
            try
            {
                BeforeMoveForTests?.Invoke(path);
                if (Directory.Exists(path))
                {
                    Directory.Move(path, target);
                }
                else
                {
                    File.Move(path, target);
                }

                moved.Add((path, target));
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && path == paths.LogDirectory)
            {
                // The session that starts next may already hold today's log open, which Windows will not move. The log is
                // not the data: its files are deleted where they can be, and the reset goes on.
                LogLogsNotMoved(logger, ex);
                DeleteFilesWhereTheyCanBe(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                PutBack(moved);
                TryDeleteEmpty(aside);
                LogMoveFailed(logger, ex, path);
                throw new DataResetException(path, $"Could not move {path} aside; everything moved was put back.", ex);
            }
        }

        LogMovedAside(logger, moved.Count);
    }

    /// <summary>
    /// Deletes what an earlier reset moved aside; called before the data is opened. A folder that cannot be deleted yet (a
    /// file in use) is logged and tried again at the next start; the data it held is not the app's any more.
    /// </summary>
    internal static void FinishInterrupted(AppPaths paths, ILogger logger)
    {
        if (!Directory.Exists(paths.DataDirectory))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(paths.DataDirectory, AsidePrefix + "*"))
        {
            if (!DateTime.TryParseExact(Path.GetFileName(folder)[AsidePrefix.Length..], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            {
                continue;
            }

            try
            {
                Directory.Delete(folder, recursive: true);
                LogFinished(logger);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogFinishFailed(logger, ex);
            }
        }
    }

    /// <summary>
    /// Every file or folder the app writes for its data, in the order they move: the database first (once it is gone
    /// nothing else can be opened), then replaced databases, backups, attachment originals, MCP servers' working folders
    /// and the log.
    /// </summary>
    private IEnumerable<string> WrittenByTheApp()
    {
        foreach (var file in DatabaseFiles().Concat(ReplacedFiles()))
        {
            yield return file;
        }

        var restoring = paths.DatabasePath + ".restoring";
        if (File.Exists(restoring))
        {
            yield return restoring;
        }

        var probe = Path.Combine(paths.DataDirectory, ".storage-probe");
        if (File.Exists(probe))
        {
            yield return probe;
        }

        foreach (var folder in new[] { paths.BackupDirectory, paths.ResourceDirectory, Path.Combine(paths.DataDirectory, "mcp"), paths.LogDirectory })
        {
            if (Directory.Exists(folder))
            {
                yield return folder;
            }
        }
    }

    private IEnumerable<string> DatabaseFiles() =>
        new[] { string.Empty, "-wal", "-shm", "-journal" }.Select(s => paths.DatabasePath + s).Where(File.Exists);

    private IEnumerable<string> ReplacedFiles() =>
        Directory.Exists(paths.DataDirectory)
            ? Directory.EnumerateFiles(paths.DataDirectory, Path.GetFileName(paths.DatabasePath) + ".replaced-*").Order(StringComparer.Ordinal)
            : [];

    private void PutBack(List<(string From, string To)> moved)
    {
        for (var i = moved.Count - 1; i >= 0; i--)
        {
            try
            {
                if (Directory.Exists(moved[i].To))
                {
                    Directory.Move(moved[i].To, moved[i].From);
                }
                else
                {
                    File.Move(moved[i].To, moved[i].From);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogPutBackFailed(logger, ex, moved[i].To, moved[i].From);
            }
        }
    }

    private static void DeleteFilesWhereTheyCanBe(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToArray())
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use by the logger of the session starting now; it holds only that session's lines from here on.
            }
        }
    }

    private static void TryDeleteEmpty(string folder)
    {
        try
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An empty folder named for a reset is deleted at the next start anyway.
        }
    }

    private static long SizeOf(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static long SizeOfFolder(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase all: {Count} files and folders of the data were moved aside")]
    private static partial void LogMovedAside(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase all: {Path} could not be moved aside; everything was put back")]
    private static partial void LogMoveFailed(ILogger logger, Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Erase all: {From} could not be put back to {To}; move it back by hand before starting again")]
    private static partial void LogPutBackFailed(ILogger logger, Exception exception, string from, string to);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase all: the log folder could not be moved aside; its files were deleted where they could be")]
    private static partial void LogLogsNotMoved(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Erase all: the data moved aside by a reset was deleted")]
    private static partial void LogFinished(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase all: the data moved aside by a reset could not all be deleted; the next start tries again")]
    private static partial void LogFinishFailed(ILogger logger, Exception exception);
}
