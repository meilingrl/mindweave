using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Core.Branches;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Return and review increment 5 (requirements §10.10.6): “总结” on a conversation with branches asks what to cover, the
/// conversation alone or with all its branches; the version says which branches it covers, and “有后续” follows them.
/// </summary>
[Collection(Text.LanguageTests.Name)] // The gallery switches the language.
public class SummaryWithBranchesUiTests
{
    [AvaloniaFact]
    public async Task Summarize_on_a_conversation_with_branches_offers_both_scopes_and_the_version_names_its_branches()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var root = await app.StartWithConversationAsync(waitForTitle: true);

        // Without a branch the button summarizes at once, as before.
        window.UpdateLayout();
        Assert.False(root.Summary.HasBranchesToCover);
        Assert.True(Find<Control>(CurrentView(window), "SummarizeButton").IsEffectivelyVisible);
        Assert.False(Find<Control>(CurrentView(window), "SummarizeScopeButton").IsEffectivelyVisible);

        root = await WithBranchAsync(app, root);
        window.UpdateLayout();
        Assert.True(root.Summary.HasBranchesToCover, "scope");
        Assert.False(Find<Control>(CurrentView(window), "SummarizeButton").IsEffectivelyVisible);
        var scope = Find<Button>(CurrentView(window), "SummarizeScopeButton");
        Assert.True(scope.IsEffectivelyVisible);
        Assert.Equal(UiText.Summarize, Avalonia.Automation.AutomationProperties.GetName(scope));

        // The menu names both scopes; the one with branches summarizes the conversation with its branch.
        scope.Flyout!.ShowAt(scope);
        window.UpdateLayout();
        var items = window.GetVisualDescendants().OfType<MenuItem>().Where(m => m.Name?.StartsWith("Summarize", StringComparison.Ordinal) == true).ToList();
        Assert.Equal([UiText.SummarizeConversationOnly, UiText.SummarizeWithBranches], items.Select(i => i.Header));
        Assert.Equal("只总结这个会话", UiText.SummarizeConversationOnly);
        scope.Flyout.Hide();

        await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => root.Summary.HasSummary && root.Summary.RunningSummary is null);
        Assert.Null(root.Summary.SummaryNotice);
        var summaries = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Application.Summaries.SummaryService>(app.Services);
        Assert.False((await summaries.ForConversationAsync(root.Id, CancellationToken.None))!.Markers.HasLaterContent);

        // A new answer in the branch is later content of the summary, and the note says it may be in a branch.
        var branch = await OpenAsync(app, root.Messages[1].Branches.Single().Child);
        await AskAsync(branch, "它跑多快？");
        Assert.True((await summaries.ForConversationAsync(root.Id, CancellationToken.None))!.Markers.HasLaterContent);
        var summary = await OpenSummaryAsync(app, await OpenAsync(app, root.Id));
        Assert.Contains("含 1 个分支", summary.ShownLabel, StringComparison.Ordinal);
        Assert.Contains("含 1 个分支", Assert.Single(summary.History).Coverage, StringComparison.Ordinal);
        Assert.True(summary.HasLaterContent);
        Assert.Equal(UiText.LaterContentNoteWithBranches, summary.LaterContentNote);
        window.Close();
    }

    /// <summary>
    /// A summary page already open (or kept for its route) follows new content: a finished answer in the conversation, in a
    /// branch the version covers, or a new branch under a covered one turns on “有后续” and its note without leaving the page.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("alone", "conversation")]
    [InlineData("with branches", "conversation")]
    [InlineData("with branches", "covered branch")]
    [InlineData("with branches", "new branch")]
    public async Task An_open_summary_page_marks_later_content_when_it_arrives(string scope, string where)
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var root = await WithBranchAsync(app, await app.StartWithConversationAsync(waitForTitle: true));
        var branch = root.Messages[1].Branches.Single().Child;
        await (scope == "alone" ? root.Summary.SummarizeCommand : root.Summary.SummarizeWithBranchesCommand).ExecuteAsync(null);
        await UiWait.UntilAsync(() => root.Summary.HasSummary && root.Summary.RunningSummary is null);
        var summary = await OpenSummaryAsync(app, root);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        Assert.False(summary.HasLaterContent);
        Assert.False(Find<Control>(view, "LaterContentNote").IsEffectivelyVisible);
        var markersBefore = summary.ShownMarkersText;

        var conversations = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Application.Conversations.ConversationService>(app.Services);
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        _ = where switch
        {
            "conversation" => await SummaryNetworkScenario.AskAsync(app, conversations, root.Id, workspace, "后来呢？"),
            "covered branch" => await SummaryNetworkScenario.AskAsync(app, conversations, branch, workspace, "它跑多快？"),
            _ => await SummaryNetworkScenario.BranchAsync(app, conversations, branch, "铁轨用什么做？"),
        };

        await UiWait.UntilAsync(() => summary.HasLaterContent);
        Assert.Same(summary, app.Workbench.CurrentPage);
        Assert.Equal(scope == "alone" ? UiText.LaterContentNote : UiText.LaterContentNoteWithBranches, summary.LaterContentNote);
        Assert.NotEqual(markersBefore, summary.ShownMarkersText);
        window.UpdateLayout();
        Assert.True(Find<Control>(view, "LaterBadge").IsEffectivelyVisible);
        var note = Find<TextBlock>(view, "LaterContentNote");
        Assert.True(note.IsEffectivelyVisible);
        Assert.Equal(summary.LaterContentNote, note.Text);
        window.Close();
    }

    /// <summary>
    /// P9-4: the note on later content is about the version on screen. A candidate with branches that covers everything has
    /// none, though the current version of the conversation alone misses the new answer; once the candidate is adopted, the
    /// older version opened from the history has it, in the wording for a version of the conversation alone.
    /// </summary>
    [AvaloniaFact]
    public async Task A_candidate_that_covers_everything_is_not_said_to_miss_later_content()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var root = await WithBranchAsync(app, await app.StartWithConversationAsync(waitForTitle: true));
        await root.Summary.SummarizeCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => root.Summary.HasSummary && root.Summary.RunningSummary is null);
        await AskAsync(root, "后来呢？");
        await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => root.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
        var summary = await OpenSummaryAsync(app, root);
        await UiWait.UntilAsync(() => summary.HasCandidate);
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<SummaryView>().Single();
        Assert.True(Find<TextBlock>(view, "LaterContentNote").IsEffectivelyVisible, "precondition: the current version misses the new answer");
        var older = summary.Shown!.Id;

        summary.ShowCandidateCommand.Execute(null);
        window.UpdateLayout();
        var detail = (await Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
            .GetRequiredService<Application.Summaries.SummaryService>(app.Services).GetAsync(summary.Node, CancellationToken.None))!;
        Assert.True(summary.ShownIsCandidate);
        Assert.True(summary.Shown!.CoversBranches);
        Assert.Equal(detail.LastFinishedSeq, summary.Shown.ToSeq); // the candidate covers everything
        var note = Find<TextBlock>(view, "LaterContentNote");
        Assert.False(note.IsEffectivelyVisible, $"note under the candidate: {note.Text}");
        Assert.True(Find<Control>(view, "LaterBadge").IsEffectivelyVisible, "the badge is the node's mark (§7.1)");

        // Adopted, the current version is up to date; the older one opened from the history still misses the new answer.
        await summary.AdoptCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !summary.HasCandidate && summary.ShownIsCurrent && !summary.HasLaterContent);
        summary.ShowVersionCommand.Execute(older);
        window.UpdateLayout();
        Assert.False(summary.ShownIsCurrent);
        Assert.True(note.IsEffectivelyVisible, "the older version misses the new answer");
        Assert.Equal(UiText.LaterContentNote, note.Text);
        window.Close();
    }

    /// <summary>
    /// The conversation page's summary entry follows its summary's branches at any depth: a finished answer in a covered
    /// branch of a branch, which the page does not show, still turns on “有后续” there.
    /// </summary>
    [AvaloniaFact]
    public async Task The_conversation_page_marks_later_content_in_a_covered_branch_of_a_branch()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var root = await WithBranchAsync(app, await app.StartWithConversationAsync(waitForTitle: true));
        var conversations = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Application.Conversations.ConversationService>(app.Services);
        var deep = await SummaryNetworkScenario.BranchAsync(app, conversations, root.Messages[1].Branches.Single().Child, "谁造了第一台？");
        root = await OpenAsync(app, root.Id);
        await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => root.Summary.HasSummary && root.Summary.RunningSummary is null);
        Assert.DoesNotContain(UiText.MarkerLater, root.Summary.SummaryMarkersText ?? string.Empty, StringComparison.Ordinal);

        await SummaryNetworkScenario.AskAsync(app, conversations, deep, app.Workbench.CurrentWorkspace!.Id, "它跑多快？");
        await UiWait.UntilAsync(() => root.Summary.SummaryMarkersText?.Contains(UiText.MarkerLater, StringComparison.Ordinal) == true);
        Assert.Same(root, app.Workbench.CurrentPage);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_refusal_of_a_summary_with_branches_is_said_on_the_page_with_its_count()
    {
        CurrentLanguage.Set(UiLanguage.Chinese);
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var root = await WithBranchAsync(app, await app.StartWithConversationAsync(waitForTitle: true));

        // A branch still answering: summarizing with branches waits for it; the conversation alone does not.
        var branch = await OpenAsync(app, root.Messages[1].Branches.Single().Child);
        var gate = app.Client.Hold();
        branch.Composer.Text = "还没答完的问题";
        await branch.Composer.SendCommand.ExecuteAsync(null);
        await gate.Started.Task;
        root = await OpenAsync(app, root.Id);
        await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
        Assert.Equal(UiText.SummarizeRejected(Application.Summaries.SummarizeRejection.BranchAnswerInProgress), root.Summary.SummaryNotice);
        window.UpdateLayout();
        Assert.True(Find<TextBlock>(CurrentView(window), "SummaryNotice").IsEffectivelyVisible);
        gate.Release.SetResult();

        // The count a too-long refusal carries is said in its words.
        Assert.Contains("其中 2 个分支既没有总结也没有回顾", UiText.SummarizeRejected(
            new Application.Summaries.SummarizeOutcome(Application.Summaries.SummarizeRejection.BranchesTooLong, null) { BranchesWithoutShortText = 2 }), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>
    /// For looking at (MINDWEAVE_SCREENSHOT_DIR, <c>--filter FullyQualifiedName~SummaryWithBranchesUiTests.Gallery</c>): the
    /// scope menu on the conversation page, the summary page with a version that covers branches, the history opened, and
    /// a candidate that covers the newer content on screen.
    /// </summary>
    [AvaloniaTheory]
    [Trait("Category", "Gallery")]
    [InlineData("Light", UiLanguage.Chinese)]
    [InlineData("Dark", UiLanguage.Chinese)]
    [InlineData("Light", UiLanguage.English)]
    [InlineData("Dark", UiLanguage.English)]
    public async Task Gallery(string theme, UiLanguage language)
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Screenshots only.");
        var before = CurrentLanguage.Value;
        CurrentLanguage.Set(language);
        try
        {
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow(1100, 720, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
            var root = await WithBranchAsync(app, await app.StartWithConversationAsync(waitForTitle: true));
            var suffix = $"{theme.ToLowerInvariant()}-{(language == UiLanguage.English ? "en" : "zh")}";
            window.UpdateLayout();
            var scope = Find<Button>(CurrentView(window), "SummarizeScopeButton");
            scope.Flyout!.ShowAt(scope);
            window.UpdateLayout();
            Screenshots.Capture(window, $"summary-with-branches-menu-{suffix}");
            scope.Flyout.Hide();

            await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => root.Summary.HasSummary && root.Summary.RunningSummary is null);
            await AskAsync(await OpenAsync(app, root.Messages[1].Branches.Single().Child), language == UiLanguage.English ? "How fast did it run?" : "它跑多快？");
            await OpenSummaryAsync(app, await OpenAsync(app, root.Id));
            var history = window.GetVisualDescendants().OfType<SummaryView>().Single()
                .GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "HistoryPanel");
            history.IsExpanded = true;
            window.UpdateLayout();
            Screenshots.Capture(window, $"summary-with-branches-page-{suffix}");

            // A candidate that covers the new answer: the node's badge stays, the note under the candidate does not (P9-4).
            root = await OpenAsync(app, root.Id);
            await root.Summary.SummarizeWithBranchesCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => root.Summary.SummaryMarkersText?.Contains(UiText.MarkerCandidate, StringComparison.Ordinal) == true);
            var summary = await OpenSummaryAsync(app, root);
            await UiWait.UntilAsync(() => summary.HasCandidate);
            summary.ShowCandidateCommand.Execute(null);
            window.UpdateLayout();
            Screenshots.Capture(window, $"summary-with-branches-candidate-{suffix}");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(before);
        }
    }

    /// <summary>A branch from the root's first answer with one question answered; returns the root's page opened again.</summary>
    private static async Task<ConversationViewModel> WithBranchAsync(DesktopHarness app, ConversationViewModel root)
    {
        await root.CreateBranchAsync(new BranchSelection(root.Messages[1].Id, 0, "火车", "{\"v\":1}", 1, "test-profile"));
        var branch = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        Assert.NotEqual(root.Id, branch.Id);
        await branch.Loaded;
        await AskAsync(branch, "第一辆火车用什么燃料？");
        var page = await OpenAsync(app, root.Id);
        await UiWait.UntilAsync(() => page.Summary.HasBranchesToCover);
        return page;
    }

    private static async Task AskAsync(ConversationViewModel page, string question)
    {
        var count = page.Messages.Count + 2;
        page.Composer.Text = question;
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages.Count == count && page.Messages[^1].CanBranch);
    }

    private static async Task<ConversationViewModel> OpenAsync(DesktopHarness app, Core.Conversations.ConversationId id)
    {
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(id)));
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        return page;
    }

    private static async Task<SummaryViewModel> OpenSummaryAsync(DesktopHarness app, ConversationViewModel page)
    {
        await UiWait.UntilAsync(() => page.Summary.HasSummary);
        page.Summary.OpenSummaryCommand.Execute(null);
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        return summary;
    }
}
