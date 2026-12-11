using Microsoft.Data.Sqlite;
using Mindweave.Application.Exchange;
using Mindweave.Application.Storage;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// Summary nodes and versions (architecture §8.2). Each operation re-checks its preconditions inside its own
/// transaction; the node ↔ version references are deferred foreign keys checked at commit.
/// </summary>
internal sealed class SqliteSummaryStore(SqliteDatabase database) : ISummaryStore
{
    private const string NodeColumns = "id, workspace_id, conversation_id, current_version_id, pending_version_id, base_title, display_name, name_source, created_at, updated_at";
    private const string VersionColumns = "id, node_id, seq, title, body, to_seq, origin, baseline_id, task_id, model, created_at, short_title";

    /// <summary>
    /// A message that can be later content of a summary (requirements §7.1), as a condition on <c>message <paramref name="m"/></c>:
    /// final, and standing, since a summary leaves out a question taken back and its attempts (§6.2).
    /// </summary>
    private static string LaterContent(string m) => $"{m}.state NOT IN ('pending', 'streaming') AND {SqlitePassageStore.Stands(m)}";

    public Task<IReadOnlyList<SummaryEntry>> ListAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<SummaryEntry>>(
            connection =>
            {
                var nodes = Nodes(connection, null, "workspace_id = $ws ORDER BY created_at", ("$ws", workspace.ToString()));
                return [.. nodes.Select(n => Entry(connection, n))];
            },
            cancellationToken);

    public Task<SummaryEntry?> ForConversationAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection => Nodes(connection, null, "conversation_id = $conv", ("$conv", conversation.ToString())) is [var node] ? Entry(connection, node) : null,
            cancellationToken);

    public Task<SummaryDetail?> GetAsync(SummaryNodeId node, CancellationToken cancellationToken) =>
        database.ReadAsync(connection => Detail(connection, null, node), cancellationToken);

    public Task<IReadOnlyDictionary<SummaryVersionId, string>> ExcerptsAsync(IReadOnlyCollection<SummaryVersionId> versions, int maxCodePoints, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCodePoints);
        return database.ReadAsync<IReadOnlyDictionary<SummaryVersionId, string>>(
            connection =>
            {
                var ids = versions.Distinct().ToList();
                var excerpts = new Dictionary<SummaryVersionId, string>();
                if (ids.Count == 0)
                {
                    return excerpts;
                }

                // substr counts characters (code points) on TEXT, so an excerpt never ends inside a surrogate pair.
                var parameters = ids.Select((id, i) => ($"$v{i}", (object?)id.ToString())).Append(("$max", maxCodePoints)).ToArray();
                var list = string.Join(", ", ids.Select((_, i) => $"$v{i}"));
                using var command = connection.Command(null, $"SELECT id, substr(body, 1, $max) FROM summary_version WHERE id IN ({list});", parameters);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    excerpts[SummaryVersionId.Parse(reader.GetString(0))] = reader.GetString(1);
                }

                return excerpts;
            },
            cancellationToken);
    }

    public Task<SummarySaved?> SaveGeneratedAsync(
        GenerationTaskId task, ConversationId conversation, GeneratedSummary summary, int toSeq, IReadOnlyList<SummaryCoveredBranch> branches, SummaryVersionId? baseline, string model, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(branches);
        return database.WriteAsync<SummarySaved?>(
            (connection, transaction) =>
            {
                // The version exists exactly when the task completed (MW-C06): a stopped or interrupted task saves nothing.
                if (connection.Execute(transaction,
                        "UPDATE generation_task SET state = 'completed', finished_at = $at WHERE id = $id AND state = 'running';",
                        ("$id", task.ToString()), ("$at", at.Ms())) != 1)
                {
                    return null;
                }

                var version = SummaryVersionId.New();
                var existing = Nodes(connection, transaction, "conversation_id = $conv", ("$conv", conversation.ToString()));
                if (existing is [var node])
                {
                    if (node.Pending is not null)
                    {
                        throw new SummaryRefusedException(SummaryRefusal.HasCandidate);
                    }

                    InsertVersion(connection, transaction, new(version, node.Id, NextSeq(connection, transaction, node.Id), summary.Title, summary.Body, toSeq, SummaryOrigin.Generated, baseline, task, model, at, summary.ShortTitle) { Branches = branches });
                    connection.Execute(transaction, "UPDATE summary_node SET pending_version_id = $v, updated_at = $at WHERE id = $id;",
                        ("$id", node.Id.ToString()), ("$v", version.ToString()), ("$at", at.Ms()));
                    return new SummarySaved(node.Id, version, IsCandidate: true);
                }

                var workspace = connection.Scalar<string>(transaction, "SELECT workspace_id FROM conversation WHERE id = $id;", ("$id", conversation.ToString()))
                    ?? throw new SummaryRefusedException(SummaryRefusal.Changed);
                var id = SummaryNodeId.New();
                connection.Execute(transaction, $"""
                    INSERT INTO summary_node ({NodeColumns})
                    VALUES ($id, $ws, $conv, $v, NULL, $title, $title, 'base', $at, $at);
                    """, ("$id", id.ToString()), ("$ws", workspace), ("$conv", conversation.ToString()), ("$v", version.ToString()), ("$title", summary.Title), ("$at", at.Ms()));
                InsertVersion(connection, transaction, new(version, id, 1, summary.Title, summary.Body, toSeq, SummaryOrigin.Generated, null, task, model, at, summary.ShortTitle) { Branches = branches });
                return new SummarySaved(id, version, IsCandidate: false)
                {
                    RecommendedLink = LinkToRecommendationBasis(connection, transaction, WorkspaceId.Parse(workspace), conversation, id, at),
                };
            },
            cancellationToken);
    }

    public Task AdoptAsync(SummaryNodeId node, SummaryVersionId candidate, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                var current = RequireNode(connection, transaction, node);
                if (current.Pending != candidate)
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                ThrowIfDraft(connection, transaction, node);
                return connection.Execute(transaction,
                    "UPDATE summary_node SET current_version_id = $v, pending_version_id = NULL, updated_at = $at WHERE id = $id;",
                    ("$id", node.ToString()), ("$v", candidate.ToString()), ("$at", at.Ms()));
            },
            cancellationToken);

    public Task DiscardAsync(SummaryNodeId node, SummaryVersionId candidate, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                if (RequireNode(connection, transaction, node).Pending != candidate)
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                connection.Execute(transaction, "UPDATE summary_node SET pending_version_id = NULL, updated_at = $at WHERE id = $id;", ("$id", node.ToString()), ("$at", at.Ms()));
                return DeleteVersion(connection, transaction, candidate);
            },
            cancellationToken);

    public Task SetCurrentAsync(SummaryNodeId node, SummaryVersionId version, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                var current = RequireNode(connection, transaction, node);
                if (current.Pending == version || !VersionBelongs(connection, transaction, node, version))
                {
                    throw new SummaryRefusedException(current.Pending == version ? SummaryRefusal.IsCandidate : SummaryRefusal.Changed);
                }

                ThrowIfDraft(connection, transaction, node);
                return connection.Execute(transaction, "UPDATE summary_node SET current_version_id = $v, updated_at = $at WHERE id = $id;",
                    ("$id", node.ToString()), ("$v", version.ToString()), ("$at", at.Ms()));
            },
            cancellationToken);

    public Task<VersionsDeleted> DeleteVersionsAsync(SummaryNodeId node, IReadOnlySet<SummaryVersionId> versions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versions);
        return database.WriteAsync(
            (connection, transaction) =>
            {
                var detail = Detail(connection, transaction, node) ?? throw new SummaryRefusedException(SummaryRefusal.Changed);
                if (detail.Node.Pending is { } pending && versions.Contains(pending))
                {
                    throw new SummaryRefusedException(SummaryRefusal.IsCandidate);
                }

                if (!versions.All(v => detail.Versions.Any(x => x.Id == v)))
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                if (detail.Draft is not null)
                {
                    throw new SummaryRefusedException(SummaryRefusal.HasDraft);
                }

                if (detail.HasUnfinishedTask)
                {
                    throw new SummaryRefusedException(SummaryRefusal.TaskRunning);
                }

                var next = SummaryRules.NextCurrent(detail.Saved, detail.Node.Current, versions);
                if (next is null)
                {
                    if (detail.Node.Pending is not null)
                    {
                        throw new SummaryRefusedException(SummaryRefusal.HasCandidate);
                    }

                    // The last saved version goes, and the node with it; the source conversation stays.
                    connection.Execute(transaction, "DELETE FROM summary_node WHERE id = $id;", ("$id", node.ToString()));
                }
                else
                {
                    connection.Execute(transaction, "UPDATE summary_node SET current_version_id = $v, updated_at = $at WHERE id = $id;",
                        ("$id", node.ToString()), ("$v", next.Value.ToString()), ("$at", at.Ms()));
                }

                foreach (var version in versions)
                {
                    DeleteVersion(connection, transaction, version);
                }

                return new VersionsDeleted(next);
            },
            cancellationToken);
    }

    public Task SaveDraftAsync(SummaryEditDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return database.WriteAsync(
            (connection, transaction) =>
            {
                // A draft only ever edits the current version.
                if (RequireNode(connection, transaction, draft.Node).Current != draft.Baseline)
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                return connection.Execute(transaction, """
                    INSERT INTO summary_edit_draft (node_id, baseline_id, title, body, updated_at) VALUES ($node, $base, $title, $body, $at)
                    ON CONFLICT (node_id) DO UPDATE SET baseline_id = excluded.baseline_id, title = excluded.title, body = excluded.body, updated_at = excluded.updated_at;
                    """, ("$node", draft.Node.ToString()), ("$base", draft.Baseline.ToString()), ("$title", draft.Title), ("$body", draft.Body), ("$at", draft.UpdatedAt.Ms()));
            },
            cancellationToken);
    }

    public Task DeleteDraftAsync(SummaryNodeId node, CancellationToken cancellationToken) =>
        database.WriteAsync((connection, transaction) => connection.Execute(transaction, "DELETE FROM summary_edit_draft WHERE node_id = $id;", ("$id", node.ToString())), cancellationToken);

    public Task<SummaryVersionId?> SaveEditAsync(SummaryNodeId node, SummaryVersionId baseline, string title, string body, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync<SummaryVersionId?>(
            (connection, transaction) =>
            {
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
                {
                    throw new SummaryRefusedException(SummaryRefusal.Empty);
                }

                var detail = Detail(connection, transaction, node) ?? throw new SummaryRefusedException(SummaryRefusal.Changed);
                if (detail.Node.Current != baseline)
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                connection.Execute(transaction, "DELETE FROM summary_edit_draft WHERE node_id = $id;", ("$id", node.ToString()));
                var source = detail.Current;
                if (source.Title == title && source.Body == body)
                {
                    return null;
                }

                // An edit keeps its baseline's coverage, its branches too; it never extends to later messages.
                var version = SummaryVersionId.New();
                InsertVersion(connection, transaction, new(version, node, NextSeq(connection, transaction, node), title, body, source.ToSeq, SummaryOrigin.Edited, baseline, null, null, at, source.ShortTitle) { Branches = source.Branches });
                connection.Execute(transaction, "UPDATE summary_node SET current_version_id = $v, updated_at = $at WHERE id = $id;",
                    ("$id", node.ToString()), ("$v", version.ToString()), ("$at", at.Ms()));
                UpsertRead(connection, transaction, version, ReadSource.Edit, null, null, at);
                return version;
            },
            cancellationToken);

    public Task SetReadAsync(SummaryVersionId version, ReadSource? source, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                if (connection.Scalar<long>(transaction, "SELECT count(*) FROM summary_version WHERE id = $id;", ("$id", version.ToString())) == 0)
                {
                    throw new SummaryRefusedException(SummaryRefusal.Changed);
                }

                connection.Execute(transaction, """
                    INSERT INTO summary_read_state (version_id, read_source, max_progress, updated_at) VALUES ($id, $source, 0, $at)
                    ON CONFLICT (version_id) DO UPDATE SET read_source = excluded.read_source, updated_at = excluded.updated_at;
                    """, ("$id", version.ToString()), ("$source", source is { } s ? SqlNames.Of(s) : null), ("$at", at.Ms()));
                return 0;
            },
            cancellationToken);

    public Task RecordProgressAsync(SummaryVersionId version, double progress, string? locator, bool markRead, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                // A version deleted while it was open is simply not recorded.
                if (connection.Scalar<long>(transaction, "SELECT count(*) FROM summary_version WHERE id = $id;", ("$id", version.ToString())) == 0)
                {
                    return 0;
                }

                UpsertRead(connection, transaction, version, markRead ? ReadSource.Progress : null, Math.Clamp(progress, 0, 1), locator, at);
                return 1;
            },
            cancellationToken);

    public Task RenameAsync(SummaryNodeId node, string displayName, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) =>
            {
                RequireNode(connection, transaction, node);
                return connection.Execute(transaction, "UPDATE summary_node SET display_name = $name, name_source = 'manual', updated_at = $at WHERE id = $id;",
                    ("$id", node.ToString()), ("$name", displayName), ("$at", at.Ms()));
            },
            cancellationToken);

    public Task<IReadOnlyList<SummaryNodeId>> ApplyNamesAsync(IReadOnlyList<(NamingExpectation Expected, string DisplayName)> names, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        return database.WriteAsync<IReadOnlyList<SummaryNodeId>>(
            (connection, transaction) =>
            {
                var renamed = new List<SummaryNodeId>();
                foreach (var (expected, displayName) in names)
                {
                    // Late results check the node still is what the naming saw; manual names are never touched.
                    var changed = connection.Execute(transaction, """
                        UPDATE summary_node SET display_name = $name, name_source = 'auto', updated_at = $at
                        WHERE id = $id AND current_version_id = $v AND display_name = $old AND name_source <> 'manual' AND display_name <> $name;
                        """, ("$id", expected.Node.ToString()), ("$v", expected.Current.ToString()), ("$old", expected.DisplayName), ("$name", displayName), ("$at", at.Ms()));
                    if (changed == 1)
                    {
                        renamed.Add(expected.Node);
                    }
                }

                return renamed;
            },
            cancellationToken);
    }

    public Task UpdateBaseTitleAsync(SummaryNodeId node, SummaryVersionId current, string baseTitle, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction, """
                UPDATE summary_node
                SET base_title = $title,
                    display_name = CASE WHEN name_source = 'manual' THEN display_name ELSE $title END,
                    name_source = CASE WHEN name_source = 'manual' THEN 'manual' ELSE 'base' END,
                    updated_at = $at
                WHERE id = $id AND current_version_id = $v;
                """, ("$id", node.ToString()), ("$v", current.ToString()), ("$title", baseTitle), ("$at", at.Ms())),
            cancellationToken);

    public Task<SummaryTaskStatus?> LatestTaskAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        database.ReadAsync(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT id, state, error_kind, error_detail, created_at FROM generation_task
                    WHERE conversation_id = $conv AND kind = 'summary' ORDER BY created_at DESC, rowid DESC LIMIT 1;
                    """, ("$conv", conversation.ToString()));
                using var reader = command.ExecuteReader();
                return reader.Read()
                    ? new SummaryTaskStatus(
                        GenerationTaskId.Parse(reader.GetString(0)),
                        SqlNames.ParseTaskState(reader.GetString(1)),
                        reader.NullableString(2) is { } kind ? SqlNames.ParseErrorKind(kind) : null,
                        reader.NullableString(3),
                        reader.Time(4))
                    : null;
            },
            cancellationToken);

    /// <summary>A node with its current version's head only: no version body is read (architecture §11.2).</summary>
    private static SummaryEntry Entry(SqliteConnection connection, SummaryNode node)
    {
        var current = Head(connection, node.Current);
        var read = ReadStates(connection, null, [node.Current]).GetValueOrDefault(node.Current);
        var covered = CoveredBranches(connection, null, node.Current);
        var later = LaterInBranches(connection, null, node.Conversation, node.Current, covered);
        return new(node, current, SummaryRules.Markers(node, current.ToSeq, read, LastFinishedSeq(connection, null, node.Conversation), later), SqliteArchive.IsHidden(connection, null, node.Conversation))
        {
            CoveredBranches = [.. covered.Select(b => b.Conversation)],
        };
    }

    private static SummaryVersionHead Head(SqliteConnection connection, SummaryVersionId version)
    {
        using var command = connection.Command(null, "SELECT id, seq, title, short_title, to_seq, origin, created_at FROM summary_version WHERE id = $id;", ("$id", version.ToString()));
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidOperationException($"Summary version {version} is missing.");
        }

        return new(
            SummaryVersionId.Parse(reader.GetString(0)),
            reader.GetInt32(1),
            reader.GetString(2),
            reader.NullableString(3),
            reader.GetInt32(4),
            SqlNames.ParseOrigin(reader.GetString(5)),
            reader.Time(6));
    }

    private static SummaryDetail? Detail(SqliteConnection connection, SqliteTransaction? transaction, SummaryNodeId id)
    {
        if (Nodes(connection, transaction, "id = $id", ("$id", id.ToString())) is not [var node])
        {
            return null;
        }

        var versions = Versions(connection, transaction, id);
        SummaryEditDraft? draft = null;
        using (var command = connection.Command(transaction, "SELECT baseline_id, title, body, updated_at FROM summary_edit_draft WHERE node_id = $id;", ("$id", id.ToString())))
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                draft = new(id, SummaryVersionId.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.Time(3));
            }
        }

        var running = connection.Scalar<long>(transaction,
            "SELECT count(*) FROM generation_task WHERE conversation_id = $conv AND kind = 'summary' AND state IN ('queued', 'running');",
            ("$conv", node.Conversation.ToString())) > 0;
        // Each version with branches, not the current one alone: the page's note is about the version on screen (P9-4).
        return new(node, versions, ReadStates(connection, transaction, [.. versions.Select(v => v.Id)]), draft, LastFinishedSeq(connection, transaction, node.Conversation), running)
        {
            LaterInBranches = versions.Where(v => LaterInBranches(connection, transaction, node.Conversation, v.Id, v.Branches)).Select(v => v.Id).ToHashSet(),
        };
    }

    private static int? LastFinishedSeq(SqliteConnection connection, SqliteTransaction? transaction, ConversationId conversation) =>
        connection.Scalar<int?>(transaction, $"SELECT max(m.seq) FROM message m WHERE m.conversation_id = $conv AND {LaterContent("m")};", ("$conv", conversation.ToString()));

    /// <summary>The branches a version covers (requirements §10.10.6), each marked when it no longer exists.</summary>
    private static List<SummaryCoveredBranch> CoveredBranches(SqliteConnection connection, SqliteTransaction? transaction, SummaryVersionId version)
    {
        using var command = connection.Command(transaction, """
            SELECT b.conversation_id, b.to_seq, b.shortened, EXISTS (SELECT 1 FROM conversation c WHERE c.id = b.conversation_id)
            FROM summary_version_branch b WHERE b.version_id = $v ORDER BY b.conversation_id;
            """, ("$v", version.ToString()));
        using var reader = command.ExecuteReader();
        var list = new List<SummaryCoveredBranch>();
        while (reader.Read())
        {
            list.Add(new(ConversationId.Parse(reader.GetString(0)), reader.IsDBNull(1) ? null : reader.GetInt32(1), reader.GetBoolean(2)) { Deleted = !reader.GetBoolean(3) });
        }

        return list;
    }

    /// <summary>
    /// Whether the version, made with branches, has later content in them (requirements §10.10.6; <see cref="SummaryRules.LaterInBranches"/>):
    /// a covered branch's finished messages that stand after its range, or a visible branch under a covered conversation that the version
    /// does not cover. No query for a version of the conversation alone (<paramref name="covered"/> empty).
    /// </summary>
    private static bool LaterInBranches(
        SqliteConnection connection, SqliteTransaction? transaction, ConversationId conversation, SummaryVersionId version, IReadOnlyList<SummaryCoveredBranch> covered)
    {
        if (covered.Count == 0)
        {
            return false;
        }

        var lastFinished = new Dictionary<ConversationId, int>();
        using (var command = connection.Command(transaction, $"""
            SELECT b.conversation_id, (SELECT max(m.seq) FROM message m WHERE m.conversation_id = b.conversation_id AND {LaterContent("m")})
            FROM summary_version_branch b WHERE b.version_id = $v;
            """, ("$v", version.ToString())))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (!reader.IsDBNull(1))
                {
                    lastFinished[ConversationId.Parse(reader.GetString(0))] = reader.GetInt32(1);
                }
            }
        }

        var uncovered = (int)connection.Scalar<long>(transaction, $"""
            SELECT count(*) FROM branch_source s
            WHERE (s.parent_id = $conv OR s.parent_id IN (SELECT conversation_id FROM summary_version_branch WHERE version_id = $v))
              AND s.child_id NOT IN (SELECT conversation_id FROM summary_version_branch WHERE version_id = $v)
              AND NOT {SqliteArchive.HiddenCondition("s.child_id")};
            """, ("$conv", conversation.ToString()), ("$v", version.ToString()));
        return SummaryRules.LaterInBranches(covered, lastFinished, uncovered);
    }

    /// <summary>
    /// The conversation's first summary node was just made: when it was started from a recommendation whose basis summary
    /// is still in the workspace, the two are linked (origin recommended, note "来自推荐" or, in English, "Recommendation"; requirements §10.3.5). Either
    /// way the starting recommendation is applied now, so no later node of the conversation is linked again.
    /// </summary>
    private static SummaryLink? LinkToRecommendationBasis(SqliteConnection connection, SqliteTransaction transaction, WorkspaceId workspace, ConversationId conversation, SummaryNodeId node, DateTimeOffset at)
    {
        var basis = connection.Scalar<string>(transaction, """
            SELECT s.basis_node_id FROM starting_recommendation s
            JOIN summary_node n ON n.id = s.basis_node_id AND n.workspace_id = $ws
            WHERE s.conversation_id = $conv AND s.applied_at IS NULL;
            """, ("$conv", conversation.ToString()), ("$ws", workspace.ToString()));
        if (connection.Execute(transaction, "UPDATE starting_recommendation SET applied_at = $at WHERE conversation_id = $conv AND applied_at IS NULL;",
                ("$conv", conversation.ToString()), ("$at", at.Ms())) == 0 || basis is null)
        {
            return null;
        }

        var (a, b) = SummaryLinkPair.Normalize(node, SummaryNodeId.Parse(basis));
        return a == b || SqliteSummaryLinkStore.IsLinked(connection, transaction, workspace, a, b)
            ? null
            : SqliteSummaryLinkStore.Insert(connection, transaction, workspace, a, b, SummaryLinkNote.FromRecommendation, SummaryLinkOrigin.Recommended, at);
    }

    private static List<SummaryNode> Nodes(SqliteConnection connection, SqliteTransaction? transaction, string where, params (string, object?)[] parameters)
    {
        using var command = connection.Command(transaction, $"SELECT {NodeColumns} FROM summary_node WHERE {where};", parameters);
        using var reader = command.ExecuteReader();
        var list = new List<SummaryNode>();
        while (reader.Read())
        {
            list.Add(new(
                SummaryNodeId.Parse(reader.GetString(0)),
                WorkspaceId.Parse(reader.GetString(1)),
                ConversationId.Parse(reader.GetString(2)),
                SummaryVersionId.Parse(reader.GetString(3)),
                reader.NullableString(4) is { } pending ? SummaryVersionId.Parse(pending) : null,
                reader.GetString(5),
                reader.GetString(6),
                SqlNames.ParseNameSource(reader.GetString(7)),
                reader.Time(8),
                reader.Time(9)));
        }

        return list;
    }

    private static List<SummaryVersion> Versions(SqliteConnection connection, SqliteTransaction? transaction, SummaryNodeId node)
    {
        // The task's recorded input says whether context summaries stood in for part of the conversation (health check P5-1).
        using var command = connection.Command(
            transaction,
            $"""
            SELECT {string.Join(", ", VersionColumns.Split(", ").Select(c => "v." + c))}, coalesce(t.input_summary_ids, '[]') <> '[]'
            FROM summary_version v LEFT JOIN generation_task t ON t.id = v.task_id
            WHERE v.node_id = $id ORDER BY v.seq;
            """,
            ("$id", node.ToString()));
        using var reader = command.ExecuteReader();
        var list = new List<SummaryVersion>();
        while (reader.Read())
        {
            list.Add(new(
                SummaryVersionId.Parse(reader.GetString(0)),
                SummaryNodeId.Parse(reader.GetString(1)),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetInt32(5),
                SqlNames.ParseOrigin(reader.GetString(6)),
                reader.NullableString(7) is { } baseline ? SummaryVersionId.Parse(baseline) : null,
                reader.NullableString(8) is { } task ? GenerationTaskId.Parse(task) : null,
                reader.NullableString(9),
                reader.Time(10),
                reader.NullableString(11))
            {
                MadeFromContextSummaries = reader.GetBoolean(12),
            });
        }

        reader.Close();
        return [.. list.Select(v => v with { Branches = CoveredBranches(connection, transaction, v.Id) })];
    }

    private static Dictionary<SummaryVersionId, SummaryReadState> ReadStates(SqliteConnection connection, SqliteTransaction? transaction, IReadOnlyList<SummaryVersionId> versions)
    {
        var states = new Dictionary<SummaryVersionId, SummaryReadState>();
        foreach (var version in versions)
        {
            using var command = connection.Command(transaction, "SELECT read_source, max_progress, locator FROM summary_read_state WHERE version_id = $id;", ("$id", version.ToString()));
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                states[version] = new(version, reader.NullableString(0) is { } source ? SqlNames.ParseReadSource(source) : null, reader.GetDouble(1), reader.NullableString(2));
            }
        }

        return states;
    }

    private static SummaryNode RequireNode(SqliteConnection connection, SqliteTransaction transaction, SummaryNodeId node) =>
        Nodes(connection, transaction, "id = $id", ("$id", node.ToString())) is [var found] ? found : throw new SummaryRefusedException(SummaryRefusal.Changed);

    private static void ThrowIfDraft(SqliteConnection connection, SqliteTransaction transaction, SummaryNodeId node)
    {
        if (connection.Scalar<long>(transaction, "SELECT count(*) FROM summary_edit_draft WHERE node_id = $id;", ("$id", node.ToString())) > 0)
        {
            throw new SummaryRefusedException(SummaryRefusal.HasDraft);
        }
    }

    private static bool VersionBelongs(SqliteConnection connection, SqliteTransaction transaction, SummaryNodeId node, SummaryVersionId version) =>
        connection.Scalar<long>(transaction, "SELECT count(*) FROM summary_version WHERE id = $v AND node_id = $n;", ("$v", version.ToString()), ("$n", node.ToString())) == 1;

    private static int NextSeq(SqliteConnection connection, SqliteTransaction transaction, SummaryNodeId node) =>
        (int)(connection.Scalar<long?>(transaction, "SELECT max(seq) FROM summary_version WHERE node_id = $id;", ("$id", node.ToString())) ?? 0) + 1;

    /// <summary>
    /// A summary version a shared file brought (docs/design/sharing-import.md §2): the current one of a conversation without a
    /// summary, otherwise one more saved version, and the current one stays. Nothing marks it as read.
    /// </summary>
    internal static void AddReceived(SqliteConnection connection, SqliteTransaction transaction, WorkspaceId workspace, ConversationId conversation, ExchangeSummary summary)
    {
        var existing = connection.Scalar<string>(transaction, "SELECT id FROM summary_node WHERE conversation_id = $conv;", ("$conv", conversation.ToString()));
        var node = existing is null ? SummaryNodeId.New() : SummaryNodeId.Parse(existing);
        var seq = NextSeq(connection, transaction, node);
        if (existing is null)
        {
            connection.Execute(transaction, $"""
                INSERT INTO summary_node ({NodeColumns})
                VALUES ($id, $ws, $conv, $v, NULL, $title, $title, 'base', $at, $at);
                """, ("$id", node.ToString()), ("$ws", workspace.ToString()), ("$conv", conversation.ToString()), ("$v", summary.Id.ToString()), ("$title", summary.Title), ("$at", summary.At.Ms()));
        }

        InsertVersion(connection, transaction, new(summary.Id, node, seq, summary.Title, summary.Body, summary.ToSeq, SummaryOrigin.Generated, null, null, null, summary.At));
    }

    private static void InsertVersion(SqliteConnection connection, SqliteTransaction transaction, SummaryVersion v)
    {
        connection.Execute(transaction, $"""
            INSERT INTO summary_version ({VersionColumns}) VALUES ($id, $node, $seq, $title, $body, $to, $origin, $baseline, $task, $model, $at, $short);
            """,
            ("$id", v.Id.ToString()),
            ("$node", v.Node.ToString()),
            ("$seq", v.Seq),
            ("$title", v.Title),
            ("$body", v.Body),
            ("$to", v.ToSeq),
            ("$origin", SqlNames.Of(v.Origin)),
            ("$baseline", v.Baseline?.ToString()),
            ("$task", v.Task?.ToString()),
            ("$model", v.Model),
            ("$at", v.CreatedAt.Ms()),
            ("$short", v.ShortTitle));
        foreach (var branch in v.Branches)
        {
            connection.Execute(transaction, "INSERT INTO summary_version_branch (version_id, conversation_id, to_seq, shortened) VALUES ($v, $conv, $to, $short);",
                ("$v", v.Id.ToString()), ("$conv", branch.Conversation.ToString()), ("$to", branch.ToSeq), ("$short", branch.Shortened ? 1 : 0));
        }
    }

    /// <summary>Removes a version's text and its read state; nothing keeps a hidden copy (§8.2).</summary>
    private static int DeleteVersion(SqliteConnection connection, SqliteTransaction transaction, SummaryVersionId version) =>
        connection.Execute(transaction, "DELETE FROM summary_version WHERE id = $id;", ("$id", version.ToString()));

    private static void UpsertRead(SqliteConnection connection, SqliteTransaction transaction, SummaryVersionId version, ReadSource? markRead, double? progress, string? locator, DateTimeOffset at) =>
        connection.Execute(transaction, """
            INSERT INTO summary_read_state (version_id, read_source, max_progress, locator, updated_at) VALUES ($id, $source, coalesce($progress, 0), $locator, $at)
            ON CONFLICT (version_id) DO UPDATE SET
                read_source = coalesce(read_source, excluded.read_source),
                max_progress = max(max_progress, excluded.max_progress),
                locator = coalesce(excluded.locator, locator),
                updated_at = excluded.updated_at;
            """,
            ("$id", version.ToString()),
            ("$source", markRead is { } s ? SqlNames.Of(s) : null),
            ("$progress", progress),
            ("$locator", locator),
            ("$at", at.Ms()));
}
