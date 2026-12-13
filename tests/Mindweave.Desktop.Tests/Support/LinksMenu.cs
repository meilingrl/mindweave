using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>The network toolbar's 关联 menu (2026-11-16): 建议关联 and 显示／隐藏关联, opened by a real click on its button.</summary>
internal static class LinksMenu
{
    public static Button Button(Window window) => Find<Button>(window, "LinksMenuButton");

    /// <summary>Clicks the 关联 button and returns its menu, open and laid out.</summary>
    public static MenuFlyout Open(Window window)
    {
        window.UpdateLayout();
        UiInput.Click(window, Button(window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var flyout = Assert.IsType<MenuFlyout>(Button(window).Flyout);
        Assert.True(flyout.IsOpen);
        return flyout;
    }

    /// <summary>A shown entry of the open menu.</summary>
    public static MenuItem Entry(Window window, string name) =>
        window.GetVisualDescendants().OfType<MenuItem>().Single(m => m.Name == name && m.IsEffectivelyVisible);

    /// <summary>Whether the open menu shows the entry.</summary>
    public static bool Shows(Window window, string name) =>
        window.GetVisualDescendants().OfType<MenuItem>().Any(m => m.Name == name && m.IsEffectivelyVisible);

    /// <summary>Opens the menu and clicks an entry (which closes it).</summary>
    public static void Choose(Window window, string name)
    {
        Open(window);
        UiInput.Click(window, Entry(window, name));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    public static void Close(Window window)
    {
        (Button(window).Flyout as MenuFlyout)?.Hide();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    /// <summary>Asks through the toolbar's menu with the model naming these pairs (by short names), and waits for them on the network.</summary>
    public static async Task SuggestAsync(DesktopHarness app, Window window, SummaryNetworkHomeViewModel network, params (string A, string B, string? Note, string? Reason)[] pairs)
    {
        await SettledAsync(network);
        var named = pairs.Select(p => (NameOf(network, p.A), NameOf(network, p.B), p.Note, p.Reason)).ToArray();
        app.Client.LinkSuggestionAnswer = r => FakeChatClient.PairsByName(r, named);
        LinksMenu.Choose(window, "SuggestLinksMenuItem");
        await UiWait.UntilAsync(() => network.Suggestions!.Items.Count == pairs.Length && !network.Suggestions.IsRunning);
        await UiWait.UntilAsync(() => network.SuggestionsReloaded.IsCompleted && network.SuggestionEdges.Count == (network.LinksHidden ? 0 : pairs.Length));
        window.UpdateLayout();
    }

    /// <summary>The network and its suggestions loaded, and their last reload done.</summary>
    public static async Task SettledAsync(SummaryNetworkHomeViewModel network)
    {
        await network.Loaded;
        await network.Suggestions!.Loaded;
        await UiWait.UntilAsync(() => network.SuggestionsReloaded.IsCompleted);
    }

    /// <summary>The name the network shows for the summary with <paramref name="shortTitle"/>.</summary>
    public static string NameOf(SummaryNetworkHomeViewModel network, string shortTitle) => network.Nodes.Single(n => n.ShortTitle == shortTitle).DisplayName;
}
