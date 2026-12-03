namespace Mindweave.Application.Storage;

/// <summary>
/// The local database is not open, or is closing and accepts no further writes (health check C1-6). An expected state
/// during an exit, a restore or erasing, unlike a defect: a caller that may run then (a sweep, a checkpoint) catches this,
/// and nothing else.
/// </summary>
public sealed class StorageClosedException : Exception
{
    public StorageClosedException()
        : base("The database is not open.")
    {
    }

    public StorageClosedException(string message)
        : base(message)
    {
    }

    public StorageClosedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
