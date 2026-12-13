using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Credentials;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;

namespace Mindweave.Application.Models;

public enum ModelSettingsProblem
{
    InvalidUrl,
    InsecureUrl,
    MissingModel,
    MissingKey,
    InvalidContextWindow,

    /// <summary>
    /// A chat model's context window below <see cref="ModelSettingsOptions.MinContextWindow"/> (owner's decision 2026-12-06):
    /// it cannot hold a question with what it refers back to.
    /// </summary>
    ContextWindowTooSmall,

    /// <summary>An answer output limit below <see cref="ModelSettingsInput.MinOutputLimit"/> or above half the context capacity.</summary>
    InvalidOutputLimit,

    /// <summary>A user name or password in the address (low finding security-5): it would be stored and sent in plain text.</summary>
    CredentialsInUrl,

    /// <summary>The connection already holds a model of this name.</summary>
    DuplicateModel,

    /// <summary>The connection or model being edited was removed meanwhile.</summary>
    MissingConnection,

    /// <summary>
    /// The model chosen for search by meaning is at a service elsewhere that no statement the user confirmed named
    /// (requirements §10.11.3, item 2): its connection moved after the choice was shown (health check P8-3).
    /// </summary>
    MeaningSearchUnstated,
}

/// <param name="ContextWindowTokens">The model's context capacity as the user declared it; null when unknown (a default applies).</param>
/// <param name="Capabilities">
/// What the model can do as the form declares it (a preset's suggestion or the user's override); its context capacity is
/// ignored in favour of <paramref name="ContextWindowTokens"/>. Null keeps what is saved for the same model and starts a
/// different model from the protocol defaults.
/// </param>
/// <param name="MaxOutputTokens">
/// The answer output limit as the user set it (高级设置 › 输出上限, 2026-11-21); null sends none and the service's default
/// applies. Internal requests (summaries, compression, names) keep their own limits.
/// </param>
public sealed record ModelSettingsInput(
    string Name,
    string BaseUrl,
    string Model,
    string? NewApiKey,
    int? ContextWindowTokens = null,
    ModelCapabilities? Capabilities = null,
    int? MaxOutputTokens = null)
{
    /// <summary>The protocol the connection speaks (requirements §10.11.2, item 1); Chat Completions unless chosen.</summary>
    public ChatProtocol Protocol { get; init; } = ChatProtocol.ChatCompletions;

    /// <summary>How long the connection asks its cache to be kept (requirements §10.11.4, item 3); one hour unless chosen.</summary>
    public CacheLifetime CacheLifetime { get; init; } = CacheLifetime.OneHour;

    /// <summary>
    /// A chat model or an embedding model (requirements §10.11.3, item 1). Read for a new model only: a saved model keeps
    /// its kind, so no role ever points at a model of the wrong kind.
    /// </summary>
    public ModelKind Kind { get; init; } = ModelKind.Chat;

    /// <summary>
    /// The address whose statement (requirements §10.11.3, item 2) the user confirmed for this save. A save that moves the
    /// connection of the model for search by meaning to another service elsewhere turns the setting off, unless this is that
    /// service: the statement made when the model was chosen named the old address, or none (health check P8-3).
    /// </summary>
    public string? MeaningSearchStatedFor { get; init; }

    /// <summary>
    /// The smallest context window a chat model is saved with (owner's decision 2026-12-06, set at 4,096 on 2026-12-07):
    /// below it a question with its quotes, recent turns and context summaries no longer fits, while the small local models
    /// people run (4,096 is a common default) still do. The one place of this number.
    /// </summary>
    public const int MinContextWindow = 4_096;

    public const int MaxContextWindow = 10_000_000;

    /// <summary>Below this an answer is cut off almost at once, and a reasoning model may never reach its answer.</summary>
    public const int MinOutputLimit = 256;

    /// <summary>
    /// The largest output limit for this input: half the context capacity (declared, or the default), so the reserve
    /// never leaves the question less room than the answer.
    /// </summary>
    public int MaxOutputLimit => (ContextWindowTokens ?? Mindweave.Core.Context.ContextBudget.DefaultCapacity) / 2;
}

public sealed class ModelSettingsException(ModelSettingsProblem problem) : Exception(problem.ToString())
{
    public ModelSettingsProblem Problem { get; } = problem;
}

/// <summary>
/// A saved key is only ever sent to the service it was saved for. Same service means same scheme, host and port; a
/// different path on the same host (another API version) is the same service.
/// </summary>
public static class ServiceAddress
{
    public static bool SameService(string? savedBaseUrl, string? baseUrl) =>
        Uri.TryCreate((savedBaseUrl ?? string.Empty).Trim(), UriKind.Absolute, out var saved)
        && Uri.TryCreate((baseUrl ?? string.Empty).Trim(), UriKind.Absolute, out var current)
        && Uri.Compare(saved, current, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    /// <summary>
    /// A server on this machine (requirements §10.11.2, item 5): it may be saved and asked without a key, and what is sent to
    /// it stays on the machine.
    /// </summary>
    public static bool IsOnThisMachine(string? baseUrl) =>
        Uri.TryCreate((baseUrl ?? string.Empty).Trim(), UriKind.Absolute, out var uri) && uri.IsLoopback;

    /// <summary>
    /// Moving a connection from <paramref name="savedBaseUrl"/> to <paramref name="baseUrl"/> sends what went to it to another
    /// service, not on this machine: one that a statement made for the saved address did not name.
    /// </summary>
    public static bool MovesElsewhere(string? savedBaseUrl, string? baseUrl) =>
        !SameService(savedBaseUrl, baseUrl) && !IsOnThisMachine(baseUrl);

    /// <summary>Whether the address's last path segment names an API version: <c>v1</c>, <c>v4</c>, <c>v1beta</c>.</summary>
    public static bool EndsInVersion(string? baseUrl) =>
        Uri.TryCreate((baseUrl ?? string.Empty).Trim(), UriKind.Absolute, out var uri)
        && uri.AbsolutePath.TrimEnd('/').Split('/')[^1] is { Length: >= 2 } last
        && last[0] is 'v' or 'V' && char.IsAsciiDigit(last[1]);

    /// <summary>
    /// Whether a failure may come from a missing version segment (real-service review F12, 2026-12-12): HTTP 404 from an
    /// address without one. Many services answer only under <c>/v1</c>; this is a suggestion, and the address stays as typed.
    /// </summary>
    public static bool MayNeedVersion(int? httpStatus, string? baseUrl) => httpStatus == 404 && !EndsInVersion(baseUrl);
}

/// <summary>
/// What removing the model key did: removed, or not, because this many requests use it and the user was not asked yet.
/// <paramref name="KeyLeft"/>: removed, but the system's key store did not delete the item (locked, or no answer); it is
/// retired for a later cleanup (D2 §2.6).
/// </summary>
public sealed record KeyRemoval(bool Removed, int RequestsUsingKey, bool KeyLeft = false);

/// <summary>
/// What a save wrote, and whether it turned search by meaning off: the model chosen for it went with its connection to a
/// service elsewhere that no statement the user confirmed named (health check P8-3). Decided where the setting is read, under
/// the gate, so a choice made while the save waited counts.
/// </summary>
public sealed record ModelSave(ModelSettings Saved, bool MeaningSearchTurnedOff);

/// <summary>The outcome of 测试连接; a failure carries its details (D2 §2.1): time, model, status, request ID, duration and text.</summary>
public sealed record ConnectionTestResult(
    bool Succeeded,
    Mindweave.Core.Conversations.GenerationErrorKind? Error,
    string? Detail,
    Diagnostics.FailureDetails? Details = null);

/// <summary>
/// Which saved model a save writes (requirements §10.11.2): a new connection with its first model, a new model on a saved
/// connection, or a saved model (and with it the fields of its connection, which all its models share).
/// </summary>
public sealed record ModelTarget(string? ConnectionId, string? ModelConfigId)
{
    public static ModelTarget NewConnection { get; } = new(null, null);

    public static ModelTarget NewModel(string connectionId) => new(connectionId, null);

    public static ModelTarget Existing(ModelSettings model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new(model.ConnectionId, model.ModelConfigId);
    }

    public bool IsNewConnection => ConnectionId is null;
}

public enum ConnectionRemovalOutcome
{
    Removed,

    /// <summary>It holds the current model, and another saved model can be chosen first (requirements §10.11.2, item 9).</summary>
    HoldsCurrentModel,

    /// <summary>Requests use the connection's key; they are stopped only when the user agrees (D2 §2.3).</summary>
    KeyInUse,

    /// <summary>The only model of its connection: the connection itself is what is removed.</summary>
    LastModel,
}

/// <summary>What removing a connection or a model did, and how many requests use the key when that is why not.</summary>
/// <param name="KeyLeft">Removed, but the system's key store did not delete the connection's key; it is retired for a later cleanup.</param>
public sealed record ConnectionRemoval(ConnectionRemovalOutcome Outcome, int RequestsUsingKey = 0, bool KeyLeft = false);

/// <summary>
/// The saved connections and their models, and which of them is the current model (requirements §10.11.2; architecture
/// §7.5). Keys go to the credential store under a new reference each time they change; the old reference is deleted only
/// once no unfinished task still uses it (MW-C15). A connection's key can be removed (D2 §2.3): the connection keeps its
/// address and models with an empty reference, which reads as not configured. An empty reference is stored, never a missing
/// one, so nothing stored changes shape. Nothing here switches models on its own: the current model changes only when the
/// user chooses one, or when the connection holding it is the last one and is removed.
/// </summary>
public sealed class ModelSettingsOptions
{
    /// <summary>The smallest context window a chat model is saved with; tests that budget against a small context lower it.</summary>
    public int MinContextWindow { get; init; } = ModelSettingsInput.MinContextWindow;
}

public sealed partial class ModelSettingsService(
    IModelSettingsStore store,
    ICredentialStore credentials,
    IChatClient client,
    IEmbeddingClient embeddings,
    IClock clock,
    RetiredCredentials retired,
    Conversations.GenerationCoordinator generation,
    Diagnostics.KnownSecrets secrets,
    ModelSettingsOptions options,
    ILogger<ModelSettingsService> logger) : IModelSettings, IDisposable
{
    /// <summary>
    /// The role of the model for search by meaning and the address of its connection change one at a time: a choice and the
    /// part of a save that writes the address never interleave, so each sees where the other left the model (health check P8-3).
    /// </summary>
    private readonly SemaphoreSlim _meaningSearchGate = new(1, 1);

    public event EventHandler? Changed;

    public Task<ModelSettings?> GetAsync(CancellationToken cancellationToken) => store.GetActiveAsync(cancellationToken);

    public Task<IReadOnlyList<ModelSettings>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    public async Task<bool> ActiveModelHasAsync(ModelCapability capability, CancellationToken cancellationToken) =>
        ((await store.GetActiveAsync(cancellationToken).ConfigureAwait(false))?.Capabilities ?? ModelCapabilities.None).Has(capability);

    public async Task<bool> SavedKeyExistsAsync(CancellationToken cancellationToken) =>
        await store.GetActiveAsync(cancellationToken).ConfigureAwait(false) is { } current
        && await KeyExistsAsync(current.CredentialRef, cancellationToken).ConfigureAwait(false);

    public async Task<bool> SavedKeyExistsAsync(string connectionId, CancellationToken cancellationToken) =>
        await ConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false) is { } connection
        && await KeyExistsAsync(connection.CredentialRef, cancellationToken).ConfigureAwait(false);

    private async Task<bool> KeyExistsAsync(string reference, CancellationToken cancellationToken)
    {
        if (reference.Length == 0)
        {
            return false;
        }

        try
        {
            return await credentials.ReadAsync(reference, cancellationToken).ConfigureAwait(false) is { Length: > 0 };
        }
        catch (CredentialUnavailableException)
        {
            return true;
        }
    }

    /// <summary>The frozen snapshot new tasks are accepted with, or null when nothing is configured or the key was removed.</summary>
    public async Task<ModelSnapshot?> GetActiveSnapshotAsync(CancellationToken cancellationToken) =>
        SnapshotOf(await store.GetActiveAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// The snapshot a task of <paramref name="role"/> is accepted with (architecture §7.5): the model for background work is
    /// the current model while none is chosen. Null when the model the role resolves to cannot be used (nothing configured,
    /// or its key removed); nothing else is chosen in its place.
    /// </summary>
    public async Task<ModelSnapshot?> GetSnapshotAsync(ModelRole role, CancellationToken cancellationToken) => role switch
    {
        ModelRole.Current => await GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false),
        ModelRole.Background => await store.GetRoleAsync(ModelRole.Background, cancellationToken).ConfigureAwait(false) is { } chosen
            ? SnapshotOf(chosen)
            : await GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false),
        ModelRole.Embedding => SnapshotOf(await store.GetRoleAsync(ModelRole.Embedding, cancellationToken).ConfigureAwait(false)),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    /// <summary>The model chosen for background work; null means the current model (the default).</summary>
    public Task<ModelSettings?> GetBackgroundAsync(CancellationToken cancellationToken) => store.GetRoleAsync(ModelRole.Background, cancellationToken);

    /// <summary>Chooses the model for background work, or null for "the same as the current model". Only a chat model can be it.</summary>
    public Task SetBackgroundAsync(string? modelConfigId, CancellationToken cancellationToken) =>
        SetRoleAsync(ModelRole.Background, ModelKind.Chat, modelConfigId, statedFor: null, cancellationToken);

    /// <summary>The model for search by meaning (requirements §10.11.3); null means none, and search is by keyword only.</summary>
    public Task<ModelSettings?> GetEmbeddingAsync(CancellationToken cancellationToken) => store.GetRoleAsync(ModelRole.Embedding, cancellationToken);

    /// <summary>Chooses the model for search by meaning, or none (null), with no statement made: only a model on this computer.</summary>
    public Task SetEmbeddingAsync(string? modelConfigId, CancellationToken cancellationToken) =>
        SetEmbeddingAsync(modelConfigId, statedFor: null, cancellationToken);

    /// <summary>
    /// Chooses the model for search by meaning, or none (null). Only an embedding model can be it. One at a service elsewhere
    /// needs the user's yes to the statement for its address (<paramref name="statedFor"/>, requirements §10.11.3, item 2):
    /// a choice made from a list that showed the model at another address, before a save moved its connection, is refused
    /// (health check P8-3).
    /// </summary>
    public Task SetEmbeddingAsync(string? modelConfigId, string? statedFor, CancellationToken cancellationToken) =>
        SetRoleAsync(ModelRole.Embedding, ModelKind.Embedding, modelConfigId, statedFor, cancellationToken);

    private async Task SetRoleAsync(ModelRole role, ModelKind kind, string? modelConfigId, string? statedFor, CancellationToken cancellationToken)
    {
        await _meaningSearchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var model = modelConfigId is null ? null
                : (await store.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(m => m.ModelConfigId == modelConfigId && m.Kind == kind)
                  ?? throw new ModelSettingsException(ModelSettingsProblem.MissingModel);
            if (role == ModelRole.Embedding && model is not null && ServiceAddress.MovesElsewhere(statedFor, model.BaseUrl))
            {
                throw new ModelSettingsException(ModelSettingsProblem.MeaningSearchUnstated);
            }

            await store.SetRoleAsync(role, modelConfigId, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _meaningSearchGate.Release();
        }

        Notify.All(Changed, this, logger);
    }

    /// <summary>A usable snapshot: a key is saved, or none is needed because the server is on this machine.</summary>
    private static ModelSnapshot? SnapshotOf(ModelSettings? settings) =>
        settings is null || (settings.CredentialRef.Length == 0 && !ServiceAddress.IsOnThisMachine(settings.BaseUrl))
            ? null
            : new ModelSnapshot(settings.ModelConfigId, settings.BaseUrl, settings.Protocol, settings.Model, settings.CredentialRef, settings.MaxOutputTokens, settings.Capabilities)
            {
                CacheLifetime = settings.CacheLifetime,
            };

    /// <summary>
    /// Makes a saved model the current model for every question accepted from now on (requirements §10.11.2, item 2). A
    /// question already accepted keeps its model.
    /// </summary>
    public async Task SetCurrentAsync(string modelConfigId, CancellationToken cancellationToken)
    {
        var models = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        if (models.All(m => m.ModelConfigId != modelConfigId || m.Kind != ModelKind.Chat))
        {
            throw new ModelSettingsException(ModelSettingsProblem.MissingModel);
        }

        await store.SetActiveAsync(modelConfigId, cancellationToken).ConfigureAwait(false);
        Notify.All(Changed, this, logger);
    }

    /// <summary>Which model, and which connection while it exists, wrote each of these answers (requirements §10.11.2, item 7).</summary>
    public Task<IReadOnlyDictionary<Core.Conversations.MessageId, AnsweringModel>> AnsweredByAsync(
        IReadOnlyCollection<Core.Conversations.MessageId> answers, CancellationToken cancellationToken) =>
        store.AnsweredByAsync(answers, cancellationToken);

    /// <summary>Saves the current model and its connection; with none saved, the first connection, which becomes current.</summary>
    public async Task SaveAsync(ModelSettingsInput input, CancellationToken cancellationToken)
    {
        var current = await store.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        await SaveAsync(input, current is null ? ModelTarget.NewConnection : ModelTarget.Existing(current), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves one model and the fields of its connection (<paramref name="target"/>). The first model saved, or any model
    /// saved while none is current, becomes the current model; otherwise the current model stays.
    /// </summary>
    public async Task<ModelSave> SaveAsync(ModelSettingsInput input, ModelTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(target);
        var baseUrl = NormalizeBaseUrl(input.BaseUrl);
        var model = input.Model.Trim();
        if (model.Length == 0)
        {
            throw new ModelSettingsException(ModelSettingsProblem.MissingModel);
        }

        if (input.ContextWindowTokens is < 1 or > ModelSettingsInput.MaxContextWindow)
        {
            throw new ModelSettingsException(ModelSettingsProblem.InvalidContextWindow);
        }

        if (input.MaxOutputTokens is { } limit && (limit < ModelSettingsInput.MinOutputLimit || limit > input.MaxOutputLimit))
        {
            throw new ModelSettingsException(ModelSettingsProblem.InvalidOutputLimit);
        }

        var all = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        var siblings = target.IsNewConnection ? [] : all.Where(m => m.ConnectionId == target.ConnectionId).ToList();
        if (!target.IsNewConnection && siblings.Count == 0)
        {
            // The connection was removed meanwhile (another page): nothing to add to.
            throw new ModelSettingsException(ModelSettingsProblem.MissingConnection);
        }

        var existing = target.ModelConfigId is { } id ? siblings.FirstOrDefault(m => m.ModelConfigId == id) : null;
        if (target.ModelConfigId is not null && existing is null)
        {
            throw new ModelSettingsException(ModelSettingsProblem.MissingConnection);
        }

        if (siblings.Any(m => m.ModelConfigId != target.ModelConfigId && string.Equals(m.Model, model, StringComparison.Ordinal)))
        {
            throw new ModelSettingsException(ModelSettingsProblem.DuplicateModel);
        }

        // An embedding model holds no conversation, so the minimum is a chat model's alone.
        if ((existing?.Kind ?? input.Kind) == ModelKind.Chat && input.ContextWindowTokens < options.MinContextWindow)
        {
            throw new ModelSettingsException(ModelSettingsProblem.ContextWindowTooSmall);
        }

        var connection = existing ?? siblings.FirstOrDefault();
        var connectionId = connection?.ConnectionId ?? Guid.CreateVersion7().ToString("D");

        // A saved key belongs to the service it was saved for: another host needs its own key.
        var credentialRef = connection is not null && ServiceAddress.SameService(connection.BaseUrl, baseUrl) ? connection.CredentialRef : null;

        string? written = null;
        if (!string.IsNullOrWhiteSpace(input.NewApiKey))
        {
            var newRef = $"{connectionId}/{Guid.CreateVersion7():D}";
            await credentials.WriteAsync(newRef, input.NewApiKey.Trim(), cancellationToken).ConfigureAwait(false);
            credentialRef = written = newRef;
        }

        // A server on this machine needs no key (requirements §10.11.2, item 5): it is saved with an empty reference.
        if (string.IsNullOrEmpty(credentialRef) && !ServiceAddress.IsOnThisMachine(baseUrl))
        {
            throw new ModelSettingsException(ModelSettingsProblem.MissingKey);
        }

        credentialRef ??= string.Empty;

        // A blank name is the host; a model added to a saved connection keeps the connection's name.
        var name = !string.IsNullOrWhiteSpace(input.Name) ? input.Name.Trim()
            : existing is null && connection is not null ? connection.ConnectionName
            : new Uri(baseUrl).Host;
        var saved = new ModelSettings(
            connectionId,
            name,
            baseUrl,
            input.Protocol,
            credentialRef,
            existing?.ModelConfigId ?? Guid.CreateVersion7().ToString("D"),
            model,
            input.MaxOutputTokens,
            // What the form declares wins. Otherwise declared capabilities belong to a model, and a different model
            // starts from the protocol defaults. The context capacity is what the form says now.
            (input.Capabilities
             ?? (existing is not null && existing.Model == model ? existing.Capabilities : ModelCapabilities.DefaultsFor(input.Protocol)))
                with
            { ContextWindowTokens = input.ContextWindowTokens })
        {
            CacheLifetime = input.CacheLifetime,
            Kind = existing?.Kind ?? input.Kind,
        };

        bool turnedOff;
        try
        {
            // The address is a column of the connection, so this write moves every model of it.
            turnedOff = await WriteMovingMeaningSearchAsync(saved, input.MeaningSearchStatedFor, cancellationToken).ConfigureAwait(false);
        }
        catch when (written is not null)
        {
            // Not stored, so nothing names the key just written and no cleanup or sweep would ever delete it (health check P3-2).
            await retired.DeleteUnstoredAsync(written).ConfigureAwait(false);
            throw;
        }

        // The connection's key, when the save no longer names it: replaced by a typed key, or dropped for another service that
        // needs none (a server on this machine). It is deleted at the cleanup below, or when the last task using it ends. No
        // start-up sweep would delete it, since none may have seen it referred to (health check P3-2). The key is the
        // connection's, so the write above already dropped it for every model of the connection: it is retired here, before the
        // other models are written, and neither a failure there nor a cancellation skips it.
        foreach (var replaced in siblings.Select(m => m.CredentialRef).Where(r => r.Length > 0 && r != credentialRef).Distinct(StringComparer.Ordinal))
        {
            await retired.RetireAsync(replaced).ConfigureAwait(false);
        }

        // The connection's other models share its name, address and key: they are written with it.
        foreach (var sibling in siblings.Where(m => m.ModelConfigId != saved.ModelConfigId)
                     .Where(m => (m.ConnectionName, m.BaseUrl, m.CredentialRef, m.Protocol, m.CacheLifetime) != (saved.ConnectionName, saved.BaseUrl, saved.CredentialRef, saved.Protocol, saved.CacheLifetime)))
        {
            await store.SaveAsync(sibling with { ConnectionName = saved.ConnectionName, BaseUrl = saved.BaseUrl, CredentialRef = saved.CredentialRef, Protocol = saved.Protocol, CacheLifetime = saved.CacheLifetime }, clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
        }

        Notify.All(Changed, this, logger);
        await retired.CleanUpAsync(cancellationToken).ConfigureAwait(false);
        return new ModelSave(saved, turnedOff);
    }

    /// <summary>
    /// Writes <paramref name="saved"/> with its connection. The model for search by meaning goes where its connection goes,
    /// whichever of its models is saved. Before text goes to a service elsewhere, Settings state it (requirements §10.11.3,
    /// item 2); unless the user confirmed that statement for the new address (<paramref name="statedFor"/>), the setting is
    /// turned off (health check P8-3). The setting is read here, after the key store has answered (which may take long), and
    /// no choice comes between that read and the write. Returns whether it turned the setting off.
    /// </summary>
    private async Task<bool> WriteMovingMeaningSearchAsync(ModelSettings saved, string? statedFor, CancellationToken cancellationToken)
    {
        await _meaningSearchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var turnedOff = false;
            if (await store.GetRoleAsync(ModelRole.Embedding, cancellationToken).ConfigureAwait(false) is { } embedding
                && embedding.ConnectionId == saved.ConnectionId
                && ServiceAddress.MovesElsewhere(embedding.BaseUrl, saved.BaseUrl)
                && !ServiceAddress.SameService(statedFor, saved.BaseUrl))
            {
                // Off before the address is written, so no pass of the index reads the new address with the setting still on.
                // A save that fails after this leaves it off, which sends nothing.
                await store.SetRoleAsync(ModelRole.Embedding, null, cancellationToken).ConfigureAwait(false);
                var host = Host(saved.BaseUrl);
                LogMeaningSearchTurnedOff(logger, host);
                turnedOff = true;
            }

            await store.SaveAsync(saved, clock.UtcNow, cancellationToken).ConfigureAwait(false);
            return turnedOff;
        }
        finally
        {
            _meaningSearchGate.Release();
        }
    }

    /// <summary>
    /// Removes a connection with its models and its key (requirements §10.11.2, item 9). It is refused while it holds the
    /// current model and another model is saved: that one is chosen first. While requests use its key nothing happens unless
    /// <paramref name="stopRequests"/>, as with removing the key. The key goes as with removing the key.
    /// </summary>
    public async Task<ConnectionRemoval> RemoveConnectionAsync(string connectionId, bool stopRequests, CancellationToken cancellationToken)
    {
        var all = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        var models = all.Where(m => m.ConnectionId == connectionId).ToList();
        if (models.Count == 0)
        {
            return new ConnectionRemoval(ConnectionRemovalOutcome.Removed);
        }

        // Another chat model can be chosen first; an embedding model cannot answer.
        var current = await store.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        if (current is not null && current.ConnectionId == connectionId && all.Any(m => m.ConnectionId != connectionId && m.Kind == ModelKind.Chat))
        {
            return new ConnectionRemoval(ConnectionRemovalOutcome.HoldsCurrentModel);
        }

        var reference = models[0].CredentialRef;
        if (reference.Length > 0 && generation.CountUsing(reference) is var count && count > 0)
        {
            if (!stopRequests)
            {
                return new ConnectionRemoval(ConnectionRemovalOutcome.KeyInUse, count);
            }

            await generation.StopUsingAsync(reference).ConfigureAwait(false);
        }

        // Nothing names the key once the connection is gone, and only then is the key deleted (see RemoveKeyAsync).
        await store.DeleteConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false);
        var left = await retired.DeleteDroppedAsync(reference).ConfigureAwait(false);
        LogConnectionRemoved(logger, models.Count);
        Notify.All(Changed, this, logger);
        return new ConnectionRemoval(ConnectionRemovalOutcome.Removed, KeyLeft: left);
    }

    /// <summary>
    /// Removes one model of a connection. The current model is not removed (another is chosen first), nor the only model of
    /// its connection (that is removing the connection). Answers keep the recorded name of their model.
    /// </summary>
    public async Task<ConnectionRemoval> RemoveModelAsync(string modelConfigId, CancellationToken cancellationToken)
    {
        var all = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        if (all.FirstOrDefault(m => m.ModelConfigId == modelConfigId) is not { } model)
        {
            return new ConnectionRemoval(ConnectionRemovalOutcome.Removed);
        }

        if (all.Count(m => m.ConnectionId == model.ConnectionId) == 1)
        {
            return new ConnectionRemoval(ConnectionRemovalOutcome.LastModel);
        }

        if ((await store.GetActiveAsync(cancellationToken).ConfigureAwait(false))?.ModelConfigId == modelConfigId)
        {
            return new ConnectionRemoval(ConnectionRemovalOutcome.HoldsCurrentModel);
        }

        await store.DeleteModelAsync(modelConfigId, cancellationToken).ConfigureAwait(false);
        Notify.All(Changed, this, logger);
        return new ConnectionRemoval(ConnectionRemovalOutcome.Removed);
    }

    /// <summary>One model of the connection, standing for the connection's shared fields; null when it is not saved.</summary>
    private async Task<ModelSettings?> ConnectionAsync(string connectionId, CancellationToken cancellationToken) =>
        (await store.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(m => m.ConnectionId == connectionId);

    /// <summary>How many unfinished requests use the current model's key: what removing it would stop.</summary>
    public async Task<int> RequestsUsingKeyAsync(CancellationToken cancellationToken) =>
        await store.GetActiveAsync(cancellationToken).ConfigureAwait(false) is { } current
            ? await RequestsUsingKeyAsync(current.ConnectionId, cancellationToken).ConfigureAwait(false)
            : 0;

    /// <summary>How many unfinished requests use the key of this connection.</summary>
    public async Task<int> RequestsUsingKeyAsync(string connectionId, CancellationToken cancellationToken) =>
        await ConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false) is { CredentialRef: { Length: > 0 } reference }
            ? generation.CountUsing(reference)
            : 0;

    /// <summary>Removes the key of the current model's connection; see the overload with a connection.</summary>
    public async Task<KeyRemoval> RemoveKeyAsync(bool stopRequests, CancellationToken cancellationToken) =>
        await store.GetActiveAsync(cancellationToken).ConfigureAwait(false) is { } current
            ? await RemoveKeyAsync(current.ConnectionId, stopRequests, cancellationToken).ConfigureAwait(false)
            : new KeyRemoval(Removed: true, RequestsUsingKey: 0);

    /// <summary>
    /// Removes a connection's saved key (D2 §2.3). While requests use it nothing happens unless <paramref name="stopRequests"/>:
    /// they are counted for the user to decide. Otherwise those requests are stopped, the connection stops naming the key, and
    /// only then is the item deleted from the system's key store, as for the web search key and an MCP server's secrets. A key
    /// store that is locked or does not answer leaves the item retired, and the next cleanup deletes it (D2 §2.6); the
    /// removal then says so (<see cref="KeyRemoval.KeyLeft"/>).
    /// </summary>
    public async Task<KeyRemoval> RemoveKeyAsync(string connectionId, bool stopRequests, CancellationToken cancellationToken)
    {
        var models = (await store.ListAsync(cancellationToken).ConfigureAwait(false)).Where(m => m.ConnectionId == connectionId).ToList();
        if (models is not [{ CredentialRef: { Length: > 0 } reference }, ..])
        {
            return new KeyRemoval(Removed: true, RequestsUsingKey: 0);
        }

        if (generation.CountUsing(reference) is var count && count > 0)
        {
            if (!stopRequests)
            {
                return new KeyRemoval(Removed: false, RequestsUsingKey: count);
            }

            await generation.StopUsingAsync(reference).ConfigureAwait(false);
        }

        // The settings stop naming the key before it is deleted: a delete the key store finishes after the wait (a keychain
        // prompt answered late) then cannot leave a connection naming a key that is gone. The key is a column of the
        // connection, so this write drops it for every model of it. A task accepted between the stop and the write still names
        // the reference; when it ends it finds no key and says so.
        await store.SaveAsync(models[0] with { CredentialRef = string.Empty }, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var left = await retired.DeleteDroppedAsync(reference).ConfigureAwait(false);
        Notify.All(Changed, this, logger);
        return new KeyRemoval(Removed: true, RequestsUsingKey: 0, KeyLeft: left);
    }

    /// <summary>Lists models for the current model's connection; see the overload with a connection.</summary>
    public async Task<IReadOnlyList<string>> DiscoverModelsAsync(string baseUrl, string? typedKey, CancellationToken cancellationToken) =>
        await DiscoverModelsAsync((await store.GetActiveAsync(cancellationToken).ConfigureAwait(false))?.ConnectionId, baseUrl, typedKey, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Lists models with the typed key, or with the saved key of <paramref name="connectionId"/> when none is typed and the
    /// address is still that connection's service. A new connection (null) has no saved key. Not a generation request.
    /// </summary>
    public async Task<IReadOnlyList<string>> DiscoverModelsAsync(string? connectionId, string baseUrl, string? typedKey, CancellationToken cancellationToken)
    {
        var normalized = NormalizeBaseUrl(baseUrl);
        var key = await KeyForAsync(connectionId, normalized, typedKey, cancellationToken).ConfigureAwait(false);
        return await client.ListModelsAsync(normalized, key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// What a server on this machine says about <paramref name="model"/> (requirements §10.11.2, item 5): its capabilities and
    /// context, where it tells; null for any other server or when it tells nothing. Not a generation request.
    /// </summary>
    public async Task<ModelDetails?> DescribeModelAsync(string? connectionId, string baseUrl, string? typedKey, string model, CancellationToken cancellationToken)
    {
        var normalized = NormalizeBaseUrl(baseUrl);
        if (!ServiceAddress.IsOnThisMachine(normalized) || string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        var key = await KeyForAsync(connectionId, normalized, typedKey, cancellationToken).ConfigureAwait(false);
        return await client.DescribeModelAsync(normalized, key, model.Trim(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tests the current model's connection; see the overload with a connection.</summary>
    public async Task<ConnectionTestResult> TestAsync(string baseUrl, string model, string? typedKey, CancellationToken cancellationToken) =>
        await TestAsync((await store.GetActiveAsync(cancellationToken).ConfigureAwait(false))?.ConnectionId, baseUrl, model, typedKey, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Explicit connection test: one very short generation, which the provider may bill.</summary>
    public Task<ConnectionTestResult> TestAsync(string? connectionId, string baseUrl, string model, string? typedKey, CancellationToken cancellationToken) =>
        TestAsync(connectionId, baseUrl, model, typedKey, ChatProtocol.ChatCompletions, cancellationToken);

    /// <summary>Explicit connection test in <paramref name="protocol"/>: one very short generation, which the provider may bill.</summary>
    public async Task<ConnectionTestResult> TestAsync(string? connectionId, string baseUrl, string model, string? typedKey, ChatProtocol protocol, CancellationToken cancellationToken)
    {
        var started = clock.UtcNow;
        var name = model.Trim();
        var normalized = NormalizeBaseUrl(baseUrl);
        int? status = null;
        string? requestId = null;
        ConnectionTestResult result;
        try
        {
            var key = await KeyForAsync(connectionId, normalized, typedKey, cancellationToken).ConfigureAwait(false);
            secrets.Add(key); // A typed key never passes the key store; the log scrubs it all the same (D2).
            var snapshot = new ModelSnapshot("connection-test", normalized, protocol, name, "connection-test", MaxOutputTokens: 16, ModelCapabilities.DefaultsFor(protocol));
            var request = new ChatRequest(snapshot, [new ChatTurn(ChatRole.User, "Reply with the single word OK.")]);
            result = Failed(Core.Conversations.GenerationErrorKind.InvalidResponse, "The stream ended without completing.");
            await foreach (var item in client.StreamAsync(request, key, cancellationToken).ConfigureAwait(false))
            {
                if (item is ChatStreamEvent.ResponseStarted response)
                {
                    (status, requestId) = (response.HttpStatus, response.ProviderRequestId);
                }
                else if (item is ChatStreamEvent.Completed)
                {
                    result = new ConnectionTestResult(true, null, null);
                    break;
                }
            }
        }
        catch (ChatClientException ex)
        {
            (status, requestId) = (ex.HttpStatus ?? status, ex.ProviderRequestId ?? requestId);
            result = Failed(ex.Kind, ex.Message);
        }
        catch (CredentialUnavailableException ex)
        {
            result = Failed(Core.Conversations.GenerationErrorKind.CredentialUnavailable, ex.Message);
        }

        // Low finding observability-8: a connection test leaves a trace, without the key or the address's path.
        var host = Host(normalized);
        var outcome = result.Succeeded ? "succeeded" : $"failed ({result.Error})";
        var took = (long)(clock.UtcNow - started).TotalMilliseconds;
        LogTested(logger, host, name, outcome, status, took);
        return result;

        ConnectionTestResult Failed(Core.Conversations.GenerationErrorKind kind, string detail) =>
            new(false, kind, detail, new Diagnostics.FailureDetails(started, name, status, requestId, clock.UtcNow - started, Diagnostics.Redaction.Scrub(detail)));
    }

    /// <summary>
    /// Explicit test of an embedding model (requirements §10.11.3): one embedding of a single word, which the provider may
    /// bill. It succeeds when the service returns one vector.
    /// </summary>
    public async Task<ConnectionTestResult> TestEmbeddingAsync(string? connectionId, string baseUrl, string model, string? typedKey, CancellationToken cancellationToken)
    {
        var started = clock.UtcNow;
        var name = model.Trim();
        var normalized = NormalizeBaseUrl(baseUrl);
        var protocol = connectionId is null ? ChatProtocol.ChatCompletions
            : (await ConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false))?.Protocol ?? ChatProtocol.ChatCompletions;
        ConnectionTestResult result;
        int? status = null;
        string? requestId = null;
        try
        {
            var key = await KeyForAsync(connectionId, normalized, typedKey, cancellationToken).ConfigureAwait(false);
            secrets.Add(key);
            var snapshot = new ModelSnapshot("connection-test", normalized, protocol, name, "connection-test", null, ModelCapabilities.DefaultsFor(protocol));
            var embedded = await embeddings.EmbedAsync(snapshot, ["OK"], key, cancellationToken).ConfigureAwait(false);
            (status, requestId) = (embedded.HttpStatus, embedded.ProviderRequestId);
            result = new ConnectionTestResult(true, null, null);
        }
        catch (ChatClientException ex)
        {
            (status, requestId) = (ex.HttpStatus, ex.ProviderRequestId);
            result = Failed(ex.Kind, ex.Message);
        }
        catch (CredentialUnavailableException ex)
        {
            result = Failed(Core.Conversations.GenerationErrorKind.CredentialUnavailable, ex.Message);
        }

        var host = Host(normalized);
        var outcome = result.Succeeded ? "succeeded" : $"failed ({result.Error})";
        var took = (long)(clock.UtcNow - started).TotalMilliseconds;
        LogTested(logger, host, name, outcome, status, took);
        return result;

        ConnectionTestResult Failed(Core.Conversations.GenerationErrorKind kind, string detail) =>
            new(false, kind, detail, new Diagnostics.FailureDetails(started, name, status, requestId, clock.UtcNow - started, Diagnostics.Redaction.Scrub(detail)));
    }

    public void Dispose() => _meaningSearchGate.Dispose();

    /// <summary>Only the host of a service address goes into the log.</summary>
    private static string Host(string normalizedBaseUrl) =>
        Uri.TryCreate(normalizedBaseUrl, UriKind.Absolute, out var uri) ? uri.Authority : "?";

    /// <summary>Absolute http(s) URL without trailing slash; plain http only for this machine.</summary>
    public static string NormalizeBaseUrl(string raw)
    {
        if (!Uri.TryCreate((raw ?? string.Empty).Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ModelSettingsException(ModelSettingsProblem.InvalidUrl);
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
        {
            throw new ModelSettingsException(ModelSettingsProblem.InsecureUrl);
        }

        if (uri.UserInfo.Length > 0)
        {
            throw new ModelSettingsException(ModelSettingsProblem.CredentialsInUrl);
        }

        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    private async Task<string> KeyForAsync(string? connectionId, string normalizedBaseUrl, string? typedKey, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(typedKey))
        {
            return typedKey.Trim();
        }

        var saved = connectionId is null ? null : await ConnectionAsync(connectionId, cancellationToken).ConfigureAwait(false);
        var key = saved is null || !ServiceAddress.SameService(saved.BaseUrl, normalizedBaseUrl) || saved.CredentialRef.Length == 0
            ? null
            : await credentials.ReadAsync(saved.CredentialRef, cancellationToken).ConfigureAwait(false);

        // A server on this machine is asked without a key when it has none.
        return key ?? (ServiceAddress.IsOnThisMachine(normalizedBaseUrl) ? string.Empty : throw new ModelSettingsException(ModelSettingsProblem.MissingKey));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A model connection was removed, with {Models} models")]
    private static partial void LogConnectionRemoved(ILogger logger, int models);

    [LoggerMessage(Level = LogLevel.Information, Message = "Search by meaning was turned off: its model's connection moved to {Host}, which no confirmed statement named")]
    private static partial void LogMeaningSearchTurnedOff(ILogger logger, string host);

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection test to {Host}, model {Model}: {Outcome}, status {Status}, {Milliseconds} ms")]
    private static partial void LogTested(ILogger logger, string host, string model, string outcome, int? status, long milliseconds);
}
