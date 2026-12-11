using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Startup;
using Mindweave.Core.Workspaces;
using ConversationId = Mindweave.Core.Conversations.ConversationId;

namespace Mindweave.Desktop.Tests;

/// <summary>A workspace with a backup made before one of its conversations was deleted, for the backup, restore and erase tests.</summary>
internal static class BackupScenario
{
    public sealed record Seed(WorkspaceId Workspace, ConversationId Kept, ConversationId Deleted, ConversationId Later, BackupInfo Backup);

    /// <summary>
    /// Workspace "火车" with two conversations; a backup made before one of them is deleted (as a cascade delete makes);
    /// then the delete, and a third conversation started after it.
    /// </summary>
    public static async Task<Seed> SeedAsync(DesktopHarness app)
    {
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var kept = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "火车是怎么发明的？");
        var deleted = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "铁轨用什么做？");
        var path = await app.Services.GetRequiredService<IDatabaseBackup>().BackupAsync(BackupReason.BeforeConversationDelete, CancellationToken.None);
        var deletion = app.Services.GetRequiredService<IConversationDeletion>();
        Assert.True((await deletion.DeleteAsync(await deletion.InspectAsync([deleted], CancellationToken.None), CancellationToken.None)).IsDeleted);
        var later = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "高铁为什么快？");
        var backup = Assert.Single(app.Services.GetRequiredService<IBackupFiles>().ListBackups(), b => b.Path == path);
        return new Seed(workspace, kept, deleted, later, backup);
    }
}
