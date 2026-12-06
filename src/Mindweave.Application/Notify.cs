using Microsoft.Extensions.Logging;

namespace Mindweave.Application;

/// <summary>
/// The one way an Application service raises its events (health check C1-1): each subscriber is called in its own try, so
/// one that throws neither stops the others from being told nor reaches the code that raised the event (a run, a send, a
/// save, the storage recovery loop). A failure is logged with the owner's logger under <see cref="SubscriberFailed"/>.
/// Events are raised on whatever thread made the change; a handler only checks a flag and posts its work
/// (docs/design/failure-handling.md).
/// </summary>
public static partial class Notify
{
    /// <summary>The event id every subscriber failure is logged under; the test harnesses fail a test that logs it.</summary>
    public static readonly EventId SubscriberFailed = new(9100, nameof(SubscriberFailed));

    public static void All(EventHandler? handlers, object sender, ILogger logger)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
        {
            try
            {
                // A run's held language stays with the run; the subscriber speaks the interface's.
                using (Languages.CurrentLanguage.Release())
                {
                    handler(sender, EventArgs.Empty);
                }
            }
#pragma warning disable CA1031 // A subscriber's failure is logged; it must not reach the code that raised the event.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSubscriberFailed(logger, ex, sender.GetType().Name, handler.Method.Name);
            }
        }
    }

    public static void All<T>(EventHandler<T>? handlers, object sender, T args, ILogger logger)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
        {
            try
            {
                using (Languages.CurrentLanguage.Release())
                {
                    handler(sender, args);
                }
            }
#pragma warning disable CA1031 // A subscriber's failure is logged; it must not reach the code that raised the event.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSubscriberFailed(logger, ex, sender.GetType().Name, handler.Method.Name);
            }
        }
    }

    [LoggerMessage(EventId = 9100, EventName = nameof(SubscriberFailed), Level = LogLevel.Error, Message = "A subscriber of {Owner} failed in {Handler}")]
    private static partial void LogSubscriberFailed(ILogger logger, Exception exception, string owner, string handler);
}
