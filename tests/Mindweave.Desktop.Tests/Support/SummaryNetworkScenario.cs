using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A seeded workspace for the knowledge-network UI tests: summarized conversations made through the services, and the
/// network page opened in a shown window.
/// </summary>
internal static class SummaryNetworkScenario
{
    /// <summary>Root "火车" summarized; a branch without a summary; its branch summarized; a sibling summarized.</summary>
    internal static async Task SeedAsync(DesktopHarness app, bool secondExploration = false)
    {
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var summaries = app.Services.GetRequiredService<SummaryService>();

        // The second exploration's summary comes first, so pairs with it keep it first (a pair is stored older end first).
        if (secondExploration)
        {
            var steam = await AskAsync(app, conversations, null, workspace, "蒸汽机是怎么工作的？");
            app.Client.Knowledge.Replies.Enqueue("标题：蒸汽机的详细说明\n短名：蒸汽机\n\n正文");
            var first = await summaries.SummarizeAsync(steam, CancellationToken.None);
            Assert.True(first.Accepted, first.Rejection?.ToString());
            await UiWait.UntilAsync(() => summaries.LatestTaskAsync(steam, CancellationToken.None).Result is { State: GenerationTaskState.Completed });
        }

        var root = await AskAsync(app, conversations, null, workspace, "火车是怎么发明的？");
        var middle = await BranchAsync(app, conversations, root, "谁造了第一台？");
        var leaf = await BranchAsync(app, conversations, middle, "它跑多快？");
        var sibling = await BranchAsync(app, conversations, root, "铁轨用什么做？");
        foreach (var (conversation, title) in new[] { (root, "火车起源"), (leaf, "火箭号速度"), (sibling, "铁轨") })
        {
            app.Client.Knowledge.Replies.Enqueue($"标题：{title}的详细说明\n短名：{title}\n\n正文");
            var outcome = await summaries.SummarizeAsync(conversation, CancellationToken.None);
            Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
            await UiWait.UntilAsync(() => summaries.LatestTaskAsync(conversation, CancellationToken.None).Result is { State: GenerationTaskState.Completed });
        }
    }

    /// <summary>Two roots on the same day: the first with a branch and a summary, the second with neither.</summary>
    internal static async Task<(ConversationId Summarized, ConversationId Branch, ConversationId Plain)> SeedTwoRootsAsync(DesktopHarness app)
    {
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var root = await AskAsync(app, conversations, null, workspace, "火车是怎么发明的？");
        var branch = await BranchAsync(app, conversations, root, "谁造了第一台？");
        var plain = await AskAsync(app, conversations, null, workspace, "摄影怎么入门？");
        var summaries = app.Services.GetRequiredService<SummaryService>();
        app.Client.Knowledge.Replies.Enqueue("标题：火车起源的详细说明\n短名：火车起源\n\n正文");
        var outcome = await summaries.SummarizeAsync(root, CancellationToken.None);
        Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
        await UiWait.UntilAsync(() => summaries.LatestTaskAsync(root, CancellationToken.None).Result is { State: GenerationTaskState.Completed });

        // Every answer seen: the hints they popped up go, so none covers the details panel in the screenshots.
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        await UiWait.UntilAsync(() => new[] { root, branch, plain }.All(marks.IsUnread));
        foreach (var id in new[] { root, branch, plain })
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
        return (root, branch, plain);
    }

    /// <summary>
    /// <see cref="SeedAsync"/> with every answer seen: the hints its answers popped up are gone, so none covers the details
    /// panel a test clicks in, and none shortens a Settings page under its pointer (in Settings the page ends above them).
    /// They come up a moment after the answers, so a click may or may not race them otherwise.
    /// </summary>
    /// <param name="secondExploration">
    /// Also a second exploration: one summarized conversation, "蒸汽机", of its own. Link suggestions pair summaries across
    /// explorations or in separate branches, never on one line of descent (design session-network §8), so tests that need
    /// several suggestible pairs ask for it.
    /// </param>
    internal static async Task SeedSeenAsync(DesktopHarness app, bool secondExploration = false)
    {
        await SeedAsync(app, secondExploration);
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        var all = (await app.Services.GetRequiredService<ConversationService>().ListAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None))
            .Select(c => c.Conversation.Id).ToList();
        await UiWait.UntilAsync(() => all.All(marks.IsUnread));
        foreach (var id in all)
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
    }

    /// <summary>
    /// Marks an answered conversation seen once it shows as unread, and waits until no hint is up: as
    /// <see cref="SeedSeenAsync"/> does for a seed, for an answer a test adds before clicking in Settings.
    /// </summary>
    internal static async Task SeeAsync(DesktopHarness app, ConversationId conversation)
    {
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        await UiWait.UntilAsync(() => marks.IsUnread(conversation));
        marks.MarkSeen(conversation);
        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
    }

    internal static async Task<ConversationId> AskAsync(DesktopHarness app, ConversationService conversations, ConversationId? existing, WorkspaceId workspace, string question)
    {
        var sent = existing is { } id ? await conversations.AskAsync(id, question, CancellationToken.None) : await conversations.StartAsync(workspace, question, CancellationToken.None);
        await UiWait.UntilAsync(() => conversations.LoadAsync(sent.Conversation, CancellationToken.None).Result!.Messages.All(m => m.IsFinished));
        _ = app;
        return sent.Conversation;
    }

    internal static async Task<ConversationId> BranchAsync(DesktopHarness app, ConversationService conversations, ConversationId parent, string question)
    {
        var source = (await conversations.LoadAsync(parent, CancellationToken.None))!.Messages.Last(m => m.Role == MessageRole.Assistant);
        var branch = await conversations.CreateBranchAsync(parent, new BranchSelection(source.Id, 0, source.Text[..2], "{\"v\":1}", 1, "test-profile"), CancellationToken.None);
        Assert.True(branch.Accepted);
        return await AskAsync(app, conversations, branch.Child, default, question);
    }

    internal static async Task<SummaryNetworkHomeViewModel> OpenSummaryNetworkAsync(DesktopHarness app, MainWindow window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.SummaryNetwork);
        var network = Assert.IsType<SummaryNetworkHomeViewModel>(app.Workbench.CurrentPage);
        await network.Loaded;
        await UiWait.UntilAsync(() => network.Nodes.Count > 0);
        window.UpdateLayout();
        return network;
    }

    /// <summary>
    /// Lets the network's waiting recommendation of nodes be made now, and waits until <paramref name="expected"/>
    /// recommended nodes are shown and their reload has run.
    /// </summary>
    internal static async Task PrepareRecommendedNodesAsync(DesktopHarness app, SummaryNetworkHomeViewModel network, Window window, int expected = 1)
    {
        var service = app.Services.GetRequiredService<RecommendationService>();
        await UiWait.UntilAsync(() => service.IsWaiting(network.Workspace.Id, RecommendationKind.Node));
        app.PreparationTime.Advance(TimeSpan.FromSeconds(1));
        await service.SettledAsync();
        await UiWait.UntilAsync(() => network.RecommendedNodes.Count == expected);

        // The reload the request's end posted has run too, so nothing rebuilds the rows after this.
        await UiWait.UntilAsync(() => network.RecommendationsReloaded.IsCompleted);
        await network.RecommendationsReloaded;
        window.UpdateLayout();
    }

    public static async Task SetCreatedAsync(DesktopHarness app, ConversationId conversation, DateTime local)
    {
        var at = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUnixTimeMilliseconds();
        await app.Services.GetRequiredService<SqliteDatabase>().WriteAsync(
            (c, t) => c.Execute(t, "UPDATE conversation SET created_at = $at WHERE id = $id;", ("$at", at), ("$id", conversation.ToString())),
            CancellationToken.None);
    }

    /// <summary>Adds answered-looking user questions to a conversation directly in storage, so its weight grows without asking the model.</summary>
    public static async Task AddQuestionsAsync(DesktopHarness app, ConversationId conversation, int count) =>
        await app.Services.GetRequiredService<SqliteDatabase>().WriteAsync(
            (c, t) => Enumerable.Range(0, count).Sum(i => c.Execute(
                t,
                "INSERT INTO message (id, conversation_id, seq, role, state, created_at) VALUES ($id, $c, $seq, 'user', 'complete', 0);",
                ("$id", Guid.NewGuid().ToString()), ("$c", conversation.ToString()), ("$seq", 1000 + i))),
            CancellationToken.None);
}
