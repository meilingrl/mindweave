using Avalonia.Headless.XUnit;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>The course navigation path: Root → Menu → Content, and per-workspace runtime history.</summary>
public class NavigationTests
{
    [AvaloniaFact]
    public async Task First_run_asks_for_a_workspace_then_opens_new_exploration_over_its_home()
    {
        await using var app = DesktopHarness.Create();
        await app.StartAsync();

        var onboarding = Assert.IsType<OnboardingViewModel>(app.Root.Current);
        Assert.False(onboarding.Form.SubmitCommand.CanExecute(null));
        onboarding.Form.Name = "   ";
        Assert.False(onboarding.Form.SubmitCommand.CanExecute(null));
        onboarding.Form.Name = "  火车   历史 ";
        await onboarding.Form.SubmitCommand.ExecuteAsync(null);

        // The guide's last step (2026-11-17): 新探索, ready to ask; back is the workspace's home.
        Assert.Same(app.ShellPage, app.Root.Current);
        Assert.IsType<ViewModels.Conversations.NewConversationViewModel>(app.ShellPage.CurrentPage);
        app.ShellPage.GoBackCommand.Execute(null);
        var home = Assert.IsType<ExploreHomeViewModel>(app.ShellPage.CurrentPage);
        Assert.Equal("火车 历史", home.Title);
        Assert.False(app.ShellPage.GoBackCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Menu_switches_keep_each_sections_own_content_history()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("A");
        var shell = app.ShellPage;

        shell.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(shell.CurrentPage);
        settings.ShowStorageDetailsCommand.Execute(null);
        Assert.IsType<StorageDetailsViewModel>(shell.CurrentPage);
        Assert.True(shell.GoBackCommand.CanExecute(null));

        shell.ShowSectionCommand.Execute(MainSection.Explore);
        Assert.IsType<ExploreHomeViewModel>(shell.CurrentPage);
        Assert.False(shell.GoBackCommand.CanExecute(null));

        shell.ShowSectionCommand.Execute(MainSection.Settings);
        Assert.IsType<StorageDetailsViewModel>(shell.CurrentPage);

        shell.GoBackCommand.Execute(null);
        Assert.Same(settings, shell.CurrentPage);
        Assert.False(shell.GoBackCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Pushing_the_page_already_on_top_does_not_grow_history()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("A");

        app.Workbench.Navigate(new NavigationRequest(MainSection.Settings, StorageDetailsRoute.Instance));
        app.Workbench.Push(StorageDetailsRoute.Instance);
        app.Workbench.GoBack();

        Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        Assert.False(app.Workbench.CanGoBack);
    }

    /// <summary>
    /// Health check ui-vm-5: a link to Settings landed on whatever Settings page was last open, and the Workspaces page's link
    /// stacked a second Settings home. Links now land on the one home, and a Settings page already open is gone back to.
    /// </summary>
    [AvaloniaFact]
    public async Task Links_to_Settings_land_on_its_one_home_and_never_stack_a_page_twice()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("A");
        var shell = app.ShellPage;
        shell.ShowSectionCommand.Execute(MainSection.Settings);
        var home = Assert.IsType<SettingsHomeViewModel>(shell.CurrentPage);
        app.Workbench.Push(UsageStatisticsRoute.Instance);

        // From a new exploration with no model: its link goes to the home, not to the statistics left open.
        shell.ShowSectionCommand.Execute(MainSection.Explore);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var draft = Assert.IsType<ViewModels.Conversations.NewConversationViewModel>(app.Workbench.CurrentPage);
        draft.OpenSettingsCommand.Execute(null);
        Assert.Same(home, app.Workbench.CurrentPage);
        Assert.False(app.Workbench.CanGoBack);

        // From the Workspaces page: back to the same home, not a second one above it.
        shell.ManageWorkspacesCommand.Execute(null);
        var workspaces = Assert.IsType<WorkspacesViewModel>(app.Workbench.CurrentPage);
        workspaces.OpenModelSettings();
        Assert.Same(home, app.Workbench.CurrentPage);
        Assert.False(app.Workbench.CanGoBack);

        // A Settings page already in the history is gone back to: [home, Workspaces, statistics] + Workspaces = [home, Workspaces].
        shell.ManageWorkspacesCommand.Execute(null);
        app.Workbench.Push(UsageStatisticsRoute.Instance);
        shell.ManageWorkspacesCommand.Execute(null);
        Assert.IsType<WorkspacesViewModel>(app.Workbench.CurrentPage);
        app.Workbench.GoBack();
        Assert.Same(home, app.Workbench.CurrentPage);
        Assert.False(app.Workbench.CanGoBack);
    }

    [AvaloniaFact]
    public async Task Each_workspace_keeps_its_own_section_and_history_while_switching()
    {
        await using var app = DesktopHarness.Create();
        var first = await app.StartWithWorkspaceAsync("A");
        var shell = app.ShellPage;
        shell.ShowSectionCommand.Execute(MainSection.Settings);
        app.Workbench.Push(StorageDetailsRoute.Instance);

        shell.BeginCreateWorkspaceCommand.Execute(null);
        shell.NewWorkspace.Name = "B";
        await shell.NewWorkspace.SubmitCommand.ExecuteAsync(null);
        var second = app.Workbench.CurrentWorkspace!;
        Assert.NotEqual(first.Id, second.Id);
        Assert.False(shell.IsCreatingWorkspace);
        Assert.True(shell.IsExplore);
        shell.ShowSectionCommand.Execute(MainSection.SummaryNetwork);

        shell.SelectedWorkspace = first;
        Assert.True(shell.IsSettings);
        Assert.IsType<StorageDetailsViewModel>(shell.CurrentPage);

        shell.SelectedWorkspace = second;
        Assert.True(shell.IsSummaryNetwork);
        Assert.Equal(second, Assert.IsType<SummaryNetworkHomeViewModel>(shell.CurrentPage).Workspace);
    }

    [AvaloniaFact]
    public async Task Restart_restores_the_last_workspace_and_section_but_not_back_history()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("A");
        var shell = app.ShellPage;
        shell.BeginCreateWorkspaceCommand.Execute(null);
        shell.NewWorkspace.Name = "B";
        await shell.NewWorkspace.SubmitCommand.ExecuteAsync(null);
        shell.ShowSectionCommand.Execute(MainSection.Settings);
        app.Workbench.Push(StorageDetailsRoute.Instance);

        await app.RestartAsync();

        Assert.IsType<ShellViewModel>(app.Root.Current);
        Assert.Equal(["A", "B"], app.Workbench.Workspaces.Select(w => w.Name.Value));
        Assert.Equal("B", app.Workbench.CurrentWorkspace!.Name.Value);
        Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        Assert.False(app.Workbench.CanGoBack);
    }

    [AvaloniaFact]
    public async Task Invalid_new_workspace_name_is_reported_and_kept()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("A");
        var form = app.ShellPage.NewWorkspace;

        form.Name = new string('长', WorkspaceName.MaxLength + 1);
        await form.SubmitCommand.ExecuteAsync(null);

        Assert.NotNull(form.Error);
        Assert.Equal(WorkspaceName.MaxLength + 1, form.Name.Length);
        Assert.Single(app.Workbench.Workspaces);
    }
}
