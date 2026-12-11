using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Application.Resources;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Core.Models;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Trial helper for the user's search by meaning as built (direction A, the owner, 2026-12-06): the network page with
/// real-looking questions, answers, summaries and an attachment, searched for "速度". The titles before Enter, the passages,
/// the moment while meaning is still searched, and when it was not available; light and dark, Chinese and English.
/// Skipped unless <c>MINDWEAVE_SCREENSHOT_DIR</c> is set (<c>--filter Category=Gallery</c>).
/// </summary>
[Trait("Category", "Gallery")]
[Collection(Text.LanguageTests.Name)]
public class PassageSearchPanelShots
{
    private const string Query = "速度";

    public static TheoryData<string, UiLanguage> Looks => new()
    {
        { "Light", UiLanguage.Chinese },
        { "Dark", UiLanguage.Chinese },
        { "Light", UiLanguage.English },
        { "Dark", UiLanguage.English },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Looks))]
    public async Task Render_the_search_panel(string theme, UiLanguage language)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Set MINDWEAVE_SCREENSHOT_DIR to render these shots.");

        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1280, 820, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            await SeedAsync(app);
            var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
            await UiWait.UntilAsync(() => network.Search.IsOn);
            var look = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";

            network.Select(null);
            network.SearchText = Query;
            Settle(window);
            Screenshots.Capture(window, $"search-1-titles-{look}");

            network.FindCommand.Execute(null);
            await network.Search.Searched;
            Settle(window);
            Screenshots.Capture(window, $"search-2-passages-{look}");

            var gate = app.Embeddings.Hold();
            network.FindCommand.Execute(null);
            await UiWait.UntilAsync(() => network.Search.Passages.Count > 0);
            Settle(window);
            Screenshots.Capture(window, $"search-3-searching-{look}");
            gate.SetResult();
            await network.Search.Searched;

            app.Embeddings.Unreachable(count: 10);
            network.FindCommand.Execute(null);
            await network.Search.Searched;
            Settle(window);
            Screenshots.Capture(window, $"search-4-unavailable-{look}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    /// <summary>Railway history: questions and answers that speak of speed, three summaries, a pasted text, all indexed.</summary>
    private static async Task SeedAsync(DesktopHarness app)
    {
        await app.StartWithWorkspaceAsync("铁路史");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;

        app.Client.Reply("火车的出现靠的是蒸汽机。瓦特改良蒸汽机之后，矿山先用它拉煤车；后来人们把它装上轮子，才有了机车。");
        var root = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "火车是怎么发明的？");
        app.Client.Reply("特里维西克的机车 1804 年就拉动了十吨铁，但速度只有每小时八公里，铁轨也常被压断。");
        var first = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "谁造了第一台？");
        app.Client.Reply("火箭号在 1829 年的雨山试验中跑出了约 47 公里的时速，靠的是多管锅炉：产汽更快，速度才提得上去。");
        var rocket = await SummaryNetworkScenario.BranchAsync(app, conversations, first, "火箭号跑多快？速度从哪来？");
        app.Client.Reply("木轨很快磨损，铸铁轨又脆；直到熟铁轨出现，列车才能放心提高速度、加大载重。");
        var rails = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "铁轨用什么做？");

        var summaries = app.Services.GetRequiredService<SummaryService>();
        foreach (var (conversation, title, shortName, body) in new[]
                 {
                     (root, "火车起源的详细说明", "火车起源", "早期机车最大的问题不是跑不快，而是跑不久：锅炉漏气、车轮打滑，常常半路停下。"),
                     (rocket, "火箭号与早期机车的速度", "火箭号速度", "火箭号把速度提到每小时 47 公里，关键是多管锅炉和直接连到车轮的活塞。"),
                     (rails, "铁轨材料的演变", "铁轨", "从木轨到熟铁轨，再到钢轨，每一步都让列车能更重、更快。"),
                 })
        {
            app.Client.Knowledge.Replies.Enqueue($"标题：{title}\n短名：{shortName}\n\n{body}");
            var outcome = await summaries.SummarizeAsync(conversation, CancellationToken.None);
            Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
            await UiWait.UntilAsync(() => summaries.LatestTaskAsync(conversation, CancellationToken.None).Result is { State: GenerationTaskState.Completed });
        }

        var pasted = await app.Services.GetRequiredService<ResourceService>().AttachPasteAsync(
            DraftSlot.NewExploration(workspace),
            "利物浦—曼彻斯特铁路 1830 年开通时，列车的平均速度约为每小时 27 公里，已比马车快一倍，票价却便宜不少。",
            CancellationToken.None);
        app.Client.Reply("这段材料说的是第一条城际铁路开通时的情形。");
        var sent = await conversations.StartAsync(workspace, "这份材料讲了什么？", [pasted.Resource!.Resource.Id], null, CancellationToken.None);
        await UiWait.UntilAsync(() => conversations.LoadAsync(sent.Conversation, CancellationToken.None).Result!.Messages.All(m => m.IsFinished));

        var models = app.Services.GetRequiredService<ModelSettingsService>();
        var (saved, _) = await models.SaveAsync(new ModelSettingsInput("Embed", "http://localhost:11434/v1", "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, CancellationToken.None);
        await models.SetEmbeddingAsync(saved.ModelConfigId, CancellationToken.None);
        Assert.Null(await app.Services.GetRequiredService<MeaningIndex>().BuildAsync(CancellationToken.None));

        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        var all = (await conversations.ListAsync(workspace, CancellationToken.None)).Select(c => c.Conversation.Id).ToList();
        await UiWait.UntilAsync(() => all.All(marks.IsUnread));
        foreach (var id in all)
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
    }

    private static void Settle(Avalonia.Controls.Window window)
    {
        window.UpdateLayout();
        window.UpdateLayout();
    }
}
