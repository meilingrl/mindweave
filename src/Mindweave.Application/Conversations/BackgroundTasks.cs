namespace Mindweave.Application.Conversations;

/// <summary>
/// What every background AI helper keeps of its own work (health check C4-1): one stop token for the application closing,
/// the tasks still in flight, and a way to wait until none is. The helper keeps its rules (when work is due, what it asks,
/// how it reads the answer); this keeps only the plumbing the three helpers had written out three times.
/// </summary>
/// <remarks>Not disposable on purpose: the stop token is cancelled, never disposed, as a request ending after the stop may still read it.</remarks>
#pragma warning disable CA1001 // See the remarks: the token source is cancelled and left to the collector.
internal sealed class BackgroundTasks(Action<Exception> crashed)
#pragma warning restore CA1001
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private readonly HashSet<Task> _inFlight = [];

    /// <summary>Cancelled once <see cref="Stop"/> was called.</summary>
    public CancellationToken Token => _stop.Token;

    public bool IsStopped => _stop.IsCancellationRequested;

    /// <summary>Keeps <paramref name="task"/> until it ends; an exception it ends with goes to the owner's log.</summary>
    public void Track(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        lock (_gate)
        {
            _inFlight.Add(task);
        }

        _ = task.ContinueWith(
            t =>
            {
                lock (_gate)
                {
                    _inFlight.Remove(t);
                }

                if (t.Exception is { } ex)
                {
                    crashed(ex.InnerException ?? ex);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Completes once nothing tracked is in flight, including work started by work that was (tests).</summary>
    public async Task SettledAsync()
    {
        while (true)
        {
            Task[] pending;
            lock (_gate)
            {
                pending = [.. _inFlight];
            }

            if (pending.Length == 0)
            {
                return;
            }

            await Task.WhenAll(pending).ConfigureAwait(false);
        }
    }

    /// <summary>The application is closing. Cancelled, not disposed: a request ending meanwhile may still read the token.</summary>
    public void Stop() => _stop.Cancel();
}
