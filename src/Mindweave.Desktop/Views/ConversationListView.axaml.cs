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

    public ConversationListView()
    {
        InitializeComponent();

        // Multi-select (requirements v0.12 §8.2): a modified click on a row is taken before the row's button sees it,
        // so it selects instead of opening.
        ConversationList.AddHandler(PointerPressedEvent, OnRowPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ConversationList.AddHandler(KeyDownEvent, OnRowKeyDown, Avalonia.Interactivity.RoutingStrategies.Bubble);

        // A double click on a row renames it (the first click has opened it). The row's button handles the presses, so the
        // gesture is listened for with handled events too.
        ConversationList.AddHandler(InputElement.DoubleTappedEvent, OnRowDoubleTapped, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        DataContextChanged += (_, _) => WatchList(DataContext as ConversationListViewModel);
    }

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
