using Mindweave.Application.Storage;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Faults;

/// <summary>
/// Low finding gap-native-interop-7: a failed file write is read per system. On macOS and Linux the HResult is the errno, so a
/// read-only volume and an exceeded quota are not plain I/O errors, and Windows codes are not read into it.
/// </summary>
public class DiskFailureClassifyTests
{
    [Theory]
    [InlineData(28, false, StorageFailureKind.Full)] // ENOSPC
    [InlineData(69, true, StorageFailureKind.Full)] // EDQUOT on macOS
    [InlineData(122, false, StorageFailureKind.Full)] // EDQUOT on Linux
    [InlineData(30, true, StorageFailureKind.ReadOnly)] // EROFS
    [InlineData(30, false, StorageFailureKind.ReadOnly)]
    [InlineData(39, false, StorageFailureKind.IoError)] // ENOTEMPTY, not ERROR_HANDLE_DISK_FULL
    [InlineData(112, true, StorageFailureKind.IoError)] // not ERROR_DISK_FULL
    [InlineData(5, true, StorageFailureKind.IoError)] // EIO
    public void On_macos_and_linux_the_errno_decides(int errno, bool macOS, StorageFailureKind expected) =>
        Assert.Equal(expected, SqliteDiskProbe.Classify(new IOException("probe", errno), windows: false, macOS));

    [Theory]
    [InlineData(unchecked((int)0x80070070), StorageFailureKind.Full)] // ERROR_DISK_FULL
    [InlineData(unchecked((int)0x80070027), StorageFailureKind.Full)] // ERROR_HANDLE_DISK_FULL
    [InlineData(unchecked((int)0x80070013), StorageFailureKind.ReadOnly)] // ERROR_WRITE_PROTECT
    [InlineData(unchecked((int)0x8007001F), StorageFailureKind.IoError)] // ERROR_GEN_FAILURE
    public void On_windows_the_win32_code_decides(int hresult, StorageFailureKind expected) =>
        Assert.Equal(expected, SqliteDiskProbe.Classify(new IOException("probe", hresult), windows: true, macOS: false));

    [Fact]
    public void Access_refused_is_read_only_everywhere()
    {
        Assert.Equal(StorageFailureKind.ReadOnly, SqliteDiskProbe.Classify(new UnauthorizedAccessException(), windows: false, macOS: true));
        Assert.Equal(StorageFailureKind.ReadOnly, SqliteDiskProbe.Classify(new UnauthorizedAccessException(), windows: true, macOS: false));
    }
}
