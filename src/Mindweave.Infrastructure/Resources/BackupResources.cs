using System.Collections.Concurrent;
using Mindweave.Core.Resources;

namespace Mindweave.Infrastructure.Resources;

/// <summary>Where a backup keeps the attachment originals its delete removed: a folder beside it, named after it.</summary>
internal static class BackupResources
{
    public const string Suffix = ".resources";

    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.Ordinal);

    public static string DirectoryOf(string backupPath) => backupPath + Suffix;

    /// <summary>
    /// Held while copies move between a backup folder and the store, and by a sweep while it decides what backups need:
    /// a copy handed back during a sweep is never taken by it.
    /// </summary>
    public static object GateFor(string backupDirectory) => Gates.GetOrAdd(Path.GetFullPath(backupDirectory), _ => new object());

    /// <summary>
    /// Removes a backup's originals folder, if any, after handing its copies back to the store at
    /// <paramref name="resourceDirectory"/> (health check P1-2): restored data may still name an original whose only copy is
    /// here, and a sweep later deletes those nothing names. A copy the store already has is dropped. Throws like
    /// <see cref="Directory.Delete(string, bool)"/>.
    /// </summary>
    public static void DeleteFor(string backupPath, string resourceDirectory)
    {
        var folder = DirectoryOf(backupPath);
        if (!Directory.Exists(folder))
        {
            return;
        }

        lock (GateFor(Path.GetDirectoryName(Path.GetFullPath(backupPath))!))
        {
            foreach (var copy in Directory.EnumerateFiles(folder))
            {
                if (!ContentHash.TryParse(Path.GetFileName(copy), out var hash))
                {
                    continue;
                }

                var target = Path.Combine(resourceDirectory, hash.Hex[..2], hash.Hex);
                if (!File.Exists(target))
                {
                    // Same volume: a rename, so the name in the store holds the whole content from the start.
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(copy, target);
                }
            }

            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Bytes the backup's originals take, 0 without any.</summary>
    public static long SizeFor(string backupPath)
    {
        var folder = DirectoryOf(backupPath);
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles().Sum(f => f.Length) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
