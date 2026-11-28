using Microsoft.Extensions.Logging;
using Mindweave.Application.Preferences;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools.Mcp;

namespace Mindweave.Application.Credentials;

/// <summary>
/// Keys left behind (D2 §2.3): at start-up every item of this channel's key store that nothing refers to is deleted. Referred
/// to are the key of every stored connection, the web search key, each MCP server's secrets and the key of every unfinished
/// task. Lists and deletes; never reads a key. The log gets the count, never a reference or a value.
/// </summary>
/// <remarks>
/// A save writes its item before it stores the reference, so an item written after the sweep began may not be referred to yet:
/// it is kept. The connection's reference is read before the unfinished tasks', so a task accepted in between uses a key that is
/// either the one read or a newer item. After restoring an older backup, a key entered later is not referred to and goes; the
/// design accepts that.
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

            var referred = await ReferredAsync(cancellationToken).ConfigureAwait(false);
            var unreferred = listed.Where(i => !referred.Contains(i.Reference) && !(i.LastWritten > began - WrittenMargin)).ToList();
            var (removed, failed) = await DeleteEachAsync(unreferred, cancellationToken).ConfigureAwait(false);
            if (unreferred.Count > 0)
            {
                LogSwept(logger, removed, listed.Count - unreferred.Count, failed);
            }

            return removed;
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
            var result = await DeleteEachAsync(listed, cancellationToken).ConfigureAwait(false);
            LogRemovedAll(logger, result.Removed, result.Failed);
            return result;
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

    private async Task<(int Removed, int Failed)> DeleteEachAsync(IEnumerable<StoredCredential> items, CancellationToken cancellationToken)
    {
        var (removed, failed) = (0, 0);
        foreach (var item in items)
        {
            try
            {
                await credentials.DeleteAsync(item.Reference, cancellationToken).ConfigureAwait(false);
                removed++;
            }
            catch (CredentialUnavailableException ex)
            {
                LogDeleteRefused(logger, ex);
                failed++;
            }
        }

        return (removed, failed);
    }

    /// <summary>Every reference something stored names. The connections are read before the unfinished tasks (see remarks).</summary>
    private async Task<HashSet<string>> ReferredAsync(CancellationToken cancellationToken)
    {
        var referred = new HashSet<string>(StringComparer.Ordinal);
        referred.UnionWith(await models.ConnectionCredentialRefsAsync(cancellationToken).ConfigureAwait(false));
        if (await preferences.GetAsync(WebSearchSettingsService.CredentialKey, cancellationToken).ConfigureAwait(false) is { Length: > 0 } search)
        {
            referred.Add(search);
        }

        var servers = McpServerSettings.Parse(await preferences.GetAsync(McpServerSettings.Key, cancellationToken).ConfigureAwait(false));
        referred.UnionWith(servers.Select(s => s.Credential).OfType<string>().Where(r => r.Length > 0));
        referred.UnionWith(await conversations.CredentialRefsInUseAsync(cancellationToken).ConfigureAwait(false));
        return referred;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} keys nothing refers to from the system's key store; {Kept} kept, {Failed} could not be removed")]
    private static partial void LogSwept(ILogger logger, int count, int kept, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removed all keys of this channel from the system's key store: {Count} removed, {Failed} could not be removed")]
    private static partial void LogRemovedAll(ILogger logger, int count, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system's key store did not delete an item; it is tried again later")]
    private static partial void LogDeleteRefused(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sweep of keys nothing refers to failed; the next start tries again")]
    private static partial void LogSweepFailed(ILogger logger, Exception exception);
}
