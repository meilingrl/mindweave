using Microsoft.Extensions.Logging;
using Mindweave.Application.Storage;

namespace Mindweave.Application.Startup;

/// <summary>
/// The erase steps and their order (architecture §17.1, §17.3). Each step is safe by itself: a failed rewrite leaves the
/// data as it was; a failed fresh backup stops before any old copy is deleted; a copy that cannot be deleted is named and
/// the others still go. Running it again finishes what an interruption left.
/// </summary>
public sealed partial class ErasureService(
    IDeletedContentStore store,
    IDatabaseBackup backup,
    IBackupFiles files,
    IResourceBlobStore blobs,
    StorageHealth health,
    ILogger<ErasureService> logger) : IErasure
{
    public async Task<ErasePlan> InspectAsync(CancellationToken cancellationToken)
    {
        var copies = await store.FindCopiesWithDeletedContentAsync(cancellationToken).ConfigureAwait(false);
        var space = await store.MeasureSpaceAsync(cancellationToken).ConfigureAwait(false);
        var superseded = files.ListBackups()
            .Where(b => b.Reason == BackupReason.AfterErase && !copies.Any(c => c.Backup?.Path == b.Path))
            .Select(b => new ErasableCopy(b, null))
            .ToArray();
        return new ErasePlan(copies, space, superseded);
    }

    public async Task<EraseOutcome> EraseAsync(ErasePlan confirmed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        health.ThrowIfBlocked();

        // Looked at again: the user confirmed a list, and only that list is deleted.
        var plan = await InspectAsync(cancellationToken).ConfigureAwait(false);
        if (!plan.Space.IsEnough)
        {
            LogNotEnoughSpace(logger, plan.Space.Needed, plan.Space.Available);
            return new EraseOutcome(EraseStatus.NotEnoughSpace, plan);
        }

        if (!plan.SameCopies(confirmed))
        {
            return new EraseOutcome(EraseStatus.Changed, plan);
        }

        try
        {
            await store.RewriteAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // Any failure of the rewrite leaves the data as it was: say so, delete nothing.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogRewriteFailed(logger, ex);
            return new EraseOutcome(EraseStatus.RewriteFailed, plan);
        }

        string fresh;
        try
        {
            fresh = await backup.BackupAsync(BackupReason.AfterErase, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // Without a fresh copy of the current data no old copy may go.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogBackupFailed(logger, ex);
            return new EraseOutcome(EraseStatus.BackupFailed, plan);
        }

        // The copies that held deleted content, then the backups earlier erases made: the fresh one takes their place.
        var left = new List<ErasableCopy>();
        foreach (var copy in plan.Copies.Concat(plan.Superseded))
        {
            try
            {
                store.Delete(copy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                LogCopyNotDeleted(logger, ex);
                left.Add(copy);
            }
        }

        store.DeleteStrayPieces();

        // Originals only the deleted replaced databases still named go too (architecture §15.2).
        await Resources.ResourceService.SweepQuietlyAsync(blobs, logger).ConfigureAwait(false);
        LogErased(logger, plan.Copies.Count - left.Count, left.Count);
        return left.Count == 0
            ? new EraseOutcome(EraseStatus.Erased, plan, fresh)
            : new EraseOutcome(EraseStatus.PartlyErased, plan, fresh, left);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Erase refused: {Needed} bytes of free space needed, {Available} free")]
    private static partial void LogNotEnoughSpace(ILogger logger, long needed, long? available);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase: the database could not be rewritten; nothing was deleted")]
    private static partial void LogRewriteFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase: the fresh backup failed; no old copy was deleted")]
    private static partial void LogBackupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erase: a copy holding deleted content could not be deleted")]
    private static partial void LogCopyNotDeleted(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Erased deleted content: database rewritten, one fresh backup, {Deleted} old copies deleted, {Left} left")]
    private static partial void LogErased(ILogger logger, int deleted, int left);
}
