using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Startup;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Infrastructure.Hosting;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Desktop;

/// <summary>Process-lifetime resources: the single-instance lock and the services of the current session.</summary>
internal sealed class AppHost(SingleInstance instance, AppSession session) : IAsyncDisposable
{
    private SingleInstance Instance { get; } = instance;

    public AppSession Session { get; } = session;

    /// <summary>A second start of the application brings this one forward through <paramref name="bringToFront"/>.</summary>
    /// <summary>
    /// A second start brings the window forward; once the exit is releasing it is told this instance is quitting instead
    /// (cross-platform-3), so it waits for the lock and starts on its own.
    /// </summary>
    public void ListenForSecondStart(Action bringToFront) =>
        Instance.StartListening(bringToFront, () => Session.RootViewModel.Exit.Stage == ExitStage.Releasing);

    /// <summary>
    /// Runs the desktop lifetime's loop (<paramref name="runUiLoop"/>), then releases everything. The database closes only
    /// once that loop has returned: by then Avalonia's dispatcher has shut down, so queued UI work was dropped and new posts
    /// are refused, and no page refresh can reach a closed database. Closing it in the lifetime's <c>Exit</c> event was too
    /// early: on macOS the loop still ran one queued UI job after that event in about half of the exits (2026-11-05).
    /// </summary>
    /// <remarks>
    /// Released on a pool thread: the UI thread's synchronization context may still be installed, and a continuation
    /// posted to the stopped dispatcher would never run.
    /// </remarks>
    public int Run(Func<int> runUiLoop)
    {
        ArgumentNullException.ThrowIfNull(runUiLoop);
        try
        {
            return runUiLoop();
        }
        finally
        {
            // Also when the loop throws: kept writes are flushed, the database closed and the single-instance lock released.
            Task.Run(async () => await DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// Last resort after the exit coordinator (architecture §12.3 step 6): stops generation, stops storage recovery, and
    /// saves again by the exit's own list (idempotent, normally nothing is left), then closes the database. The
    /// single-instance lock is released whatever fails before it.
    /// </summary>
    /// <remarks>
    /// Runs after the UI loop has ended (see <see cref="Run"/>), with the window gone. When the coordinator has stopped
    /// generation (it is releasing) a task still running has already had its bounded wait, so this one does not wait for it again.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        Instance.StopAnswering();
        try
        {
            var (root, view) = (Session.Root, Session.View);
            var wait = view.GetRequiredService<ExitCoordinator>().Stage == ExitStage.Releasing
                ? TimeSpan.Zero
                : root.GetRequiredService<ExitOptions>().StopWait;
            await AppSession.EndAsync(root, view, wait, uiLoopRunning: false).ConfigureAwait(false);
        }
        finally
        {
            await Instance.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The services of the open database, for as long as the window and the single-instance lock live. They are in two
/// providers (bilingual-ui.md §6.2): the root with every service, and the view on it with the window's view models.
/// <see cref="ReplaceView"/> replaces only the view, so running work goes on. Restoring a backup from inside the
/// application (2026-11-12) ends both and starts new ones on the same window and lock: every service, page and cache
/// then starts from the restored data exactly as after a fresh start, which resetting the state held by some twenty
/// singletons one by one could not promise.
/// </summary>
public sealed class AppSession : IInAppRestore, IInAppReset, IViewSession
{
    private readonly Func<Action<IServiceCollection>, ServiceProvider> _buildRoot;
    private readonly Func<IServiceProvider, ServiceProvider> _buildView;

    /// <param name="buildRoot">Builds one session's root provider; the registrations it is given must be applied (they make this session reachable).</param>
    /// <param name="buildView">Builds a view provider on a root provider.</param>
    public AppSession(Func<Action<IServiceCollection>, ServiceProvider> buildRoot, Func<IServiceProvider, ServiceProvider> buildView)
    {
        ArgumentNullException.ThrowIfNull(buildRoot);
        ArgumentNullException.ThrowIfNull(buildView);
        _buildRoot = buildRoot;
        _buildView = buildView;
        (Root, View) = Build();
    }

    /// <summary>The root provider: every service. Replaced only by a restore.</summary>
    public ServiceProvider Root { get; private set; }

    /// <summary>The view provider the window shows. Replaced by <see cref="ReplaceView"/> and by a restore.</summary>
    public ServiceProvider View { get; private set; }

    public RootViewModel RootViewModel => View.GetRequiredService<RootViewModel>();

    /// <summary>A new view provider took over (after a restore, on a new root too): the window shows <see cref="RootViewModel"/> from now on.</summary>
    public event EventHandler? ViewReplaced;

    /// <summary>The last restore's hand-over and start, for tests; the UI never awaits it.</summary>
    internal Task LastRestore { get; private set; } = Task.CompletedTask;

    /// <summary>The last reset's hand-over and start, for tests; the UI never awaits it.</summary>
    internal Task LastReset { get; private set; } = Task.CompletedTask;

    /// <summary>A logger that writes through the current root each time, so it outlives a restore.</summary>
    internal ILogger Logger(string category) => new SessionLogger(this, category);

    /// <summary>The window is to let go of the current root view (a language switch, before the new view is built).</summary>
    public event EventHandler? ViewDetaching;

    /// <summary>Raises <see cref="ViewDetaching"/>: the window takes the current root view out.</summary>
    internal void DetachView() => ViewDetaching?.Invoke(this, EventArgs.Empty);

    /// <summary>Raises <see cref="ViewReplaced"/> for the current view: the window shows it in a new root view.</summary>
    internal void ShowView() => ViewReplaced?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Builds a new view provider on the same root, lets <paramref name="prepare"/> fill it (a language switch replays
    /// where the user was), makes it current and raises <see cref="ViewReplaced"/>. Returns the old one: the caller
    /// disposes it once the new one is shown. If <paramref name="prepare"/> or showing throws, the current one stays
    /// and the new one is discarded: the pages it already made are released (they listen to services and run timers),
    /// then it is disposed.
    /// </summary>
    internal ServiceProvider ReplaceView(Action<ServiceProvider>? prepare = null)
    {
        var next = _buildView(Root);
        var old = View;
        try
        {
            prepare?.Invoke(next);
            View = next;
            ViewReplaced?.Invoke(this, EventArgs.Empty);
            return old;
        }
        catch
        {
            View = old;
            Discard(next);
            throw;
        }
    }

    /// <summary>A view that never became current goes, with every page its workbench made; a failure on the way is logged.</summary>
    private void Discard(ServiceProvider view)
    {
        try
        {
            try
            {
                view.GetService<Workbench>()?.ReleaseAll();
            }
            finally
            {
                view.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
#pragma warning disable CA1031 // The failure that led here is the one the caller reports; this one is only logged.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Logger("Mindweave.Desktop").LogDiscardViewFailed(ex);
        }
    }

    void IViewSession.DetachView() => DetachView();

    void IViewSession.ShowView() => ShowView();

    ServiceProvider IViewSession.ReplaceView(Action<ServiceProvider> prepare) => ReplaceView(prepare);

    /// <summary>
    /// Called by the restore once the old session has stopped its work and saved everything, and the current data is in
    /// the verified backup <paramref name="keptCopy"/>. The window moves to new services showing the start page, the old
    /// ones end (their database closes), then the new ones put the backup in place and start as usual.
    /// </summary>
    public Task RestoreAsync(BackupInfo backup, string keptCopy)
    {
        ArgumentNullException.ThrowIfNull(backup);
        LastRestore = RunAsync(backup, keptCopy);
        return LastRestore;
    }

    private async Task RunAsync(BackupInfo backup, string keptCopy)
    {
        var (_, nextView) = await HandOverAsync("Mindweave.Restore");
        await nextView.GetRequiredService<AppStartup>().RestoreInPlaceAsync(backup, keptCopy);
    }

    /// <summary>
    /// Called by 清除全部数据 once the old session has stopped its work, saved everything and removed the keys (requirements
    /// v0.38 §10.8, architecture §17.5). The window moves to new services showing the start page, the old ones end (their
    /// database closes), every data file is moved aside, and the new services start as on first launch, which deletes
    /// what was moved. When a file cannot be moved, everything is put back and the data opens as before, with a notice.
    /// </summary>
    public Task EraseAllAsync()
    {
        LastReset = ResetAsync();
        return LastReset;
    }

    private async Task ResetAsync()
    {
        var (nextRoot, nextView) = await HandOverAsync("Mindweave.EraseAll");
        DataResetException? failure = null;
        try
        {
            await Task.Run(nextRoot.GetRequiredService<IDataReset>().MoveDataAside);
        }
        catch (DataResetException ex)
        {
            failure = ex;
        }

        await nextView.GetRequiredService<AppStartup>().RunAsync();
        if (failure is not null)
        {
            nextView.GetRequiredService<ShellViewModel>().ShowRestoreNotice(UiText.EraseAllMoveFailed(failure.Path), isError: true);
        }
    }

    /// <summary>
    /// The window moves to a new session showing the start page, and the old one ends: its pages are released and its
    /// database closes. Returns the new session's providers, not started yet.
    /// </summary>
    private async Task<(ServiceProvider Root, ServiceProvider View)> HandOverAsync(string category)
    {
        var (oldRoot, oldView) = (Root, View);
        var (nextRoot, nextView) = Build();
        nextView.GetRequiredService<IRootNavigator>().Show(new StartupViewModel());
        (Root, View) = (nextRoot, nextView);
        ViewReplaced?.Invoke(this, EventArgs.Empty);

        // The old pages leave with their session: disposed, so none of their timers or reloads reaches the closed database.
        oldView.GetRequiredService<Workbench>().ReleaseAll();

        // Its generation was stopped by the restore's exit steps; nothing waits for it again. A failure while it ends is
        // logged and the restore goes on (low finding architecture-3): the window already shows the new session, and the
        // restore itself checks the files and puts the previous data back if it cannot use the copy.
        try
        {
            await EndAsync(oldRoot, oldView, TimeSpan.Zero, uiLoopRunning: true);
        }
#pragma warning disable CA1031 // The old session is gone either way; the restore must not be left on a spinner.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            nextRoot.GetRequiredService<ILoggerFactory>().CreateLogger(category).LogOldSessionEndFailed(ex);
        }

        return (nextRoot, nextView);
    }

    private (ServiceProvider Root, ServiceProvider View) Build()
    {
        var root = _buildRoot(services =>
        {
            services.AddSingleton<IInAppRestore>(this);
            services.AddSingleton<IInAppReset>(this);
            services.AddSingleton<IViewSession>(this);
        });
        try
        {
            var view = _buildView(root);

            // Building the first view made every root singleton, so every owner of kept writes has registered its retry:
            // registration ends here, before startup admits any work (health check C1-3; ended by StopAsync in EndAsync).
            root.GetRequiredService<Mindweave.Application.Storage.StorageHealth>().Start();
            return (root, view);
        }
        catch
        {
            root.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    /// <summary>
    /// Ends one session's services: stops generation (bounded by <paramref name="wait"/>), stops storage recovery, saves
    /// what is kept in memory by the same list as the exit (idempotent, normally nothing is left), then closes the database
    /// and disposes the view provider and the root provider.
    /// </summary>
    /// <param name="uiLoopRunning">
    /// The UI loop still runs (a restore's hand-over, tests): the view's services belong to its thread, which goes on running
    /// work posted to it meanwhile, so they are disposed there and none is torn down while that work changes it (the pop-up
    /// hints of a stopped answer, CI 2026-12-05). False after the loop has ended (the exit): nothing else runs on it then,
    /// and a call to it would never return.
    /// </param>
    internal static async Task EndAsync(ServiceProvider root, ServiceProvider view, TimeSpan wait, bool uiLoopRunning)
    {
        try
        {
            // Stop first, so terminal states are written before the database closes.
            await root.GetRequiredService<Mindweave.Application.Conversations.GenerationCoordinator>()
                .ShutdownAsync(wait).ConfigureAwait(false);

            // Recovery stops (and a probe or retry in progress finishes) before the database closes; then everything kept
            // in memory is saved once more by the exit's own list, while the database is still open (architecture review
            // R3, health check architecture-5).
            await root.GetRequiredService<Mindweave.Application.Storage.StorageHealth>().StopAsync().ConfigureAwait(false);
            await root.GetRequiredService<Mindweave.Application.Recaps.RecapService>().StopAsync().ConfigureAwait(false);
            await root.GetRequiredService<Mindweave.Application.MeaningSearch.MeaningIndex>().StopAsync().ConfigureAwait(false);
            await root.GetRequiredService<Mindweave.Application.Storage.ISaveBeforeClose>().SaveAsync().ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await root.GetRequiredService<SqliteDatabase>().CloseAsync().ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    if (uiLoopRunning)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() => view.DisposeAsync().AsTask()).ConfigureAwait(false);
                    }
                    else
                    {
                        await view.DisposeAsync().ConfigureAwait(false);
                    }
                }
                finally
                {
                    await root.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Logs through whichever root is current; between two sessions, or after the last one, nothing is logged.</summary>
    private sealed class SessionLogger(AppSession session, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => Current()?.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => Current()?.IsEnabled(logLevel) ?? false;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Current()?.Log(logLevel, eventId, state, exception, formatter);

        private ILogger? Current()
        {
            try
            {
                return session.Root.GetRequiredService<ILoggerFactory>().CreateLogger(category);
            }
            catch (ObjectDisposedException)
            {
                return null;
            }
        }
    }
}

internal static partial class AppHostLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Ending the previous session before a restore failed; the restore goes on")]
    public static partial void LogOldSessionEndFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Discarding a view that could not be shown failed")]
    public static partial void LogDiscardViewFailed(this ILogger logger, Exception exception);
}
