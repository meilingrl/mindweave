using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Mindweave.Application.Preferences;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

public sealed partial class ShellView : UserControl
{
    /// <summary>The page always keeps at least this much width: a narrow window narrows the sidebar, not the content.</summary>
    public const double MinContentWidth = 480;

    /// <summary>The badge's one pulse when the count grows (2026-11-10): short, once, never looping.</summary>
    internal static readonly TimeSpan PulseDuration = TimeSpan.FromMilliseconds(600);

    private KeyBinding? _toggleSidebar;
    private double? _dragStartX;
    private double _dragStartWidth;
    private WorkspaceNewsViewModel? _news;

    public ShellView()
    {
        InitializeComponent();
        AttachHints();
        SidebarSplitter.PointerPressed += OnSplitterPressed;
        SidebarSplitter.PointerMoved += OnSplitterMoved;
        SidebarSplitter.PointerReleased += OnSplitterReleased;
        SidebarSplitter.PointerCaptureLost += (_, _) => EndDrag();

        // Esc clears the sidebar's selection: listened for on the window (see OnAttachedToVisualTree).
        DataContextChanged += (_, _) => WatchNews(ViewModel?.WorkspaceNews);

        // A new page fades in rising 4 px instead of replacing the old one in a single frame (2026-11-10 polish).
        PageHost.PropertyChanged += (_, e) =>
        {
            if (e.Property == ContentControl.ContentProperty && e.OldValue is not null && e.NewValue is not null && Motion.Enabled)
            {
                _ = Motion.Play(PageHost, AppearMotion.Page);
            }
        };
    }

    /// <summary>Set while the switcher's badge pulses (tests).</summary>
    internal bool IsPulsing => Header.IsPulsing;

    /// <summary>How many times the switcher's badge has started to pulse (tests).</summary>
    internal int PulsesStarted => Header.PulsesStarted;

    /// <summary>The pop-up hints are held while the pointer is on them, and kept to what the window has room for (the switcher's badge watches its own count).</summary>
    private void WatchNews(WorkspaceNewsViewModel? news)
    {
        _news = news;
        FitHints();
    }

    /// <summary>A hint under the pointer stays; it gets its full time again once the pointer leaves.</summary>
    private void OnToastPointerEntered(object? sender, PointerEventArgs e) => HoldToast(sender, held: true);

    private void OnToastPointerExited(object? sender, PointerEventArgs e) => HoldToast(sender, held: false);

    private void HoldToast(object? sender, bool held)
    {
        if ((sender as StyledElement)?.DataContext is WorkspaceToastViewModel toast)
        {
            _news?.Hold(toast, held);
        }
    }

    /// <summary>
    /// Cmd/Ctrl+Shift+R toggles focused reading. Esc leaves it, then clears a sidebar selection on the
    /// next press. Let dialogs, previews and the attachment viewer take their own shortcuts first.
    /// </summary>
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var shortcut = e.Key == Key.R && e.KeyModifiers == (KeyModifiers.Shift | (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control));
        if ((!shortcut && (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)) || !IsEffectivelyVisible || ViewModel is not { } shell)
        {
            return;
        }

        var top = TopLevel.GetTopLevel(this);
        var focused = top?.FocusManager?.GetFocusedElement() as Visual;
        if ((focused is not null && focused != top && !this.IsVisualAncestorOf(focused)) || shell.ConversationPage?.AttachmentViewer.IsOpen == true)
        {
            return;
        }

        if (shell.IsFocusedReading || (shortcut && shell.ConversationPage is { IsMissing: false, IsRenaming: false }))
        {
            shell.ToggleFocusedReadingCommand.Execute(null);
            e.Handled = true;
        }
        else if (!shortcut && shell.Conversations.ShowsSelectionBar)
        {
            shell.Conversations.ClearSelection();
            e.Handled = true;
        }
    }

    private ShellViewModel? ViewModel => DataContext as ShellViewModel;

    /// <summary>
    /// Caps the sidebar at what the window can spare. Only the shown width is capped: the stored width stays, so the
    /// sidebar widens again when the window does.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        // Set before the children are measured, so a resized window lays out once with the cap in place.
        var cap = double.IsFinite(availableSize.Width) ? Math.Max(SidebarLayout.MinWidth, availableSize.Width - MinContentWidth) : double.PositiveInfinity;
        if (Sidebar.MaxWidth != cap)
        {
            Sidebar.MaxWidth = cap;
        }

        return base.MeasureOverride(availableSize);
    }

    /// <summary>The collapse shortcut works wherever the focus is in the window, so it is bound on the window itself.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            _toggleSidebar = new KeyBinding
            {
                Gesture = new KeyGesture(Key.B, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control),
                Command = new ToggleSidebar(this),
            };
            top.KeyBindings.Add(_toggleSidebar);
            top.AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Bubble);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_toggleSidebar is not null && TopLevel.GetTopLevel(this) is { } top)
        {
            top.KeyBindings.Remove(_toggleSidebar);
            top.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        }

        _toggleSidebar = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is not { } shell || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragStartX = e.GetPosition(this).X;

        // From the width shown, which a narrow window may cap below the stored one.
        _dragStartWidth = Math.Min(shell.SidebarWidth, Sidebar.MaxWidth);
        e.Pointer.Capture(SidebarSplitter);
        SidebarSplitter.Classes.Set("dragging", true);
        e.Handled = true;
    }

    private void OnSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartX is { } start && ViewModel is { } shell)
        {
            // The view model keeps the width within its bounds; the window's cap applies as well.
            shell.SidebarWidth = Math.Min(_dragStartWidth + (e.GetPosition(this).X - start), Sidebar.MaxWidth);
            e.Handled = true;
        }
    }

    private void OnSplitterReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragStartX is not null)
        {
            e.Pointer.Capture(null);
            EndDrag();
            e.Handled = true;
        }
    }

    private void EndDrag()
    {
        if (_dragStartX is null)
        {
            return;
        }

        _dragStartX = null;
        SidebarSplitter.Classes.Set("dragging", false);
        ViewModel?.CommitSidebarWidth();
    }

    /// <summary>Routes the window's shortcut to whichever shell view model this view shows.</summary>
    private sealed class ToggleSidebar(ShellView view) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => view.ViewModel is not null && view.IsEffectivelyVisible;

        public void Execute(object? parameter) => view.ViewModel?.ToggleSidebarCommand.Execute(null);
    }
}
