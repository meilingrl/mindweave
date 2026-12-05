using Mindweave.Application.Recaps;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Recaps;

/// <summary>
/// What the user did with a conversation, as the recap check reads it from what is stored (requirements §10.10.1, D-060), and
/// the reason a recap keeps (migration v27). Seeded by hand, so message times are exact.
/// </summary>
public sealed class RecapActionsTests : IDisposable
{
    private const long Hour = 3_600_000;

    private static readonly WorkspaceId Space = WorkspaceId.New();
    private static readonly ConversationId Root = ConversationId.New();
    private static readonly ConversationId ArchivedBranch = ConversationId.New();
    private static readonly ConversationId Branch = ConversationId.New();
    private static readonly ConversationId Elsewhere = ConversationId.New();
    private static readonly MessageId RootAnswer = MessageId.New();

    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task A_summary_branches_archived_ones_too_questions_asked_after_a_break_and_quotes_elsewhere_are_counted()
    {
        await using var database = await SeededAsync();

        var actions = await new SqliteRecapStore(database).ActionsAsync(Space, RecapSchedule.ComeBackGap, Ct);

        // The root: summarized, two branches (one archived), one question 13 hours after the answer before it (the one an
        // hour later does not count), and one question in its branch quoting it; its own quote of itself does not count.
        Assert.Equal(new RecapReason(Summarized: true, Branches: 2, CameBack: 1, Quoted: 1), actions[Root]);
        Assert.Equal(2 + 2 + 1 + 1, actions[Root].Count);

        // Nothing was done with the branches; a conversation of another workspace is not read.
        Assert.False(actions.ContainsKey(Branch));
        Assert.False(actions.ContainsKey(ArchivedBranch));
        Assert.False(actions.ContainsKey(Elsewhere));

        // A shorter gap counts the hour too.
        Assert.Equal(2, (await new SqliteRecapStore(database).ActionsAsync(Space, TimeSpan.FromMinutes(30), Ct))[Root].CameBack);
    }

    [Fact]
    public async Task A_recap_keeps_why_it_was_written_and_one_from_before_has_no_reason()
    {
        await using var database = await SeededAsync();
        var store = new SqliteRecapStore(database);
        var chosen = new RecapReason(Summarized: true, Branches: 2, CameBack: 1, Quoted: 0);

        Assert.True(await store.SaveAsync(Root, new RecapDraft(["要点"], []), chosen, 9, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
        Assert.Equal(chosen, (await store.GetAsync(Root, Ct))!.Reason);

        Assert.True(await store.SaveAsync(Root, new RecapDraft(["要点二"], []), RecapReason.AskedFor, 9, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));
        Assert.Equal(RecapReason.AskedFor, (await store.GetAsync(Root, Ct))!.Reason);

        using (var raw = _dir.Raw())
        {
            SqliteConnections.Execute(raw, "UPDATE recap SET reason = NULL;");
        }

        Assert.Null((await store.GetAsync(Root, Ct))!.Reason);
    }

    private async Task<SqliteDatabase> SeededAsync()
    {
        var database = _dir.Database();
        Assert.True((await database.OpenAsync(Ct)).IsReady);
        var other = WorkspaceId.New();
        using var raw = _dir.Raw();
        string M(int seq, ConversationId c, string role, long created, long? completed = null, MessageId? id = null) =>
            $"INSERT INTO message (id, conversation_id, seq, role, state, created_at, completed_at) VALUES ('{id ?? MessageId.New()}', '{c}', {seq}, '{role}', 'complete', {created}, {completed?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL"});";
        var quoting = MessageId.New();
        var selfQuoting = MessageId.New();
        var passage = "{\"number\":1,\"note\":null,\"passage\":{\"message\":\"" + RootAnswer + "\",\"block\":0,\"anchor\":\"{}\",\"format_version\":1,\"render_profile\":\"p\"}}";
        const string FromOutside = "{\"number\":2,\"note\":null,\"passage\":null,\"from\":{\"application\":\"Safari\",\"window\":null}}";
        SqliteConnections.Execute(raw, $"""
            PRAGMA foreign_keys = OFF;
            INSERT INTO workspace VALUES ('{Space}', 'Rails', 1);
            INSERT INTO workspace VALUES ('{other}', 'Cameras', 1);
            INSERT INTO conversation (id, workspace_id, title, title_source, created_at, updated_at) VALUES
                ('{Root}', '{Space}', 'Gauge', 'manual', 1, 1), ('{ArchivedBranch}', '{Space}', NULL, 'none', 1, 1),
                ('{Branch}', '{Space}', NULL, 'none', 1, 1), ('{Elsewhere}', '{other}', NULL, 'none', 1, 1);
            {M(0, Root, "user", 0)}
            {M(1, Root, "assistant", 1 * Hour, 2 * Hour, RootAnswer)}
            {M(2, Root, "user", 15 * Hour)}
            {M(3, Root, "assistant", 15 * Hour, 16 * Hour)}
            {M(4, Root, "user", 17 * Hour, id: selfQuoting)}
            {M(5, Root, "assistant", 17 * Hour, 18 * Hour)}
            {M(0, Branch, "user", 20 * Hour, id: quoting)}
            {M(0, Elsewhere, "user", 0)}
            {M(1, Elsewhere, "user", 100 * Hour)}
            INSERT INTO message_block (message_id, ordinal, kind, text, data) VALUES
                ('{quoting}', 0, 'quote', 'a gauge', '{passage}'),
                ('{selfQuoting}', 0, 'quote', 'a gauge', '{passage}'),
                ('{quoting}', 1, 'quote', 'from a browser', '{FromOutside}');
            INSERT INTO branch_source (child_id, parent_id, created_at) VALUES ('{ArchivedBranch}', '{Root}', 3), ('{Branch}', '{Root}', 4);
            INSERT INTO conversation_archive VALUES ('{ArchivedBranch}', 5);
            INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, base_title, display_name, name_source, created_at, updated_at)
                VALUES ('{Guid.NewGuid()}', '{Space}', '{Root}', 'v', 'Gauge', 'Gauge', 'base', 6, 6);
            PRAGMA foreign_keys = ON;
            """);
        return database;
    }
}
