using Microsoft.Extensions.Logging;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>What became of a quote taken from outside.</summary>
public enum PendingQuoteOutcome
{
    /// <summary>It waits with the others.</summary>
    Kept,

    /// <summary>There was nothing to keep: the text was empty.</summary>
    Empty,

    /// <summary>
    /// Saving it failed, so it is not kept (requirements §10.11.1): the box says so, and the selection is still in the other
    /// application.
    /// </summary>
    NotSaved,

    /// <summary>The list is full; one must be sent or removed first.</summary>
    Full,
}

/// <summary>
/// The quotes taken from outside that wait in the menu-bar item until they are sent (requirements §10.11.1, architecture §18.2).
/// Every change is written at once: a quote is kept only once it is saved, so what the item shows is what survives quitting.
/// Changes are made one after another, in the order they were asked for.
/// </summary>
public sealed partial class PendingQuotes(IPendingQuoteStore store, IClock clock, StorageHealth health, ILogger<PendingQuotes> logger) : IDisposable
{
    /// <summary>The most quotes that wait at once, the same as one question takes.</summary>
    public const int MaxQuotes = 20;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<QuoteBlock> _quotes = [];

    /// <summary>The waiting quotes in their order, numbered from 1.</summary>
    public IReadOnlyList<QuoteBlock> Quotes => Volatile.Read(ref _quotes);

    public int Count => Quotes.Count;

    /// <summary>Raised after the list changed and was saved, on the thread that made the change.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads the quotes kept from before; on failure the list starts empty and says nothing of the stored ones.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Publish(await store.GetAsync(cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Keeps a quote taken from another application, after the others. <paramref name="text"/> longer than
    /// <see cref="QuoteBlock.MaxText"/> is cut to it, and the note to <see cref="QuoteBlock.MaxNote"/>.
    /// </summary>
    public async Task<PendingQuoteOutcome> AddAsync(string text, QuoteSource from, string? note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(from);
        if (string.IsNullOrWhiteSpace(text))
        {
            return PendingQuoteOutcome.Empty;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_quotes.Count >= MaxQuotes)
            {
                return PendingQuoteOutcome.Full;
            }

            var quote = new QuoteBlock(_quotes.Count + 1, Cut(text, QuoteBlock.MaxText), NoteOf(note)) { From = from };
            return await WriteAsync([.. _quotes, quote], cancellationToken).ConfigureAwait(false)
                ? PendingQuoteOutcome.Kept
                : PendingQuoteOutcome.NotSaved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Replaces the waiting quotes with <paramref name="quotes"/> (the panel removed one, changed a note, or sent some), numbered
    /// again in their order. False when it could not be saved; the list then stays as it was.
    /// </summary>
    public async Task<bool> ReplaceAsync(IReadOnlyList<QuoteBlock> quotes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var next = quotes.Select((q, i) => q with { Number = i + 1, Note = NoteOf(q.Note) }).ToList();
            return next.SequenceEqual(_quotes) || await WriteAsync(next, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<bool> WriteAsync(IReadOnlyList<QuoteBlock> quotes, CancellationToken cancellationToken)
    {
        var numbered = quotes.Select((q, i) => q with { Number = i + 1 }).ToList();
        if (health.IsBlocked)
        {
            // Storage is paused after an earlier failure; nothing new is written until it recovers.
            LogBlocked(logger);
            return false;
        }

        try
        {
            await store.SaveAsync(numbered, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }
        catch (StorageWriteException failure)
        {
            LogNotSaved(logger, failure);
            health.Report(failure);
            return false;
        }

        Publish(numbered);
        return true;
    }

    private void Publish(IReadOnlyList<QuoteBlock> quotes)
    {
        Volatile.Write(ref _quotes, quotes);
        Notify.All(Changed, this, logger);
    }

    private static string? NoteOf(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : Cut(note.Trim(), QuoteBlock.MaxNote);

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    [LoggerMessage(Level = LogLevel.Information, Message = "Storage is paused; the waiting quotes stay as they were")]
    private static partial void LogBlocked(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A quote from outside could not be saved; the waiting quotes stay as they were")]
    private static partial void LogNotSaved(ILogger logger, Exception failure);
}
