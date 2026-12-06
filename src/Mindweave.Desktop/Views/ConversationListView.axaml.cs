using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.Views;

/// <summary>
/// The sidebar's conversations: the branch tree's rows with their menus and inline rename, and the selection gestures
/// (C3-2). Esc, which clears the selection from anywhere in the shell, stays with <see cref="ShellView"/>.
/// </summary>
public sealed partial class ConversationListView : UserControl
{
    private ConversationListViewModel? _list;

    /// <summary>Set while <see cref="TabFromRow"/> moves the focus from row to row, so the move is not taken for an entry.</summary>
    private bool _tabbingInside;

    /// <summary>Set while the window handles a press of Tab: only then is a row's focus an entry by Tab.</summary>
    private bool _tabKey;

    private TopLevel? _top;

    public ConversationListView()
    {
        InitializeComponent();

        // Multi-select (requirements v0.12 §8.2): a modified click on a row is taken before the row's button sees it,
        // so it selects instead of opening.
        ConversationList.AddHandler(PointerPressedEvent, OnRowPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ConversationList.AddHandler(KeyDownEvent, OnRowKeyDown, Avalonia.Interactivity.RoutingStrategies.Bubble);
        ConversationList.AddHandler(GotFocusEvent, OnRowGotFocus, Avalonia.Interactivity.RoutingStrategies.Bubble);

        // A double click on a row renames it (the first click has opened it). The row's button handles the presses, so the
        // gesture is listened for with handled events too.
        ConversationList.AddHandler(InputElement.DoubleTappedEvent, OnRowDoubleTapped, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        DataContextChanged += (_, _) => WatchList(DataContext as ConversationListViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _top?.AddHandler(KeyDownEvent, OnWindowKeyDone, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _top?.RemoveHandler(KeyDownEvent, OnWindowKeyDone);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e) => _tabKey = e.Key == Key.Tab;

    private void OnWindowKeyDone(object? sender, KeyEventArgs e) => _tabKey = false;

    private void WatchList(ConversationListViewModel? list)
    {
        if (ReferenceEquals(list, _list))
        {
            return;
        }

        if (_list is not null)
        {
            _list.RenameStarted -= OnRenameStarted;
            _list.RenameEnded -= OnRenameEnded;
        }

        _list = list;
        if (list is not null)
        {
            list.RenameStarted += OnRenameStarted;
            list.RenameEnded += OnRenameEnded;
        }
    }

    // ── A row's context menu and its inline rename (2026-11-10) ──────────────────────────────────────────────────────

    /// <summary>Not while rows are selected (the bar acts on them), and not on a row being renamed.</summary>
    private void OnRowMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (MenuRow(sender)?.DataContext is not ConversationItemViewModel || _list?.OffersRowMenu != true)
        {
            e.Cancel = true;
        }
    }

    /// <summary>While its menu is open the row keeps a hover tint, so it is clear which conversation the menu acts on.</summary>
    private void OnRowMenuOpened(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => MenuRow(sender)?.Classes.Set("menu-open", true);

    private void OnRowMenuClosed(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => MenuRow(sender)?.Classes.Set("menu-open", false);

    /// <summary>
    /// On the focused row: → unfolds and ← folds its branches (D-059). Shift+F10 asks for the row's menu, as on Windows
    /// and Linux; the platform's own gesture (the menu key) is handled by Avalonia. Only Shift+F10 is added here, so a
    /// platform that has both does not open the menu twice.
    /// </summary>
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Left or Key.Right && _list is { } list
            && e.Source is Button { ContextMenu: not null, DataContext: ConversationItemViewModel { HasBranches: true } item })
        {
            list.Fold(item, e.Key == Key.Left);
            e.Handled = true;
            return;
        }

        if (!e.Handled && e.Key is Key.PageDown or Key.PageUp && e.KeyModifiers == KeyModifiers.None
            && e.Source is Button { ContextMenu: not null, DataContext: ConversationItemViewModel } paged && PageFromRow(paged, e.Key == Key.PageDown))
        {
            e.Handled = true;
            return;
        }

        if (!e.Handled && e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift && _list is { } rows
            && e.Source is Button { ContextMenu: not null, DataContext: ConversationItemViewModel from } && TabFromRow(rows, from, e.KeyModifiers))
        {
            e.Handled = true;
            return;
        }

        if (e.Handled || e.Key != Key.F10 || e.KeyModifiers != KeyModifiers.Shift || e.Source is not Button { ContextMenu: not null } row
            || row.DataContext is not ConversationItemViewModel)
        {
            return;
        }

        if (Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration.OpenContextMenu.Any(g => g.Matches(e)) == true)
        {
            return;
        }

        row.RaiseEvent(new ContextRequestedEventArgs());
        e.Handled = true;
    }

    /// <summary>
    /// A double click on a row's title starts its rename, as 改名 in its menu does. Not while rows are selected or in the
    /// 选择 mode (a click there ticks rows), and not with a modifier (a modified click selects).
    /// </summary>
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_list?.OffersRowMenu != true || e.KeyModifiers != KeyModifiers.None || IsOnFoldToggle(e.Source)
            || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not { } row || !row.Classes.Contains("nav")
            || row.DataContext is not ConversationItemViewModel { IsRenaming: false } item)
        {
            return;
        }

        _list.BeginRenameRowCommand.Execute(item);
        e.Handled = true;
    }

    /// <summary>The row's box takes the focus with its text selected, once the menu that started it has closed.</summary>
    private void OnRenameStarted(object? sender, ConversationItemViewModel item) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (item.IsRenaming && RowPart<TextBox>(item, "RowRenameBox") is { } box)
                {
                    // Focused as by Tab, the box selects its whole text: typing replaces the old name.
                    box.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Background);

    /// <summary>Back to the row, so the keyboard user can go on from where they were (only if the box had the focus).</summary>
    private void OnRenameEnded(object? sender, ConversationItemViewModel item)
    {
        if (RowPart<TextBox>(item, "RowRenameBox") is { IsKeyboardFocusWithin: true })
        {
            Dispatcher.UIThread.Post(() => RowButton(item)?.Focus(NavigationMethod.Tab), DispatcherPriority.Background);
        }
    }

    /// <summary>Enter saves and Esc cancels; both stop here, so the row's button and the window's Esc never see them.</summary>
    private void OnRenameBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ConversationItemViewModel item || _list is null || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            _list.CommitRenameRowCommand.Execute(item);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _list.CancelRenameRowCommand.Execute(item);
            e.Handled = true;
        }
    }

    /// <summary>Leaving the box (a click elsewhere, Tab) saves, as file lists do.</summary>
    private void OnRenameBoxLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not ConversationItemViewModel { IsRenaming: true } item)
        {
            return;
        }

        // The box's own cut/copy/paste menu took the focus: still editing (to paste a name, say). The focus comes back
        // to the box when that menu closes, and leaving the box after that saves as usual.
        if (box.ContextFlyout is { IsOpen: true })
        {
            return;
        }

        _list?.CommitRenameRowCommand.Execute(item);
    }

    /// <summary>The row that holds <paramref name="menu"/> (asked before the menu is attached to it, too).</summary>
    private Button? MenuRow(object? menu) =>
        ConversationList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.ContextMenu is { } held && ReferenceEquals(held, menu));

    private T? RowPart<T>(ConversationItemViewModel item, string name)
        where T : Control =>
        ConversationList.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && ReferenceEquals(c.DataContext, item));

    /// <summary>
    /// Tab and Shift+Tab go from row to row in the list's order and then out of the list, as when every row was built. The
    /// list builds only the rows in view (2026-12-07): Tab alone would stop at the last row built, and once the list has
    /// scrolled its rows are no longer in the panel in their order.
    /// </summary>
    private bool TabFromRow(ConversationListViewModel list, ConversationItemViewModel from, KeyModifiers modifiers)
    {
        var back = modifiers == KeyModifiers.Shift;
        var index = list.VisibleRows.IndexOf(from);
        if (index < 0)
        {
            return false;
        }

        var next = index + (back ? -1 : 1);
        if (next >= 0 && next < list.VisibleRows.Count)
        {
            return FocusRow(list.VisibleRows[next], modifiers);
        }

        // Out of the list: the first tab stop after it in the window's order (the last before it, with Shift).
        return OutsideList(back) is { } outside && outside.Focus(NavigationMethod.Tab, modifiers);
    }

    /// <summary>Tab from before the list lands on its first row, Shift+Tab from after it on its last, as when every row was built.</summary>
    private void OnRowGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_tabbingInside || !_tabKey || e.NavigationMethod != NavigationMethod.Tab || _list is not { VisibleRows.Count: > 0 } list
            || e.Source is not Button { ContextMenu: not null, DataContext: ConversationItemViewModel row }
            || (e.OldFocusedElement as Visual)?.FindAncestorOfType<ItemsControl>() == ConversationList)
        {
            return;
        }

        // After the focus change has run its course: it brings the row it landed on into view last.
        var entry = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? list.VisibleRows[^1] : list.VisibleRows[0];
        var modifiers = e.KeyModifiers;
        if (!ReferenceEquals(row, entry))
        {
            Dispatcher.UIThread.Post(() => FocusRow(entry, modifiers), DispatcherPriority.Input);
        }
    }

    private bool FocusRow(ConversationItemViewModel item, KeyModifiers modifiers)
    {
        if (ShownRow(item) is null)
        {
            ConversationList.ScrollIntoView(item);
            ConversationList.UpdateLayout();
        }

        _tabbingInside = true;
        try
        {
            return ShownRow(item)?.Focus(NavigationMethod.Tab, modifiers) == true;
        }
        finally
        {
            _tabbingInside = false;
        }
    }

    /// <summary>
    /// Page Down and Page Up scroll the list by a page, as before. The panel lets go of a row scrolled out of view, so the
    /// focus moves to the nearest row in view instead of staying on one no longer built.
    /// </summary>
    private bool PageFromRow(Button row, bool down)
    {
        if (ConversationList.FindAncestorOfType<ScrollViewer>() is not { } scroller)
        {
            return false;
        }

        if (down)
        {
            scroller.PageDown();
        }
        else
        {
            scroller.PageUp();
        }

        scroller.UpdateLayout();
        if (row.IsEffectivelyVisible && row.IsAttachedToVisualTree() && InView(row, scroller))
        {
            row.Focus(NavigationMethod.Directional);
            return true;
        }

        var shown = ConversationList.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("nav") && b.IsEffectivelyVisible && InView(b, scroller))
            .OrderBy(b => b.TranslatePoint(default, scroller)?.Y ?? 0)
            .ToList();
        var target = down ? shown.FirstOrDefault() : shown.LastOrDefault();
        target?.Focus(NavigationMethod.Directional);
        return true;
    }

    private static bool InView(Control control, ScrollViewer scroller) =>
        control.TranslatePoint(default, scroller) is { } top && top.Y >= -0.5 && top.Y + control.Bounds.Height <= scroller.Viewport.Height + 0.5;

    private InputElement? OutsideList(bool back)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return null;
        }

        var all = top.GetVisualDescendants().ToList();
        var start = all.IndexOf(ConversationList);
        var end = start + ConversationList.GetVisualDescendants().Count();
        var stops = (back ? all.Take(start).Reverse() : all.Skip(end + 1)).OfType<InputElement>();
        return stops.FirstOrDefault(e => e is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } && KeyboardNavigation.GetIsTabStop(e));
    }

    private Button? ShownRow(ConversationItemViewModel item) =>
        ConversationList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("nav") && ReferenceEquals(b.DataContext, item) && b.IsEffectivelyVisible);

    private Button? RowButton(ConversationItemViewModel item) =>
        ConversationList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("nav") && ReferenceEquals(b.DataContext, item));

    /// <summary>Whether the pointer is on a row's fold chevron (anything inside it, up to the row's button).</summary>
    private static bool IsOnFoldToggle(object? source)
    {
        for (var visual = source as Visual; visual is not null and not Button; visual = visual.GetVisualParent())
        {
            if (visual is Border { Name: "FoldToggle" })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The modifier that adds a row to the selection: Cmd on macOS (where Ctrl click is a right click), Ctrl elsewhere.</summary>
    internal static KeyModifiers ToggleModifier => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_list is not { } list
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || (e.Source as StyledElement)?.DataContext is not ConversationItemViewModel item)
        {
            return;
        }

        // The chevron after the title folds or unfolds, and the row does not open (D-059). Taken here, before the row's
        // button sees the press; a second press of a double click folds back and does not rename.
        if (IsOnFoldToggle(e.Source))
        {
            list.Fold(item, !item.IsFolded);
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            list.SelectRange(item);
            e.Handled = true;
        }
        else if (e.KeyModifiers.HasFlag(ToggleModifier))
        {
            list.Toggle(item);
            e.Handled = true;
        }
    }
}
