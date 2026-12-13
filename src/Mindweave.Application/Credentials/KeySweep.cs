using System.Text.Json;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Storage;

namespace Mindweave.Application.Credentials;

/// <summary>
/// Keys left behind (D2 §2.3): at start-up every item of this channel's key store that this data folder once referred to and
/// nothing refers to now is deleted. What is referred to is <see cref="KeyHolders"/>. Lists and deletes; never reads a key. The
/// log gets the count, never a reference or a value.
/// </summary>
/// <remarks>
/// The key store is the channel's, shared by every data folder of the channel (a preview from a task worktree, a run on
/// <c>MINDWEAVE_DATA_DIR</c>, a database file put back by hand). So each sweep records in this database the references it saw
/// referred to (<see cref="SeenKey"/>), and only those can ever go: a sweep never deletes an item another folder made
/// (health check P3-2). An item referred to only between two starts is not recorded, so a holder never leaves a reference it
/// drops to the sweep: it deletes the item, or retires it when the key store does not delete it then (<see cref="RetiredCredentials"/>).
/// A save that wrote its item and then failed to store the reference, or was canceled, does the same with the item.
/// A save writes its item before it stores the reference, so an item written after the sweep began may not be referred to yet:
/// it is kept. The connection's reference is read before the unfinished tasks', so a task accepted in between uses a key that is
/// either the one read or a newer item. After restoring an older backup, a key entered later was never seen by that data and
/// stays in the key store.
/// </remarks>
public sealed partial class KeySweep(
    RetiredCredentials retired,
    ICredentialStore credentials,
    IModelSettingsStore models,
    IConversationStore conversations,
    IPreferenceStore preferences,
    IClock clock,
    ILogger<KeySweep> logger) : IDisposable
{
    /// <summary>
    /// An item written this close before the sweep began is kept. The keychain keeps whole seconds, so an item the sweep
    /// itself raced with could read as written up to a second early.
    /// </summary>
    internal static readonly TimeSpan WrittenMargin = TimeSpan.FromSeconds(2);

    /// <summary>The references this data folder's sweeps have seen referred to, as a JSON array of strings.</summary>
    public const string SeenKey = "seen_credential_refs";

    private readonly KeyHolders _holders = new(models, conversations, preferences);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The sweep <see cref="SweepSoon"/> started last; it never faults (tests wait for it).</summary>
    public Task Latest { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// In the background, for start-up: the retired keys first, then the items nothing refers to. It never delays the window,
    /// and a failure is a log line; the next start tries again.
    /// </summary>
    public void SweepSoon()
    {
        Latest = Task.Run(async () =>
        {
            try
            {
                await retired.CleanUpAsync(CancellationToken.None).ConfigureAwait(false);
                await SweepAsync(CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Housekeeping: a locked store, storage paused or closing, or anything else waits for the next start.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSweepFailed(logger, ex);
            }
        });
    }

    /// <summary>
    /// Deletes every item nothing refers to and returns how many. An item the store will not delete (one an older build of the
    /// app wrote may belong to it alone) is counted and skipped, so it never holds up the rest. Throws
    /// <see cref="CredentialUnavailableException"/> when the store cannot be listed.
    /// </summary>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var began = clock.UtcNow;
            var listed = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
            if (listed.Count == 0)
            {
                return 0;
            }

            var referred = await _holders.ReferencesAsync(cancellationToken).ConfigureAwait(false);
            var seen = await SeenAsync(cancellationToken).ConfigureAwait(false);
            var unreferred = listed
                .Where(i => seen.Contains(i.Reference) && !referred.Contains(i.Reference) && !(i.LastWritten > began - WrittenMargin))
                .ToList();
            var (removed, failed) = await DeleteEachAsync(unreferred, cancellationToken).ConfigureAwait(false);
            if (unreferred.Count > 0)
            {
                LogSwept(logger, removed.Count, listed.Count - unreferred.Count, failed);
            }

            // What is referred to now, and what was seen before and is still in the store (written just now, or refused).
            var stillThere = listed.Select(i => i.Reference).Where(r => seen.Contains(r) && !removed.Contains(r));
            await RecordSeenAsync([.. referred.Union(stillThere, StringComparer.Ordinal).Order(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
            return removed.Count;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Deletes every item of this channel, referred to or not (<see cref="KeyRemovalService"/>): how many went and how many
    /// the store would not delete. Throws <see cref="CredentialUnavailableException"/> when the store cannot be listed.
    /// </summary>
    public async Task<(int Removed, int Left)> RemoveEveryItemAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var listed = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
            var (removed, failed) = await DeleteEachAsync(listed, cancellationToken).ConfigureAwait(false);
            LogRemovedAll(logger, removed.Count, failed);
            return (removed.Count, failed);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>How many items this channel has in the key store. Throws <see cref="CredentialUnavailableException"/>.</summary>
    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        (await credentials.ListAsync(cancellationToken).ConfigureAwait(false)).Count;

    public void Dispose() => _gate.Dispose();

    private async Task<(HashSet<string> Removed, int Failed)> DeleteEachAsync(IEnumerable<StoredCredential> items, CancellationToken cancellationToken)
    {
        var (removed, failed) = (new HashSet<string>(StringComparer.Ordinal), 0);
        foreach (var item in items)
        {
            try
            {
                await credentials.DeleteAsync(item.Reference, cancellationToken).ConfigureAwait(false);
                removed.Add(item.Reference);
            }
            catch (CredentialUnavailableException ex)
            {
                LogDeleteRefused(logger, ex);
                failed++;
            }
        }

        return (removed, failed);
    }

    private async Task<HashSet<string>> SeenAsync(CancellationToken cancellationToken)
    {
        var stored = await preferences.GetAsync(SeenKey, cancellationToken).ConfigureAwait(false);
        try
        {
            return new HashSet<string>(stored is { Length: > 0 } ? JsonSerializer.Deserialize<string[]>(stored) ?? [] : [], StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            // Unreadable: nothing counts as seen, so nothing is deleted this time, and the record starts again.
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private Task RecordSeenAsync(string[] references, CancellationToken cancellationToken) =>
        preferences.SetAsync(SeenKey, JsonSerializer.Serialize(references), cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} keys nothing refers to from the system's key store; {Kept} kept, {Failed} could not be removed")]
    private static partial void LogSwept(ILogger logger, int count, int kept, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removed all keys of this channel from the system's key store: {Count} removed, {Failed} could not be removed")]
    private static partial void LogRemovedAll(ILogger logger, int count, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system's key store did not delete an item; it is tried again later")]
    private static partial void LogDeleteRefused(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sweep of keys nothing refers to failed; the next start tries again")]
    private static partial void LogSweepFailed(ILogger logger, Exception exception);
}
