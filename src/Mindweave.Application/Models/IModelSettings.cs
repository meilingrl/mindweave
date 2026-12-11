using Mindweave.Application.Storage;
using Mindweave.Core.Models;

namespace Mindweave.Application.Models;

/// <summary>
/// The model connections as the settings page and the model picker use them (course requirement C3; requirements
/// §10.11.2). The members without a connection act on the current model and its connection.
/// </summary>
public interface IModelSettings
{
    /// <summary>Something saved, chosen or removed: the list, the current model or a key.</summary>
    event EventHandler? Changed;

    /// <summary>The current model with its connection, or null when none is chosen.</summary>
    Task<ModelSettings?> GetAsync(CancellationToken cancellationToken);

    /// <summary>Every saved model with its connection, by connection in the order they were added.</summary>
    Task<IReadOnlyList<ModelSettings>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Makes a saved model the current model for all questions accepted from now on.</summary>
    Task SetCurrentAsync(string modelConfigId, CancellationToken cancellationToken);

    /// <summary>The model chosen for background work; null means the same as the current model.</summary>
    Task<ModelSettings?> GetBackgroundAsync(CancellationToken cancellationToken);

    /// <summary>Chooses the model for background work; null returns it to the current model.</summary>
    Task SetBackgroundAsync(string? modelConfigId, CancellationToken cancellationToken);

    /// <summary>The model for search by meaning (requirements §10.11.3); null means none: search by keyword only.</summary>
    Task<ModelSettings?> GetEmbeddingAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Chooses an embedding model for search by meaning, or none (null). One at a service elsewhere needs the user's yes to the
    /// statement for its address (<paramref name="statedFor"/>; null: none was made); otherwise it is refused.
    /// </summary>
    Task SetEmbeddingAsync(string? modelConfigId, string? statedFor, CancellationToken cancellationToken);

    /// <summary>The explicit test of an embedding model: one short embedding request, which the provider may bill.</summary>
    Task<ConnectionTestResult> TestEmbeddingAsync(string? connectionId, string baseUrl, string model, string? typedKey, CancellationToken cancellationToken);

    /// <summary>Saves one model and its connection's fields; returns what was saved and whether search by meaning was turned off.</summary>
    Task<ModelSave> SaveAsync(ModelSettingsInput input, ModelTarget target, CancellationToken cancellationToken);

    /// <summary>Removes a connection, its models and its key; see <see cref="ConnectionRemovalOutcome"/> for when it is refused.</summary>
    Task<ConnectionRemoval> RemoveConnectionAsync(string connectionId, bool stopRequests, CancellationToken cancellationToken);

    /// <summary>Removes one model of a connection that holds others, unless it is the current model.</summary>
    Task<ConnectionRemoval> RemoveModelAsync(string modelConfigId, CancellationToken cancellationToken);

    /// <summary>Which model, and which connection while it exists, wrote each of these answers.</summary>
    Task<IReadOnlyDictionary<Core.Conversations.MessageId, AnsweringModel>> AnsweredByAsync(
        IReadOnlyCollection<Core.Conversations.MessageId> answers, CancellationToken cancellationToken);

    /// <summary>Whether the connection's key is still in the system's credential store (as <see cref="SavedKeyExistsAsync(CancellationToken)"/>).</summary>
    Task<bool> SavedKeyExistsAsync(string connectionId, CancellationToken cancellationToken);

    /// <summary>How many unfinished requests use the connection's key.</summary>
    Task<int> RequestsUsingKeyAsync(string connectionId, CancellationToken cancellationToken);

    /// <summary>Removes the connection's key (as <see cref="RemoveKeyAsync(bool, CancellationToken)"/>).</summary>
    Task<KeyRemoval> RemoveKeyAsync(string connectionId, bool stopRequests, CancellationToken cancellationToken);

    /// <summary>Lists models with the typed key, or the saved key of <paramref name="connectionId"/> (null: a new connection).</summary>
    Task<IReadOnlyList<string>> DiscoverModelsAsync(string? connectionId, string baseUrl, string? typedKey, CancellationToken cancellationToken);

    /// <summary>What a server on this machine says about one of its models; null elsewhere or when it tells nothing.</summary>
    Task<Ai.ModelDetails?> DescribeModelAsync(string? connectionId, string baseUrl, string? typedKey, string model, CancellationToken cancellationToken);

    /// <summary>The explicit connection test with the typed key, or the saved key of <paramref name="connectionId"/>.</summary>
    Task<ConnectionTestResult> TestAsync(string? connectionId, string baseUrl, string model, string? typedKey, CancellationToken cancellationToken);

    /// <summary>The explicit connection test in the connection's protocol.</summary>
    Task<ConnectionTestResult> TestAsync(string? connectionId, string baseUrl, string model, string? typedKey, ChatProtocol protocol, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the active model can do <paramref name="capability"/> (take images, call tools, …): the one question a
    /// feature asks before offering something that needs it, instead of looking at the service or model name (E4).
    /// False while no model is configured and for anything the model is not declared to have. A request already
    /// accepted asks its own frozen snapshot (<c>ModelSnapshot.Capabilities.Has</c>) instead.
    /// </summary>
    Task<bool> ActiveModelHasAsync(ModelCapability capability, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the saved settings' key is still in the system's credential store. A restored backup can point at a key
    /// replaced (and deleted) since (health check 2026-11-12, gap-schema-2). True when the store cannot be asked (locked):
    /// the key may well be there.
    /// </summary>
    Task<bool> SavedKeyExistsAsync(CancellationToken cancellationToken);

    Task SaveAsync(ModelSettingsInput input, CancellationToken cancellationToken);

    /// <summary>How many unfinished requests use the saved key (D2 §2.3): what <see cref="RemoveKeyAsync"/> would stop.</summary>
    Task<int> RequestsUsingKeyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 移除密钥 (D2 §2.3): the connection stops naming the saved key and reads as not configured, then the key is deleted from
    /// the system's key store. While requests use the key it is removed only with <paramref name="stopRequests"/>, which stops
    /// them first. A key store that is locked or does not answer does not stop the removal: the key is left to the next
    /// cleanup (D2 §2.6), and <see cref="KeyRemoval.KeyLeft"/> says so.
    /// </summary>
    Task<KeyRemoval> RemoveKeyAsync(bool stopRequests, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> DiscoverModelsAsync(string baseUrl, string? typedKey, CancellationToken cancellationToken);

    Task<ConnectionTestResult> TestAsync(string baseUrl, string model, string? typedKey, CancellationToken cancellationToken);
}
