using Mindweave.Core.Conversations;
using Mindweave.Core.Models;

namespace Mindweave.Application.Storage;

/// <summary>One saved model with its connection, as stored (no secret).</summary>
public sealed record ModelSettings(
    string ConnectionId,
    string ConnectionName,
    string BaseUrl,
    ChatProtocol Protocol,
    string CredentialRef,
    string ModelConfigId,
    string Model,
    int? MaxOutputTokens,
    ModelCapabilities Capabilities)
{
    /// <summary>How long a Messages connection asks its cache to be kept (requirements §10.11.4, item 3); shared by its models.</summary>
    public CacheLifetime CacheLifetime { get; init; } = CacheLifetime.OneHour;

    /// <summary>A chat model or an embedding model (requirements §10.11.3, item 1); chosen when the model is added.</summary>
    public ModelKind Kind { get; init; } = ModelKind.Chat;
}

/// <summary>
/// The model that wrote an answer, as recorded when the answer was accepted (requirements §10.11.2, item 7):
/// <paramref name="ConnectionName"/> is the connection's name while it still exists, otherwise null, and
/// <paramref name="Host"/> comes from the recorded address, so an answer keeps naming where it came from.
/// </summary>
public sealed record AnsweringModel(string Model, string? ConnectionName, string Host);

/// <summary>
/// The saved connections and their models (architecture §7.2, §7.5): several rows each, one of them the current model.
/// </summary>
public interface IModelSettingsStore
{
    /// <summary>The current model, or null when none is chosen.</summary>
    Task<ModelSettings?> GetActiveAsync(CancellationToken cancellationToken);

    /// <summary>Every saved model with its connection: connections in the order they were added, then their models in that order.</summary>
    Task<IReadOnlyList<ModelSettings>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Saves connection and model config and marks the model current, in one transaction.</summary>
    Task SaveActiveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The key reference of every stored connection, the active one and any other, without the empty ones.</summary>
    Task<IReadOnlyList<string>> ConnectionCredentialRefsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves connection and model config. The current model stays as it is, unless none is chosen: then this model becomes it,
    /// when it is a chat model.
    /// </summary>
    Task SaveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Makes a saved model the current model.</summary>
    Task SetActiveAsync(string modelConfigId, CancellationToken cancellationToken);

    /// <summary>The model chosen for <paramref name="role"/>; null when none is (the current model's own role reads <see cref="GetActiveAsync"/>).</summary>
    Task<ModelSettings?> GetRoleAsync(Models.ModelRole role, CancellationToken cancellationToken);

    /// <summary>Chooses a saved model for <paramref name="role"/>, or none (null): the role's default applies.</summary>
    Task SetRoleAsync(Models.ModelRole role, string? modelConfigId, CancellationToken cancellationToken);

    /// <summary>Deletes one model. A role that pointed at it is unset.</summary>
    Task DeleteModelAsync(string modelConfigId, CancellationToken cancellationToken);

    /// <summary>Deletes a connection and its models, in one transaction. A role that pointed at one of them is unset.</summary>
    Task DeleteConnectionAsync(string connectionId, CancellationToken cancellationToken);

    /// <summary>Which model wrote each of these answers, for those that were written by a model of this app.</summary>
    Task<IReadOnlyDictionary<MessageId, AnsweringModel>> AnsweredByAsync(IReadOnlyCollection<MessageId> answers, CancellationToken cancellationToken);

    /// <summary>References replaced by newer credentials, waiting to be deleted once no task uses them.</summary>
    Task<IReadOnlyList<string>> RetiredCredentialRefsAsync(CancellationToken cancellationToken);

    Task SetRetiredCredentialRefsAsync(IReadOnlyList<string> references, CancellationToken cancellationToken);
}
