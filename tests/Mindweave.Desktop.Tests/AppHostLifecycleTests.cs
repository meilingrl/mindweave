using System.Reflection;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.Views;
using Mindweave.Infrastructure.Hosting;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.ExitScenario;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The host around the exit (architecture §12.3): a bounded stop, a step that throws, a second launch, and the database
/// and single-instance lock released only after the UI loop has returned, even when something fails.
/// </summary>
public class AppHostLifecycleTests
{
    [AvaloniaFact]
    public async Task A_step_that_throws_while_stopping_shows_the_failure_instead_of_hanging()
    {
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IGenerationExit>(
            sp => new FirstStopThrows(sp.GetRequiredService<GenerationCoordinator>())));
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("火车");

        window.Close();
        await app.Root.Exit.Running;

        Assert.Equal(ExitStage.Failed, app.Root.Exit.Stage);
        Assert.Equal(0, app.Shell.ExitRequests);

        app.Root.Exit.RetryCommand.Execute(null);
        await app.Root.Exit.Running;
        Assert.Equal(1, app.Shell.ExitRequests);
    }

    /// <summary>The real exit entry, except that its first stop throws, as a broken step would.</summary>
    private sealed class FirstStopThrows(IGenerationExit inner) : IGenerationExit
    {
        private bool _thrown;

        public UnfinishedUserWork UnfinishedUserWork => inner.UnfinishedUserWork;

        public Task<bool> StopForExitAsync(TimeSpan wait)
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new InvalidOperationException("simulated failure while stopping");
            }

            return inner.StopForExitAsync(wait);
        }

        public Task<bool> SaveUnsavedAsync() => inner.SaveUnsavedAsync();

        public void Reopen() => inner.Reopen();
    }

    [AvaloniaFact]
    public async Task A_second_launch_during_the_final_release_does_not_touch_the_closed_window()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("火车");

        window.Close();
        await app.Root.Exit.Running;
        Assert.Equal(ExitStage.Releasing, app.Root.Exit.Stage);
        window.Close();

        window.BringToFront();
        Assert.False(window.IsVisible);
    }

    /// <summary>cross-platform-3: once the exit is releasing, a second start is told this instance is quitting.</summary>
    [AvaloniaFact]
    public async Task A_second_launch_during_the_final_release_is_told_the_app_is_quitting()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithWorkspaceAsync("火车");
        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var host = app.HandOverToHost(instance);
        var brought = 0;
        host.ListenForSecondStart(() => Interlocked.Increment(ref brought));
        try
        {
            Assert.Equal(SecondaryLaunchResult.Activated, await SingleInstance.SignalPrimaryAsync(app.Paths, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

            Assert.True(app.Root.Exit.InterceptClose());
            await app.Root.Exit.Running;
            Assert.Equal(ExitStage.Releasing, app.Root.Exit.Stage);

            Assert.Equal(SecondaryLaunchResult.PrimaryExiting, await SingleInstance.SignalPrimaryAsync(app.Paths, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
        finally
        {
            await host.DisposeAsync();
        }

        Assert.Equal(1, Volatile.Read(ref brought));
    }

    /// <summary>
    /// The real start path (P6-1): the application made over the host sets the main window over the session's root and
    /// posts the start-up, which lands on onboarding with fresh data. Every other test makes its own window and starts by
    /// hand, so only this one fails when the start path stops doing either.
    /// </summary>
    [AvaloniaFact]
    public async Task The_application_over_the_host_makes_the_main_window_and_starts()
    {
        await using var app = DesktopHarness.Create();
        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var host = app.HandOverToHost(instance);
        using var lifetime = new ClassicDesktopStyleApplicationLifetime();
        try
        {
            new App(host) { ApplicationLifetime = lifetime }.OnFrameworkInitializationCompleted();

            var window = Assert.IsType<MainWindow>(lifetime.MainWindow);
            Assert.Same(app.Root, window.DataContext);
            await UiWait.UntilAsync(() => app.Root.Current is OnboardingViewModel);
        }
        finally
        {
            // Undo what the start installed: its Exit handlers drop the exception guard (Shutdown would end the test
            // dispatcher, so the event is raised directly), and the log goes back to none.
            var exit = (EventHandler<ControlledApplicationLifetimeExitEventArgs>?)typeof(ClassicDesktopStyleApplicationLifetime)
                .GetField(nameof(lifetime.Exit), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lifetime);
            exit?.Invoke(lifetime, new ControlledApplicationLifetimeExitEventArgs(0));
            DesktopLog.Use(NullLogger.Instance);
            if (lifetime.MainWindow is { } made)
            {
                made.Content = null;
                made.DataContext = null;
                made.Close();
            }

            await host.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public async Task The_host_does_not_wait_again_for_a_task_the_exit_already_gave_up_on()
    {
        var stubborn = new StubbornClient();
        await using var app = DesktopHarness.Create(s =>
        {
            s.AddSingleton<IChatClient>(stubborn);
            s.AddSingleton(new ExitOptions { StopWait = TimeSpan.FromSeconds(2) });
        });
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        await app.Services.GetRequiredService<ConversationService>().StartAsync(app.Workbench.CurrentWorkspace!.Id, "问", CancellationToken.None);
        await stubborn.Started.Task.WithinAsync(TestWaits.Seconds(5));
        Assert.True(app.Root.Exit.InterceptClose());
        app.Root.Exit.StopAndExitCommand.Execute(null);
        await app.Root.Exit.Running.WithinAsync(TestWaits.Seconds(6));
        Assert.Equal(ExitStage.Releasing, app.Root.Exit.Stage);

        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var host = app.HandOverToHost(instance);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await host.DisposeAsync();
        }
        finally
        {
            watch.Stop();
            stubborn.Release.TrySetResult();
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"The host waited {watch.Elapsed}.");
    }

    /// <summary>
    /// TRACK 2026-11-02: a command flips its flag and then refreshes the page. On macOS the lifetime still ran one queued UI
    /// job after its Exit event in about half of the exits (probe, 2026-11-05), so the host closed the database too early when
    /// it did so in that event. Here that last job is such a command; it must find the database open, which closes once the
    /// UI loop has returned.
    /// </summary>
    [AvaloniaFact]
    public async Task The_database_closes_only_after_the_ui_loop_so_its_last_jobs_still_find_it_open()
    {
        await using var app = DesktopHarness.Create();
        var page = await app.StartWithConversationAsync(waitForTitle: false);
        await UiWait.UntilAsync(() => page.RunningAnswer is null);
        Assert.True(app.Root.Exit.InterceptClose());
        await app.Root.Exit.Running;
        Assert.Equal(ExitStage.Releasing, app.Root.Exit.Stage);
        var database = app.Services.GetRequiredService<SqliteDatabase>();

        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var host = app.HandOverToHost(instance);
        Task? archiving = null;
        var openDuringLoop = false;
        var code = host.Run(() =>
        {
            // The lifetime has raised Exit; one queued job still runs: archive (the flag) and then the page refresh.
            openDuringLoop = database.IsOpen;
            archiving = page.Lifecycle.ArchiveCommand.ExecuteAsync(null);
            PumpUntil(archiving);
            return 7;
        });

        Assert.Equal(7, code);
        Assert.True(openDuringLoop);
        Assert.NotNull(archiving);
        await archiving;
        Assert.True(page.IsArchived);
        Assert.False(database.IsOpen);
        await using var again = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(again);
    }

    /// <summary>A UI loop that ends by throwing still has the database closed and the single-instance lock released.</summary>
    [AvaloniaFact]
    public async Task A_ui_loop_that_throws_still_closes_the_database_and_releases_the_lock()
    {
        await using var app = DesktopHarness.Create();
        await app.StartWithConversationAsync(waitForTitle: false);
        var database = app.Services.GetRequiredService<SqliteDatabase>();
        var instance = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(instance);
        var host = app.HandOverToHost(instance);

        var thrown = Assert.Throws<InvalidOperationException>(() => host.Run(() => throw new InvalidOperationException("loop failed")));

        Assert.Equal("loop failed", thrown.Message);
        Assert.False(database.IsOpen);
        await using var again = SingleInstance.TryAcquire(app.Paths);
        Assert.NotNull(again);
    }

    /// <summary>Runs UI jobs synchronously until <paramref name="task"/> ends, as the lifetime's loop would before returning.</summary>
    private static void PumpUntil(Task task)
    {
        var watch = new WaitWatch(TestWaits.Seconds(5));
        while (!task.IsCompleted && !watch.IsOver)
        {
            watch.Poll();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    [AvaloniaFact]
    public async Task The_stop_step_waits_a_bounded_time_for_a_task_that_does_not_acknowledge()
    {
        var stubborn = new StubbornClient();
        await using var app = DesktopHarness.Create(s =>
        {
            s.AddSingleton<IChatClient>(stubborn);
            s.AddSingleton(new ExitOptions { StopWait = TimeSpan.FromMilliseconds(300) });
        });
        await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        await app.Services.GetRequiredService<ConversationService>().StartAsync(app.Workbench.CurrentWorkspace!.Id, "问", CancellationToken.None);
        await stubborn.Started.Task.WithinAsync(TestWaits.Seconds(5));

        Assert.True(app.Root.Exit.InterceptClose());
        app.Root.Exit.StopAndExitCommand.Execute(null);
        await app.Root.Exit.Running.WithinAsync(TestWaits.Seconds(4));

        Assert.Equal(1, app.Shell.ExitRequests);
        stubborn.Release.TrySetResult();
    }

    [AvaloniaFact]
    public async Task A_session_ended_while_the_window_runs_disposes_its_view_on_the_ui_thread()
    {
        // The view's services belong to the UI thread, which still runs work posted to it while the session ends: disposed
        // elsewhere, one could be torn down while that work changes it (WorkspaceNewsViewModel's hints, CI 2026-12-05).
        // A view service (the page factory, which tests may wrap) stands in for them all.
        UiThreadProbe? probe = null;
        var app = DesktopHarness.Create(s => s.AddSingleton<IPageFactory>(sp => probe = new UiThreadProbe(ActivatorUtilities.CreateInstance<PageFactory>(sp))));
        var pages = app.Services.GetRequiredService<IPageFactory>();
        Assert.Same(probe, pages);

        await app.DisposeAsync();

        Assert.NotNull(probe!.DisposedOnUiThread);
        Assert.True(probe.DisposedOnUiThread.Value);
    }

    /// <summary>The page factory, noting which thread disposed it.</summary>
    private sealed class UiThreadProbe(IPageFactory inner) : IPageFactory, IDisposable
    {
        public bool? DisposedOnUiThread { get; private set; }

        public PageViewModel Create(ContentRoute route, PageContext context) => inner.Create(route, context);

        public void Dispose() => DisposedOnUiThread = Dispatcher.UIThread.CheckAccess();
    }

    [Fact]
    public async Task The_host_releases_the_single_instance_lock_even_when_disposal_fails()
    {
        var paths = new AppPaths("test", Path.Combine(Path.GetTempPath(), "mindweave-desktop-tests", Guid.NewGuid().ToString("N")));
        var instance = SingleInstance.TryAcquire(paths);
        Assert.NotNull(instance);
        var session = new AppSession(
            extra => CompositionRoot.BuildRoot(paths, new DesktopHarness.RecordingShell(), NullLoggerProvider.Instance, s =>
            {
                s.AddSingleton<IChatClient>(_ => new FailingDisposal());
                s.AddSingleton<Application.Credentials.ICredentialStore>(new MemoryCredentialStore());
                extra(s);
            }),
            root => CompositionRoot.BuildView(root));
        var host = new AppHost(instance, session);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.DisposeAsync().AsTask());

        await using var again = SingleInstance.TryAcquire(paths);
        Assert.NotNull(again);
    }

    /// <summary>A client whose disposal fails, standing in for any resource that throws while the host shuts down.</summary>
    private sealed class FailingDisposal : IChatClient, IAsyncDisposable
    {
        public IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, string apiKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListModelsAsync(string baseUrl, string apiKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => throw new InvalidOperationException("simulated disposal failure");
    }
}
