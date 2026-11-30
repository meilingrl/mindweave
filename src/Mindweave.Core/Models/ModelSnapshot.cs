namespace Mindweave.Core.Models;

public enum ChatProtocol
{
    ChatCompletions,

    /// <summary>The Messages protocol (requirements §10.11.2, item 6; architecture §7.5).</summary>
    Messages,

    /// <summary>The Responses protocol, used without state kept on the provider's side (requirements §10.11.2, item 6).</summary>
    Responses,
}

/// <summary>
/// The configuration a generation task was accepted with. Frozen at acceptance: later settings changes
/// affect only new tasks. Holds a credential reference, never the secret.
/// </summary>
public sealed record ModelSnapshot(
    string ModelConfigId,
    string BaseUrl,
    ChatProtocol Protocol,
    string Model,
    string CredentialRef,
    int? MaxOutputTokens,
    ModelCapabilities Capabilities)
{
    /// <summary>How long the provider is asked to keep a cached start (Messages only; requirements §10.11.4, item 3).</summary>
    public CacheLifetime CacheLifetime { get; init; } = CacheLifetime.OneHour;
}
