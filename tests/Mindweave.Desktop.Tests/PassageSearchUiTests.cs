using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using LiveMarkdown.Avalonia;
using Mindweave.Application.Conversations;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Application.Resources;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Avalonia.Headless;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.SummaryNetworkScenario;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The user's search by meaning on the network page (requirements §10.11.3, items 1 and 6; design ask-anywhere.md §7, first
/// increment step 2; prototypes/passage-search, direction A): with a model for it chosen, the titles come as the words are
/// typed and the passages after Enter, in the details' place; each passage jumps to where it is, highlighted. With none
/// chosen the box finds titles only, as before.
/// </summary>
[Collection(Text.LanguageTests.Name)]
public class PassageSearchUiTests
{
    private const string Local = "http://localhost:11434/v1";

    private static async Task ChooseEmbeddingAsync(DesktopHarness app)
    {
        var models = app.Services.GetRequiredService<ModelSettingsService>();
        var saved = await models.SaveAsync(new ModelSettingsInput("Embed", Local, "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, CancellationToken.None);
        await models.SetEmbeddingAsync(saved.ModelConfigId, CancellationToken.None);
    }

    private static async Task BuildIndexAsync(DesktopHarness app) =>
        Assert.Null(await app.Services.GetRequiredService<MeaningIndex>().BuildAsync(CancellationToken.None));

    /// <summary>The network page with a model for search by meaning chosen, the search on.</summary>
    private static async Task<SummaryNetworkHomeViewModel> OpenWithSearchAsync(DesktopHarness app, MainWindow window)
    {
        var network = await OpenSummaryNetworkAsync(app, window);
        await UiWait.UntilAsync(() => network.Search.IsOn);
        return network;
    }

    private static async Task<SummaryNetworkHomeViewModel> SearchAsync(SummaryNetworkHomeViewModel network, MainWindow window, string words)
    {
        network.SearchText = words;
        network.FindCommand.Execute(null);
        await network.Search.Searched;
        window.UpdateLayout();
        return network;
    }

    private static List<MarkdownTextBlock> Highlighted(Visual root) =>
        [.. root.GetVisualDescendants().OfType<MarkdownTextBlock>().Where(b => b.Highlights.TryGetValue("branch-source", out _))];

    [AvaloniaFact]
    public async Task With_no_model_for_meaning_the_box_finds_titles_only_and_Enter_selects_as_before()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        var network = await OpenSummaryNetworkAsync(app, window);
        await network.SearchFollowed;
        var view = window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single();
        var box = Find<TextBox>(view, "FindBox");
        Assert.Equal((UiText.FindWatermark, 120d), (box.PlaceholderText, box.Width));

        network.SearchText = "铁轨";
        window.UpdateLayout();
        Assert.False(Find<ScrollViewer>(view, "SearchScroller").IsVisible);
        network.FindCommand.Execute(null);

        Assert.Equal(network.Nodes.Single(n => n.ShortTitle == "铁轨").Id, network.Selected?.Conversation);
        Assert.Equal(SearchState.NotAsked, network.Search.State);
        Assert.Empty(app.Embeddings.Requests);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Titles_come_as_typed_and_passages_after_Enter_in_the_details_place()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        await ChooseEmbeddingAsync(app);
        await BuildIndexAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        var view = window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single();
        Assert.Equal((UiText.FindTitlesAndPassagesWatermark, 200d), (Find<TextBox>(view, "FindBox").PlaceholderText, Find<TextBox>(view, "FindBox").Width));

        network.SearchText = "铁轨";
        window.UpdateLayout();
        var results = Find<ScrollViewer>(view, "SearchScroller");
        Assert.True(results.IsVisible);
        Assert.False(Find<ScrollViewer>(view, "OverviewScroller").IsVisible);
        Assert.Equal(["铁轨"], network.Search.Titles.Select(t => t.Name));
        Assert.True(Find<TextBlock>(view, "PressEnterForPassages").IsVisible);

        // Enter centres the first title without selecting it, so the results stay; the passages come with the line saying how.
        await SearchAsync(network, window, "铁轨");
        Assert.Null(network.Selected);
        Assert.True(results.IsVisible);
        Assert.Equal(SearchState.Done, network.Search.State);
        Assert.Contains(network.Search.Passages, p => p.Passage.Kind == PassageKind.Question && p.Excerpt.Any(e => e.IsMark && e.Text == "铁轨"));
        Assert.Equal(UiText.FoundByKeywordAndMeaning, network.Search.Note);
        var shown = results.GetVisualDescendants().OfType<ExcerptText>().ToList();
        Assert.Equal(network.Search.Passages.Count, shown.Count);
        Assert.False(Find<TextBlock>(view, "PressEnterForPassages").IsVisible);

        // Other words: the passages found for the old ones go until Enter.
        network.SearchText = "铁";
        Assert.Empty(network.Search.Passages);
        Assert.Equal(SearchState.NotAsked, network.Search.State);

        // A title selects its dot: the details take the place again.
        network.Search.Titles[0].SelectCommand.Execute(null);
        window.UpdateLayout();
        Assert.NotNull(network.Selected);
        Assert.False(results.IsVisible);

        // Esc in the box ends the search.
        network.Select(null);
        var box = Find<TextBox>(view, "FindBox");
        box.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.UpdateLayout();
        Assert.Equal(string.Empty, network.SearchText);
        Assert.False(results.IsVisible);
        Assert.True(Find<ScrollViewer>(view, "OverviewScroller").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Keyword_passages_show_while_meaning_is_still_searched()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        await ChooseEmbeddingAsync(app);
        await BuildIndexAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        var gate = app.Embeddings.Hold();

        network.SearchText = "铁轨";
        network.FindCommand.Execute(null);
        await UiWait.UntilAsync(() => network.Search.Passages.Count > 0);
        window.UpdateLayout();

        Assert.True(network.Search.IsSearching);
        Assert.Null(network.Search.PassageCount);
        var view = window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single();
        Assert.True(Find<StackPanel>(view, "SearchingLine").IsVisible);

        gate.SetResult();
        await network.Search.Searched;
        Assert.Equal(SearchState.Done, network.Search.State);
        Assert.False(Find<StackPanel>(view, "SearchingLine").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task When_meaning_is_not_available_the_keyword_passages_come_with_a_warning()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        await ChooseEmbeddingAsync(app);
        await BuildIndexAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        app.Embeddings.Unreachable(count: 10);

        await SearchAsync(network, window, "铁轨");

        Assert.NotEmpty(network.Search.Passages);
        Assert.Equal(UiText.MeaningUnavailableKeywordOnly, network.Search.Note);
        var note = Find<TextBlock>(window.GetVisualDescendants().OfType<SummaryNetworkHomeView>().Single(), "SearchNote");
        Assert.True(note.IsVisible && note.Classes.Contains("warning"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_answer_opens_its_conversation_with_the_passage_highlighted()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        await ChooseEmbeddingAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        await SearchAsync(network, window, "跑多快");
        var answer = network.Search.Passages.First(p => p.Passage.Kind == PassageKind.Answer);

        await answer.OpenCommand.ExecuteAsync(null);

        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        Assert.Equal(answer.Passage.Conversation, page.Id);
        await UiWait.UntilAsync(() => { window.UpdateLayout(); return Highlighted(CurrentView(window)).Count > 0; });
        var block = Assert.Single(Highlighted(CurrentView(window)));
        Assert.Contains("跑多快", block.LayoutText, StringComparison.Ordinal);
        Assert.True(block.FindAncestorOfType<AnswerView>() is { DataContext: MessageItemViewModel { IsAnswer: true } });
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_summary_opens_at_the_passage_highlighted()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        await ChooseEmbeddingAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        await SearchAsync(network, window, "正文");
        var inSummary = network.Search.Passages.First(p => p.Passage.Kind == PassageKind.Summary);

        await inSummary.OpenCommand.ExecuteAsync(null);

        var page = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await UiWait.UntilAsync(() =>
        {
            window.UpdateLayout();
            return window.GetVisualDescendants().OfType<SummaryView>().SingleOrDefault() is { } view && Highlighted(view).Count > 0;
        });
        var block = Highlighted(window.GetVisualDescendants().OfType<SummaryView>().Single())[0];
        Assert.Contains("正文", block.LayoutText, StringComparison.Ordinal);
        Assert.Equal(inSummary.Passage.Summary, page.Node);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_attachment_opens_in_the_viewer_over_the_page_at_the_passage()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await SeedSeenAsync(app);
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var pasted = await app.Services.GetRequiredService<ResourceService>()
            .AttachPasteAsync(DraftSlot.NewExploration(workspace), "第一段讲铁路的修建。\n\n第二段讲勘测员的工作。", CancellationToken.None);
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var sent = await conversations.StartAsync(workspace, "看看这份材料", [pasted.Resource!.Resource.Id], null, CancellationToken.None);
        await UiWait.UntilAsync(() => conversations.LoadAsync(sent.Conversation, CancellationToken.None).Result!.Messages.All(m => m.IsFinished));
        await SeeAsync(app, sent.Conversation);
        await ChooseEmbeddingAsync(app);
        var network = await OpenWithSearchAsync(app, window);
        await SearchAsync(network, window, "勘测");
        var inAttachment = network.Search.Passages.Single(p => p.Passage.Kind == PassageKind.Attachment);
        Assert.Equal(UiText.PassagePlace(UiText.PastedTextName, PassageKind.Attachment), inAttachment.Place);

        await inAttachment.OpenCommand.ExecuteAsync(null);

        Assert.Same(network, app.Workbench.CurrentPage);
        var viewer = network.AttachmentViewer;
        Assert.True(viewer.IsOpen);
        var (start, end) = viewer.Highlight!.Value;
        Assert.Contains("勘测员", viewer.Text![start..end], StringComparison.Ordinal);
        window.Close();
    }
}
