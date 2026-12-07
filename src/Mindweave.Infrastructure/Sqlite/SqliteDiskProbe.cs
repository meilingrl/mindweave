using Mindweave.Application.Storage;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>The file-system half of the storage probe: whether the disk under the data directory takes writes.</summary>
internal static class SqliteDiskProbe
{
    /// <summary>
    /// Writes <see cref="ProbeBytes"/> to a file in <paramref name="dataDirectory"/>, flushes it through to the disk and
    /// deletes it again. A failure is a <see cref="StorageWriteException"/> classified as read-only, full or I/O error.
    /// </summary>
    public static void Write(string dataDirectory)
    {
        var probe = Path.Combine(dataDirectory, ".storage-probe");
        try
        {
            using (var stream = new FileStream(probe, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(new byte[ProbeBytes]);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageWriteException(Classify(ex), ex.Message, ex);
        }
        finally
        {
            try
            {
                File.Delete(probe);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>What a failed file write says about the disk under it, on this system.</summary>
    internal static StorageFailureKind Classify(Exception ex) => Classify(ex, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());

    /// <summary>
    /// What a failed file write says about the disk under it (gap-native-interop-7). Access refused is read-only. On Windows
    /// the Win32 code is in the low word of the HResult: ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL are full,
    /// ERROR_WRITE_PROTECT is read-only. Elsewhere the HResult is the errno: ENOSPC and EDQUOT (69 on macOS, 122 on Linux) are
    /// full, EROFS is read-only. Anything else is an I/O error.
    /// </summary>
    internal static StorageFailureKind Classify(Exception ex, bool windows, bool macOS)
    {
        ArgumentNullException.ThrowIfNull(ex);
        if (ex is UnauthorizedAccessException)
        {
            return StorageFailureKind.ReadOnly;
        }

        if (windows)
        {
            return (ex.HResult & 0xFFFF) switch
            {
                0x70 or 0x27 => StorageFailureKind.Full,
                0x13 => StorageFailureKind.ReadOnly,
                _ => StorageFailureKind.IoError,
            };
        }

        const int ENOSPC = 28, EROFS = 30;
        var edquot = macOS ? 69 : 122;
        return ex.HResult == ENOSPC || ex.HResult == edquot ? StorageFailureKind.Full
            : ex.HResult == EROFS ? StorageFailureKind.ReadOnly
            : StorageFailureKind.IoError;
    }

    /// <summary>How much the probe writes: more than a typical question or summary, so recovery is not declared early.</summary>
    internal const int ProbeBytes = 64 * 1024;
}
