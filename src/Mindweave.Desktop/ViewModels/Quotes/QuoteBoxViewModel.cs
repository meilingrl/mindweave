using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Desktop.ViewModels.Quotes;

/// <summary>What the box near the pointer shows.</summary>
public enum QuoteBoxKind
{
    /// <summary>The selected text, where it came from and a note field: Return keeps it, Esc discards it.</summary>
    Quote,

    /// <summary>A picture of the screen, the text recognized in it and a note field: Return keeps it, Esc discards it.</summary>
    Picture,

    /// <summary>Mindweave may not read other applications yet: why it needs to, before the system asks.</summary>
    NeedsAccess,

    /// <summary>Mindweave may not record the screen yet: why it needs to, before the system asks.</summary>
    NeedsScreenAccess,

    /// <summary>Nothing could be quoted: no selected text, or a picture that could not be taken or kept.</summary>
    NothingSelected,
}

/// <summary>
/// The small box that appears near the pointer after the shortcut (requirements §10.11.1): the quote, or the picture taken
/// from the screen with its recognized text, and a note field. Return keeps the quote, with or without a note, and Esc
/// discards it; the box then goes away. When the quote cannot be kept it stays and says why. Without a permission it explains
/// first and lets the system ask only on the user's word.
/// </summary>
public sealed partial class QuoteBoxViewModel : ViewModelBase
{
    /// <summary>
    /// How much of a long selection the box shows; all of it is kept up to a quote's limit, and <see cref="CutNotice"/> says
    /// when the selection is over that.
    /// </summary>
    public const int ShownLength = 600;

    private readonly string? _text;
    private readonly QuoteSource? _from;
    private readonly IPendingQuotes? _quotes;
    private readonly Action? _askToAllow;
    private readonly Action? _openSystemSettings;
    private readonly byte[]? _picture;
    private readonly Task<string>? _recognition;
    private readonly Task<bool>? _refusesPictures;
    private readonly WorkspaceId _workspace;

    /// <summary>The box for what reading the selection found: the text, or why there is none.</summary>
    public QuoteBoxViewModel(SelectionReading reading, IPendingQuotes quotes, ISelectionReader reader)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(reader);
        _text = reading.Text;
        _from = reading.From;
        _quotes = quotes;
        _askToAllow = reader.AskToAllow;
        _openSystemSettings = reader.OpenSystemSettings;
        Kind = reading.Text is not null ? QuoteBoxKind.Quote
            : reading.Failure == SelectionFailure.NotAllowed ? QuoteBoxKind.NeedsAccess
            : QuoteBoxKind.NothingSelected;
        Message = Kind == QuoteBoxKind.NothingSelected
            ? reading.From is { } from ? UiText.NothingSelected(from.Application) : UiText.NothingSelectedAnywhere
            : null;
    }

    private QuoteBoxViewModel(QuoteBoxKind kind, string? message, QuoteSource? from)
    {
        Kind = kind;
        Message = message;
        _from = from;
    }

    private QuoteBoxViewModel(byte[] picture, Task<string> recognition, Task<bool> refusesPictures, WorkspaceId workspace, IPendingQuotes quotes)
        : this(QuoteBoxKind.Picture, null, PictureSource.Screen)
    {
        _picture = picture;
        _recognition = recognition;
        _refusesPictures = refusesPictures;
        _workspace = workspace;
        _quotes = quotes;
        IsRecognizing = !recognition.IsCompleted;
        Recognized = ShowRecognizedAsync();
    }

    private QuoteBoxViewModel(IScreenCapture capture)
        : this(QuoteBoxKind.NeedsScreenAccess, null, null)
    {
        _askToAllow = capture.AskToAllow;
        _openSystemSettings = capture.OpenSystemSettings;
    }

    /// <summary>
    /// The box for a picture taken from the screen: shown at once, with its text once recognized. Return keeps it in
    /// <paramref name="workspace"/> (the one in use), after the recognition has finished, as from the screen
    /// (<see cref="PictureSource"/>). <paramref name="refusesPictures"/> is whether a model is connected that cannot view
    /// images (<see cref="Conversations.ModelConnectionNote.ModelRefusesPictures"/>): a picture with no text is then kept but
    /// marked as not sendable to it.
    /// </summary>
    public static QuoteBoxViewModel ForPicture(byte[] picture, Task<string> recognition, Task<bool> refusesPictures, WorkspaceId workspace, IPendingQuotes quotes)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(recognition);
        ArgumentNullException.ThrowIfNull(refusesPictures);
        ArgumentNullException.ThrowIfNull(quotes);
        return new(picture, recognition, refusesPictures, workspace, quotes);
    }

    /// <summary>Why a picture needs the screen recording permission, before the system asks.</summary>
    public static QuoteBoxViewModel ForScreenAccess(IScreenCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return new(capture);
    }

    /// <summary>Only a message: the picture came back blank, or could not be taken.</summary>
    public static QuoteBoxViewModel WithMessage(string message) => new(QuoteBoxKind.NothingSelected, message, null);

    public QuoteBoxKind Kind { get; }

    /// <summary>A picture's recognized text and its mark are shown (tests); completed for every other box.</summary>
    internal Task Recognized { get; } = Task.CompletedTask;

    public bool IsQuote => Kind == QuoteBoxKind.Quote;

    public bool IsPicture => Kind == QuoteBoxKind.Picture;

    /// <summary>The box keeps something: a text quote or a picture, with a note.</summary>
    public bool Keeps => IsQuote || IsPicture;

    public bool NeedsAccess => Kind == QuoteBoxKind.NeedsAccess;

    public bool NeedsScreenAccess => Kind == QuoteBoxKind.NeedsScreenAccess;

    /// <summary>A permission is explained, with the button that lets the system ask.</summary>
    public bool ExplainsPermission => NeedsAccess || NeedsScreenAccess;

    /// <summary>The selection on a few lines, cut at <see cref="ShownLength"/>.</summary>
    public string Excerpt => Flat(_text);

    /// <summary>The picture's bytes, for its thumbnail; null for a text quote.</summary>
    public byte[]? Picture => _picture;

    /// <summary>The text recognized in the picture, on a few lines; while recognizing, or when there is none, what the box says instead.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecognizedLine))]
    [NotifyPropertyChangedFor(nameof(CutNotice))]
    public partial string RecognizedText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecognizedLine))]
    [NotifyPropertyChangedFor(nameof(NotSendableReason))]
    public partial bool IsRecognizing { get; private set; }

    /// <summary>
    /// A model is connected and it cannot view images. Until it is read, and while no model is connected, nothing is marked:
    /// with none, the panel and the composer give that as the reason Send is off.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotSendableReason))]
    public partial bool ModelRefusesPictures { get; private set; }

    /// <summary>
    /// Why the picture, kept, cannot go to the current model: no text was recognized and the model cannot view images
    /// (requirements §10.11.1). Null otherwise, and while recognizing.
    /// </summary>
    public string? NotSendableReason => IsPicture && !IsRecognizing && RecognizedText.Length == 0 && ModelRefusesPictures ? UiText.PictureNotSendable : null;

    public string RecognizedLine => IsRecognizing ? UiText.PictureRecognizing
        : RecognizedText.Length == 0 ? UiText.PictureNoText
        : Flat(RecognizedText);

    public string? SourceLine => _from is { } from ? IsPicture ? UiText.PictureSourceLine(from) : UiText.QuoteSourceLine(from) : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CutNotice))]
    public partial string Note { get; set; } = string.Empty;

    /// <summary>What Return would cut (requirements §10.11.1: nothing is cut silently); null while nothing is over its limit.</summary>
    public string? CutNotice => Keeps
        ? UiText.QuoteCut(PendingQuotes.IsTextCut(IsPicture ? RecognizedText : _text), IsPicture, PendingQuotes.IsNoteCut(Note))
        : null;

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

    /// <summary>"Take a rectangle instead", in the accessibility explanation: the box goes and the rectangle takes over.</summary>
    public event EventHandler? RectangleWanted;

    /// <summary>Return: keeps the quote, then closes; anything else simply closes.</summary>
    [RelayCommand]
    private async Task KeepAsync()
    {
        if (!Keeps)
        {
            Closed?.Invoke(this, false);
            return;
        }

        PendingQuoteOutcome outcome;
        if (IsPicture)
        {
            var said = CutNotice;
            RecognizedText = (await RecognizedAsync()).Trim();
            if (CutNotice != said)
            {
                // Return came while recognizing, and the text found then is over a quote's limit: what the box said at Return
                // was not all that keeping cuts. Nothing is kept yet; the box says it now, and the next Return keeps the first part.
                return;
            }

            outcome = await _quotes!.AddPictureAsync(_workspace, _picture!, RecognizedText, _from!, Note, CancellationToken.None);
        }
        else
        {
            outcome = await _quotes!.AddAsync(_text!, _from!, Note, CancellationToken.None);
        }

        switch (outcome)
        {
            case PendingQuoteOutcome.Kept:
            case PendingQuoteOutcome.Cut: // The box said what is cut before Return, also for text recognized after it.
            case PendingQuoteOutcome.Empty:
                Closed?.Invoke(this, outcome != PendingQuoteOutcome.Empty);
                break;
            case PendingQuoteOutcome.Full:
                Message = UiText.QuoteListFull;
                break;
            default:
                Message = IsPicture ? UiText.PictureNotSaved : UiText.QuoteNotSaved;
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
        _askToAllow?.Invoke();
        AskedForAccess = true;
        Message = NeedsScreenAccess ? UiText.ScreenAccessWaiting : UiText.AccessWaiting;
    }

    [RelayCommand]
    private void OpenSystemSettings() => _openSystemSettings?.Invoke();

    [RelayCommand]
    private void TakeRectangle()
    {
        RectangleWanted?.Invoke(this, EventArgs.Empty);
        Closed?.Invoke(this, false);
    }

    /// <summary>The recognized text; empty when recognition was stopped or failed (the picture is kept without text).</summary>
    private async Task<string> RecognizedAsync()
    {
        try
        {
            return await _recognition!;
        }
#pragma warning disable CA1031 // Recognition is a help: without it the picture is kept with no text, as for a picture of none.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Services.DesktopLog.Swallowed(ex);
            return string.Empty;
        }
    }

    private async Task ShowRecognizedAsync()
    {
        RecognizedText = (await RecognizedAsync()).Trim();
        try
        {
            ModelRefusesPictures = await _refusesPictures!;
        }
#pragma warning disable CA1031 // A mark: when the settings cannot be read, sending says what is wrong.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Services.DesktopLog.Swallowed(ex);
        }

        IsRecognizing = false;
    }

    private static string Flat(string? text)
    {
        var flat = string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= ShownLength ? flat : string.Concat(flat.AsSpan(0, ShownLength).TrimEnd(), "…");
    }
}
