namespace Mindweave.Application.Startup;

/// <summary>
/// A copy the app keeps that still holds deleted content (architecture §17.3): a backup, or the database an earlier restore
/// replaced, that has a conversation, a summary version or a resource whose ID is not in the current data. A copy that
/// cannot be read to find out is <paramref name="Unreadable"/>; it may hold deleted content and cannot be restored, so it
/// is erased with the others.
/// </summary>
public sealed record ErasableCopy(BackupInfo? Backup, LeftoverDatabase? Leftover, bool Unreadable = false)
{
    public DateTimeOffset At => Backup?.CreatedAt ?? Leftover!.ReplacedAt;

    public long SizeBytes => Backup?.SizeBytes ?? Leftover!.SizeBytes;

    /// <summary>A replaced database (listed by its leftover files, or as a backup of reason <see cref="BackupReason.Replaced"/>).</summary>
    public bool IsReplaced => Leftover is not null || Backup?.Reason == BackupReason.Replaced;

    /// <summary>A stable identity: the backup's path, or the leftover's first file.</summary>
    public string Key => Backup?.Path ?? Leftover!.Files[0];
}

/// <summary>
/// The free space erasing needs (the rewrite and the fresh backup), and what the disk holding the data has; null when it
/// cannot be read, and then the erase is not refused for it.
/// </summary>
public sealed record EraseSpace(long Needed, long? Available)
{
    public bool IsEnough => Available is not { } available || available >= Needed;
}

/// <summary>
/// What erasing found: the copies it will delete, and the space. <paramref name="Superseded"/> are the backups earlier
/// erases made that hold nothing deleted since: the fresh backup takes their place, so they go after it is made and there
/// is never more than one (owner, 2026-11-30).
/// </summary>
public sealed record ErasePlan(IReadOnlyList<ErasableCopy> Copies, EraseSpace Space, IReadOnlyList<ErasableCopy>? Superseded = null)
{
    public IReadOnlyList<ErasableCopy> Superseded { get; } = Superseded ?? [];

    public long CopiesBytes => Copies.Sum(c => c.SizeBytes);

    /// <summary>The same copies as <paramref name="other"/>, by identity.</summary>
    public bool SameCopies(ErasePlan other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Copies.Select(c => c.Key).Order(StringComparer.Ordinal).SequenceEqual(other.Copies.Select(c => c.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }
}

public enum EraseStatus
{
    /// <summary>The database was rewritten, a fresh backup made, and every copy that held deleted content deleted.</summary>
    Erased,

    /// <summary>Refused before anything changed: the disk has less free space than <see cref="EraseSpace.Needed"/>.</summary>
    NotEnoughSpace,

    /// <summary>Nothing changed: the copies found now are not the ones confirmed; the new plan is to be confirmed again.</summary>
    Changed,

    /// <summary>The rewrite failed; the database is as it was and nothing was deleted.</summary>
    RewriteFailed,

    /// <summary>The database was rewritten, but the fresh backup failed: no old copy was deleted.</summary>
    BackupFailed,

    /// <summary>Done except for the copies in <see cref="EraseOutcome.Left"/>, which could not be deleted; erasing again retries them.</summary>
    PartlyErased,
}

/// <param name="Plan">What was confirmed, or for <see cref="EraseStatus.Changed"/> and <see cref="EraseStatus.NotEnoughSpace"/> what was found now.</param>
/// <param name="FreshBackup">The backup made of the current data, once made.</param>
/// <param name="Left">The copies that could not be deleted.</param>
public sealed record EraseOutcome(EraseStatus Status, ErasePlan Plan, string? FreshBackup = null, IReadOnlyList<ErasableCopy>? Left = null);

/// <summary>
/// Erasing deleted content for good (requirements §10.8, architecture §17.3): every copy the app keeps is made to match the
/// current data. In this order: the database file is rewritten, one fresh backup is made, then the copies that still hold
/// deleted content are deleted with the attachment copies beside them. Every step is safe alone, so running it again
/// finishes an interrupted erase; nothing is recorded about what was erased. The caller stops running work first.
/// </summary>
public interface IErasure
{
    /// <summary>What erasing would delete, and whether the space is enough. Changes nothing.</summary>
    Task<ErasePlan> InspectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Erases, when what is found now is what was <paramref name="confirmed"/>. Throws a
    /// <see cref="Storage.StorageWriteException"/> while storage is paused, with nothing changed.
    /// </summary>
    Task<EraseOutcome> EraseAsync(ErasePlan confirmed, CancellationToken cancellationToken);
}

/// <summary>The storage steps of erasing (architecture §17.1), implemented by Infrastructure.</summary>
public interface IDeletedContentStore
{
    /// <summary>
    /// The backups and replaced databases that hold a conversation, a summary version or a resource whose ID is not in the
    /// current data, newest first. Each is opened read-only to find out.
    /// </summary>
    Task<IReadOnlyList<ErasableCopy>> FindCopiesWithDeletedContentAsync(CancellationToken cancellationToken);

    /// <summary>The space the rewrite and the fresh backup need, and what is free on the data's disk.</summary>
    Task<EraseSpace> MeasureSpaceAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Rewrites the database file on the single writer, so no deleted text is left in free pages, the search index or the
    /// write-ahead log: the log is folded in, the search index merged, the file rebuilt, and the log emptied. A failure
    /// leaves the data as it was.
    /// </summary>
    Task RewriteAsync(CancellationToken cancellationToken);

    /// <summary>Deletes one copy with the attachment copies beside it; a failure (in use, no permission) is thrown.</summary>
    void Delete(ErasableCopy copy);

    /// <summary>
    /// Removes what is left of earlier copies without the copy itself: attachment copies whose backup is gone, and backups
    /// an interrupted write left unfinished. Best effort.
    /// </summary>
    void DeleteStrayPieces();
}
