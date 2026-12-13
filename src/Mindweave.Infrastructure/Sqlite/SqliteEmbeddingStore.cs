using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Storage;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>The table <c>embedding</c> (architecture §18.4): one model's vectors, beside the content they belong to.</summary>
internal sealed class SqliteEmbeddingStore(SqliteDatabase database) : IEmbeddingStore
{
    /// <summary>
    /// A stored vector whose content is no longer searched, as a condition on the embedding row <paramref name="e"/>: a
    /// summary's earlier version, a question taken back after it was indexed or an attempt to answer it, or a resource that is
    /// not an attachment of a message that stands (a tool result or a draft's attachment, which earlier versions indexed, or
    /// one only a question taken back holds). Such a vector is never read, and the next pass deletes it. A message's other
    /// conditions in <see cref="SqlitePassageStore.Searchable"/> do not change once it is indexed. Each part is true or false,
    /// never null, so the condition can be negated.
    /// </summary>
    private static string Unsearched(string e) => $"""
        ({e}.summary_version_id IS NOT NULL AND {e}.summary_version_id NOT IN (SELECT current_version_id FROM summary_node))
        OR ({e}.message_id IS NOT NULL AND {e}.message_id IN (SELECT um.id FROM message um WHERE NOT {SqlitePassageStore.Stands("um")}))
        OR ({e}.resource_id IS NOT NULL AND NOT {SqlitePassageStore.Attached($"{e}.resource_id")})
        """;

    public async Task<int> DeleteOthersAsync(string? model, CancellationToken cancellationToken)
    {
        // Read first: with nothing to delete (most passes, and always while no model is chosen) nothing is written.
        var any = await database.ReadAsync(
                connection => connection.Scalar<long>(null, $"""
                    SELECT EXISTS (SELECT 1 FROM embedding WHERE $model IS NULL OR model <> $model)
                        OR EXISTS (SELECT 1 FROM embedding WHERE {Unsearched("embedding")});
                    """, ("$model", model)),
                cancellationToken)
            .ConfigureAwait(false);
        if (any == 0)
        {
            return 0;
        }

        return await database.WriteAsync(
            (connection, transaction) =>
            {
                var deleted = model is null
                    ? connection.Execute(transaction, "DELETE FROM embedding;")
                    : connection.Execute(transaction, "DELETE FROM embedding WHERE model <> $model;", ("$model", model));
                return deleted + connection.Execute(transaction, $"DELETE FROM embedding WHERE {Unsearched("embedding")};");
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The keys of one kind as a JSON array for <c>json_each</c>: owners, or for chunks [resource, ordinal] pairs.</summary>
    private static string Keys(IReadOnlyCollection<PendingKey> keys, EmbeddedKind kind) => kind == EmbeddedKind.Chunk
        ? JsonSerializer.Serialize(keys.Where(k => k.Kind == kind).Select(k => new object[] { k.Owner, k.Part }))
        : JsonSerializer.Serialize(keys.Where(k => k.Kind == kind).Select(k => k.Owner));

    /// <summary>A chunk <c>c</c> among the [resource, ordinal] pairs of the JSON array in <paramref name="parameter"/>.</summary>
    private static string ChunkIn(string parameter) =>
        $"(c.resource_id, c.ordinal) IN (SELECT json_extract(value, '$[0]'), json_extract(value, '$[1]') FROM json_each({parameter}))";

    public Task<IReadOnlyList<PendingContent>> PendingAsync(string model, int limit, IReadOnlyCollection<PendingKey> skip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skip);
        var (skipSummaries, skipMessages, skipChunks) = (Keys(skip, EmbeddedKind.Summary), Keys(skip, EmbeddedKind.Message), Keys(skip, EmbeddedKind.Chunk));
        return database.ReadAsync<IReadOnlyList<PendingContent>>(
            connection =>
            {
                // What is skipped is left out here, so a long list of it costs no reading of its rows or texts.
                var pending = new List<PendingContent>();
                using (var summaries = connection.Command(null, """
                    SELECT n.workspace_id, v.id, v.title, v.body
                    FROM summary_node n JOIN summary_version v ON v.id = n.current_version_id
                    WHERE NOT EXISTS (SELECT 1 FROM embedding e WHERE e.summary_version_id = v.id AND e.model = $model)
                      AND v.id NOT IN (SELECT value FROM json_each($skip))
                    ORDER BY n.workspace_id, n.created_at, n.rowid
                    LIMIT $limit;
                    """, ("$model", model), ("$skip", skipSummaries), ("$limit", limit)))
                using (var reader = summaries.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        pending.Add(new PendingContent(WorkspaceId.Parse(reader.GetString(0)), EmbeddedKind.Summary, reader.GetString(1), reader.GetString(2), reader.GetString(3)));
                    }
                }

                if (pending.Count >= limit)
                {
                    return pending;
                }

                // Questions and answers next (requirements §10.11.3, item 3): each whole, cut into parts by the index.
                var messages = new List<(string Workspace, string Message, string Title)>();
                using (var command = connection.Command(null, $"""
                    SELECT c.workspace_id, m.id, coalesce(c.title, '')
                    FROM message m JOIN conversation c ON c.id = m.conversation_id
                    WHERE {SqlitePassageStore.Searchable}
                      AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.message_id = m.id AND e.model = $model)
                      AND m.id NOT IN (SELECT value FROM json_each($skip))
                    ORDER BY c.workspace_id, m.created_at, m.rowid
                    LIMIT $limit;
                    """, ("$model", model), ("$skip", skipMessages), ("$limit", limit - pending.Count)))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        messages.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
                    }
                }

                var texts = SqlitePassageStore.MessageTexts(connection, messages.Select(m => m.Message));
                foreach (var message in messages)
                {
                    if (texts.TryGetValue(message.Message, out var text) && text.Length > 0)
                    {
                        pending.Add(new PendingContent(WorkspaceId.Parse(message.Workspace), EmbeddedKind.Message, message.Message, message.Title, text));
                    }
                }

                if (pending.Count >= limit)
                {
                    return pending;
                }

                // Then the chunks of attachments: not of tool results, nor of a draft not yet sent or a question taken back (item 3).
                var chunks = new List<(string Workspace, string Resource, int Ordinal, int Start, int End)>();
                using (var command = connection.Command(null, $"""
                    SELECT r.workspace_id, c.resource_id, c.ordinal, c.start_char, c.end_char
                    FROM resource_chunk c JOIN resource r ON r.id = c.resource_id
                    WHERE {SqlitePassageStore.Attached("c.resource_id")}
                      AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.resource_id = c.resource_id AND e.part = c.ordinal AND e.model = $model)
                      AND NOT {ChunkIn("$skip")}
                    ORDER BY r.workspace_id, r.created_at, c.resource_id, c.ordinal
                    LIMIT $limit;
                    """, ("$model", model), ("$skip", skipChunks), ("$limit", limit - pending.Count)))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        chunks.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4)));
                    }
                }

                foreach (var resource in chunks.GroupBy(c => (c.Workspace, c.Resource)))
                {
                    var text = connection.Scalar<string>(null, "SELECT text FROM resource_derivative WHERE resource_id = $id AND kind = 'text' LIMIT 1;", ("$id", resource.Key.Resource));
                    var name = connection.Scalar<string>(null, "SELECT name FROM resource WHERE id = $id;", ("$id", resource.Key.Resource)) ?? string.Empty;
                    if (text is null)
                    {
                        continue;
                    }

                    foreach (var chunk in resource)
                    {
                        // Offsets are UTF-16 positions of the text, as the chunker cut it; one that no longer fits is skipped.
                        if (chunk.End <= text.Length && chunk.Start < chunk.End)
                        {
                            pending.Add(new PendingContent(
                                WorkspaceId.Parse(resource.Key.Workspace), EmbeddedKind.Chunk, resource.Key.Resource, name, text[chunk.Start..chunk.End], chunk.Ordinal, chunk.Start));
                        }
                    }
                }

                return pending;
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<PendingKey>> StillPendingAsync(string model, IReadOnlyCollection<PendingKey> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<PendingKey>>([]);
        }

        var (summaries, messages, chunks) = (Keys(keys, EmbeddedKind.Summary), Keys(keys, EmbeddedKind.Message), Keys(keys, EmbeddedKind.Chunk));
        return database.ReadAsync<IReadOnlyList<PendingKey>>(
            connection =>
            {
                // The conditions of PendingAsync, on these keys alone.
                using var command = connection.Command(null, $"""
                    SELECT 0, v.id, 0
                    FROM summary_node n JOIN summary_version v ON v.id = n.current_version_id
                    WHERE v.id IN (SELECT value FROM json_each($summaries))
                      AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.summary_version_id = v.id AND e.model = $model)
                    UNION ALL
                    SELECT 1, m.id, 0
                    FROM message m
                    WHERE m.id IN (SELECT value FROM json_each($messages)) AND {SqlitePassageStore.Searchable}
                      AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.message_id = m.id AND e.model = $model)
                    UNION ALL
                    SELECT 2, c.resource_id, c.ordinal
                    FROM resource_chunk c
                    WHERE {ChunkIn("$chunks")} AND {SqlitePassageStore.Attached("c.resource_id")}
                      AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.resource_id = c.resource_id AND e.part = c.ordinal AND e.model = $model);
                    """, ("$model", model), ("$summaries", summaries), ("$messages", messages), ("$chunks", chunks));
                using var reader = command.ExecuteReader();
                var still = new List<PendingKey>();
                while (reader.Read())
                {
                    var kind = reader.GetInt32(0) switch { 0 => EmbeddedKind.Summary, 1 => EmbeddedKind.Message, _ => EmbeddedKind.Chunk };
                    still.Add(new PendingKey(kind, reader.GetString(1), reader.GetInt32(2)));
                }

                return still;
            },
            cancellationToken);
    }

    public Task SaveAsync(string model, WorkspaceId workspace, IReadOnlyList<EmbeddedPiece> pieces, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        return database.WriteAsync(
            (connection, transaction) =>
            {
                var written = 0;
                foreach (var piece in pieces)
                {
                    var (column, exists) = Owner(piece.Kind);

                    // The content may have been deleted while its vector was made: nothing is stored for it then.
                    if (connection.Scalar<long>(transaction, exists, ("$owner", piece.Owner)) == 0)
                    {
                        continue;
                    }

                    connection.Execute(transaction, $"DELETE FROM embedding WHERE {column} = $owner AND part = $part;", ("$owner", piece.Owner), ("$part", piece.Part));
                    written += connection.Execute(transaction, $"""
                        INSERT INTO embedding (workspace_id, {column}, part, start_char, end_char, model, vector, created_at)
                        VALUES ($workspace, $owner, $part, $start, $end, $model, $vector, $at);
                        """,
                        ("$workspace", workspace.ToString()), ("$owner", piece.Owner), ("$part", piece.Part), ("$start", piece.Start),
                        ("$end", piece.End), ("$model", model), ("$vector", Encode(piece.Vector)), ("$at", at.Ms()));
                }

                return written;
            },
            cancellationToken);
    }

    public Task DeleteAsync(IReadOnlyCollection<(EmbeddedKind Kind, string Owner)> owners, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owners);
        return owners.Count == 0
            ? Task.CompletedTask
            : database.WriteAsync(
                (connection, transaction) => owners.Sum(o => connection.Execute(transaction, $"DELETE FROM embedding WHERE {Owner(o.Kind).Column} = $owner;", ("$owner", o.Owner))),
                cancellationToken);
    }

    public Task<EmbeddingProgress> ProgressAsync(string model, CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection =>
            {
                var total = connection.Scalar<long>(null, $"""
                    SELECT (SELECT count(*) FROM summary_node) + (SELECT count(*) FROM resource_chunk c WHERE {SqlitePassageStore.Attached("c.resource_id")})
                         + (SELECT count(*) FROM message m WHERE {SqlitePassageStore.Searchable});
                    """);
                var done = connection.Scalar<long>(null, $"""
                    SELECT (SELECT count(*) FROM summary_node n
                            WHERE EXISTS (SELECT 1 FROM embedding e WHERE e.summary_version_id = n.current_version_id AND e.model = $model))
                         + (SELECT count(*) FROM message m
                            WHERE {SqlitePassageStore.Searchable} AND EXISTS (SELECT 1 FROM embedding e WHERE e.message_id = m.id AND e.model = $model))
                         + (SELECT count(*) FROM resource_chunk c
                            WHERE {SqlitePassageStore.Attached("c.resource_id")}
                              AND EXISTS (SELECT 1 FROM embedding e WHERE e.resource_id = c.resource_id AND e.part = c.ordinal AND e.model = $model));
                    """, ("$model", model));
                return new EmbeddingProgress((int)done, (int)total);
            },
            cancellationToken);

    public Task<long> IndexedCharactersAsync(CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection => connection.Scalar<long>(null, $"""
                SELECT ifnull((SELECT sum(length(v.title) + length(v.body)) FROM summary_node n JOIN summary_version v ON v.id = n.current_version_id), 0)
                     + ifnull((SELECT sum(c.end_char - c.start_char) FROM resource_chunk c WHERE {SqlitePassageStore.Attached("c.resource_id")}), 0)
                     + ifnull((SELECT sum(length(b.text)) FROM message m JOIN message_block b ON b.message_id = m.id
                               WHERE {SqlitePassageStore.Searchable} AND b.kind IN ('{SqlNames.TextBlockKind}', '{SqlNames.QuoteBlockKind}')), 0);
                """),
            cancellationToken);

    public Task<IReadOnlyList<StoredEmbedding>> SummaryVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<StoredEmbedding>>(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT e.summary_version_id, e.part, e.start_char, e.end_char, e.vector
                    FROM summary_node n JOIN embedding e ON e.summary_version_id = n.current_version_id
                    WHERE n.workspace_id = $workspace AND e.model = $model;
                    """, ("$workspace", workspace.ToString()), ("$model", model));
                return Read(command, EmbeddedKind.Summary);
            },
            cancellationToken);

    public Task<IReadOnlyList<StoredEmbedding>> WorkspaceVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<StoredEmbedding>>(
            connection =>
            {
                // What is no longer searched is not read, even before the builder's next pass deletes its vectors.
                using var command = connection.Command(null, $"""
                    SELECT CASE WHEN e.summary_version_id IS NOT NULL THEN 0 WHEN e.message_id IS NOT NULL THEN 1 ELSE 2 END,
                           coalesce(e.summary_version_id, e.message_id, e.resource_id), e.part, e.start_char, e.end_char, e.vector
                    FROM embedding e
                    WHERE e.workspace_id = $workspace AND e.model = $model AND NOT ({Unsearched("e")});
                    """, ("$workspace", workspace.ToString()), ("$model", model));
                using var reader = command.ExecuteReader();
                var list = new List<StoredEmbedding>();
                while (reader.Read())
                {
                    var kind = reader.GetInt32(0) switch { 0 => EmbeddedKind.Summary, 1 => EmbeddedKind.Message, _ => EmbeddedKind.Chunk };
                    list.Add(new StoredEmbedding(kind, reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4), (byte[])reader.GetValue(5)));
                }

                return list;
            },
            cancellationToken);

    public Task<IReadOnlyList<StoredEmbedding>> ChunkVectorsAsync(IReadOnlyCollection<ResourceId> resources, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return resources.Count == 0
            ? Task.FromResult<IReadOnlyList<StoredEmbedding>>([])
            : database.ReadAsync<IReadOnlyList<StoredEmbedding>>(
                connection =>
                {
                    using var command = connection.Command(null, $"""
                        SELECT e.resource_id, e.part, e.start_char, e.end_char, e.vector
                        FROM embedding e
                        WHERE e.resource_id IN (SELECT value FROM json_each($ids)) AND e.model = $model AND NOT ({Unsearched("e")});
                        """, ("$ids", JsonSerializer.Serialize(resources.Select(r => r.ToString()))), ("$model", model));
                    return Read(command, EmbeddedKind.Chunk);
                },
                cancellationToken);
    }

    private static List<StoredEmbedding> Read(SqliteCommand command, EmbeddedKind kind)
    {
        using var reader = command.ExecuteReader();
        var list = new List<StoredEmbedding>();
        while (reader.Read())
        {
            list.Add(new StoredEmbedding(kind, reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), (byte[])reader.GetValue(4)));
        }

        return list;
    }

    private static (string Column, string Exists) Owner(EmbeddedKind kind) => kind switch
    {
        EmbeddedKind.Summary => ("summary_version_id", "SELECT EXISTS (SELECT 1 FROM summary_version WHERE id = $owner);"),
        EmbeddedKind.Message => ("message_id", "SELECT EXISTS (SELECT 1 FROM message WHERE id = $owner);"),
        EmbeddedKind.Chunk => ("resource_id", "SELECT EXISTS (SELECT 1 FROM resource WHERE id = $owner);"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Little-endian float32, whatever the machine.</summary>
    internal static byte[] Encode(float[] vector)
    {
        var bytes = new byte[vector.Length * sizeof(float)];
        for (var i = 0; i < vector.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), vector[i]);
        }

        return bytes;
    }
}
