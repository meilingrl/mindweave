using System.Collections.Concurrent;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// Exceptions of tasks nobody awaited, as the app's handler would log them ("Unhandled exception"): those whose stack names
/// <c>owner</c>. The finalizer reports a task only once it is collected, so this collects a few times after
/// <c>settle</c>.
/// </summary>
internal static class UnobservedFailures
{
    public static async Task<IReadOnlyList<Exception>> CollectAsync(string owner, TimeSpan settle)
    {
        var seen = new ConcurrentQueue<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            foreach (var ex in e.Exception.Flatten().InnerExceptions)
            {
                if (ex.StackTrace?.Contains(owner, StringComparison.Ordinal) == true)
                {
                    seen.Enqueue(ex);
                }
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            await Task.Delay(settle);
            for (var i = 0; i < 5; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(20);
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }

        return [.. seen];
    }
}
