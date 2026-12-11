using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Desktop.Tests;

/// <summary>Steps of the manual backup tests: two workspaces to back up, saving a backup, and asking in a conversation.</summary>
internal static class ManualBackupScenario
{
    /// <summary>Two workspaces with an answered question each.</summary>
    public static async Task<(Workspace First, Workspace Second)> SeedAsync(DesktopHarness app, string firstName = "Trains", string secondName = "Cooking")
    {
        var first = await app.StartWithWorkspaceAsync(firstName);
        await app.ConfigureModelAsync();
        var second = await app.Services.GetRequiredService<IWorkspaces>().CreateAsync(WorkspaceName.FromStored(secondName), CancellationToken.None);
        await StartAsync(app, first.Id, "A question in the first workspace?");
        await StartAsync(app, second.Id, "A question in the second workspace?");
        return (first, second);
    }

    /// <summary>A new conversation in <paramref name="workspace"/>, once its answer is finished.</summary>
    public static async Task<ConversationId> StartAsync(DesktopHarness app, WorkspaceId workspace, string question)
    {
        var sent = await app.Services.GetRequiredService<IConversations>().StartAsync(workspace, question, CancellationToken.None);
        Assert.True(sent.Accepted);
        var store = app.Services.GetRequiredService<Application.Storage.IConversationStore>();
        for (var tries = 0; !(await store.GetMessagesAsync(sent.Conversation, CancellationToken.None)).Any(m => m.Id == sent.Answer && m.IsFinished); tries++)
        {
            Assert.True(tries < 500, "The answer did not finish.");
            await Task.Delay(10, CancellationToken.None);
        }

        return sent.Conversation;
    }

    public static async Task SaveAsync(DesktopHarness app, string path)
    {
        app.ShellPage.BackUpCommand.Execute(null);
        var backup = app.Root.ManualBackup;
        await backup.Loading;
        app.Shell.NextBackup = _ => new ExportDestination(Path.GetFileName(path), path, null);
        await backup.SaveCommand.ExecuteAsync(null);
        Assert.Equal(UiText.ManualBackupSaved(Path.GetFileName(path)), backup.Notice);
        backup.CloseCommand.Execute(null);
    }

    public static async Task AskAsync(DesktopHarness app, ConversationId conversation, string question)
    {
        var sent = await app.Services.GetRequiredService<IConversations>().AskAsync(conversation, question, CancellationToken.None);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var store = app.Services.GetRequiredService<Application.Storage.IConversationStore>();
        for (var tries = 0; !(await store.GetMessagesAsync(conversation, CancellationToken.None)).Any(m => m.Id == sent.Answer && m.IsFinished); tries++)
        {
            Assert.True(tries < 500, "The answer did not finish.");
            await Task.Delay(10, CancellationToken.None);
        }
    }
}
