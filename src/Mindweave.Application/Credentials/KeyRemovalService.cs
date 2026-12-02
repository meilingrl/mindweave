using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Tools.Mcp;

namespace Mindweave.Application.Credentials;

/// <summary>What “移除所有密钥” did: how many items went, and how many the system's key store would not delete.</summary>
public sealed record AllKeysRemoval(int Removed, int Left);

/// <summary>Removes every key of Mindweave from this computer (D2 §2.3); see <see cref="KeyRemovalService"/>.</summary>
public interface IKeyRemoval
{
    Task<AllKeysRemoval> RemoveAllAsync(CancellationToken cancellationToken);
}

/// <summary>
/// “移除所有密钥” on 诊断 (D2 §2.3, requirements §10.8): every key of Mindweave leaves this computer's key store, for before the
/// app is deleted. Running requests that use a model key are stopped, and every model connection and web search are marked as
/// without a key, as their own Remove key does, so they read as not configured. An MCP server with secrets is stopped, since a
/// running one still holds them (health check P3-4); it keeps its settings, and starting it again says its secrets are missing.
/// Then every item left (MCP secrets, retired keys, items nothing refers to) is deleted.
/// </summary>
public sealed class KeyRemovalService(IModelSettings models, IWebSearchSettings webSearch, IMcpServers mcpServers, IMcpConnections mcp, KeySweep sweep)
    : IKeyRemoval
{
    /// <summary>
    /// Removes every key; the user has been asked once. Throws <see cref="CredentialUnavailableException"/> when the store is
    /// locked or does not answer, before anything changes. An item the store will not delete is counted in
    /// <see cref="AllKeysRemoval.Left"/>; running it again tries those again.
    /// </summary>
    public async Task<AllKeysRemoval> RemoveAllAsync(CancellationToken cancellationToken)
    {
        // Listing first: a locked store stops everything here, with nothing changed.
        var before = await sweep.CountAsync(cancellationToken).ConfigureAwait(false);
        // Every connection, not only the current model's: each is marked as without a key and reads as not set up.
        var connections = (await models.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(m => m.CredentialRef.Length > 0)
            .Select(m => m.ConnectionId)
            .Distinct(StringComparer.Ordinal);
        foreach (var connection in connections)
        {
            try
            {
                await models.RemoveKeyAsync(connection, stopRequests: true, cancellationToken).ConfigureAwait(false);
            }
            catch (CredentialUnavailableException)
            {
                // The store would not delete this key: the connection keeps it, and the count below says one is left.
            }
        }

        await webSearch.RemoveKeyAsync(cancellationToken).ConfigureAwait(false);

        // A started server keeps its secrets in its process or its connection's header: it stops before they are deleted.
        foreach (var server in (await mcpServers.ListAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.Credential is not null))
        {
            await mcp.StopAsync(server.Id).ConfigureAwait(false);
        }

        // The model and web search keys went with their own removal, so the last pass counts only what was left of the rest.
        var (_, left) = await sweep.RemoveEveryItemAsync(cancellationToken).ConfigureAwait(false);
        return new AllKeysRemoval(Math.Max(before - left, 0), left);
    }
}
