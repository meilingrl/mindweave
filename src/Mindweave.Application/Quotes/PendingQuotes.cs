using Microsoft.Extensions.Logging;
using Mindweave.Application.Languages;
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

    /// <summary>
    /// It waits with the others, but cut: its text was over <see cref="QuoteBlock.MaxText"/> or its note over
    /// <see cref="QuoteBlock.MaxNote"/>, and only the first part of each is kept, ending with <see cref="PendingQuotes.CutLine"/>.
    /// The box said so before it was kept.
    /// </summary>
    Cut,
}

/// <summary>
/// The quotes taken from outside that wait in the menu-bar item until they are sent (requirements §10.11.1, architecture §18.2).
/// Every change is written at once: a quote is kept only once it is saved, so what the item shows is what survives quitting.
/// Changes are made one after another, in the order they were asked for.
/// </summary>
public sealed partial class PendingQuotes(
    IPendingQuoteStore store, IClock clock, StorageHealth health, ILogger<PendingQuotes> logger, Resources.ResourceService pictures) : IPendingQuotes, IDisposable
{
    /// <summary>The most quotes that wait at once, the same as one question takes.</summary>
    public const int MaxQuotes = 20;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<QuoteBlock> _quotes = [];

    /// <summary>The waiting quotes in their order, numbered from 1.</summary>
    public IReadOnlyList<QuoteBlock> Quotes => Volatile.Read(ref _quotes);

    public int Count => Quotes.Count;

    /// <summary>Raised after the list changed and was saved, on whichever thread finished the save.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised after a deleted workspace took the pictures kept in it, once this list has let go of its own: a composer that
    /// holds a picture quote looks whether its picture is gone (<see cref="GoneAsync"/>). On whichever thread finished the delete.
    /// </summary>
    public event EventHandler? PicturesGone;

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
    /// <see cref="QuoteBlock.MaxText"/> is cut to it, and the note to <see cref="QuoteBlock.MaxNote"/>, each ending with
    /// <see cref="CutLine"/>; the outcome is then <see cref="PendingQuoteOutcome.Cut"/>, never <see cref="PendingQuoteOutcome.Kept"/>.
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
            return !await WriteAsync([.. _quotes, quote], cancellationToken).ConfigureAwait(false) ? PendingQuoteOutcome.NotSaved
                : IsCut(text, note) ? PendingQuoteOutcome.Cut
                : PendingQuoteOutcome.Kept;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Keeps a picture taken from the screen, after the others: its resource first, then the quote that refers to it. A
    /// picture that cannot be kept, or a quote that cannot be saved, leaves nothing behind. The recognized text is cut to
    /// <see cref="QuoteBlock.MaxText"/> and the note to <see cref="QuoteBlock.MaxNote"/>, with the line, as for a text quote, and the outcome
    /// is then <see cref="PendingQuoteOutcome.Cut"/>. A picture whose resource is dropped later goes with the next clean-up of resources.
    /// </summary>
    public async Task<PendingQuoteOutcome> AddPictureAsync(
        Core.Workspaces.WorkspaceId workspace, byte[] png, string recognizedText, QuoteSource from, string? note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(png);
        ArgumentNullException.ThrowIfNull(recognizedText);
        ArgumentNullException.ThrowIfNull(from);
        if (png.Length == 0)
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

            if (health.IsBlocked)
            {
                LogBlocked(logger);
                return PendingQuoteOutcome.NotSaved;
            }

            var recognized = Cut(recognizedText.Trim(), QuoteBlock.MaxText);
            QuotePicture? picture;
            try
            {
                picture = await pictures.KeepAsync(workspace, png, recognized, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Storage refusing it, or the workspace deleted while the box was open: not kept, and the box says so.
            catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogNotSaved(logger, failure);
                return PendingQuoteOutcome.NotSaved;
            }

            if (picture is null)
            {
                return PendingQuoteOutcome.Empty;
            }

            var quote = new QuoteBlock(_quotes.Count + 1, recognized, NoteOf(note)) { From = from, Picture = picture };
            if (await WriteAsync([.. _quotes, quote], cancellationToken).ConfigureAwait(false))
            {
                return IsCut(recognizedText.Trim(), note) ? PendingQuoteOutcome.Cut : PendingQuoteOutcome.Kept;
            }

            await ReleaseQuietlyAsync(picture).ConfigureAwait(false);
            return PendingQuoteOutcome.NotSaved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Changes the waiting quotes (the panel removed one, wrote a note, or sent some): <paramref name="change"/> gets the list as
    /// it is when this change's turn comes, after any change asked for before it, so a quote kept meanwhile is not lost and one
    /// sent meanwhile does not come back. The result is numbered again in its order. False when it could not be saved; the
    /// list then stays as it was.
    /// </summary>
    public async Task<bool> ChangeAsync(Func<IReadOnlyList<QuoteBlock>, IReadOnlyList<QuoteBlock>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var next = change(_quotes).Select((q, i) => q with { Number = i + 1, Note = NoteOf(q.Note) }).ToList();
            return next.SequenceEqual(_quotes) || await WriteAsync(next, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Lets go of the quotes whose picture is gone. A workspace that is deleted takes the pictures kept while it was in use, and
    /// their stored quotes with them; the list follows, so it no longer offers them. Nothing is written. A failed look is
    /// logged and the list stays as it is; the store leaves such a quote out when it next writes the list.
    /// </summary>
    public async Task ForgetGonePicturesAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var gone = await GoneAsync(_quotes.Select(q => q.Picture), CancellationToken.None).ConfigureAwait(false);
            var rest = new List<QuoteBlock>(_quotes.Count);
            foreach (var quote in _quotes)
            {
                if (quote.Picture is null || !gone.Contains(quote.Picture.Resource))
                {
                    rest.Add(quote with { Number = rest.Count + 1 });
                }
            }

            if (rest.Count < _quotes.Count)
            {
                Publish(rest);
            }
        }
#pragma warning disable CA1031 // Called after a delete that has already happened; see summary.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogNotForgotten(logger, failure);
        }
        finally
        {
            _gate.Release();
        }

        Notify.All(PicturesGone, this, logger);
    }

    /// <summary>The resources of those of <paramref name="quoted"/> that are no longer stored; a quote with no picture is passed over.</summary>
    public async Task<IReadOnlySet<Core.Resources.ResourceId>> GoneAsync(IEnumerable<QuotePicture?> quoted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quoted);
        var gone = new HashSet<Core.Resources.ResourceId>();
        foreach (var resource in quoted.OfType<QuotePicture>().Select(p => p.Resource).Distinct().ToList())
        {
            if (await pictures.GetAsync(resource, cancellationToken).ConfigureAwait(false) is null)
            {
                gone.Add(resource);
            }
        }

        return gone;
    }

    /// <summary>
    /// <paramref name="quotes"/> without <paramref name="gone"/>: each one gone takes away the first waiting quote with its
    /// text and source, whatever its number or note is now.
    /// </summary>
    public static IReadOnlyList<QuoteBlock> Without(IReadOnlyList<QuoteBlock> quotes, IEnumerable<QuoteBlock> gone)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        ArgumentNullException.ThrowIfNull(gone);
        var rest = quotes.ToList();
        foreach (var quote in gone)
        {
            var at = rest.FindIndex(q => IsSame(q, quote));
            if (at >= 0)
            {
                rest.RemoveAt(at);
            }
        }

        return rest;
    }

    /// <summary>The same quote taken from outside: the same text from the same place, and the same picture if it is one.</summary>
    public static bool IsSame(QuoteBlock a, QuoteBlock b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Text == b.Text && a.From == b.From && a.Picture?.Resource == b.Picture?.Resource;
    }

    /// <summary>Whether keeping cuts a quote's text: it is over <see cref="QuoteBlock.MaxText"/>.</summary>
    public static bool IsTextCut(string? text) => text?.Length > QuoteBlock.MaxText;

    /// <summary>Whether keeping cuts a note: once trimmed, it is over <see cref="QuoteBlock.MaxNote"/>.</summary>
    public static bool IsNoteCut(string? note) => note?.Trim().Length > QuoteBlock.MaxNote;

    /// <summary>
    /// The line a cut text or note ends with, in the interface language at keeping: it is part of the text, so the user sees it
    /// wherever the quote is shown, and the model gets it with the quote.
    /// </summary>
    public static string CutLine => Bilingual.T("[Cut: only the first part was kept.]", "【已截断：只保留了前一部分。】");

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
#pragma warning disable CA1031 // Any other refusal of the write: the list stays as it was, and the box says the quote is not kept.
        catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogNotSaved(logger, failure);
            return false;
        }

        Publish(numbered);
        return true;
    }

    private async Task ReleaseQuietlyAsync(QuotePicture picture)
    {
        try
        {
            await pictures!.ReleaseAsync(picture, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A picture left behind goes with the next clean-up of resources.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogNotReleased(logger, failure);
        }
    }

    private void Publish(IReadOnlyList<QuoteBlock> quotes)
    {
        Volatile.Write(ref _quotes, quotes);
        Notify.All(Changed, this, logger);
    }

    private static string? NoteOf(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : Cut(note.Trim(), QuoteBlock.MaxNote);

    private static bool IsCut(string text, string? note) => IsTextCut(text) || IsNoteCut(note);

    /// <summary>
    /// <paramref name="text"/> when it is within <paramref name="max"/>; otherwise its first part, never ending in half a
    /// surrogate pair, then <see cref="CutLine"/> on a line of its own, together within <paramref name="max"/>.
    /// </summary>
    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var line = "\n" + CutLine;
        var end = max - line.Length;
        return text[..(char.IsHighSurrogate(text[end - 1]) ? end - 1 : end)] + line;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Storage is paused; the waiting quotes stay as they were")]
    private static partial void LogBlocked(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A quote from outside could not be saved; the waiting quotes stay as they were")]
    private static partial void LogNotSaved(ILogger logger, Exception failure);

    [LoggerMessage(Level = LogLevel.Information, Message = "The picture of a quote that was not kept stays until the next clean-up of resources")]
    private static partial void LogNotReleased(ILogger logger, Exception failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The waiting quotes could not be checked for pictures that are gone; they stay as they were")]
    private static partial void LogNotForgotten(ILogger logger, Exception failure);
}
