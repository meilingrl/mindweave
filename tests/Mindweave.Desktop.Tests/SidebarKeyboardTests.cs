using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The sidebar builds only the rows in view (2026-12-07, performance-3). A long list must still be walked by the keyboard
/// as before: Tab and Shift+Tab go row by row past the rows not yet built, scrolling each into view.
/// </summary>
public class SidebarKeyboardTests
{
    [AvaloniaFact]
    public async Task Tab_walks_every_row_of_a_long_sidebar_and_back()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 600);
        var list = await SeedAsync(app, window);
        Assert.True(Rows(window).Count() < 80, "The window shows only part of the list.");

        Rows(window).First(r => ReferenceEquals(r.DataContext, list.Items[0])).Focus(NavigationMethod.Tab);
        var forward = Walk(window, list, PhysicalKey.Tab, RawInputModifiers.None);
        Assert.Equal(list.Items.Select(i => i.Id), forward);

        var back = Walk(window, list, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal(list.Items.Reverse().Select(i => i.Id), back);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Arrow_keys_keep_the_focus_and_page_keys_scroll_a_page()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 600);
        var list = await SeedAsync(app, window);
        var scroller = Find<ItemsControl>(window, "ConversationList").FindAncestorOfType<ScrollViewer>()!;

        // As with the panel that built every row: the arrows, Home and End move nothing (← and → fold only a row with
        // branches, FoldUiTests).
        Rows(window).First(r => ReferenceEquals(r.DataContext, list.Items[5])).Focus(NavigationMethod.Tab);
        foreach (var key in new[] { Key.Down, Key.Down, Key.Up, Key.Left, Key.Right, Key.End, Key.Home })
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            Settle(window);
            Assert.Same(list.Items[5], Assert.IsType<Button>(window.FocusManager?.GetFocusedElement()).DataContext);
            Assert.Equal(0, scroller.Offset.Y);
        }

        // Page Down and Page Up scroll by a page; the focus goes to the nearest row in view.
        window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
        Settle(window);
        Assert.True(scroller.Offset.Y > scroller.Viewport.Height / 2);
        var below = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Contains(below, Rows(window));
        window.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.None, null);
        Settle(window);
        Assert.Equal(0, scroller.Offset.Y);
        Assert.Contains(Assert.IsType<Button>(window.FocusManager?.GetFocusedElement()), Rows(window));
        window.Close();
    }

    private static async Task<ConversationListViewModel> SeedAsync(DesktopHarness app, Window window)
    {
        var workspace = await app.StartWithWorkspaceAsync("长列表");
        var store = app.Services.GetRequiredService<IConversationStore>();
        await PerfSeed.FillAsync(store, workspace.Id, new PerfShape(80, 1, 200, 0, 0), CancellationToken.None);
        var list = app.ShellPage.Conversations;
        await list.ReloadNow();
        await UiWait.UntilAsync(() => list.Items.Count == 80);
        Settle(window);
        return list;
    }

    /// <summary>The rows the focus lands on, in order, until it leaves the list; each is in view when focused.</summary>
    private static List<ConversationId> Walk(Window window, ConversationListViewModel list, PhysicalKey key, RawInputModifiers modifiers)
    {
        var scroller = Find<ItemsControl>(window, "ConversationList").FindAncestorOfType<ScrollViewer>()!;
        var reached = new List<ConversationId>();
        for (var step = 0; step < list.Items.Count * 3; step++)
        {
            if (window.FocusManager?.GetFocusedElement() is Button { DataContext: ConversationItemViewModel item } row && row.Classes.Contains("nav"))
            {
                if (reached.Count == 0 || reached[^1] != item.Id)
                {
                    reached.Add(item.Id);
                    var top = row.TranslatePoint(default, scroller)!.Value.Y;
                    Assert.InRange(top, -1, scroller.Viewport.Height - row.Bounds.Height + 1);
                }
            }
            else if (reached.Count > 0 && (window.FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ItemsControl>() is not { Name: "ConversationList" })
            {
                break;
            }

            window.KeyPress(Key.Tab, modifiers, key, null);
            Settle(window);
        }

        return reached;
    }

    private static IEnumerable<Button> Rows(Window window) =>
        Find<ItemsControl>(window, "ConversationList").GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("nav") && b.IsEffectivelyVisible);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
