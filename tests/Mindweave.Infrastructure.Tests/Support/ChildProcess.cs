using System.Diagnostics;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

/// <summary>Runs Mindweave.TestHost so a test can kill a real process at a known point.</summary>
public sealed class ChildProcess : IDisposable
{
    private readonly Process _process;

    private ChildProcess(Process process) => _process = process;

    public static ChildProcess Start(string command, string dataDirectory, params string[] arguments)
    {
        var host = Path.Combine(AppContext.BaseDirectory, "Mindweave.TestHost.dll");
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(host);
        info.ArgumentList.Add(command);
        info.ArgumentList.Add(dataDirectory);
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return new ChildProcess(Process.Start(info) ?? throw new InvalidOperationException("Could not start test host."));
    }

    /// <summary>
    /// The child's next line of output, waiting <paramref name="timeout"/> counted while this process runs
    /// (<see cref="TestWaits.WithinAsync{T}(Task{T}, TimeSpan, CancellationToken, string?, string?, int)"/>): a runner that
    /// pauses the machine pauses the child too.
    /// </summary>
    public async Task<string> WaitForLineAsync(TimeSpan timeout)
    {
        using var stop = new CancellationTokenSource();
        try
        {
            var line = await _process.StandardOutput.ReadLineAsync(stop.Token).AsTask().WithinAsync(timeout);
            return line ?? throw new InvalidOperationException(
                $"Test host exited: {await _process.StandardError.ReadToEndAsync(stop.Token).WithinAsync(timeout)}");
        }
        finally
        {
            await stop.CancelAsync();
        }
    }

    public async Task KillAsync()
    {
        _process.Kill(entireProcessTree: true);
        await _process.WaitForExitAsync();
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
        }

        _process.Dispose();
    }
}
