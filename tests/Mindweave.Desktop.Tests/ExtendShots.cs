using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Trial helper for “延伸” (Extend, requirements §10.10.5), for the owner to judge the look: a dot with a recap and no
/// summary before 延伸, while it runs, after it with the three directions beside the dot, one of them selected, and a dot
/// with neither summary nor recap (which offers no 延伸, the design's default). Light and dark. Skipped unless
/// <c>MINDWEAVE_SCREENSHOT_DIR</c> is set (<c>--filter Category=Gallery</c>).
/// </summary>
[Trait("Category", "Gallery")]
public class ExtendShots
{
    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task Render_extend_before_during_and_after(string theme)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Set MINDWEAVE_SCREENSHOT_DIR to render these shots.");

        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1280, 820, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        await app.StartWithWorkspaceAsync("铁路史");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var root = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "火车是怎么发明的？为什么最早出现在英国？");
        var recapped = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "斯蒂芬森和特里维西克各自做了什么？");
        var bare = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "铁轨用什么做？为什么从木轨换成了铁轨？");
        var summaries = app.Services.GetRequiredService<SummaryService>();
        app.Client.Knowledge.Replies.Enqueue("标题：火车起源的详细说明\n短名：火车起源\n\n正文");
        Assert.True((await summaries.SummarizeAsync(root, CancellationToken.None)).Accepted);
        await UiWait.UntilAsync(() => summaries.LatestTaskAsync(root, CancellationToken.None).Result is { State: GenerationTaskState.Completed });

        var messages = (await conversations.LoadAsync(recapped, CancellationToken.None))!.Messages;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }).Max(m => m.Seq);
        Assert.True(await app.Services.GetRequiredService<IRecapStore>().SaveAsync(recapped, new RecapDraft(
            ["特里维西克 1804 年造出第一台在铁轨上跑的蒸汽机车，但太重压坏了铸铁轨", "斯蒂芬森改进了锅炉和轨道，火箭号让蒸汽机车真正可用"],
            ["为什么特里维西克没能把机车做成生意？"]), covers, Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));

        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        await UiWait.UntilAsync(() => new[] { root, recapped, bare }.All(marks.IsUnread));
        foreach (var id in new[] { root, recapped, bare })
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await UiWait.UntilAsync(() => network.Nodes.Count == 3);
        await UiWait.UntilAsync(() => network.RecommendationsReloaded.IsCompleted);
        var tag = theme.ToLowerInvariant();

        network.Select(recapped);
        await network.RecapLoaded;
        await UiWait.UntilAsync(() => network.ShowsExtend);
        Settle(window);
        Screenshots.Capture(window, $"extend-1-before-{tag}");

        var gate = app.Client.Extensions.Hold();
        var asked = network.ExtendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => network.ShowsExtendHints);
        Settle(window);
        Screenshots.Capture(window, $"extend-2-running-{tag}");
        gate.SetResult();
        await asked;
        await UiWait.UntilAsync(() => network.RecommendedNodes.Count(n => n.Recommendation.IsExtension) == 3);
        await UiWait.UntilAsync(() => network.ExtendStatus is not null);
        Settle(window);
        Screenshots.Capture(window, $"extend-3-after-{tag}");

        network.SelectRecommendation(network.RecommendedNodes.First(n => n.Recommendation.IsExtension));
        Settle(window);
        Screenshots.Capture(window, $"extend-4-node-{tag}");

        network.Select(bare);
        await network.RecapLoaded;
        Settle(window);
        Screenshots.Capture(window, $"extend-5-neither-{tag}");

        window.Close();
    }

    private static void Settle(Avalonia.Controls.Window window)
    {
        window.UpdateLayout();
        window.UpdateLayout();
    }
}
