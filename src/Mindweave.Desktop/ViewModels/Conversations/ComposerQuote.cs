using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// One quote in the composer's list (requirements §10.11.1): its number in the question, the quoted passage, and a note the
/// user may write on it. It goes with the question as numbered material; removing it renumbers the rest.
/// </summary>
public sealed partial class ComposerQuote : ViewModelBase
{
    /// <summary>How much of a long quote the composer shows; the whole text is sent.</summary>
    public const int ShownLength = 280;

    private readonly QuoteBlock _quote;
    private readonly Action<ComposerQuote> _remove;

    public ComposerQuote(QuoteBlock quote, Action<ComposerQuote> remove)
    {
        ArgumentNullException.ThrowIfNull(quote);
        _quote = quote;
        _remove = remove;
        Note = quote.Note ?? string.Empty;
        Number = quote.Number;
    }

    /// <summary>[n]: its place in the list, which is its number in the question.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(RemoveName))]
    public partial int Number { get; set; }

    public string Label => $"[{Number}]";

    public string Text => _quote.Text;

    /// <summary>A picture taken from the screen: its thumbnail shows above its recognized text.</summary>
    public QuotePicture? Picture => _quote.Picture;

    public bool IsPicture => _quote.Picture is not null;

    /// <summary>The passage, or a picture's recognized text, on one or a few lines, cut at <see cref="ShownLength"/>.</summary>
    public string Excerpt
    {
        get
        {
            if (IsPicture && string.IsNullOrWhiteSpace(_quote.Text))
            {
                return UiText.PictureNoText;
            }

            var flat = string.Join(' ', _quote.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return flat.Length <= ShownLength ? flat : string.Concat(flat.AsSpan(0, ShownLength).TrimEnd(), "…");
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoteFull))]
    public partial string Note { get; set; }

    /// <summary>
    /// The note is as long as a quote's note may be. The quote panel's note field takes no more and says so, so a longer paste
    /// is not cut unsaid; the composer's field takes more, and sending then refuses the question with the reason.
    /// </summary>
    public bool IsNoteFull => Note.Length >= QuoteBlock.MaxNote;

    /// <summary>
    /// A model is connected and it cannot view images (<see cref="ModelConnectionNote.ModelRefusesPictures"/>). The list
    /// holding the quote sets it, and leaves it off while it does not know and while no model is connected (requirements
    /// §10.11.1: only a picture with no text, for a model that cannot view images, is marked).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotSendableReason), nameof(IsNotSendable))]
    public partial bool ModelRefusesPictures { get; set; }

    /// <summary>Why the quote cannot go to the current model: a picture with no recognized text it cannot view. Null otherwise.</summary>
    public string? NotSendableReason => IsPicture && string.IsNullOrWhiteSpace(_quote.Text) && ModelRefusesPictures ? UiText.PictureNotSendable : null;

    public bool IsNotSendable => NotSendableReason is not null;

    /// <summary>For a quote from outside: the application and window it came from.</summary>
    public string? SourceLine => _quote.From is { } from ? IsPicture ? UiText.PictureSourceLine(from) : UiText.QuoteSourceLine(from) : null;

    public bool HasSource => _quote.From is not null;

    public string RemoveName => UiText.RemoveQuote(Number);

    /// <summary>The quote as it goes with the question: a blank note is none.</summary>
    public QuoteBlock Block => _quote with { Number = Number, Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim() };

    [RelayCommand]
    private void Remove() => _remove(this);
}
