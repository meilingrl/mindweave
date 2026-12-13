using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Preferences;
using Mindweave.Application.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A view provider is replaced while the services live on (bilingual-ui.md §6.3): every view-layer singleton that
/// listens to a service stops listening when its view is disposed, so a rebuilt view leaves no handler behind and an
/// answer that ends afterwards is announced once.
/// </summary>
public class ViewRebuildTests
{
    [AvaloniaFact]
    public async Task Rebuild_leaves_service_handler_counts_unchanged()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        var root = app.Session.Root;
        var before = EventHandlers.HandlerCounts(root);

        var first = CompositionRoot.BuildView(root);
        Compose(first);
        var oneView = EventHandlers.HandlerCounts(root);

        // A view listens to the services at all: otherwise this test would prove nothing.
        Assert.Contains(oneView, p => p.Value > before.GetValueOrDefault(p.Key));

        await first.DisposeAsync();
        EventHandlers.AssertSame(before, EventHandlers.HandlerCounts(root));

        var second = CompositionRoot.BuildView(root);
        Compose(second);
        EventHandlers.AssertSame(oneView, EventHandlers.HandlerCounts(root));
        await second.DisposeAsync();
        EventHandlers.AssertSame(before, EventHandlers.HandlerCounts(root));
    }

    [AvaloniaFact]
    public async Task One_toast_and_one_sound_after_a_rebuild()
    {
        await using var scene = await NewsHintScene.StartAsync();
        var app = scene.App;
        await app.Services.GetRequiredService<INewsAlerts>().SetSoundAsync(true, CancellationToken.None);
        var oldNews = scene.News;

        // The view is rebuilt on the same services, then opens the same workspace (the switch's replay stands in here).
        var workspaces = await app.Services.GetRequiredService<WorkspaceService>().ListAsync(CancellationToken.None);
        var old = app.Session.ReplaceView();
        old.GetRequiredService<Workbench>().ReleaseAll();
        app.Workbench.Initialize(workspaces, null);
        app.Services.GetRequiredService<IRootNavigator>().Show(app.ShellPage);
        app.ShellPage.SelectedWorkspace = scene.HighSpeed;
        await UiWait.UntilAsync(() => app.Workbench.CurrentWorkspace?.Id == scene.HighSpeed.Id);
        Assert.NotSame(oldNews, scene.News);
        await old.DisposeAsync();

        await scene.AnswerAsync(scene.Trains, "火车是怎么发明的？");
        await scene.SettledAsync();
        await oldNews.Loaded;
        await oldNews.Alerting;
        await scene.News.Alerting;

        Assert.Equal(scene.Trains.Id, Assert.Single(scene.News.Toasts).Workspace);
        Assert.Empty(oldNews.Toasts);
        Assert.Equal(1, app.Sound.Played);
        scene.Window.Close();
    }

    /// <summary>
    /// The window keeps only window-level things (bilingual-ui.md §6.7): a replaced view gets a new root view in the same
    /// window, at the same size, and the old root view leaves the window.
    /// </summary>
    [AvaloniaFact]
    public async Task RootView_is_replaced_and_window_is_kept()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1000, 700);
        await app.StartWithWorkspaceAsync("火车");
        window.UpdateLayout();
        var before = Assert.IsType<Views.RootView>(window.Content);
        Assert.Same(app.Root, before.DataContext);
        var bounds = window.Bounds;

        var old = app.Session.ReplaceView();
        old.GetRequiredService<Workbench>().ReleaseAll();
        await old.DisposeAsync();
        window.UpdateLayout();

        var after = Assert.IsType<Views.RootView>(window.Content);
        Assert.NotSame(before, after);
        Assert.Same(app.Root, after.DataContext);
        Assert.Same(app.Root, window.DataContext);
        Assert.Null(before.Parent);
        Assert.True(window.IsVisible);
        Assert.Equal(bounds, window.Bounds);
        Assert.Equal(1000, window.Width);
        Assert.Equal(700, window.Height);
        window.Close();
    }

    /// <summary>Makes every view-layer singleton, as showing the window and starting would.</summary>
    private static void Compose(IServiceProvider view)
    {
        view.GetRequiredService<AppStartup>();
        view.GetRequiredService<RootViewModel>();
        view.GetRequiredService<ShellViewModel>();
        view.GetRequiredService<ConversationListViewModel>();
        view.GetRequiredService<WorkspaceNewsViewModel>();
    }
}
