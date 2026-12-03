using Mindweave.Application.Storage;

namespace Mindweave.Application.Startup;

/// <summary>
/// The service half of a start, as the Desktop asks for it (architecture §2; health check C1-3): open and upgrade the
/// data, mark what the previous run left unfinished, load the unread marks, and say what to show. Showing it is the
/// Desktop's.
/// </summary>
public interface IStartup
{
    /// <param name="upgrading">Told when the data is about to be upgraded, so the start-up page can say so (gap-schema-4).</param>
    Task<StartupOutcome> StartAsync(IProgress<DataUpgradeStarting>? upgrading, CancellationToken cancellationToken);

    /// <summary>What the recovery page offers: the backups and the databases earlier restores replaced (gap-schema-5).</summary>
    IReadOnlyList<BackupInfo> ListBackups();

    /// <summary>A restore from the recovery page, then the rest of a start.</summary>
    Task<StartupOutcome> RestoreAsync(BackupInfo backup, IProgress<DataUpgradeStarting>? upgrading, CancellationToken cancellationToken);

    /// <summary>
    /// Restoring from inside the running application (2026-11-12): the database is replaced (or, after a failure, the
    /// previous one put back) and then continues exactly as a start would.
    /// </summary>
    Task<InPlaceRestoreOutcome> RestoreInPlaceAsync(BackupInfo backup, string keptCopy, IProgress<DataUpgradeStarting>? upgrading, CancellationToken cancellationToken);
}
