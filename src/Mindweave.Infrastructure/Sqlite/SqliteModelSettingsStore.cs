using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Sqlite;

internal sealed class SqliteModelSettingsStore(SqliteDatabase database) : IModelSettingsStore
{
    /// <summary>The current model (a stored name: it kept its key when the one configuration became the current model).</summary>
    private const string ActiveKey = "active_model_config_id";
    private const string RetiredKey = "retired_credential_refs";

    /// <summary>The model for background work (requirements §10.11.2, item 3); no row means the current model.</summary>
    private const string BackgroundKey = "background_model_config_id";

    /// <summary>The model for search by meaning (requirements §10.11.3, item 1); no row means none: search by keyword only.</summary>
    private const string EmbeddingKey = "embedding_model_config_id";

    /// <summary>The keys of <c>app_state</c> that name a model by its ID: each is unset when that model goes.</summary>
    private static readonly string[] RoleKeys = [ActiveKey, BackgroundKey, EmbeddingKey];

    private static string KeyOf(Application.Models.ModelRole role) => role switch
    {
        Application.Models.ModelRole.Current => ActiveKey,
        Application.Models.ModelRole.Background => BackgroundKey,
        Application.Models.ModelRole.Embedding => EmbeddingKey,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Not stored yet."),
    };

    private const string Columns = "c.id, c.name, c.base_url, c.protocol, c.credential_ref, m.id, m.model, m.max_output_tokens, m.capabilities, c.cache_lifetime, m.kind";

    public Task<ModelSettings?> GetActiveAsync(CancellationToken cancellationToken) => GetRoleAsync(Application.Models.ModelRole.Current, cancellationToken);

    public Task<ModelSettings?> GetRoleAsync(Application.Models.ModelRole role, CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection =>
            {
                using var command = connection.Command(null, $"""
                    SELECT {Columns}
                    FROM app_state s
                    JOIN model_config m ON m.id = s.value
                    JOIN service_connection c ON c.id = m.connection_id
                    WHERE s.key = $key;
                    """, ("$key", KeyOf(role)));
                using var reader = command.ExecuteReader();
                return reader.Read() ? Read(reader) : null;
            },
            cancellationToken);

    public Task<IReadOnlyList<ModelSettings>> ListAsync(CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<ModelSettings>>(
            connection =>
            {
                using var command = connection.Command(null, $"""
                    SELECT {Columns}
                    FROM service_connection c
                    JOIN model_config m ON m.connection_id = c.id
                    ORDER BY c.created_at, c.rowid, m.created_at, m.rowid;
                    """);
                using var reader = command.ExecuteReader();
                var models = new List<ModelSettings>();
                while (reader.Read())
                {
                    models.Add(Read(reader));
                }

                return models;
            },
            cancellationToken);

    private static ModelSettings Read(SqliteDataReader reader)
    {
        var protocol = SqlNames.ParseProtocol(reader.GetString(3));
        return new ModelSettings(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            protocol,
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            reader.NullableInt64(7) is { } max ? (int)max : null,
            SqlNames.ParseCapabilities(reader.NullableString(8), protocol))
        {
            CacheLifetime = SqlNames.ParseCacheLifetime(reader.NullableString(9)),
            Kind = SqlNames.ParseModelKind(reader.GetString(10)),
        };
    }

    public Task SaveActiveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken) =>
        SaveAsync(settings, at, current: true, cancellationToken);

    public Task SaveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken) =>
        SaveAsync(settings, at, current: false, cancellationToken);

    private Task<int> SaveAsync(ModelSettings settings, DateTimeOffset at, bool current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return database.WriteAsync(
            (connection, transaction) =>
            {
                connection.Execute(transaction, """
                    INSERT INTO service_connection (id, name, base_url, protocol, credential_ref, created_at, updated_at, cache_lifetime)
                    VALUES ($id, $name, $url, $protocol, $cred, $at, $at, $lifetime)
                    ON CONFLICT (id) DO UPDATE SET name = excluded.name, base_url = excluded.base_url,
                        protocol = excluded.protocol, credential_ref = excluded.credential_ref, updated_at = excluded.updated_at,
                        cache_lifetime = excluded.cache_lifetime;
                    """,
                    ("$lifetime", SqlNames.Of(settings.CacheLifetime)),
                    ("$id", settings.ConnectionId), ("$name", settings.ConnectionName), ("$url", settings.BaseUrl),
                    ("$protocol", SqlNames.Of(settings.Protocol)), ("$cred", settings.CredentialRef), ("$at", at.Ms()));
                connection.Execute(transaction, """
                    INSERT INTO model_config (id, connection_id, model, max_output_tokens, capabilities, created_at, updated_at, kind)
                    VALUES ($id, $conn, $model, $max, $caps, $at, $at, $kind)
                    ON CONFLICT (id) DO UPDATE SET connection_id = excluded.connection_id, model = excluded.model,
                        max_output_tokens = excluded.max_output_tokens, capabilities = excluded.capabilities, updated_at = excluded.updated_at,
                        kind = excluded.kind;
                    """,
                    ("$id", settings.ModelConfigId), ("$conn", settings.ConnectionId), ("$model", settings.Model),
                    ("$max", settings.MaxOutputTokens), ("$caps", SqlNames.Of(settings.Capabilities)), ("$at", at.Ms()),
                    ("$kind", SqlNames.Of(settings.Kind)));

                // An embedding model never answers: it does not become the current model on its own.
                return current
                    ? SetActive(connection, transaction, settings.ModelConfigId)
                    : settings.Kind != Core.Models.ModelKind.Chat ? 0
                    : connection.Execute(transaction, """
                        INSERT INTO app_state (key, value) VALUES ($key, $value)
                        ON CONFLICT (key) DO UPDATE SET value = excluded.value
                        WHERE NOT EXISTS (SELECT 1 FROM model_config WHERE id = app_state.value);
                        """, ("$key", ActiveKey), ("$value", settings.ModelConfigId));
            },
            cancellationToken);
    }

    public Task SetActiveAsync(string modelConfigId, CancellationToken cancellationToken) =>
        database.WriteAsync((connection, transaction) => SetActive(connection, transaction, modelConfigId), cancellationToken);

    public Task SetRoleAsync(Application.Models.ModelRole role, string? modelConfigId, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) => modelConfigId is null
                ? connection.Execute(transaction, "DELETE FROM app_state WHERE key = $key;", ("$key", KeyOf(role)))
                : connection.Execute(transaction,
                    "INSERT INTO app_state (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
                    ("$key", KeyOf(role)), ("$value", modelConfigId)),
            cancellationToken);

    private static int SetActive(SqliteConnection connection, SqliteTransaction transaction, string modelConfigId) =>
        connection.Execute(transaction,
            "INSERT INTO app_state (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
            ("$key", ActiveKey), ("$value", modelConfigId));

    public Task DeleteModelAsync(string modelConfigId, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                UnsetRoles(connection, transaction, "SELECT $id", ("$id", modelConfigId));
                return connection.Execute(transaction, "DELETE FROM model_config WHERE id = $id;", ("$id", modelConfigId));
            },
            cancellationToken);

    public Task DeleteConnectionAsync(string connectionId, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                UnsetRoles(connection, transaction, "SELECT id FROM model_config WHERE connection_id = $id", ("$id", connectionId));
                connection.Execute(transaction, "DELETE FROM model_config WHERE connection_id = $id;", ("$id", connectionId));
                return connection.Execute(transaction, "DELETE FROM service_connection WHERE id = $id;", ("$id", connectionId));
            },
            cancellationToken);

    private static void UnsetRoles(SqliteConnection connection, SqliteTransaction transaction, string models, (string Name, object? Value) parameter)
    {
        foreach (var key in RoleKeys)
        {
            connection.Execute(transaction, $"DELETE FROM app_state WHERE key = $key AND value IN ({models});", ("$key", key), parameter);
        }
    }

    public Task<IReadOnlyDictionary<MessageId, AnsweringModel>> AnsweredByAsync(IReadOnlyCollection<MessageId> answers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Count == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<MessageId, AnsweringModel>>(new Dictionary<MessageId, AnsweringModel>());
        }

        return database.ReadAsync<IReadOnlyDictionary<MessageId, AnsweringModel>>(
            connection =>
            {
                // The latest answer task of each message: a retry writes a new message, so there is one in practice.
                using var command = connection.Command(null, """
                    SELECT t.target_message_id, t.model, t.base_url, c.name
                    FROM generation_task t
                    LEFT JOIN model_config m ON m.id = t.model_config_id
                    LEFT JOIN service_connection c ON c.id = m.connection_id
                    WHERE t.kind = 'answer' AND t.target_message_id IN (SELECT value FROM json_each($ids))
                    ORDER BY t.created_at, t.rowid;
                    """, ("$ids", JsonSerializer.Serialize(answers.Select(a => a.ToString()))));
                using var reader = command.ExecuteReader();
                var found = new Dictionary<MessageId, AnsweringModel>();
                while (reader.Read())
                {
                    var url = reader.GetString(2);
                    found[MessageId.Parse(reader.GetString(0))] = new AnsweringModel(
                        reader.GetString(1),
                        reader.NullableString(3),
                        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : url);
                }

                return found;
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<string>> ConnectionCredentialRefsAsync(CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<string>>(
            connection =>
            {
                using var command = connection.Command(null, "SELECT DISTINCT credential_ref FROM service_connection WHERE credential_ref <> '';");
                using var reader = command.ExecuteReader();
                var references = new List<string>();
                while (reader.Read())
                {
                    references.Add(reader.GetString(0));
                }

                return references;
            },
            cancellationToken);

    public Task<IReadOnlyList<string>> RetiredCredentialRefsAsync(CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<string>>(
            connection =>
            {
                var json = connection.Scalar<string>(null, "SELECT value FROM app_state WHERE key = $key;", ("$key", RetiredKey));
                return json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];
            },
            cancellationToken);

    public Task SetRetiredCredentialRefsAsync(IReadOnlyList<string> references, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction,
                "INSERT INTO app_state (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
                ("$key", RetiredKey), ("$value", JsonSerializer.Serialize(references))),
            cancellationToken);
}
