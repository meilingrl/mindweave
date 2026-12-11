using Mindweave.Application.Languages;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>
/// The two sources a picture quote is kept with when it names no application (requirements §10.11.1): the screen, for a
/// rectangle with no application in front or one whose application and window the user cleared in the box, and the
/// clipboard, for a screenshot pasted in the quote panel. A name is kept in the interface language of the moment and is
/// recognized in either, so a quote kept, backed up or shared in one language is described the same way in the other.
/// </summary>
/// <remarks>
/// The four names are stored values: quotes, manual backups and shares keep them, and the shared page recognizes them too.
/// Like a stored name (AGENTS.md, naming rule 2), they do not follow a change of wording.
/// </remarks>
public static class QuoteSources
{
    private static readonly BilingualText ScreenName = new("the screen", "屏幕");
    private static readonly BilingualText ClipboardName = new("the clipboard", "剪贴板");

    /// <summary>The source of a picture of the screen that names no application.</summary>
    public static QuoteSource Screen => new(ScreenName.ToString(), null);

    /// <summary>The source of a pasted screenshot.</summary>
    public static QuoteSource Clipboard => new(ClipboardName.ToString(), null);

    /// <summary>Whether a kept source is the screen's, whichever language it was kept in.</summary>
    public static bool IsScreen(QuoteSource from) => Named(from, ScreenName);

    /// <summary>Whether a kept source is the clipboard's, whichever language it was kept in.</summary>
    public static bool IsClipboard(QuoteSource from) => Named(from, ClipboardName);

    /// <summary>
    /// Whether a kept source names no application: a picture of the screen, also one a share carried as its text alone.
    /// </summary>
    public static bool NamesNoApplication(QuoteSource from) => IsScreen(from) || IsClipboard(from);

    private static bool Named(QuoteSource from, BilingualText name)
    {
        ArgumentNullException.ThrowIfNull(from);
        return from.Window is null && (from.Application == name.English || from.Application == name.Chinese);
    }
}
