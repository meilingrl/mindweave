using System.Globalization;
using Microsoft.Data.Sqlite;
using Mindweave.Application;
using Mindweave.Application.Storage;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>A workspace with something of every kind in it, for the workspace delete tests.</summary>
internal static class WorkspaceSeed
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The harness's workspace filled once (<see cref="FillAsync"/>), copied for each test; the seed is its root.</summary>
    public static SeededFolder<ConversationId> Filled { get; } = new("one workspace filled", (h, _) => FillAsync(h, h.Workspace));

    /// <summary>
    /// A second workspace 摄影史 added and filled, then the harness's own filled, in that order: the last page and the last
    /// workspace are the harness's own, which the delete tests take away.
    /// </summary>
    public static SeededFolder<TwoFilled> TwoWorkspaces { get; } = new("two workspaces filled", async (h, _) =>
    {
        var other = await AddWorkspaceAsync(h, "摄影史");
        await FillAsync(h, other);
        return new TwoFilled(h.Workspace, other, await FillAsync(h, h.Workspace));
    });

    /// <summary>What <see cref="TwoWorkspaces"/> made: the harness's workspace, the other one, and the root filled in its own.</summary>
    public sealed record TwoFilled(WorkspaceId Own, WorkspaceId Other, ConversationId Root);

    public static async Task<WorkspaceId> AddWorkspaceAsync(ChatHarness h, string name)
    {
        var workspace = new Workspace(WorkspaceId.New(), WorkspaceName.FromStored(name), DateTimeOffset.UtcNow);
        await h.Workspaces.AddAsync(workspace, Ct);
        return workspace.Id;
    }

    /// <summary>
    /// A root with an answer and a context summary; a branch with a failed answer, a retry and a regeneration, a draft
    /// and a reading position; an archived grandchild; summaries of the root (with a candidate, a read state and an edit
    /// draft) and of the branch, with saved node positions; and the last page pointing into the workspace. Returns the root.
    /// </summary>
    public static async Task<ConversationId> FillAsync(ChatHarness h, WorkspaceId workspace)
    {
        var sent = await h.Conversations.StartAsync(workspace, "火车是怎么发明的？", Ct);
        var root = sent.Conversation;
        var rootAnswer = await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.SettleAsync(root);
        await h.Summaries.AddAsync(new ContextSummary(Guid.NewGuid(), new SummaryKey(root, 0, 1, "hash", 1), "fake-model", "早期铁路的背景", DateTimeOffset.UtcNow), Ct);

        var child = await h.BranchAsync(root, rootAnswer);
        h.Client.Fail(GenerationErrorKind.ServerError);
        var failed = await h.AskAsync(child, "子问");
        var retried = await h.RetryAsync(child, failed.Id);
        var regenerated = await h.RetryAsync(child, retried.Id);
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0);
        h.Reading.SetDraft(child, ViewerSlotKey.Primary, "没发出去的草稿");
        h.Reading.SetPosition(child, ViewerSlotKey.Primary, new ReadingPosition(regenerated.Id, 0, null, 1));
        await h.Reading.FlushAsync();

        var grandchild = await h.BranchAsync(child, regenerated);
        await h.SettleAsync(child);
        Assert.True((await h.Conversations.ArchiveAsync(grandchild, Ct)).Archived);

        var rootNode = await h.SummarizeAsync(root);
        var current = (await h.SummaryService.GetAsync(rootNode, Ct))!.Node.Current;
        await h.SummaryService.SetReadAsync(rootNode, current, read: true, Ct);
        await h.SummarizeAsync(root);
        await h.SummaryNodes.SaveDraftAsync(new SummaryEditDraft(rootNode, current, "改过的标题", "改过的正文", DateTimeOffset.UtcNow), Ct);
        var childNode = await h.SummarizeAsync(child);
        await h.SummaryNetwork.SaveExplorationPlacesAsync(workspace, new Dictionary<ConversationId, ExplorationPlace> { [root] = new(10, 20, 0, 3) }, Ct);
        await h.SettleAsync(root);
        await h.SettleAsync(child);

        await new SqliteLocationStore(h.Database, new SystemClock()).SetLastAsync(new PageLocation(workspace, "explore", PageLocation.ConversationKey(child)), Ct);
        return root;
    }

    /// <summary>Every identity of the workspace: itself and every row id that belongs to it.</summary>
    public static Task<HashSet<string>> IdsOfAsync(SqliteDatabase database, WorkspaceId workspace) =>
        database.ReadAsync(
            c =>
            {
                var ids = new HashSet<string>(StringComparer.Ordinal) { workspace.ToString() };
                const string Conversations = "(SELECT id FROM conversation WHERE workspace_id = $ws)";
                foreach (var sql in new[]
                {
                    "SELECT id FROM conversation WHERE workspace_id = $ws;",
                    $"SELECT id FROM message WHERE conversation_id IN {Conversations};",
                    $"SELECT id FROM generation_task WHERE conversation_id IN {Conversations};",
                    $"SELECT id FROM ai_request WHERE task_id IN (SELECT id FROM generation_task WHERE conversation_id IN {Conversations});",
                    $"SELECT id FROM context_summary WHERE conversation_id IN {Conversations};",
                    "SELECT id FROM summary_node WHERE workspace_id = $ws;",
                    "SELECT id FROM summary_version WHERE node_id IN (SELECT id FROM summary_node WHERE workspace_id = $ws);",
                })
                {
                    using var command = c.Command(null, sql, ("$ws", workspace.ToString()));
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        ids.Add(reader.GetString(0));
                    }
                }

                return ids;
            },
            CancellationToken.None);

    /// <summary>Every "table.column" of text in the whole schema that still contains one of <paramref name="ids"/> anywhere in it.</summary>
    public static Task<List<string>> ReferencesAsync(SqliteDatabase database, HashSet<string> ids) =>
        database.ReadAsync(
            c =>
            {
                var hits = new List<string>();
                foreach (var table in Tables(c))
                {
                    var columns = new List<string>();
                    using (var info = c.Command(null, $"SELECT name FROM pragma_table_info('{table}') WHERE type = 'TEXT';"))
                    using (var reader = info.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            columns.Add(reader.GetString(0));
                        }
                    }

                    foreach (var column in columns)
                    {
                        foreach (var id in ids)
                        {
                            if (c.Scalar<long>(null, $"SELECT count(*) FROM \"{table}\" WHERE instr(\"{column}\", $v) > 0;", ("$v", id)) > 0)
                            {
                                hits.Add($"{table}.{column} ({id})");
                            }
                        }
                    }
                }

                return hits;
            },
            CancellationToken.None);

    /// <summary>Every row of every table, rendered as text and sorted.</summary>
    public static Task<IReadOnlyDictionary<string, string[]>> SnapshotAsync(SqliteDatabase database) =>
        database.ReadAsync<IReadOnlyDictionary<string, string[]>>(
            c =>
            {
                var snapshot = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
                foreach (var table in Tables(c))
                {
                    using var command = c.Command(null, $"SELECT * FROM \"{table}\";");
                    using var reader = command.ExecuteReader();
                    var rows = new List<string>();
                    while (reader.Read())
                    {
                        var values = new string[reader.FieldCount];
                        for (var i = 0; i < values.Length; i++)
                        {
                            values[i] = reader.GetValue(i) switch
                            {
                                DBNull => "∅",
                                byte[] bytes => Convert.ToHexString(bytes),
                                var value => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
                            };
                        }

                        rows.Add(string.Join('|', values));
                    }

                    snapshot[table] = [.. rows.Order(StringComparer.Ordinal)];
                }

                return snapshot;
            },
            CancellationToken.None);

    private static List<string> Tables(SqliteConnection c)
    {
        var tables = new List<string>();
        using var command = c.Command(null, "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;");
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }
}
