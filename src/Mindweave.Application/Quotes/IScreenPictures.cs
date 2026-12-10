using Mindweave.Application.Languages;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>
/// Where a picture quote came from: the screen, for one taken with the rectangle, or the clipboard, for a pasted
/// screenshot; never an application or a window. The rectangle can be drawn over any window on any screen, and nothing
/// learns which, so the window in front when the shortcut was pressed is not claimed. A name is kept in the interface
/// language of the moment and read back in either.
/// </summary>
/// <remarks>
/// The four names are stored values: quotes, manual backups and shares keep them, and they are recognized when read back.
/// Like a stored name (AGENTS.md, naming rule 2), they do not follow a change of wording.
/// </remarks>
public static class PictureSource
{
    private static readonly BilingualText ScreenName = new("the screen", "屏幕");
    private static readonly BilingualText ClipboardName = new("the clipboard", "剪贴板");

    /// <summary>The source a picture taken with the rectangle is kept with.</summary>
    public static QuoteSource Screen => new(ScreenName.ToString(), null);

    /// <summary>The source a pasted screenshot is kept with.</summary>
    public static QuoteSource Clipboard => new(ClipboardName.ToString(), null);

    /// <summary>Whether a kept source is the clipboard's, whichever language it was kept in.</summary>
    public static bool IsClipboard(QuoteSource from) => Named(from, ClipboardName);

    /// <summary>Whether a kept source is the screen's or the clipboard's, whichever language it was kept in.</summary>
    public static bool Is(QuoteSource from) => Named(from, ScreenName) || Named(from, ClipboardName);

    /// <summary>
    /// The source a picture is shown and shared with: its own when it is the screen's or the clipboard's, the screen's
    /// otherwise. Earlier versions kept a rectangle with the application and window that were in front, which it need not
    /// have covered; that stored source is not rewritten, and it is not shown or sent.
    /// </summary>
    public static QuoteSource Of(QuoteSource from) => Is(from) ? from : Screen;

    private static bool Named(QuoteSource from, BilingualText name)
    {
        ArgumentNullException.ThrowIfNull(from);
        return from.Window is null && (from.Application == name.English || from.Application == name.Chinese);
    }
}

/// <summary>Why no picture was taken from the screen.</summary>
public enum CaptureFailure
{
    /// <summary>The system has not allowed Mindweave to record the screen (on macOS, the screen recording permission).</summary>
    NotAllowed,

    /// <summary>The user left the selection (Esc) without choosing a rectangle.</summary>
    Cancelled,

    /// <summary>The system's tool could not be run or gave no picture.</summary>
    Failed,
}

/// <summary>A picture taken from the screen (PNG bytes), or why there is none.</summary>
public sealed record ScreenCapture(byte[]? Png, CaptureFailure? Failure)
{
    public static ScreenCapture Of(byte[] png) => new(png, null);

    public static ScreenCapture Failed(CaptureFailure failure) => new(null, failure);
}

/// <summary>
/// Takes a picture of a rectangle the user chooses on the screen (requirements §10.11.1, architecture §18.1), when the
/// shortcut finds no selected text. On macOS the system's own selection is used (the crosshair of a screenshot), and it needs
/// the screen recording permission, which Mindweave asks for only after explaining why.
/// </summary>
public interface IScreenCapture
{
    /// <summary>Whether this platform can take a picture of the screen at all.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Whether the system asks the user's permission for it (macOS: screen recording). Where it does not (Windows), Settings
    /// shows no permission row.
    /// </summary>
    bool AsksPermission { get; }

    /// <summary>Whether the system allows it now. On macOS a permission given while Mindweave runs counts after it restarts.</summary>
    bool IsAllowed { get; }

    /// <summary>Asks the system for the permission: on macOS its own prompt, which leads to System Settings.</summary>
    void AskToAllow();

    /// <summary>Opens the system's page where the permission is given or taken back.</summary>
    void OpenSystemSettings();

    /// <summary>Lets the user choose a rectangle and takes its picture; returns when the user has chosen or left.</summary>
    Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken);
}

/// <summary>Recognizes the text in a picture, on the machine (architecture §18.1): nothing leaves it.</summary>
public interface ITextRecognizer
{
    /// <summary>Whether this platform can recognize text at all.</summary>
    bool IsAvailable { get; }

    /// <summary>The text in the picture, its lines in reading order; empty when none was found or recognition failed.</summary>
    Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken);
}
