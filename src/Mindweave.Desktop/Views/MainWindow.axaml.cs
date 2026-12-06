using System.ComponentModel;
using Avalonia.Controls;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>
/// The window: closing, coming forward, size and position. What it shows is a <see cref="RootView"/>, replaced by a new
/// one whenever the session's view is replaced (a language switch, an in-app restore), so the window itself stays.
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Content = new RootView();
    }

    /// <summary>
    /// Shows whichever view is current: a language switch replaces the view, and an in-app restore (2026-11-12) the
    /// services too, and with them the root view model this window shows and closes through.
    /// </summary>
    internal void Follow(AppSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.ViewDetaching += (_, _) => Content = null;
        session.ViewReplaced += (_, _) =>
        {
            // A restore makes a new session, with the zoom and text size read again (Services/ViewSizes.cs).
            Services.ViewSizesInEffect.Apply(session.Root);
            ShowView(session.RootViewModel);
        };
    }

    /// <summary>
    /// A new root view for <paramref name="root"/>. The old one leaves the window first, with the old view model, so its
    /// pages save what they keep on leaving and nothing of the old view is built for the new view model.
    /// </summary>
    private void ShowView(ViewModels.RootViewModel root)
    {
        Content = null;
        DataContext = root;
        Content = new RootView();
    }

    /// <summary>
    /// Closing the window hides it and Mindweave keeps running (macOS, requirements §10.11.1); quitting is explicit. Set by
    /// the application; elsewhere closing the window quits.
    /// </summary>
    internal bool StaysRunning { get; set; }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (DataContext is RootViewModel { Exit.Stage: ExitStage.Releasing })
        {
            base.OnClosing(e);
            return;
        }

        if (StaysRunning && e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic)
        {
            // The user closed the window: it goes, Mindweave stays in the menu bar or the tray.
            e.Cancel = true;
            Hide();
            base.OnClosing(e);
            return;
        }

        // Closing the window is one way of quitting: the exit coordinator asks, stops and saves, then shuts down
        // itself; only that final shutdown passes here.
        if (DataContext is RootViewModel root && root.Exit.InterceptClose())
        {
            e.Cancel = true;
        }

        base.OnClosing(e);
    }

    private ExitCoordinator? _exit;
    private Services.Zoom? _zoom;

    /// <summary>The smallest size the window's content is laid out for, at 100 percent (MainWindow.axaml).</summary>
    private const double BaseMinWidth = 720;

    private const double BaseMinHeight = 480;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_zoom is not null)
        {
            _zoom.PropertyChanged -= OnZoomChanged;
        }

        _zoom = (DataContext as RootViewModel)?.Zoom;
        if (_zoom is not null)
        {
            _zoom.PropertyChanged += OnZoomChanged;
            FitMinimumToZoom();
        }

        if (_exit is not null)
        {
            _exit.PropertyChanged -= OnExitChanged;
        }

        _exit = (DataContext as RootViewModel)?.Exit;
        if (_exit is not null)
        {
            _exit.PropertyChanged += OnExitChanged;
        }
    }

    private void OnZoomChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Services.Zoom.Percent))
        {
            FitMinimumToZoom();
        }
    }

    /// <summary>
    /// The window keeps its size when zoomed (requirements §10.12 item 1), but not below the size its content needs at the
    /// new zoom: the smallest size grows with the zoom, never past the screen's working area.
    /// </summary>
    private void FitMinimumToZoom()
    {
        var scale = (_zoom?.Percent ?? Application.Preferences.ZoomLevel.Default) / 100.0;
        var screen = Screens?.ScreenFromWindow(this)?.WorkingArea is { } area && Screens.ScreenFromWindow(this) is { } on
            ? area.Size.ToSize(on.Scaling)
            : new Avalonia.Size(double.PositiveInfinity, double.PositiveInfinity);
        MinWidth = Math.Min(BaseMinWidth * scale, screen.Width);
        MinHeight = Math.Min(BaseMinHeight * scale, screen.Height);
        if (!double.IsNaN(Width) && Width < MinWidth)
        {
            Width = MinWidth;
        }

        if (!double.IsNaN(Height) && Height < MinHeight)
        {
            Height = MinHeight;
        }
    }

    /// <summary>
    /// Quitting from the menu-bar item or the Dock while the window is closed: its questions and progress are shown in the
    /// window, so it comes back for them.
    /// </summary>
    private void OnExitChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExitCoordinator.Stage) && !IsVisible
            && _exit?.Stage is ExitStage.TaskPrompt or ExitStage.Stopping or ExitStage.Flushing or ExitStage.Failed or ExitStage.Restoring)
        {
            BringToFront();
        }
    }

    /// <summary>
    /// Called when a second launch asks this instance to come forward. Ignored once the exit is releasing: the window
    /// is closing or closed, and this instance only still holds the single-instance lock while it shuts down.
    /// </summary>
    public void BringToFront()
    {
        if (DataContext is ViewModels.RootViewModel { Exit.Stage: ViewModels.ExitStage.Releasing })
        {
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();
    }
}
