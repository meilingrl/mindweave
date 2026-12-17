using Avalonia;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Quotes;

namespace Mindweave.Desktop;

public sealed partial class App : Avalonia.Application
{
    private readonly AppHost? _host;
    private IStyle? _motionStyles;

    /// <summary>Used by the XAML loader and by headless tests, which create their own windows.</summary>
    public App()
    {
    }

    internal App(AppHost host) => _host = host;

    /// <summary>An application that only says why Mindweave could not start (see Program.ShowStartupFailure).</summary>
    internal App(string startupFailure) => _startupFailure = startupFailure;

    private readonly string? _startupFailure;

    public override void Initialize()
    {
        Markdown.MarkdownSetup.EnsureRegistered();
        Markdown.BoldWeight.EnsureRegistered();
        ComposingOverSelection.EnsureRegistered();
        PlaceholderOpacity.EnsureRegistered();
        AvaloniaXamlLoader.Load(this);
        Themes.AccentPalette.Apply(this, Application.Preferences.AccentChoice.Default, null);

        // The headless app supplies its own choice for settled screenshots and motion tests.
        SetMotionEnabled(_host is null ? Motion.Enabled : SystemMotion.IsEnabled());
    }

    internal void SetMotionEnabled(bool enabled)
    {
        Motion.Enabled = enabled;
        if (enabled && _motionStyles is null)
        {
            _motionStyles = Motion.LoadStyles();
            Styles.Add(_motionStyles);
        }
        else if (!enabled && _motionStyles is not null)
        {
            Styles.Remove(_motionStyles);
            _motionStyles = null;
            Motion.FinishAll();
            Themes.AccentPalette.FinishTransitions(this);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (_startupFailure is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime failed)
        {
            failed.MainWindow = new StartupFailureWindow(_startupFailure);
            base.OnFrameworkInitializationCompleted();
            return;
        }

        if (_host is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The session's providers are looked up each time: switching the language replaces the view, and a restore in
            // the app (2026-11-12) replaces both; quitting goes through the current view.
            var session = _host.Session;
            // Zoom and text size apply from the first screen (requirements §10.12 item 11).
            ViewSizesInEffect.Apply(session.Root);
            var window = new MainWindow { DataContext = session.RootViewModel };
            window.Follow(session);
            window.Activated += (_, _) => SetMotionEnabled(SystemMotion.IsEnabled());
            desktop.MainWindow = window;

            // Before anything runs on the dispatcher: an exception a command does not handle is reported, not fatal.
            DesktopLog.Use(session.Logger("Mindweave.Desktop"));
            var guard = new UiExceptionGuard(
                Dispatcher.UIThread,
                () => session.View.GetService<ShellViewModel>(),
                session.Logger("Mindweave.UI"));
            desktop.Exit += (_, _) => guard.Dispose();
            desktop.ShutdownRequested += (_, e) => OnShutdownRequested(session.RootViewModel, e);
            _host.ListenForSecondStart(() => Dispatcher.UIThread.Post(window.BringToFront));
            StayRunning(desktop, session, window);
            Dispatcher.UIThread.Post(async () => await session.View.GetRequiredService<AppStartup>().RunAsync());
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// On macOS Mindweave lives until the user quits, not until its window closes (requirements §10.11.1, architecture §18.3):
    /// closing the window hides it, the menu-bar item and the shortcut stay, and answers keep running. The item and the
    /// shortcut start once the session is ready (its database open), and again after a restore. Clicking the Dock icon or
    /// starting Mindweave again brings the window back. Windows, on trial, does the same with the item in the notification
    /// area: a hidden window has no taskbar button, and the item or a second start brings it back. On other platforms closing
    /// the window still quits.
    /// </summary>
    private static void StayRunning(IClassicDesktopStyleApplicationLifetime desktop, AppSession session, MainWindow window)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows())
        {
            return;
        }

        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        window.StaysRunning = true;
        if (Current?.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen)
                {
                    window.BringToFront();
                }
            };
        }

        var quoting = new OutsideQuoting(() => session.View, window.BringToFront);
        desktop.Exit += (_, _) => quoting.Dispose();
        RootViewModel? watched = null;
        void OnRootChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RootViewModel.Current) && watched?.Current is ShellViewModel)
            {
                // Quoting from outside is an addition: if the system's item or shortcut fails, it is logged and Mindweave
                // runs without them. It runs inside showing the start page, so a failure here must never fail the start.
                try
                {
                    quoting.Ready();
                }
#pragma warning disable CA1031 // Any failure of the native item or shortcut leaves the app running without them.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    DesktopLog.Swallowed(ex);
                }
            }
        }

        void Watch()
        {
            if (watched is not null)
            {
                watched.PropertyChanged -= OnRootChanged;
            }

            watched = session.RootViewModel;
            watched.PropertyChanged += OnRootChanged;
            OnRootChanged(watched, new PropertyChangedEventArgs(nameof(RootViewModel.Current)));
        }

        session.ViewReplaced += (_, _) => Watch();
        Watch();
    }

    /// <summary>
    /// ⌘Q, the dock's "quit" and the system's shutdown request arrive here rather than at the window. They take the
    /// same exit sequence as closing the window; only the coordinator's own final shutdown is let through.
    /// </summary>
    internal static void OnShutdownRequested(RootViewModel root, ShutdownRequestedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(e);
        if (IsSystemShutdown(e) && root.Exit.EndForSystem() is { } saving)
        {
            // Logout, restart or shutdown with nothing to ask (health check 2026-11-12, gap-lifecycle-2): save now and
            // let the system go ahead, instead of vetoing it and quitting a moment later on our own.
            if (!WaitWithinLimit(saving, SystemShutdownSaveLimit))
            {
                // Not saved in time: the request is held after all, and the application quits once saving ends.
                e.Cancel = true;
                root.Exit.SystemSaveTimedOut();
            }

            return;
        }

        e.Cancel |= root.Exit.InterceptClose();
    }

    /// <summary>
    /// Whether the request comes from the system (logout, restart, shutdown) rather than ⌘Q or the dock. Avalonia 12.1.4
    /// tracks this but does not make it public, so it is read by reflection; when it cannot be read the request is treated
    /// as a quit, which asks as before.
    /// </summary>
    internal static bool IsSystemShutdown(ShutdownRequestedEventArgs e) =>
        IsOsShutdownProperty?.GetValue(e) is true;

    private static readonly System.Reflection.PropertyInfo? IsOsShutdownProperty =
        typeof(ShutdownRequestedEventArgs).GetProperty("IsOSShutdown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

    /// <summary>How long a system shutdown waits for saving; what is not written by then is lost, as a forced end would lose it.</summary>
    internal static TimeSpan SystemShutdownSaveLimit { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Keeps the UI loop running (the save steps continue on it) until <paramref name="task"/> ends or the limit passes.</summary>
    /// <returns>Whether <paramref name="task"/> ended within the limit.</returns>
    private static bool WaitWithinLimit(Task task, TimeSpan limit)
    {
        if (task.IsCompleted)
        {
            return true;
        }

        var frame = new DispatcherFrame();
        _ = task.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
        var timer = DispatcherTimer.RunOnce(() => frame.Continue = false, limit);
        Dispatcher.UIThread.PushFrame(frame);
        timer.Dispose();
        return task.IsCompleted;
    }
}
