namespace Mindweave.Application.Storage;

/// <summary>
/// What a delete does with the backup it made first when the delete itself fails with a storage error (D-050, health check
/// C4-6). Deleting conversations and deleting a workspace follow this one rule.
/// </summary>
internal static class BackupBeforeDelete
{
    /// <summary>
    /// Only a full disk drops the backup: it then only takes room the user needs. After an I/O error or corruption the backup
    /// just made and verified may be the only sound copy, so it stays, and so it does after any other storage error.
    /// </summary>
    public static bool Drops(StorageWriteException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure.Kind == StorageFailureKind.Full;
    }
}
