using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Export;
using Mindweave.Infrastructure.Export;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The real file writer, whose writing of a large file (a manual backup) waits while <see cref="Hold"/> is set, inside the
/// write with its temporary file open, until the write is cancelled. A test can then cancel a save that is surely under
/// way: a cancel posted to a save that was not held raced it, and on a fast runner the save was done first (CI run
/// 46287980932, 2026-11-30).
/// </summary>
internal sealed class HeldFileWriter : IExportFileWriter
{
    private readonly AtomicFileWriter _inner = new(NullLogger<AtomicFileWriter>.Instance);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public volatile bool Hold;

    /// <summary>Completes when a write is held, its temporary file beside the target.</summary>
    public Task Reached => _reached.Task;

    public Task<ExportWriteMode> WriteAsync(ExportDestination destination, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        _inner.WriteAsync(destination, content, cancellationToken);

    public Task<ExportWriteMode> WriteAsync(ExportDestination destination, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken) =>
        _inner.WriteAsync(destination, async (stream, ct) =>
        {
            if (Hold)
            {
                _reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            }

            await write(stream, ct).ConfigureAwait(false);
        }, cancellationToken);
}
