using Mindweave.Application.Credentials;

namespace Mindweave.Application.Startup;

/// <summary>
/// What erasing all data would remove, for the dialog (requirements v0.38 §10.8): the database with its log files, the
/// backups and replaced databases (with the attachment copies beside them), the attachment originals and the log.
/// </summary>
public sealed record DataFolderContents(long DatabaseBytes, int Backups, long BackupBytes, long AttachmentBytes, long LogBytes)
{
    public long TotalBytes => DatabaseBytes + BackupBytes + AttachmentBytes + LogBytes;
}

/// <summary>What the dialog shows: the files, and how many keys the system's key store holds (null when it did not answer).</summary>
public sealed record EraseAllPlan(DataFolderContents Contents, int? Keys);

/// <summary>A file of the data folder could not be moved aside; every one already moved was put back.</summary>
public sealed class DataResetException : IOException
{
    public DataResetException()
    {
    }

    public DataResetException(string message)
        : base(message)
    {
    }

    public DataResetException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public DataResetException(string path, string message, Exception innerException)
        : base(message, innerException) => Path = path;

    /// <summary>The file or folder that could not be moved.</summary>
    public string Path { get; } = string.Empty;
}

/// <summary>The files of erasing all data (architecture §17.5), implemented by Infrastructure.</summary>
public interface IDataReset
{
    DataFolderContents Measure();

    /// <summary>
    /// Moves every file the app wrote for its data into one folder <c>erasing-&lt;time&gt;</c> inside the data folder, by
    /// rename. The database must be closed. When one cannot be moved, every one already moved is put back and a
    /// <see cref="DataResetException"/> names it. The folder is deleted when the data is next opened.
    /// </summary>
    void MoveDataAside();
}

/// <summary>
/// Erasing all data, a reset to first launch (requirements v0.38 §10.8, architecture §17.5): the part that runs while the
/// session still does. The caller stops running work, then removes the keys, then ends the session and moves the files.
/// </summary>
public interface IEraseAll
{
    Task<EraseAllPlan> InspectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Removes every key of the channel (design §2.3, "remove all keys"). Throws <see cref="CredentialUnavailableException"/>
    /// when the key store does not answer, with nothing changed.
    /// </summary>
    Task<AllKeysRemoval> RemoveKeysAsync(CancellationToken cancellationToken);
}

/// <summary>The part of erasing all data that runs while the session still does (architecture §17.5).</summary>
public sealed class EraseAllService(IDataReset reset, IKeyRemoval keys, KeySweep sweep) : IEraseAll
{
    public async Task<EraseAllPlan> InspectAsync(CancellationToken cancellationToken)
    {
        var contents = await Task.Run(reset.Measure, cancellationToken).ConfigureAwait(false);
        int? count;
        try
        {
            count = await sweep.CountAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CredentialUnavailableException)
        {
            // Listed again when the reset runs; the dialog says the key store did not answer now.
            count = null;
        }

        return new EraseAllPlan(contents, count);
    }

    public Task<AllKeysRemoval> RemoveKeysAsync(CancellationToken cancellationToken) => keys.RemoveAllAsync(cancellationToken);
}
