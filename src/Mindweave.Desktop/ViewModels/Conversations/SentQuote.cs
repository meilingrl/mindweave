using CommunityToolkit.Mvvm.Input;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// A quote of a sent question (requirements §10.11.1): shown above the user's words, never as text the user wrote, with its
/// number and note. A quote of a passage of an answer leads back to it. A picture taken from the screen shows as the chip a
/// sent image has, which opens it in the viewer, above its recognized text.
/// </summary>
public sealed class SentQuote
{
    public SentQuote(QuoteBlock quote, Action<QuotedPassage>? open, Action<AttachmentChip>? openPicture = null)
    {
        ArgumentNullException.ThrowIfNull(quote);
        Quote = quote;
        GoCommand = new RelayCommand(() => open?.Invoke(quote.Passage!), () => open is not null && quote.Passage is not null);
        Picture = quote.Picture is { } picture
            ? AttachmentChip.ForBlock(new AttachmentBlock(picture.Resource, UiText.PictureChipName(quote.Number), picture.MediaType, picture.Size, null), openPicture)
            : null;
    }

    /// <summary>The chip of a picture quote's picture; null for a quote of text.</summary>
    public AttachmentChip? Picture { get; }

    public bool HasPicture => Picture is not null;

    public QuoteBlock Quote { get; }

    public int Number => Quote.Number;

    public string Label => $"[{Quote.Number}]";

    public string Text => Quote.Picture is not null && string.IsNullOrWhiteSpace(Quote.Text) ? UiText.PictureNoText : Quote.Text;

    public string? NoteLine => Quote.Note is { } note ? UiText.QuoteNoteLine(note) : null;

    public bool HasNote => Quote.Note is not null;

    /// <summary>For a quote from outside: the application and window it came from.</summary>
    public string? SourceLine => Quote.From is { } from ? HasPicture ? UiText.PictureSourceLine(from) : UiText.QuoteSourceLine(from) : null;

    public bool HasSource => Quote.From is not null;

    /// <summary>It is a passage of an answer, so it can be gone to.</summary>
    public bool CanGo => GoCommand.CanExecute(null);

    public string? GoTip => CanGo ? UiText.GoToQuotedPassage : null;

    public RelayCommand GoCommand { get; }
}
