using CommunityToolkit.Mvvm.Input;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// A quote of a sent question (requirements §10.11.1): shown above the user's words, never as text the user wrote, with its
/// number and note. A quote of a passage of an answer leads back to it.
/// </summary>
public sealed class SentQuote
{
    public SentQuote(QuoteBlock quote, Action<QuotedPassage>? open)
    {
        ArgumentNullException.ThrowIfNull(quote);
        Quote = quote;
        GoCommand = new RelayCommand(() => open?.Invoke(quote.Passage!), () => open is not null && quote.Passage is not null);
    }

    public QuoteBlock Quote { get; }

    public int Number => Quote.Number;

    public string Label => $"[{Quote.Number}]";

    public string Text => Quote.Text;

    public string? NoteLine => Quote.Note is { } note ? UiText.QuoteNoteLine(note) : null;

    public bool HasNote => Quote.Note is not null;

    /// <summary>For a quote from outside: the application and window it came from.</summary>
    public string? SourceLine => Quote.From is { } from ? UiText.QuoteSourceLine(from) : null;

    public bool HasSource => Quote.From is not null;

    /// <summary>It is a passage of an answer, so it can be gone to.</summary>
    public bool CanGo => GoCommand.CanExecute(null);

    public string? GoTip => CanGo ? UiText.GoToQuotedPassage : null;

    public RelayCommand GoCommand { get; }
}
