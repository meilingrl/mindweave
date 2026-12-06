using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// “延伸” (Extend) in the summary network's details (requirements §10.10.5, return-and-review.md acceptance 10): offered on a
/// dot with a summary or a recap and on no other; a click puts up to 3 recommended nodes beside the dot, each with a question
/// and a reason, and 开始探索 on one fills new exploration; a node from a recap records no basis summary, so no link follows.
/// A second click asks for a new batch; hidden recommendations show again; a failure is said beside the action.
/// </summary>
public class ExtendUiTests
{
    [AvaloniaFact]
    public async Task Extend_on_a_dot_with_a_recap_puts_three_nodes_beside_it_and_start_exploring_fills_new_exploration()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1200, 800);
        var (network, recapped, bare) = await SeedAsync(app, window);

        // A dot with neither summary nor recap offers no 延伸; one with a recap does.
        network.Select(bare);
        await network.RecapLoaded;
        window.UpdateLayout();
        Assert.False(network.ShowsExtend);
        Assert.False(Find<Button>(window, "ExtendButton").IsVisible);

        network.Select(recapped);
        await network.RecapLoaded;
        await UiWait.UntilAsync(() => network.ShowsExtend);
        window.UpdateLayout();
        var button = Find<Button>(window, "ExtendButton");
        Assert.True(button.IsVisible && button.IsEffectivelyEnabled);
        Assert.Equal(UiText.ExtendTip, network.ExtendTip);

        UiInput.Click(window, button);
        await network.ExtendRequested;
        await UiWait.UntilAsync(() => network.RecommendedNodes.Count(n => n.Recommendation.IsExtension) == 3);
        var beside = network.RecommendedNodes.Where(n => n.Recommendation.IsExtension).ToList();
        Assert.All(beside, n => Assert.Equal(recapped, n.Basis));
        Assert.All(beside, n => Assert.True(n.HasReason));
        Assert.Equal(UiText.ExtendedBeside(3), network.ExtendStatus);
        Assert.Equal(UiText.ExtendAgainTip, network.ExtendTip);
        Assert.Single(app.Client.Requests, FakeChatClient.IsExtension);

        // 开始探索 fills new exploration; the conversation it starts records the node and no basis summary (no link follows).
        var node = beside[0];
        network.SelectRecommendation(node);
        window.UpdateLayout();
        Assert.Equal(node.BasisName, Find<Avalonia.Controls.TextBlock>(window, "RecommendationBasis").Text);
        UiInput.Click(window, Find<Button>(window, "StartExplorationButton"));
        var page = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        Assert.Equal(node.Question, page.Composer.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_second_extend_asks_for_a_new_batch_and_hidden_recommendations_show_again()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1200, 800);
        var (network, recapped, _) = await SeedAsync(app, window);
        await app.Services.GetRequiredService<IRecommendations>().SetNodesHiddenAsync(app.Workbench.CurrentWorkspace!.Id, true, CancellationToken.None);
        await UiWait.UntilAsync(() => network.RecommendationsHidden);

        network.Select(recapped);
        await network.RecapLoaded;
        await UiWait.UntilAsync(() => network.CanExtend);
        await network.ExtendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => network.RecommendedNodes.Count(n => n.Recommendation.IsExtension) == 3);
        Assert.False(network.RecommendationsHidden);

        app.Client.Extensions.Replies.Enqueue("[{\"question\":\"蒸汽机车能开多快？\",\"reason\":\"速度\"}]");
        await UiWait.UntilAsync(() => network.CanExtend);
        await network.ExtendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => network.RecommendedNodes.Count(n => n.Recommendation.IsExtension) == 1);
        Assert.Equal("蒸汽机车能开多快？", network.RecommendedNodes.Single(n => n.Recommendation.IsExtension).Question);
        Assert.Equal(UiText.ExtendedBeside(1), network.ExtendStatus);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Without_a_model_the_reason_is_said_beside_the_action_and_with_nodes_off_it_is_not_offered()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1200, 800);
        var (network, recapped, bare) = await SeedAsync(app, window);
        network.Select(recapped);
        await network.RecapLoaded;
        await UiWait.UntilAsync(() => network.CanExtend);

        await app.Services.GetRequiredService<SqliteDatabase>().WriteAsync((c, t) => c.Execute(t, "DELETE FROM app_state WHERE key = 'active_model_config_id';"), CancellationToken.None);
        await network.ExtendCommand.ExecuteAsync(null);
        Assert.True(network.ShowsExtendHints);
        Assert.Equal(UiText.ExtendProblemText(RecommendationProblem.NotConfigured, null), network.ExtendHints.Note);
        Assert.True(network.ExtendHints.NeedsSettings);
        Assert.DoesNotContain(app.Client.Requests, FakeChatClient.IsExtension);

        // Another dot clears what was said; recommended nodes turned off take the action away.
        network.Select(bare);
        await network.RecapLoaded;
        Assert.False(network.ShowsExtendHints);
        network.Select(recapped);
        await network.RecapLoaded;
        await UiWait.UntilAsync(() => network.ShowsExtend);
        Assert.False(network.ShowsExtendHints);
        await app.Services.GetRequiredService<IRecommendationSettings>().SetNodesAsync(false, CancellationToken.None);
        await UiWait.UntilAsync(() => !network.ShowsExtend);
        window.Close();
    }

    /// <summary>A root with a summary, a branch with a recap and another with neither; the network open on them.</summary>
    private static async Task<(SummaryNetworkHomeViewModel Network, ConversationId Recapped, ConversationId Bare)> SeedAsync(DesktopHarness app, MainWindow window)
    {
        await app.StartWithWorkspaceAsync("铁路史");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var root = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "火车是怎么发明的？");
        var recapped = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "斯蒂芬森做了什么？");
        var bare = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "铁轨用什么做？");
        var messages = (await conversations.LoadAsync(recapped, CancellationToken.None))!.Messages;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }).Max(m => m.Seq);
        Assert.True(await app.Services.GetRequiredService<IRecapStore>().SaveAsync(
            recapped, new RecapDraft(["斯蒂芬森改进了锅炉和轨道"], ["为什么特里维西克没能把机车做成生意？"]), covers, Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        await UiWait.UntilAsync(() => new[] { root, recapped, bare }.All(marks.IsUnread));
        foreach (var id in new[] { root, recapped, bare })
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);

        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await UiWait.UntilAsync(() => network.Nodes.Count == 3 && network.Nodes.Any(n => n.Id == recapped && n.HasRecap));
        await network.RecommendationsReloaded;
        return (network, recapped, bare);
    }

    private static T Find<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single().GetVisualDescendants().OfType<T>().First(c => c.Name == name);
}
