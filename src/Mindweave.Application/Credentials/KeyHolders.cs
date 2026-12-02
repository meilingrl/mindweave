using Mindweave.Application.Preferences;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools.Mcp;

namespace Mindweave.Application.Credentials;

/// <summary>
/// The one list of what stores a reference to a key (architecture §7.3, health check C1-4): every stored connection, the web
/// search key, each MCP server's secrets and every unfinished task. Each is read from storage as it is kept, so the list needs
/// no service of the features. A new holder of a key is added here, and the sweep and the scrub both see it.
/// </summary>
public sealed class KeyHolders(IModelSettingsStore models, IConversationStore conversations, IPreferenceStore preferences)
{
    /// <summary>
    /// Every reference something stored names. The connections are read before the unfinished tasks: a task accepted in
    /// between uses a key that is either the one read or a newer item (<see cref="KeySweep"/> relies on this order).
    /// </summary>
    public async Task<HashSet<string>> ReferencesAsync(CancellationToken cancellationToken)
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
        referred.Remove(string.Empty);
        return referred;
    }
}
