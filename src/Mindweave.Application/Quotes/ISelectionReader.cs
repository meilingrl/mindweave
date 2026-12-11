using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>Why no text could be read from the application in front.</summary>
public enum SelectionFailure
{
    /// <summary>The system has not allowed Mindweave to read other applications (on macOS, the accessibility permission).</summary>
    NotAllowed,

    /// <summary>Nothing is selected, or the application does not give its selection.</summary>
    NothingGiven,

    /// <summary>The application in front is Mindweave itself or has no name; nothing is taken from it.</summary>
    NoApplication,
}

/// <summary>What reading the selection found: the text and where it came from, or why there is none.</summary>
public sealed record SelectionReading(string? Text, QuoteSource? From, SelectionFailure? Failure)
{
    public static SelectionReading Of(string text, QuoteSource from) => new(text, from, null);

    public static SelectionReading Failed(SelectionFailure failure, QuoteSource? from = null) => new(null, from, failure);
}

/// <summary>
/// Reads the text selected in the application in front (architecture §18.1), on the machine, at the moment the shortcut is
/// pressed. On macOS this needs the accessibility permission, which Mindweave asks for only after explaining why.
/// </summary>
public interface ISelectionReader
{
    /// <summary>Whether this platform can read another application's selection at all.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Whether the system asks the user's permission for it (macOS: accessibility). Where it does not (Windows), Settings
    /// shows no permission row.
    /// </summary>
    bool AsksPermission { get; }

    /// <summary>Whether the system allows it now; it can change while Mindweave runs.</summary>
    bool IsAllowed { get; }

    /// <summary>Asks the system for the permission: on macOS its own prompt, which leads to System Settings.</summary>
    void AskToAllow();

    /// <summary>Opens the system's page where the permission is given or taken back.</summary>
    void OpenSystemSettings();

    /// <summary>
    /// From now until Mindweave quits, gets each application that comes to the front ready to give its selection, so the
    /// first press of the shortcut finds it ready (an Electron application builds what the system reads only when asked).
    /// </summary>
    void KeepReady();

    /// <summary>The selection of the application in front. Called on the UI thread, before Mindweave comes forward.</summary>
    SelectionReading Read();

    /// <summary>Brings back the application the last reading came from, once the box has gone.</summary>
    void ReturnToSource();
}
