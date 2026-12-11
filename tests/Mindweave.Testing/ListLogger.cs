using Microsoft.Extensions.Logging;

namespace Mindweave.Testing;

/// <summary>A logger that keeps every entry, for tests of what a component logs.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    private readonly List<(LogLevel Level, string Message, bool WithException)> _entries = [];

    /// <summary>Each entry's formatted message.</summary>
    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries.Select(e => e.Message)];
            }
        }
    }

    /// <summary>Each entry as "Level message", with " [exception]" when one was given.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries.Select(e => $"{e.Level} {e.Message}{(e.WithException ? " [exception]" : "")}")];
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        lock (_entries)
        {
            _entries.Add((logLevel, formatter(state, exception), exception is not null));
        }
    }
}
