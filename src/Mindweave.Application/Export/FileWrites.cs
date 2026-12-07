using System.Collections.Concurrent;

namespace Mindweave.Application.Export;

/// <summary>
/// The files an export or a share is writing right now, so that the exit can let them finish without waiting for good
/// (gap-lifecycle-3): a write to a stalled network folder used to keep the app on "saving" until it was force-quit.
/// </summary>
public sealed class FileWrites
{
    private readonly ConcurrentDictionary<Task, CancellationTokenSource> _running = new();

    /// <summary>Writes running now.</summary>
    public int Count => _running.Count;

    /// <summary>Starts counting one write; its token is cancelled when the exit stops waiting. Dispose it when the write ends.</summary>
    public Write Begin(CancellationToken cancellationToken) => new(this, CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));

    /// <summary>Completes when every write running now has ended, successfully or not; never faults.</summary>
    public Task WhenIdleAsync() => Task.WhenAll(_running.Keys);

    /// <summary>
    /// Lets the writes running now finish within <paramref name="wait"/>, then cancels those still running and gives them
    /// as long again to end. False when one was still running after that: the exit goes on without it, and a file written
    /// through a temporary one is left as it was.
    /// </summary>
    public async Task<bool> StopAsync(TimeSpan wait)
    {
        var running = _running.ToArray();
        var idle = Task.WhenAll(running.Select(r => r.Key));
        if (await Task.WhenAny(idle, Task.Delay(wait)).ConfigureAwait(false) == idle)
        {
            return true;
        }

        foreach (var (_, stop) in running)
        {
            try
            {
                await stop.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                // It ended meanwhile.
            }
        }

        return await Task.WhenAny(idle, Task.Delay(wait)).ConfigureAwait(false) == idle;
    }

    /// <summary>One write being counted.</summary>
    public sealed class Write : IDisposable
    {
        private readonly FileWrites _owner;
        private readonly CancellationTokenSource _stop;
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Write(FileWrites owner, CancellationTokenSource stop)
        {
            _owner = owner;
            _stop = stop;
            owner._running.TryAdd(_done.Task, stop);
        }

        /// <summary>The caller's token, also cancelled when the exit stops waiting.</summary>
        public CancellationToken Token => _stop.Token;

        /// <summary>
        /// The exit cancelled the write, not its caller: said as a write failure, so the page reports it as one if the
        /// app stays open after all. Null when the caller cancelled.
        /// </summary>
        public ExportWriteException? StoppedByExit(OperationCanceledException exception, CancellationToken callerToken) =>
            _stop.IsCancellationRequested && !callerToken.IsCancellationRequested
                ? new ExportWriteException(ExportFailure.Failed, "Stopped because Mindweave was quitting.", exception)
                : null;

        public void Dispose()
        {
            _owner._running.TryRemove(_done.Task, out _);
            _done.SetResult();
            _stop.Dispose();
        }
    }
}
