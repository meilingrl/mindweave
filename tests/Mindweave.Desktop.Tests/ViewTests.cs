using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Pages;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

public class ViewTests
{
    [Fact]
    public void Every_view_model_shown_through_a_content_host_has_a_registered_view()
    {
        // Window DataContext, overlays and parts rendered inline by their owners' own templates.
        var inline = new[]
        {
            typeof(RootViewModel), typeof(WorkspaceNameForm), typeof(ExitCoordinator), typeof(WorkspaceDeletionViewModel), typeof(ConversationDeletionViewModel),
            typeof(BackupRestoreViewModel), typeof(BackupDeletionViewModel), typeof(EraseViewModel), typeof(EraseAllViewModel), typeof(ShareViewModel), typeof(ShareDotViewModel), typeof(ImportViewModel), typeof(ImportTargetViewModel),
            typeof(ManualBackupViewModel), typeof(ManualBackupWorkspaceViewModel),
            typeof(ViewModels.Conversations.Composer), typeof(ViewModels.Conversations.MessageItemViewModel),
            typeof(ViewModels.Conversations.ConversationItemViewModel), typeof(ViewModels.Conversations.ConversationListViewModel),
            typeof(ViewModels.Conversations.ConversationSummaryPanel), typeof(ViewModels.Conversations.ConversationLifecycleActions),
            typeof(ViewModels.Conversations.RecommendedQuestionViewModel), typeof(ViewModels.Conversations.WaitingQuestionViewModel), typeof(ViewModels.Conversations.ModelConnectionNote),
            typeof(HintRequest),
            typeof(ViewModels.Pages.ModelSettingsViewModel), typeof(ViewModels.Pages.ToolSettingsPanel), typeof(ViewModels.Pages.PersonalNotePanel), typeof(ViewModels.Pages.HintsPanel), typeof(ViewModels.Pages.AccentPanel), typeof(ViewModels.Pages.QuotingSettingsPanel), typeof(ViewModels.Pages.ViewSizesPanel), typeof(ViewModels.Pages.ArchivedItemViewModel),
            typeof(ViewModels.Conversations.AttachmentChip), typeof(ViewModels.Conversations.ComposerQuote), typeof(ViewModels.Quotes.QuoteBoxViewModel), typeof(ViewModels.Quotes.QuotePanelViewModel), typeof(ViewModels.Quotes.WaitingQuotesOffer), typeof(ViewModels.Conversations.AttachmentViewer),
            typeof(ViewModels.Conversations.WebSearchSwitch), typeof(ViewModels.Pages.WebSearchSettingsPanel),
            typeof(ViewModels.Pages.McpServersPanel), typeof(ViewModels.Pages.McpServerItem), typeof(ViewModels.Pages.McpToolItem),
            typeof(FailureViewModel), typeof(DiagnosticPackageViewModel), typeof(ViewModels.Pages.RequestRowViewModel),
            typeof(ViewModels.Pages.ModelConnectionsViewModel), typeof(ViewModels.Conversations.ModelPicker),
            typeof(ViewModels.Pages.NetworkSearch), typeof(ViewModels.Pages.TitleHit), typeof(ViewModels.Pages.PassageHit),
        };
        var hosted = typeof(ViewModelBase).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsClass: true } && typeof(ViewModelBase).IsAssignableFrom(t))
            .Except(inline);

        Assert.Empty(hosted.Except(ViewLocator.RegisteredViewModels));
    }

    [AvaloniaFact]
    public async Task Onboarding_works_through_the_real_controls()
    {
        await using var app = DesktopHarness.Create();
        var window = new MainWindow { DataContext = app.Root };
        window.Show();
        await app.StartAsync();
        window.UpdateLayout();

        // The guide (2026-11-17) is walked in OnboardingTests; here it is skipped to the workspace step.
        Invoke(window, "SkipButton");
        window.UpdateLayout();
        var name = Find<TextBox>(window, "NameBox");
        name.Focus();
        window.KeyTextInput("火车历史");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => app.Root.Current is ShellViewModel);
        await app.Workbench.LastLocationSave;
        window.UpdateLayout();

        Assert.IsType<ShellView>(window.GetVisualDescendants().OfType<ShellView>().Single());
        Assert.IsType<Views.Conversations.NewConversationView>(Find<ContentControl>(window, "PageHost").GetVisualDescendants().OfType<Views.Conversations.NewConversationView>().Single());
        Screenshots.Capture(window, "01-new-exploration");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_home_index_returns_to_the_latest_branch_per_tree_and_leaves_archived_trees_out()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var seed = await Scenes.SeedAsync(app);
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Explore);
        await UiWait.LayoutSettledAsync(window);
        var list = Find<ItemsControl>(window, "RecentExplorations");
        Assert.Equal(3, list.ItemCount);
        var service = app.Services.GetRequiredService<ConversationService>();
        await service.RenameAsync(seed.Gauge, "这条轨距", CancellationToken.None);
        await UiWait.UntilAsync(() => Entries().FirstOrDefault()?.CommandParameter is ConversationId id && id == seed.Gauge);
        UiInput.Click(window, Entries().First());
        var page = Assert.IsType<ViewModels.Conversations.ConversationViewModel>(app.Workbench.CurrentPage);
        Assert.Equal(seed.Gauge, page.Id);
        await page.Loaded;
        app.Workbench.GoBack();
        await UiWait.LayoutSettledAsync(window);
        list = Find<ItemsControl>(window, "RecentExplorations");
        await service.ArchiveAsync(seed.Root, CancellationToken.None);
        await UiWait.UntilAsync(() => list.ItemCount == 2);
        Assert.DoesNotContain(Entries(), button => Equals(button.CommandParameter, seed.Gauge));
        app.ShellPage.BeginCreateWorkspaceCommand.Execute(null);
        app.ShellPage.NewWorkspace.Name = "音乐";
        await app.ShellPage.NewWorkspace.SubmitCommand.ExecuteAsync(null);
        await app.ShellPage.Conversations.Loaded;
        await UiWait.LayoutSettledAsync(window);
        Assert.Empty(Entries());
        Assert.True(Find<Button>(window, "StartConversation").IsEffectivelyVisible);
        UiInput.Click(window, Find<Button>(window, "StartConversation"));
        Assert.IsType<ViewModels.Conversations.NewConversationViewModel>(app.Workbench.CurrentPage);
        window.Close();

        IEnumerable<Button> Entries() => window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Name == "ResumeConversation" && b.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Menu_and_content_navigation_through_the_real_controls()
    {
        await using var app = DesktopHarness.Create();
        var window = new MainWindow { DataContext = app.Root };
        window.Show();
        await app.StartWithWorkspaceAsync("火车历史");
        window.UpdateLayout();

        Invoke(window, "NavSettings");
        Invoke(window, "StorageDetailsButton");
        Assert.Single(window.GetVisualDescendants().OfType<StorageDetailsView>());
        Assert.True(Find<Button>(window, "BackButton").IsVisible);
        Screenshots.Capture(window, "02-storage-details");

        Invoke(window, "BackButton");
        Assert.Single(window.GetVisualDescendants().OfType<SettingsHomeView>());
        Assert.False(Find<Button>(window, "BackButton").IsVisible);

        Invoke(window, "NavSummaryNetwork");
        Assert.Single(window.GetVisualDescendants().OfType<SummaryNetworkHomeView>());
        Assert.Equal(MainSection.SummaryNetwork, app.Workbench.CurrentSection);
        window.Close();
    }

    /// <summary>Runs the named button's command directly, without a pointer click.</summary>
    private static void Invoke(Window window, string name)
    {
        var button = Find<Button>(window, name);
        Assert.True(button.IsEffectivelyEnabled, $"{name} is disabled");
        button.Command!.Execute(button.CommandParameter);
        window.UpdateLayout();
    }
}
