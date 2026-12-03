using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Mindweave.Application;

namespace Mindweave.Testing;

/// <summary>
/// A log that keeps only what <see cref="Notify"/> writes when an event subscriber throws (health check C1-1). The test
/// harnesses fail a test that leaves one, unless the test throws from a subscriber on purpose.
/// </summary>
public sealed class SubscriberFailureLog : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _failures = new();

    public IReadOnlyCollection<string> Failures => _failures;

    public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

    /// <summary>Throws when a subscriber failed during the test.</summary>
    public void ThrowIfAny()
    {
        if (!_failures.IsEmpty)
        {
            throw new InvalidOperationException("An event subscriber threw (logged by Notify.All):\n" + string.Join("\n\n", _failures));
        }
    }

    public void Dispose()
    {
    }

    private sealed class Recorder(SubscriberFailureLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id == Notify.SubscriberFailed.Id)
            {
                log._failures.Enqueue($"{category}: {formatter(state, exception)}\n{exception}");
            }
        }
    }
}
