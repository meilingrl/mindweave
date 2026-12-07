namespace Mindweave.Infrastructure.Hosting;

/// <summary>
/// The HTTP clients of one session (architecture-7). The container makes this holder, so it disposes it with the session,
/// and with it every client and connection pool made here; a client handed straight to a service that does not dispose
/// it lived on after each in-app restore.
/// </summary>
internal sealed class SessionHttpClients : IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<HttpClient> _made = [];
    private bool _disposed;

    /// <summary>A client on <paramref name="handler"/> with no overall timeout (each caller sets its own limits).</summary>
    public HttpClient Make(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _made.Add(client);
        }

        return client;
    }

    /// <summary>Clients made and not yet disposed (tests).</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _made.Count;
            }
        }
    }

    public void Dispose()
    {
        HttpClient[] made;
        lock (_gate)
        {
            _disposed = true;
            made = [.. _made];
            _made.Clear();
        }

        foreach (var client in made)
        {
            client.Dispose();
        }
    }
}
