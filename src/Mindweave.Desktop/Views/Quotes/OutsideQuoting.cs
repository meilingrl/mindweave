using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Resources;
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
    private QuotingShortcut? _shortcut;
    private ISelectionReader? _reader;
    private QuoteBoxWindow? _box;
    private QuotePanelWindow? _panel;
    private Avalonia.Platform.IPlatformSettings? _platformSettings;
    private bool _started;
    private bool _capturing;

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

    /// <summary>The shortcut in use: the one chosen in Settings, or the default.</summary>
    public Shortcut Shortcut => _shortcut?.Current ?? Shortcut.Default;

    public ShortcutRegistration Registration => _shortcut?.Registration ?? ShortcutRegistration.NotAvailable;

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

    /// <summary>
    /// Puts the item in the menu bar (macOS) or the notification area (Windows) and registers the shortcut, when this platform
    /// has both. On Windows a left click opens the main window and a right click shows the menu, as Windows users expect; the
    /// icon is drawn again when the taskbar turns light or dark.
    /// </summary>
    public void Start()
    {
        if (!_view().GetRequiredService<QuotingShortcut>().IsAvailable)
        {
            return;
        }

        _item = new TrayIcon
        {
            Menu = [_waiting, _ask, new NativeMenuItemSeparator(), _shortcutLine, new NativeMenuItemSeparator(), _open, _quit],
        };
        MacOSProperties.SetIsTemplateIcon(_item, true);
        if (OperatingSystem.IsWindows())
        {
            _item.Clicked += OnItemClicked;
            if (Avalonia.Application.Current?.PlatformSettings is { } settings)
            {
                _platformSettings = settings;
                settings.ColorValuesChanged += OnColoursChanged;
            }
        }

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

        var shortcut = view.GetRequiredService<QuotingShortcut>();
        if (!ReferenceEquals(shortcut, _shortcut))
        {
            if (_shortcut is not null)
            {
                _shortcut.Pressed -= OnPressed;
                _shortcut.Changed -= OnShortcutChanged;
            }

            _shortcut = shortcut;
            shortcut.Pressed += OnPressed;
            shortcut.Changed += OnShortcutChanged;
            _ = shortcut.StartAsync();
        }

        var reader = view.GetRequiredService<ISelectionReader>();
        if (!ReferenceEquals(reader, _reader))
        {
            _reader = reader;
            reader.KeepReady();
        }

        UpdateItem();
    }

    /// <summary>
    /// The shortcut was pressed in another application: read its selection and show the box near the pointer. When no
    /// selected text can be read, the rectangle takes over (requirements §10.11.1): the user drags it on the screen, and its
    /// picture, with the text recognized in it, goes in the box. Without the accessibility permission the box explains it the
    /// first time; once it has been asked for, the shortcut goes straight to the rectangle.
    /// </summary>
    internal async void OnPressed(object? sender, EventArgs e)
    {
        try
        {
            await PressedAsync();
        }
#pragma warning disable CA1031 // A press that fails shows nothing; the next press starts afresh.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
        }
    }

    /// <summary>The work of one press; done when its box is shown or nothing is to be shown. For tests.</summary>
    internal async Task PressedAsync()
    {
        if (_capturing)
        {
            return;
        }

        _box?.Close();
        var view = _view();
        var reader = view.GetRequiredService<ISelectionReader>();
        var reading = reader.Read();
        var capture = view.GetRequiredService<IScreenCapture>();
        var toRectangle = capture.IsAvailable && reading.Failure switch
        {
            SelectionFailure.NothingGiven => true,
            SelectionFailure.NotAllowed => await view.GetRequiredService<IQuoteSettings>().GetAccessAskedAsync(CancellationToken.None),
            _ => false,
        };
        if (toRectangle)
        {
            await CaptureAsync();
            return;
        }

        var box = new QuoteBoxViewModel(reading, view.GetRequiredService<IPendingQuotes>(), reader);
        box.RectangleWanted += async (_, _) =>
        {
            // The explanation was answered: from now on the shortcut goes straight to the rectangle.
            _ = view.GetRequiredService<IQuoteSettings>().SetAccessAskedAsync(CancellationToken.None);
            await CaptureQuietlyAsync();
        };
        ShowBox(box, () =>
        {
            if (box.AskedForAccess)
            {
                _ = view.GetRequiredService<IQuoteSettings>().SetAccessAskedAsync(CancellationToken.None);
            }

            // Back to where the text was, unless the system's own permission prompt is up or the rectangle takes over.
            return reading.Failure != SelectionFailure.NoApplication && !box.AskedForAccess;
        });
    }

    /// <summary>
    /// The rectangle: the system's own selection, then the box with the picture, or why there is none. A second press while
    /// the rectangle is up does nothing. The picture names no application or window: the rectangle can be drawn over any
    /// window on any screen, and nothing learns which, so the one in front at the press is not claimed.
    /// </summary>
    private async Task CaptureAsync()
    {
        var view = _view();
        var capture = view.GetRequiredService<IScreenCapture>();
        if (!capture.IsAllowed)
        {
            ShowBox(QuoteBoxViewModel.ForScreenAccess(capture), () => false);
            return;
        }

        _capturing = true;
        ScreenCapture taken;
        try
        {
            taken = await capture.CaptureAsync(CancellationToken.None);
        }
        finally
        {
            _capturing = false;
        }

        if (taken.Png is not { } png)
        {
            switch (taken.Failure)
            {
                case CaptureFailure.NotAllowed:
                    ShowBox(QuoteBoxViewModel.ForScreenAccess(capture), () => false);
                    break;
                case CaptureFailure.Failed:
                    ShowBox(QuoteBoxViewModel.WithMessage(UiText.PictureFailed), () => false);
                    break;
            }

            // Left with Esc: the user is back where they were, with nothing to say.
            return;
        }

        if (view.GetRequiredService<IImageProcessor>().IsBlank(png))
        {
            ShowBox(QuoteBoxViewModel.WithMessage(UiText.PictureBlank), () => false);
            return;
        }

        var workspace = view.GetRequiredService<Workbench>().CurrentWorkspace?.Id ?? default;
        var recognition = view.GetRequiredService<ITextRecognizer>().RecognizeAsync(png, CancellationToken.None);
        var seesImages = view.GetRequiredService<IModelSettings>().ActiveModelHasAsync(Core.Models.ModelCapability.ImageInput, CancellationToken.None);
        ShowBox(QuoteBoxViewModel.ForPicture(png, recognition, seesImages, workspace, view.GetRequiredService<IPendingQuotes>()), () => false);
    }

    private async Task CaptureQuietlyAsync()
    {
        try
        {
            await CaptureAsync();
        }
#pragma warning disable CA1031 // As a press that fails: nothing is shown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
        }
    }

    /// <summary>Shows the box near the pointer; once it closes, <paramref name="returnToSource"/> says whether the application in front before comes back.</summary>
    private void ShowBox(QuoteBoxViewModel box, Func<bool> returnToSource)
    {
        var reader = _view().GetRequiredService<ISelectionReader>();
        var window = new QuoteBoxWindow { DataContext = box };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_box, window))
            {
                _box = null;
            }

            if (returnToSource())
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
            view.GetRequiredService<IModelSettings>(),
            view.GetRequiredService<Workbench>(),
            view.GetRequiredService<IUiDispatcher>(),
            Shortcut,
            Opened,
            view.GetRequiredService<IResources>(),
            view.GetRequiredService<ITextRecognizer>());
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
            _shortcut.Changed -= OnShortcutChanged;
            _shortcut.Stop();
        }

        if (_platformSettings is not null)
        {
            _platformSettings.ColorValuesChanged -= OnColoursChanged;
        }

        _box?.Close();
        _panel?.Close();
        _item?.Dispose();
    }

    private void OnItemClicked(object? sender, EventArgs e) => _showWindow();

    private void OnColoursChanged(object? sender, Avalonia.Platform.PlatformColorValues e) => _view().GetRequiredService<IUiDispatcher>().Post(UpdateItem);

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

    private void OnShortcutChanged(object? sender, EventArgs e) => UpdateItem();

    private void UpdateItem()
    {
        // Every line is written each time, so the item follows a language switch like the window does.
        var waiting = _quotes?.Count ?? 0;
        _waiting.Header = UiText.MenuQuotesWaiting(waiting);
        _ask.Header = UiText.MenuAsk;
        // Always open: the panel also takes a pasted screenshot when there is nothing waiting yet.
        _shortcutLine.Header = Registration == ShortcutRegistration.Taken ? UiText.MenuShortcutTaken(Shortcut) : UiText.MenuShortcut(Shortcut);
        _open.Header = UiText.MenuOpen;
        _quit.Header = UiText.MenuQuit;
        if (_item is not null)
        {
            _item.ToolTipText = OperatingSystem.IsWindows() ? UiText.TrayToolTip(waiting) : UiText.MenuBarName;
            _item.Icon = MenuBarIcon.For(waiting);
        }
    }

    private static PixelPoint Centre(Screens screens) => screens.Primary?.WorkingArea.Center ?? default;
}
