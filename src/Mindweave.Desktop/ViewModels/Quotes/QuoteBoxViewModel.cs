using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Quotes;

namespace Mindweave.Desktop.ViewModels.Quotes;

/// <summary>What the box near the pointer shows.</summary>
public enum QuoteBoxKind
{
    /// <summary>The selected text, where it came from and a note field: Return keeps it, Esc discards it.</summary>
    Quote,

    /// <summary>Mindweave may not read other applications yet: why it needs to, before the system asks.</summary>
    NeedsAccess,

    /// <summary>No selected text could be read.</summary>
    NothingSelected,
}

/// <summary>
/// The small box that appears near the pointer after the shortcut (requirements §10.11.1): the quote and a note field. Return
/// keeps the quote, with or without a note, and Esc discards it; the box then goes away. When the quote cannot be kept it
/// stays and says why. Without the permission it explains first and lets the system ask only on the user's word.
/// </summary>
public sealed partial class QuoteBoxViewModel : ViewModelBase
{
    /// <summary>How much of a long selection the box shows; the whole of it is kept.</summary>
    public const int ShownLength = 600;

    private readonly SelectionReading _reading;
    private readonly IPendingQuotes _quotes;
    private readonly ISelectionReader _reader;

    public QuoteBoxViewModel(SelectionReading reading, IPendingQuotes quotes, ISelectionReader reader)
    {
        ArgumentNullException.ThrowIfNull(reading);
        _reading = reading;
        _quotes = quotes;
        _reader = reader;
        Kind = reading.Text is not null ? QuoteBoxKind.Quote
            : reading.Failure == SelectionFailure.NotAllowed ? QuoteBoxKind.NeedsAccess
            : QuoteBoxKind.NothingSelected;
        Message = Kind == QuoteBoxKind.NothingSelected
            ? reading.From is { } from ? UiText.NothingSelected(from.Application) : UiText.NothingSelectedAnywhere
            : null;
    }

    public QuoteBoxKind Kind { get; }

    public bool IsQuote => Kind == QuoteBoxKind.Quote;

    public bool NeedsAccess => Kind == QuoteBoxKind.NeedsAccess;

    /// <summary>The selection on a few lines, cut at <see cref="ShownLength"/>.</summary>
    public string Excerpt
    {
        get
        {
            var text = _reading.Text ?? string.Empty;
            var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return flat.Length <= ShownLength ? flat : string.Concat(flat.AsSpan(0, ShownLength).TrimEnd(), "…");
        }
    }

    public string? SourceLine => _reading.From is { } from ? UiText.QuoteSourceLine(from) : null;

    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    /// <summary>Why the quote was not kept, or what to do next; null while there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    public bool HasMessage => Message is not null;

    /// <summary>Whether the user asked the system for the permission from this box.</summary>
    [ObservableProperty]
    public partial bool AskedForAccess { get; private set; }

    /// <summary>The box is done: true when a quote was kept.</summary>
    public event EventHandler<bool>? Closed;

    /// <summary>Return: keeps the quote, then closes; anything else simply closes.</summary>
    [RelayCommand]
    private async Task KeepAsync()
    {
        if (!IsQuote)
        {
            Closed?.Invoke(this, false);
            return;
        }

        var outcome = await _quotes.AddAsync(_reading.Text!, _reading.From!, Note, CancellationToken.None);
        switch (outcome)
        {
            case PendingQuoteOutcome.Kept:
            case PendingQuoteOutcome.Empty:
                Closed?.Invoke(this, outcome == PendingQuoteOutcome.Kept);
                break;
            case PendingQuoteOutcome.Full:
                Message = UiText.QuoteListFull;
                break;
            default:
                Message = UiText.QuoteNotSaved;
                break;
        }
    }

    /// <summary>Esc: nothing is kept.</summary>
    [RelayCommand]
    private void Discard() => Closed?.Invoke(this, false);

    /// <summary>After the explanation: the system's own prompt, which leads to System Settings.</summary>
    [RelayCommand]
    private void Allow()
    {
        _reader.AskToAllow();
        AskedForAccess = true;
        Message = UiText.AccessWaiting;
    }

    [RelayCommand]
    private void OpenSystemSettings() => _reader.OpenSystemSettings();
}
