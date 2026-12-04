using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Quotes;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// Quoting from outside while Mindweave runs (requirements §10.11.1, architecture §18.3): the global shortcut, the box near the
/// pointer, the menu-bar item with the waiting quotes, its panel, and the item's "Open Mindweave" and "Quit". It works with the
/// services of the view the window shows and follows them when they are replaced (<see cref="Rebind"/>: a language switch, an
/// in-app restore).
/// </summary>
internal sealed class OutsideQuoting : IDisposable
{
    private readonly Func<IServiceProvider> _view;
    private readonly Action _showWindow;
    private readonly NativeMenuItem _waiting = new() { IsEnabled = false };
    private readonly NativeMenuItem _ask = new();
    private readonly NativeMenuItem _shortcutLine = new() { IsEnabled = false };
    private readonly NativeMenuItem _open = new();
    private readonly NativeMenuItem _quit = new();
    private TrayIcon? _item;
    private IServiceProvider? _boundView;
    private IPendingQuotes? _quotes;
    private IGlobalShortcut? _shortcut;
    private ISelectionReader? _reader;
    private QuoteBoxWindow? _box;
    private QuotePanelWindow? _panel;
    private bool _started;

    /// <param name="view">The services of the view the window shows now.</param>
    /// <param name="showWindow">Brings the main window forward, shown again if it was closed.</param>
    public OutsideQuoting(Func<IServiceProvider> view, Action showWindow)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(showWindow);
        _view = view;
        _showWindow = showWindow;
        _ask.Command = new RelayCommand(OpenPanel);
        _open.Command = new RelayCommand(_showWindow);
        _quit.Command = new RelayCommand(Quit);
    }

    /// <summary>The shortcut in use (until Settings can change it, the default).</summary>
    public Shortcut Shortcut { get; private set; } = Shortcut.Default;

    public ShortcutRegistration Registration { get; private set; } = ShortcutRegistration.NotAvailable;

    /// <summary>The box near the pointer while it is open; for tests.</summary>
    internal QuoteBoxWindow? Box => _box;

    /// <summary>The panel while it is open; for tests.</summary>
    internal QuotePanelWindow? Panel => _panel;

    /// <summary>The item's menu; for tests.</summary>
    internal NativeMenu? Menu => _item?.Menu;

    /// <summary>The session's services are ready (at startup, and after a restore): start, or take up the new ones.</summary>
    public void Ready()
    {
        if (_started)
        {
            Rebind();
        }
        else
        {
            _started = true;
            Start();
        }
    }

    /// <summary>Puts the item in the menu bar and registers the shortcut, when this platform has both (macOS).</summary>
    public void Start()
    {
        if (!_view().GetRequiredService<IGlobalShortcut>().IsAvailable)
        {
            return;
        }

        _item = new TrayIcon
        {
            Menu = [_waiting, _ask, new NativeMenuItemSeparator(), _shortcutLine, new NativeMenuItemSeparator(), _open, _quit],
        };
        MacOSProperties.SetIsTemplateIcon(_item, true);

        // Texts and icon first: the native item takes them when it is attached, and refuses an empty tooltip.
        Rebind();
        if (Avalonia.Application.Current is { } app)
        {
            TrayIcon.SetIcons(app, [_item]);
        }
    }

    /// <summary>
    /// Takes up the services of the view shown now: its waiting quotes and, after a restore, its shortcut and selection
    /// reader. The item's text is written again, in the language now in use. A box or panel opened on an earlier view closes
    /// (the panel keeps its notes): it works with that view's pages, which are gone, and speaks its language.
    /// </summary>
    public void Rebind()
    {
        var view = _view();
        if (_boundView is not null && !ReferenceEquals(view, _boundView))
        {
            _box?.Close();
            _panel?.Close();
        }

        _boundView = view;
        var quotes = view.GetRequiredService<IPendingQuotes>();
        if (!ReferenceEquals(quotes, _quotes))
        {
            if (_quotes is not null)
            {
                _quotes.Changed -= OnQuotesChanged;
            }

            _quotes = quotes;
            quotes.Changed += OnQuotesChanged;
            _ = quotes.LoadAsync(CancellationToken.None);
        }

        var shortcut = view.GetRequiredService<IGlobalShortcut>();
        if (!ReferenceEquals(shortcut, _shortcut))
        {
            if (_shortcut is not null)
            {
                _shortcut.Pressed -= OnPressed;
            }

            _shortcut = shortcut;
            shortcut.Pressed += OnPressed;
            Registration = shortcut.Register(Shortcut);
        }

        var reader = view.GetRequiredService<ISelectionReader>();
        if (!ReferenceEquals(reader, _reader))
        {
            _reader = reader;
            reader.KeepReady();
        }

        UpdateItem();
    }

    /// <summary>The shortcut was pressed in another application: read its selection and show the box near the pointer.</summary>
    internal void OnPressed(object? sender, EventArgs e)
    {
        _box?.Close();
        var view = _view();
        var reader = view.GetRequiredService<ISelectionReader>();
        var reading = reader.Read();
        var box = new QuoteBoxViewModel(reading, view.GetRequiredService<IPendingQuotes>(), reader);
        var window = new QuoteBoxWindow { DataContext = box };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_box, window))
            {
                _box = null;
            }

            // Back to where the text was, unless the system's own permission prompt is up.
            if (reading.Failure != SelectionFailure.NoApplication && !box.AskedForAccess)
            {
                reader.ReturnToSource();
            }
        };
        _box = window;
        window.ShowNear(PointerLocation.Current(window.Screens) ?? Centre(window.Screens));
    }

    /// <summary>Opens the panel, or brings it forward when it is open.</summary>
    public void OpenPanel()
    {
        if (_panel is { } open)
        {
            open.Activate();
            return;
        }

        var view = _view();
        var panel = new QuotePanelViewModel(
            view.GetRequiredService<IPendingQuotes>(),
            view.GetRequiredService<IConversations>(),
            view.GetRequiredService<Workbench>(),
            view.GetRequiredService<IUiDispatcher>(),
            Shortcut,
            Opened);
        var window = new QuotePanelWindow { DataContext = panel };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_panel, window))
            {
                _panel = null;
            }
        };
        _panel = window;
        window.Show();
        window.Activate();
    }

    public void Dispose()
    {
        if (_quotes is not null)
        {
            _quotes.Changed -= OnQuotesChanged;
        }

        if (_shortcut is not null)
        {
            _shortcut.Pressed -= OnPressed;
            _shortcut.Unregister();
        }

        _box?.Close();
        _panel?.Close();
        _item?.Dispose();
    }

    /// <summary>The panel's question was accepted: the main window comes to its conversation.</summary>
    private void Opened(WorkspaceId workspace, ConversationId conversation)
    {
        _panel?.Close();
        _showWindow();
        var workbench = _view().GetRequiredService<Workbench>();
        if (workbench.CurrentWorkspace?.Id != workspace)
        {
            workbench.SwitchWorkspace(workspace);
        }

        workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(conversation)));
    }

    /// <summary>"Quit" in the item: the exit of requirements §9.2, whose questions are asked in the main window.</summary>
    private void Quit()
    {
        _showWindow();
        _view().GetRequiredService<ExitCoordinator>().InterceptClose();
    }

    private void OnQuotesChanged(object? sender, EventArgs e) => _view().GetRequiredService<IUiDispatcher>().Post(UpdateItem);

    private void UpdateItem()
    {
        // Every line is written each time, so the item follows a language switch like the window does.
        var waiting = _quotes?.Count ?? 0;
        _waiting.Header = UiText.MenuQuotesWaiting(waiting);
        _ask.Header = UiText.MenuAsk;
        _ask.IsEnabled = waiting > 0;
        _shortcutLine.Header = Registration == ShortcutRegistration.Taken ? UiText.MenuShortcutTaken(Shortcut) : UiText.MenuShortcut(Shortcut);
        _open.Header = UiText.MenuOpen;
        _quit.Header = UiText.MenuQuit;
        if (_item is not null)
        {
            _item.ToolTipText = UiText.MenuBarName;
            _item.Icon = MenuBarIcon.For(waiting);
        }
    }

    private static PixelPoint Centre(Screens screens) => screens.Primary?.WorkingArea.Center ?? default;
}
