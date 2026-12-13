using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Recaps;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>Recaps and their questions left open (migration v25); cascades remove them with their conversation.</summary>
internal sealed class SqliteRecapStore(SqliteDatabase database) : IRecapStore
{
    /// <summary>
    /// A complete answer, <c>message m</c>, counts for a recap only when it stands: a recap leaves a question taken back and
    /// its attempts out (D-061), so such an answer neither makes a recap older nor makes one due.
    /// </summary>
    private static readonly string CompleteAnswerStands = SqliteConversationStore.AnswerStands("m");

    public Task<IReadOnlyDictionary<ConversationId, RecapActions>> ActionsAsync(WorkspaceId workspace, TimeSpan comeBackGap, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyDictionary<ConversationId, RecapActions>>(
            connection =>
            {
                var ws = ("$ws", (object?)workspace.ToString());
                var actions = new Dictionary<ConversationId, RecapActions>();
                void Add(string sql, Func<SqliteDataReader, RecapActions, RecapActions> apply, params (string, object?)[] parameters)
                {
                    using var command = connection.Command(null, sql, parameters);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        var id = ConversationId.Parse(reader.GetString(0));
                        actions[id] = apply(reader, actions.GetValueOrDefault(id) ?? RecapActions.None);
                    }
                }

                Add("SELECT conversation_id FROM summary_node WHERE workspace_id = $ws;", (_, r) => r with { Summarized = true }, ws);

                // Every branch, archived ones too: branching from it was done either way.
                Add("""
                    SELECT b.parent_id, count(*) FROM branch_source b JOIN conversation c ON c.id = b.parent_id
                    WHERE c.workspace_id = $ws GROUP BY b.parent_id;
                    """, (row, r) => r with { Branches = row.GetInt32(1) }, ws);

                // A question asked long after the message before it (that message's last moment: its end, if it has one).
                Add("""
                    SELECT conversation_id, count(*) FROM (
                        SELECT m.conversation_id, m.role, m.created_at,
                               LAG(max(m.created_at, coalesce(m.completed_at, m.created_at))) OVER (PARTITION BY m.conversation_id ORDER BY m.seq) AS previous
                        FROM message m JOIN conversation c ON c.id = m.conversation_id
                        WHERE c.workspace_id = $ws)
                    WHERE role = 'user' AND previous IS NOT NULL AND created_at - previous >= $gap
                    GROUP BY conversation_id;
                    """, (row, r) => r with { CameBack = row.GetInt32(1) }, ws, ("$gap", (long)comeBackGap.TotalMilliseconds));

                // A question elsewhere that quotes a passage of it: a 'quote' block whose passage is one of its messages.
                Add("""
                    SELECT source.conversation_id, count(DISTINCT b.message_id)
                    FROM message_block b
                    JOIN message asked ON asked.id = b.message_id
                    JOIN message source ON source.id = json_extract(b.data, '$.passage.message')
                    JOIN conversation c ON c.id = source.conversation_id
                    WHERE b.kind = 'quote' AND json_valid(b.data) AND c.workspace_id = $ws AND asked.conversation_id <> source.conversation_id
                    GROUP BY source.conversation_id;
                    """, (row, r) => r with { Quoted = row.GetInt32(1) }, ws);

                return actions;
            },
            cancellationToken);
    public Task<IReadOnlyList<RecapTimes>> TimesAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<RecapTimes>>(
            connection =>
            {
                // A final answer has its completion time; a question alone has none, so the rest counts from the answer. Only a
                // complete answer that stands makes a recap due again: one taken back is never recapped (§6.2).
                using var command = connection.Command(null, $"""
                    SELECT c.id,
                           (SELECT MAX(m.completed_at) FROM message m
                            WHERE m.conversation_id = c.id AND m.role = 'assistant' AND m.state NOT IN ('pending', 'streaming')),
                           (SELECT MAX(r.updated_at) FROM reading_position r WHERE r.conversation_id = c.id),
                           (SELECT MAX(m.seq) FROM message m
                            WHERE m.conversation_id = c.id AND m.role = 'assistant' AND m.state = 'complete' AND {CompleteAnswerStands}),
                           (SELECT p.covers_seq FROM recap p WHERE p.conversation_id = c.id)
                    FROM conversation c
                    WHERE c.workspace_id = $ws AND EXISTS (SELECT 1 FROM message m WHERE m.conversation_id = c.id);
                    """, ("$ws", workspace.ToString()));
                using var reader = command.ExecuteReader();
                var list = new List<RecapTimes>();
                while (reader.Read())
                {
                    list.Add(new RecapTimes(
                        ConversationId.Parse(reader.GetString(0)),
                        reader.NullableInt64(1) is { } answer ? DateTimeOffset.FromUnixTimeMilliseconds(answer) : null,
                        reader.NullableInt64(2) is { } read ? DateTimeOffset.FromUnixTimeMilliseconds(read) : null,
                        reader.NullableInt64(3) is { } complete ? (int)complete : null,
                        reader.NullableInt64(4) is { } covers ? (int)covers : null));
                }

                return list;
            },
            cancellationToken);

    public Task<int> CountWrittenSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection => (int)connection.Scalar<long>(null, "SELECT count(*) FROM recap WHERE generated_at >= $since;", ("$since", since.Ms())),
            cancellationToken);

    public Task<ConversationRecap?> GetAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        database.ReadAsync(connection => Read(connection, conversation), cancellationToken);

    public Task<IReadOnlyDictionary<ConversationId, ConversationRecap>> GetManyAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyDictionary<ConversationId, ConversationRecap>>(
            connection =>
            {
                var recaps = new Dictionary<ConversationId, ConversationRecap>();
                foreach (var conversation in conversations.Distinct())
                {
                    if (Read(connection, conversation) is { } recap)
                    {
                        recaps[conversation] = recap;
                    }
                }

                return recaps;
            },
            cancellationToken);

    public Task<IReadOnlyList<WaitingQuestion>> OpenQuestionsAsync(WorkspaceId workspace, int limit, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<WaitingQuestion>>(
            connection =>
            {
                // Newest recap first, each recap's questions in the order written; an archived conversation's wait (§10.10.3).
                // A recap older than its conversation keeps its questions, each said to be perhaps answered (v0.66).
                using var command = connection.Command(null, $"""
                    SELECT q.id, q.conversation_id, q.question, c.title, {LaterAnswer("p")}
                    FROM recap_question q
                    JOIN recap p ON p.conversation_id = q.conversation_id
                    JOIN conversation c ON c.id = q.conversation_id
                    WHERE c.workspace_id = $ws AND q.state = 'open' AND NOT {SqliteArchive.HiddenCondition("q.conversation_id")}
                    ORDER BY p.generated_at DESC, q.conversation_id, q.seq, q.rowid
                    LIMIT $limit;
                    """, ("$ws", workspace.ToString()), ("$limit", limit));
                using var reader = command.ExecuteReader();
                var list = new List<WaitingQuestion>();
                while (reader.Read())
                {
                    var conversation = ConversationId.Parse(reader.GetString(1));
                    list.Add(new WaitingQuestion(
                        new OpenQuestion(OpenQuestionId.Parse(reader.GetString(0)), conversation, reader.GetString(2), OpenQuestionState.Open)
                        {
                            MayBeAnswered = reader.GetInt64(4) != 0,
                        },
                        reader.IsDBNull(3) ? null : reader.GetString(3)));
                }

                return list;
            },
            cancellationToken);

    /// <summary>
    /// Whether the conversation of <c>recap</c> (an alias of the recap table) has a complete answer that stands after what it
    /// covers: the recap is older (§10.10.1), and its open questions may have been answered since (v0.66 §10.10.3).
    /// </summary>
    private static string LaterAnswer(string recap) => $"""
        EXISTS (SELECT 1 FROM message m
                WHERE m.conversation_id = {recap}.conversation_id AND m.role = 'assistant' AND m.state = 'complete'
                  AND m.seq > {recap}.covers_seq AND {CompleteAnswerStands})
        """;

    private static ConversationRecap? Read(SqliteConnection connection, ConversationId conversation)
    {
        var id = ("$c", (object?)conversation.ToString());
        using var command = connection.Command(null, $"""
            SELECT p.key_points, p.covers_seq, p.generation_id, p.generated_at, {LaterAnswer("p")} FROM recap p WHERE p.conversation_id = $c;
            """, id);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var keyPoints = JsonSerializer.Deserialize<List<string>>(reader.GetString(0)) ?? [];
        var coversSeq = reader.GetInt32(1);
        var generation = Guid.ParseExact(reader.GetString(2), "D");
        var at = reader.Time(3);
        var later = reader.GetInt64(4) != 0;

        using var questions = connection.Command(null, """
            SELECT id, question FROM recap_question WHERE conversation_id = $c AND state = 'open' ORDER BY seq, rowid;
            """, id);
        using var rows = questions.ExecuteReader();
        var open = new List<OpenQuestion>();
        while (rows.Read())
        {
            open.Add(new OpenQuestion(OpenQuestionId.Parse(rows.GetString(0)), conversation, rows.GetString(1), OpenQuestionState.Open) { MayBeAnswered = later });
        }

        return new ConversationRecap(conversation, keyPoints, open, coversSeq, generation, at) { IsOlder = later };
    }

    public Task<IReadOnlyList<RecapPoints>> KeyPointsAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<RecapPoints>>(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT p.conversation_id, c.title, p.key_points, p.generated_at
                    FROM recap p JOIN conversation c ON c.id = p.conversation_id
                    WHERE c.workspace_id = $ws
                    ORDER BY p.generated_at DESC, p.conversation_id;
                    """, ("$ws", workspace.ToString()));
                using var reader = command.ExecuteReader();
                var points = new List<RecapPoints>();
                while (reader.Read())
                {
                    points.Add(new RecapPoints(
                        ConversationId.Parse(reader.GetString(0)),
                        reader.IsDBNull(1) ? null : reader.GetString(1),
                        JsonSerializer.Deserialize<string[]>(reader.GetString(2)) ?? [],
                        reader.Time(3)));
                }

                return points;
            },
            cancellationToken);

    public Task<IReadOnlyDictionary<ConversationId, RecapMark>> MarksAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyDictionary<ConversationId, RecapMark>>(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT p.conversation_id,
                           (SELECT count(*) FROM recap_question q WHERE q.conversation_id = p.conversation_id AND q.state = 'open')
                    FROM recap p JOIN conversation c ON c.id = p.conversation_id
                    WHERE c.workspace_id = $ws;
                    """, ("$ws", workspace.ToString()));
                using var reader = command.ExecuteReader();
                var marks = new Dictionary<ConversationId, RecapMark>();
                while (reader.Read())
                {
                    marks[ConversationId.Parse(reader.GetString(0))] = new RecapMark(reader.GetInt32(1));
                }

                return marks;
            },
            cancellationToken);

    public Task<IReadOnlyList<string>> DismissedAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<string>>(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT question FROM recap_question WHERE conversation_id = $c AND state = 'dismissed' ORDER BY updated_at DESC, rowid;
                    """, ("$c", conversation.ToString()));
                using var reader = command.ExecuteReader();
                var dismissed = new List<string>();
                while (reader.Read())
                {
                    dismissed.Add(reader.GetString(0));
                }

                return dismissed;
            },
            cancellationToken);

    public Task<bool> SaveAsync(ConversationId conversation, RecapDraft draft, int coversSeq, Guid generationId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentOutOfRangeException.ThrowIfNegative(coversSeq);
        if (draft.KeyPoints.Count == 0)
        {
            throw new ArgumentException("A recap has at least one key point.", nameof(draft));
        }

        return database.WriteAsync(
            (connection, transaction) =>
            {
                var c = ("$c", (object?)conversation.ToString());
                var covers = ("$covers", (object?)coversSeq);
                if (connection.Scalar<long>(transaction, "SELECT count(*) FROM conversation WHERE id = $c;", c) == 0)
                {
                    return false;
                }

                // It moved on while the request ran: a newer complete answer that stands, or a recap that already covers more.
                if (connection.Scalar<long>(transaction, $"""
                    SELECT (SELECT count(*) FROM message m
                            WHERE m.conversation_id = $c AND m.role = 'assistant' AND m.state = 'complete' AND m.seq > $covers AND {CompleteAnswerStands})
                         + (SELECT count(*) FROM recap WHERE conversation_id = $c AND covers_seq > $covers);
                    """, c, covers) > 0)
                {
                    return false;
                }

                connection.Execute(transaction, "DELETE FROM recap_question WHERE conversation_id = $c AND state <> 'dismissed';", c);
                var dismissed = new HashSet<string>(StringComparer.Ordinal);
                using (var command = connection.Command(transaction, "SELECT normalized FROM recap_question WHERE conversation_id = $c;", c))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        dismissed.Add(reader.GetString(0));
                    }
                }

                var generation = ("$gen", (object?)generationId.ToString("D"));
                var time = ("$at", (object?)at.Ms());
                connection.Execute(transaction, """
                    INSERT INTO recap (conversation_id, key_points, covers_seq, generation_id, generated_at)
                    VALUES ($c, $points, $covers, $gen, $at)
                    ON CONFLICT (conversation_id) DO UPDATE SET
                        key_points = excluded.key_points, covers_seq = excluded.covers_seq,
                        generation_id = excluded.generation_id, generated_at = excluded.generated_at;
                    """, c, ("$points", JsonSerializer.Serialize(draft.KeyPoints)), covers, generation, time);

                var seq = 0;
                foreach (var question in draft.Questions)
                {
                    var normalized = RecommendationText.Normalize(question);
                    if (!dismissed.Add(normalized))
                    {
                        continue;
                    }

                    connection.Execute(transaction, """
                        INSERT INTO recap_question (id, conversation_id, generation_id, seq, question, normalized, state, updated_at)
                        VALUES ($id, $c, $gen, $seq, $question, $normalized, 'open', $at);
                        """, ("$id", OpenQuestionId.New().ToString()), c, generation, ("$seq", seq++), ("$question", question), ("$normalized", normalized), time);
                }

                return true;
            },
            cancellationToken);
    }

    public Task<ConversationId?> EndQuestionAsync(OpenQuestionId question, OpenQuestionState state, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (state == OpenQuestionState.Open)
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "A question left open never opens again.");
        }

        return database.WriteAsync(
            (connection, transaction) =>
            {
                var id = ("$id", (object?)question.ToString());
                if (connection.Scalar<string>(transaction, "SELECT conversation_id FROM recap_question WHERE id = $id AND state = 'open';", id) is not { } conversation)
                {
                    return (ConversationId?)null;
                }

                connection.Execute(transaction, "UPDATE recap_question SET state = $state, updated_at = $at WHERE id = $id;", id, ("$state", SqlNames.Of(state)), ("$at", at.Ms()));
                return ConversationId.Parse(conversation);
            },
            cancellationToken);
    }
}
