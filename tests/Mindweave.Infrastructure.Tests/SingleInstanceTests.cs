using Mindweave.Infrastructure.Hosting;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private readonly TempDataDirectory _dir = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _dir.Dispose();

    private async Task<SingleInstance?> AcquireWithinAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            if (SingleInstance.TryAcquire(_dir.Paths) is { } acquired)
            {
                return acquired;
            }

            if (DateTime.UtcNow > deadline)
            {
                return null;
            }

            await Task.Delay(50, Ct);
        }
    }

    /// <summary>
    /// Health check 2026-11-12, errors-6: only a lock held by another instance means "already running"; a lock file this
    /// user may not open is a start-up failure to report, not a running instance to signal.
    /// </summary>
    [Fact]
    public void A_lock_file_that_cannot_be_opened_is_a_failure_not_a_running_instance()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses POSIX permissions.");
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(_dir.Paths.LockPath, string.Empty);
        File.SetUnixFileMode(_dir.Paths.LockPath, UnixFileMode.UserRead);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => SingleInstance.TryAcquire(_dir.Paths));
        }
        finally
        {
            File.SetUnixFileMode(_dir.Paths.LockPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Low finding concurrency-10: a client that connects and says nothing does not block later launches.</summary>
    [Fact]
    public async Task A_silent_client_does_not_block_later_launches()
    {
        await using var holder = SingleInstance.TryAcquire(_dir.Paths)!;
        var activated = 0;
        holder.StartListening(() => Interlocked.Increment(ref activated));
        await using var silent = new System.IO.Pipes.NamedPipeClientStream(".", SingleInstance.PipeNameFor(_dir.Paths), System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        await silent.ConnectAsync(Ct);

        var result = await SingleInstance.SignalPrimaryAsync(_dir.Paths, SingleInstance.RequestTimeout + TimeSpan.FromSeconds(3), Ct);

        Assert.Equal(SecondaryLaunchResult.Activated, result);

        // The reply goes out just before the window is asked to come forward.
        var deadline = DateTime.UtcNow + TestWaits.Seconds(5);
        while (Volatile.Read(ref activated) == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, Ct);
        }

        Assert.Equal(1, Volatile.Read(ref activated));
    }

    [Fact]
    public async Task Only_one_holder_per_data_directory_and_release_frees_it()
    {
        var first = SingleInstance.TryAcquire(_dir.Paths);
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(_dir.Paths));

        await first.DisposeAsync();

        await using var second = SingleInstance.TryAcquire(_dir.Paths);
        Assert.NotNull(second);
    }

    [Fact]
    public async Task A_second_launch_activates_the_holder()
    {
        await using var holder = SingleInstance.TryAcquire(_dir.Paths)!;
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        holder.StartListening(() => activated.TrySetResult());

        var result = await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(SecondaryLaunchResult.Activated, result);
        await activated.Task.WaitAsync(TestWaits.Seconds(5), Ct);
    }

    /// <summary>
    /// cross-platform-3: a launch while the holder is releasing used to be acknowledged, end, and leave nothing running once
    /// the holder had quit. It is told the holder is quitting, the window is not asked to come forward, and the launch
    /// takes the lock as soon as it is let go.
    /// </summary>
    [Fact]
    public async Task A_launch_while_the_holder_quits_is_told_so_and_takes_the_lock_once_it_goes()
    {
        var holder = SingleInstance.TryAcquire(_dir.Paths)!;
        var activated = 0;
        var exiting = false;
        holder.StartListening(() => Interlocked.Increment(ref activated), () => Volatile.Read(ref exiting));
        Assert.Equal(SecondaryLaunchResult.Activated, await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromSeconds(5), Ct));

        Volatile.Write(ref exiting, true);
        var result = await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(SecondaryLaunchResult.PrimaryExiting, result);
        var waiting = SingleInstance.AcquireWhenReleasedAsync(_dir.Paths, TestWaits.Seconds(10), Ct);
        await Task.Delay(300, Ct);
        Assert.False(waiting.IsCompleted);
        await holder.DisposeAsync();
        await using var next = await waiting.WaitAsync(TestWaits.Seconds(10), Ct);
        Assert.NotNull(next);
        await Task.Delay(100, Ct);
        Assert.Equal(1, Volatile.Read(ref activated));
    }

    [Fact]
    public async Task A_holder_that_stopped_answering_says_it_is_quitting()
    {
        await using var holder = SingleInstance.TryAcquire(_dir.Paths)!;
        holder.StartListening(() => { });

        holder.StopAnswering();

        Assert.Equal(SecondaryLaunchResult.PrimaryExiting, await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromSeconds(5), Ct));
    }

    [Fact]
    public async Task A_holder_that_never_listens_is_reported_as_not_responding()
    {
        await using var holder = SingleInstance.TryAcquire(_dir.Paths)!;

        var result = await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromMilliseconds(800), Ct);

        Assert.Equal(SecondaryLaunchResult.PrimaryNotResponding, result);
    }

    [Fact]
    public async Task Different_data_directories_do_not_interfere()
    {
        using var other = new TempDataDirectory();
        await using var a = SingleInstance.TryAcquire(_dir.Paths);
        await using var b = SingleInstance.TryAcquire(other.Paths);

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(SingleInstance.PipeNameFor(_dir.Paths), SingleInstance.PipeNameFor(other.Paths));
    }

    [Fact]
    public async Task Another_process_holds_the_lock_until_it_is_killed()
    {
        using var child = ChildProcess.Start("hold-lock", _dir.Paths.DataDirectory);
        Assert.Equal("ready", await child.WaitForLineAsync(TestWaits.Seconds(30)));

        Assert.Null(SingleInstance.TryAcquire(_dir.Paths));
        Assert.Equal(SecondaryLaunchResult.Activated, await SingleInstance.SignalPrimaryAsync(_dir.Paths, TimeSpan.FromSeconds(5), Ct));
        Assert.Equal("activated", await child.WaitForLineAsync(TestWaits.Seconds(5)));

        await child.KillAsync();

        // Windows releases a dead process's handles shortly after it is reported exited.
        await using var mine = await AcquireWithinAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(mine);
    }
}
