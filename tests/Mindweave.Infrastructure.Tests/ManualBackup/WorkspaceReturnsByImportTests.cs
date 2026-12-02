using Mindweave.Application.Export;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.ManualBackup;

/// <summary>
/// A workspace deleted and brought back, under its own identity, by importing its manual backup in the same run (health
/// check C4-2): what is kept per workspace starts empty for it, and works again as for any workspace. Nothing chosen for it
/// while it was gone shows once it is back.
/// </summary>
public sealed class WorkspaceReturnsByImportTests : IDisposable
{
    private static readonly TimeSpan NameWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan NodeDelay = new RecommendationOptions().Delay;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-workspace-returns", Guid.NewGuid().ToString("N"));

    public WorkspaceReturnsByImportTests() => Directory.CreateDirectory(_dir);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task A_workspace_back_by_import_keeps_prepared_names_and_prepares_nodes_after_a_new_title()
    {
        await using var h = await ChatHarness.StartAsync();
        var workspace = h.Workspace;
        var first = await TitledAsync(h, "蒸汽机是怎么工作的？");
        await TitledAsync(h, "铁轨为什么是工字形的？");
        await TitledAsync(h, "第一条铁路在哪里？");
        await ManualBackupImportFlowTests.SummarizeAsync(h, first, "Title: 蒸汽机\n\n锅炉、活塞与连杆");
        var package = await SaveAsync(h);

        Assert.Equal(WorkspaceDeleteStatus.Deleted, (await h.WorkspaceDeletion.DeleteAsync(workspace, Ct)).Status);
        var imported = await ManualBackupImportFlowTests.Importer(h).ImportAsync(await ManualBackupImportFlowTests.ReadAsync(h, package), Ct);
        Assert.Equal(ManualBackupImportStatus.Imported, imported.Status);
        Assert.Null(await h.NameCache.GetAsync(workspace, null, Ct));

        // A new title: four titled conversations and no names kept, so names are prepared, and kept.
        var sentBefore = h.NamePreparer.Sent;
        await TitledAsync(h, "蒸汽机车跑多快？", workspace);
        h.PreparationTime.Advance(NameWait);
        await h.NamePreparer.SettledAsync();
        Assert.Equal(sentBefore + 1, h.NamePreparer.Sent);
        var kept = await h.NameCache.GetAsync(workspace, null, Ct);
        Assert.NotNull(kept);
        Assert.Equal(4, kept.TitledConversations);

        // Kept, they are not asked for again at the next title.
        await TitledAsync(h, "火车为什么要鸣笛？", workspace);
        h.PreparationTime.Advance(NameWait);
        await h.NamePreparer.SettledAsync();
        Assert.Equal(sentBefore + 1, h.NamePreparer.Sent);

        // Its network prepares its node by itself, as for any workspace with a summary.
        h.Recommendations.SummaryNetworkOpened(workspace);
        h.PreparationTime.Advance(NodeDelay);
        await h.Recommendations.SettledAsync();
        Assert.Single((await h.Recommendations.GetNodesAsync(workspace, Ct)).Items);
    }

    [Fact]
    public async Task What_is_chosen_while_a_workspace_is_gone_does_not_show_once_it_is_back_and_what_is_chosen_then_holds()
    {
        await using var h = await ChatHarness.StartAsync();
        var workspace = h.Workspace;
        var first = await TitledAsync(h, "蒸汽机是怎么工作的？");
        await ManualBackupImportFlowTests.SummarizeAsync(h, first, "Title: 蒸汽机\n\n锅炉、活塞与连杆");
        var package = await SaveAsync(h);
        Assert.Equal(WorkspaceDeleteStatus.Deleted, (await h.WorkspaceDeletion.DeleteAsync(workspace, Ct)).Status);

        // Late choices for the workspace that is gone: a click that lands after the delete, a draft typed into its page.
        await h.Recommendations.SetNodesHiddenAsync(workspace, true, Ct);
        await h.Links.SetHiddenAsync(workspace, true, Ct);
        h.Reading.SetNewDraft(workspace, "删除之后才写下的问题");
        Assert.True(await h.Reading.FlushAsync());
        Assert.Equal(0, await h.Database.ReadAsync(c => c.Scalar<long>(null, $"SELECT count(*) FROM app_state WHERE key LIKE '%{workspace}%';"), Ct));

        var imported = await ManualBackupImportFlowTests.Importer(h).ImportAsync(await ManualBackupImportFlowTests.ReadAsync(h, package), Ct);
        Assert.Equal(ManualBackupImportStatus.Imported, imported.Status);

        Assert.False((await h.Recommendations.GetNodesAsync(workspace, Ct)).Hidden);
        Assert.False(await h.Links.AreHiddenAsync(workspace, Ct));
        Assert.Equal(string.Empty, await h.Reading.GetNewDraftAsync(workspace, Ct));

        // Back, it works as any workspace: 隐藏推荐, 隐藏关联 and the first question are shown and remembered.
        await h.Recommendations.SetNodesHiddenAsync(workspace, true, Ct);
        await h.Links.SetHiddenAsync(workspace, true, Ct);
        h.Reading.SetNewDraft(workspace, "回来以后写下的问题");
        Assert.True(await h.Reading.FlushAsync());
        Assert.True((await h.Recommendations.GetNodesAsync(workspace, Ct)).Hidden);
        Assert.True(await h.Links.AreHiddenAsync(workspace, Ct));
        Assert.Equal("1", await h.Preferences.GetAsync(RecommendationService.NodesHiddenKeyPrefix + workspace, Ct));
        Assert.Equal("1", await h.Preferences.GetAsync(Application.SummaryLinks.SummaryLinkService.HiddenKeyPrefix + workspace, Ct));
        Assert.Equal("回来以后写下的问题", await h.Preferences.GetAsync("draft.new-exploration:" + workspace, Ct));
    }

    private async Task<string> SaveAsync(ChatHarness h)
    {
        var path = Path.Combine(_dir, "before-delete.mwbackup");
        var all = (await h.Workspaces.ListAsync(Ct)).Select(w => w.Id).ToList();
        await ManualBackupFlowTests.Backups(h).SaveAsync(all, new ExportDestination("backup", path, null), null, Ct);
        return path;
    }

    /// <summary>
    /// A new conversation with its automatic title task ended, and the background done looking at it. (The import brings task
    /// rows back without their request records, so the harness's count of traced tasks cannot be waited on here.)
    /// </summary>
    private static async Task<ConversationId> TitledAsync(ChatHarness h, string question, Core.Workspaces.WorkspaceId? workspace = null)
    {
        var sent = await h.Conversations.StartAsync(workspace ?? h.Workspace, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);
        await h.NamePreparer.SettledAsync();
        return sent.Conversation;
    }
}
