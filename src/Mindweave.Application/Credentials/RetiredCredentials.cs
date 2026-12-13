using Microsoft.Extensions.Logging;
using Mindweave.Application.Storage;

namespace Mindweave.Application.Credentials;

/// <summary>
/// Keys that were replaced or removed, waiting to be deleted from the system's key store: a model key once no unfinished task
/// uses it (MW-C15), and any other key the store did not delete when its reference was dropped or never stored (health check
/// P3-2). The list is cleaned when settings are saved, at start-up and when a task ends (D2 §2.3; until 2026-11-27 only a save
/// cleaned it, so a key retired while a task ran stayed until the next save). Every change to the list goes through one gate,
/// so a cleanup running in the background never drops a reference a save has just added. A reference storage refuses to keep
/// is kept in memory for the rest of the run, so a cleanup in this run still deletes its key. Deletes only; never reads a key.
/// </summary>
public sealed partial class RetiredCredentials(
    IModelSettingsStore settings,
    IConversationStore conversations,
    ICredentialStore credentials,
    ILogger<RetiredCredentials> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Retired references storage refused to keep (busy, full, read-only or closing); guarded by the gate.</summary>
    private readonly HashSet<string> _unstored = new(StringComparer.Ordinal);
    private int _scheduled;

    /// <summary>The cleanup <see cref="CleanUpSoon"/> started last; it never faults (tests wait for it).</summary>
    public Task Latest { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Adds a reference that nothing new may use; it is deleted once no unfinished task holds it. The caller has dropped the
    /// reference already, so when storage refuses to keep it, it is kept in memory for the rest of the run and only logged: a
    /// cleanup in this run still deletes the key, and the caller's own writes say whether storage works. It cannot be
    /// canceled, for the same reason: a retire skipped would leave the key with nothing to delete it.
    /// </summary>
    public async Task RetireAsync(string reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return;
        }

        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            var retired = await settings.RetiredCredentialRefsAsync(CancellationToken.None).ConfigureAwait(false);
            if (!retired.Contains(reference))
            {
                await settings.SetRetiredCredentialRefsAsync([.. retired, reference], CancellationToken.None).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Storage busy, full, read-only or closing: the reference is kept in memory instead.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _unstored.Add(reference);
            LogRetireNotStored(logger, ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Deletes the item of a reference just dropped that no task holds (the web search key, an MCP server's secrets, a model
    /// connection's key once its requests are stopped). A key store that is locked or does not answer leaves it retired, for
    /// the next cleanup: nothing names it any more, so no start-up sweep would delete it (health check P3-2). Callers stop
    /// naming the reference first, so a delete the key store finishes after the wait leaves nothing naming a missing item.
    /// Returns whether the key store kept the item (it is then retired), so the page can say the key is not gone yet.
    /// </summary>
    public async Task<bool> DeleteDroppedAsync(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return false;
        }

        try
        {
            await credentials.DeleteAsync(reference, CancellationToken.None).ConfigureAwait(false);
            return false;
        }
        catch (CredentialUnavailableException ex)
        {
            LogCleanupDeferred(logger, ex);
            await RetireAsync(reference).ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>
    /// Deletes the item a save wrote when storing its reference then failed or was canceled (storage busy, full or
    /// read-only): nothing names the item, so no cleanup or sweep would ever delete it (health check P3-2). As
    /// <see cref="DeleteDroppedAsync"/>, but it never throws, so the save's own failure is what its caller sees.
    /// </summary>
    public async Task DeleteUnstoredAsync(string reference)
    {
        try
        {
            await DeleteDroppedAsync(reference).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The save's own failure is what its caller sees; this one is only logged.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogUnstoredKept(logger, ex);
        }
    }

    /// <summary>
    /// Deletes the retired keys that no unfinished task and not the active settings refer to. A key store that is locked or
    /// does not answer keeps them for the next time. Safe to call any time.
    /// </summary>
    public async Task CleanUpAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var retired = (await settings.RetiredCredentialRefsAsync(cancellationToken).ConfigureAwait(false))
                .Union(_unstored, StringComparer.Ordinal).ToList();
            if (retired.Count == 0)
            {
                return;
            }

            var inUse = await conversations.CredentialRefsInUseAsync(cancellationToken).ConfigureAwait(false);
            // A reference a connection still names is no longer retired (several connections, requirements §10.11.2).
            var live = (await settings.ListAsync(cancellationToken).ConfigureAwait(false)).Select(m => m.CredentialRef).ToHashSet(StringComparer.Ordinal);
            var keep = new List<string>();
            var removed = 0;
            foreach (var reference in retired)
            {
                if (inUse.Contains(reference) || live.Contains(reference))
                {
                    keep.Add(reference);
                    continue;
                }

                try
                {
                    await credentials.DeleteAsync(reference, cancellationToken).ConfigureAwait(false);
                    removed++;
                }
                catch (CredentialUnavailableException ex)
                {
                    LogCleanupDeferred(logger, ex);
                    keep.Add(reference);
                }
            }

            await settings.SetRetiredCredentialRefsAsync(keep, cancellationToken).ConfigureAwait(false);
            _unstored.Clear(); // Each is now deleted or stored.
            if (removed > 0)
            {
                LogRemoved(logger, removed, keep.Count);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <see cref="CleanUpAsync"/> in the background, for start-up and the end of a task: it never delays them, calls that
    /// arrive while one waits to start join it, and a failure is only logged (the next occasion tries again).
    /// </summary>
    public void CleanUpSoon()
    {
        if (Interlocked.Exchange(ref _scheduled, 1) == 1)
        {
            return;
        }

        Latest = Task.Run(async () =>
        {
            // Cleared before the list is read: a task that ends from here on asks for a cleanup of its own.
            Volatile.Write(ref _scheduled, 0);
            try
            {
                await CleanUpAsync(CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Housekeeping: storage paused or closing, or anything else, waits for the next occasion.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogCleanupFailed(logger, ex);
            }
        });
    }

    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Credential cleanup deferred: credential store unavailable")]
    private static partial void LogCleanupDeferred(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} retired keys from the system's key store; {Kept} kept for now")]
    private static partial void LogRemoved(ILogger logger, int count, int kept);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Credential cleanup failed; it is tried again later")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Storage did not keep a retired key's reference; it is kept until the app ends")]
    private static partial void LogRetireNotStored(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A key written for a save that was not stored could be neither deleted nor retired; it stays in the system's key store")]
    private static partial void LogUnstoredKept(ILogger logger, Exception exception);
}
