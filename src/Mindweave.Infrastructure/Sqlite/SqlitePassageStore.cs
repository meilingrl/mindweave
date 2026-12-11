using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>The keyword half of the user's search over questions, answers and attachments (requirements §10.11.3).</summary>
internal sealed class SqlitePassageStore(SqliteDatabase database) : IPassageStore
{
    /// <summary>
    /// A message that stands, as a condition on <c>message <paramref name="m"/></c>: neither a question taken back nor an
    /// attempt to answer one (requirements §6.2). It is true or false, never null, so it can be negated.
    /// </summary>
    internal static string Stands(string m) => $"({m}.taken_back_at IS NULL AND ({m}.role = 'user' OR {SqliteConversationStore.AnswerStands(m)}))";

    /// <summary>
    /// The questions and answers that are searched and indexed, as a condition on <c>message m</c>: one that stands, not an
    /// answer still being written, and with some text typed, answered or quoted.
    /// </summary>
    internal static readonly string Searchable = $"""
        {Stands("m")} AND m.state NOT IN ('pending', 'streaming')
        AND EXISTS (SELECT 1 FROM message_block sb WHERE sb.message_id = m.id AND sb.kind IN ('{SqlNames.TextBlockKind}', '{SqlNames.QuoteBlockKind}')
                    AND length(trim(sb.text)) > 0)
        """;

    /// <summary>
    /// A resource that is an attachment of a message that stands, as a condition on the resource's ID in
    /// <paramref name="resource"/>: the only resources searched and indexed (requirements §10.11.3, item 3). A tool result, a
    /// quoted picture and an attachment of a draft not yet sent are not, nor one only a question taken back holds, though the
    /// take-back put it back in the draft.
    /// </summary>
    internal static string Attached(string resource) => $"""
        EXISTS (SELECT 1 FROM message_block ab JOIN message am ON am.id = ab.message_id
                WHERE ab.resource_id = {resource} AND ab.kind = '{SqlNames.AttachmentBlockKind}' AND {Stands("am")})
        """;

    public Task<IReadOnlyList<MessageId>> FindMessagesAsync(WorkspaceId workspace, IReadOnlyList<string> terms, IReadOnlyCollection<MessageId> excluded, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(excluded);
        if (terms.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<MessageId>>([]);
        }

        // Each term counts once per message, wherever it is (a message's text and its quotes are rows of their own).
        var score = string.Join(" + ", terms.Select((_, i) => string.Create(CultureInfo.InvariantCulture, $"max(instr(lower(b.text), $t{i}) > 0)")));
        var sql = $"""
            SELECT m.id, {score} AS score
            FROM message m JOIN conversation c ON c.id = m.conversation_id JOIN message_block b ON b.message_id = m.id
            WHERE c.workspace_id = $workspace AND b.kind IN ('{SqlNames.TextBlockKind}', '{SqlNames.QuoteBlockKind}') AND {Searchable}
                AND m.id NOT IN (SELECT value FROM json_each($excluded))
            GROUP BY m.id
            HAVING score > 0
            ORDER BY score DESC, m.created_at DESC
            LIMIT $limit;
            """;
        return database.ReadAsync<IReadOnlyList<MessageId>>(
            connection =>
            {
                using var command = connection.Command(
                    null, sql, ("$workspace", workspace.ToString()), ("$excluded", JsonSerializer.Serialize(excluded.Select(m => m.ToString()))), ("$limit", limit));
                for (var i = 0; i < terms.Count; i++)
                {
                    command.Parameters.AddWithValue(string.Create(CultureInfo.InvariantCulture, $"$t{i}"), terms[i]);
                }

                using var reader = command.ExecuteReader();
                var found = new List<MessageId>();
                while (reader.Read())
                {
                    found.Add(MessageId.Parse(reader.GetString(0)));
                }

                return found;
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<(ResourceId Resource, int Ordinal)>> FindChunksAsync(WorkspaceId workspace, string ftsQuery, int limit, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(ftsQuery);
        return database.ReadAsync<IReadOnlyList<(ResourceId, int)>>(
            connection =>
            {
                using var command = connection.Command(null, $"""
                    SELECT c.resource_id, c.ordinal
                    FROM resource_chunk_fts f JOIN resource_chunk c ON c.rowid = f.rowid JOIN resource r ON r.id = c.resource_id
                    WHERE resource_chunk_fts MATCH $query AND r.workspace_id = $workspace AND {Attached("r.id")}
                    ORDER BY bm25(resource_chunk_fts), c.resource_id, c.ordinal
                    LIMIT $limit;
                    """, ("$query", ftsQuery), ("$workspace", workspace.ToString()), ("$limit", limit));
                using var reader = command.ExecuteReader();
                var found = new List<(ResourceId, int)>();
                while (reader.Read())
                {
                    found.Add((ResourceId.Parse(reader.GetString(0)), reader.GetInt32(1)));
                }

                return found;
            },
            cancellationToken);
    }

    public Task<IReadOnlyDictionary<MessageId, MessagePassageSource>> MessagesAsync(IReadOnlyCollection<MessageId> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return messages.Count == 0
            ? Task.FromResult<IReadOnlyDictionary<MessageId, MessagePassageSource>>(new Dictionary<MessageId, MessagePassageSource>())
            : database.ReadAsync<IReadOnlyDictionary<MessageId, MessagePassageSource>>(
                connection =>
                {
                    var ids = messages.Select(m => m.ToString()).ToList();
                    var texts = MessageTexts(connection, ids);
                    using var command = connection.Command(null, $"""
                        SELECT m.id, m.conversation_id, coalesce(c.title, ''), m.role, m.created_at
                        FROM message m JOIN conversation c ON c.id = m.conversation_id
                        WHERE m.id IN (SELECT value FROM json_each($ids)) AND {Searchable};
                        """, ("$ids", JsonSerializer.Serialize(ids)));
                    using var reader = command.ExecuteReader();
                    var found = new Dictionary<MessageId, MessagePassageSource>();
                    while (reader.Read())
                    {
                        var id = reader.GetString(0);
                        if (texts.TryGetValue(id, out var text) && text.Length > 0)
                        {
                            var message = MessageId.Parse(id);
                            found[message] = new MessagePassageSource(
                                message, ConversationId.Parse(reader.GetString(1)), reader.GetString(2), SqlNames.ParseRole(reader.GetString(3)), text,
                                DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(4)));
                        }
                    }

                    return found;
                },
                cancellationToken);
    }

    public Task<IReadOnlyList<ChunkPassageSource>> ChunksAsync(IReadOnlyCollection<(ResourceId Resource, int Ordinal)> chunks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        return database.ReadAsync<IReadOnlyList<ChunkPassageSource>>(
            connection =>
            {
                var found = new List<ChunkPassageSource>();
                foreach (var resource in chunks.GroupBy(c => c.Resource))
                {
                    using var command = connection.Command(null, $"""
                        SELECT r.name, d.text FROM resource r JOIN resource_derivative d ON d.resource_id = r.id AND d.kind = 'text'
                        WHERE r.id = $id AND {Attached("r.id")};
                        """, ("$id", resource.Key.ToString()));
                    using var reader = command.ExecuteReader();
                    if (!reader.Read() || reader.IsDBNull(1))
                    {
                        continue;
                    }

                    var (name, text) = (reader.IsDBNull(0) ? string.Empty : reader.GetString(0), reader.GetString(1));
                    foreach (var (_, ordinal) in resource)
                    {
                        using var range = connection.Command(null, "SELECT start_char, end_char FROM resource_chunk WHERE resource_id = $id AND ordinal = $ordinal;",
                            ("$id", resource.Key.ToString()), ("$ordinal", ordinal));
                        using var at = range.ExecuteReader();

                        // Offsets are UTF-16 positions of the text, as the chunker cut it; one that no longer fits is left out.
                        if (at.Read() && at.GetInt32(0) is var start and >= 0 && at.GetInt32(1) is var end && end <= text.Length && start < end)
                        {
                            found.Add(new ChunkPassageSource(resource.Key, ordinal, name, text[start..end], start));
                        }
                    }
                }

                return found;
            },
            cancellationToken);
    }

    /// <summary>
    /// The searchable text of each message: its text blocks as the message's text (joined by a blank line, as
    /// <see cref="ContentBlocks.TypedTextOf"/> does), then its quotes' text, each after a blank line.
    /// </summary>
    internal static Dictionary<string, string> MessageTexts(SqliteConnection connection, IEnumerable<string> messages)
    {
        var ids = messages.ToList();
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ids.Count == 0)
        {
            return texts;
        }

        using var command = connection.Command(null, $"""
            SELECT b.message_id, b.kind, b.text
            FROM message_block b
            WHERE b.message_id IN (SELECT value FROM json_each($ids)) AND b.kind IN ('{SqlNames.TextBlockKind}', '{SqlNames.QuoteBlockKind}')
            ORDER BY b.message_id, b.ordinal;
            """, ("$ids", JsonSerializer.Serialize(ids)));
        using var reader = command.ExecuteReader();
        var typed = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var quoted = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var into = reader.GetString(1) == SqlNames.TextBlockKind ? typed : quoted;
            var id = reader.GetString(0);
            if (!into.TryGetValue(id, out var list))
            {
                into[id] = list = [];
            }

            list.Add(reader.IsDBNull(2) ? string.Empty : reader.GetString(2));
        }

        foreach (var id in ids)
        {
            var text = new StringBuilder(string.Join("\n\n", typed.GetValueOrDefault(id) ?? []));
            foreach (var quote in (quoted.GetValueOrDefault(id) ?? []).Where(q => !string.IsNullOrWhiteSpace(q)))
            {
                text.Append(text.Length > 0 ? "\n\n" : string.Empty).Append(quote);
            }

            texts[id] = text.ToString().Trim().Length == 0 ? string.Empty : text.ToString();
        }

        return texts;
    }
}
