using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Reading;
using Mindweave.Application.Share;
using Mindweave.Application.Startup;
using Mindweave.Application.Summaries;

namespace Mindweave.Application.Storage;

/// <summary>Saves everything kept in memory before the data is closed (architecture §12.3 step 4).</summary>
public interface ISaveBeforeClose
{
    /// <summary>
    /// What is left unsaved; <see cref="UnsavedWork.Any"/> is false when nothing the user wrote or received is, while page
    /// state alone may degrade. Idempotent: what is already saved is not written again.
    /// </summary>
    Task<UnsavedWork> SaveAsync();
}

/// <summary>
/// What a save before closing could not write, by kind, so that quitting without saving can say what is lost
/// (errors-9, D-042; architecture §12.3 step 5).
/// </summary>
/// <param name="SummaryEdits">Edits to summaries not yet saved.</param>
/// <param name="Drafts">Unsent question drafts and reading positions.</param>
/// <param name="Answers">The end of answers that were stopped or failed: what came after their last checkpoint.</param>
public sealed record UnsavedWork(bool SummaryEdits, bool Drafts, bool Answers)
{
    public static UnsavedWork None { get; } = new(false, false, false);

    public bool Any => SummaryEdits || Drafts || Answers;
}

public sealed class SaveBeforeCloseOptions
{
    /// <summary>
    /// How long a file still being written (an export, a share, a manual backup) gets before the exit goes on without it
    /// (gap-lifecycle-3); an export or a share is cancelled after this and given as long again.
    /// </summary>
    public TimeSpan FileWriteWait { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// The one list of what is saved before the data is closed (health check architecture-5, D-042). The exit sequence runs it
/// before quitting and before a restore keeps its copy of the current data; the end of a session runs it again as the
/// last resort, right before the database closes. A new owner of writes kept in memory is added here, and both use it.
/// The caller stops generation first, so no answer or summary writes during or after it.
/// </summary>
public sealed class SaveBeforeClose(
    ISummaryExport exports,
    IShares shares,
    IManualBackups manualBackups,
    ISummaries summaries,
    IReadingState reading,
    IConversationMarks marks,
    IGenerationExit generation,
    IDatabaseLifecycle database,
    SaveBeforeCloseOptions options) : ISaveBeforeClose
{
    public async Task<UnsavedWork> SaveAsync()
    {
        // A file still being written: an export or a share is given time to finish, so it is not cut off; a manual backup
        // can take long, so it is stopped, which removes its temporary file. None is waited for without end: a write to
        // a folder that stopped answering is cancelled, and the exit goes on without it.
        var wait = options.FileWriteWait;
        await Task.WhenAll(
            exports.StopForExitAsync(wait),
            shares.StopForExitAsync(wait),
            Task.WhenAny(manualBackups.StopAsync(), Task.Delay(wait + wait))).ConfigureAwait(false);

        // Summary edit drafts (also those still inside their autosave delay), message drafts and reading positions, the
        // new-answer marks, and the terminal writes of stopped answers that failed.
        var summaryDrafts = await summaries.FlushDraftsAsync().ConfigureAwait(false);
        var drafts = await reading.FlushAsync().ConfigureAwait(false);
        await marks.FlushAsync().ConfigureAwait(false);
        var answers = await generation.SaveUnsavedAsync().ConfigureAwait(false);

        // Then the write queue, and a best-effort checkpoint.
        await database.DrainAsync().ConfigureAwait(false);
        return new UnsavedWork(!summaryDrafts, !drafts, !answers);
    }
}
