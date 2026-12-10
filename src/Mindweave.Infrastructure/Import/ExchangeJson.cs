using System.Globalization;
using System.Text.Json;
using Mindweave.Application.Exchange;
using Mindweave.Application.Import;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;

namespace Mindweave.Infrastructure.Import;

/// <summary>
/// The checked reading of the exchange document's values (architecture §16, seam E5; health check C4-3): the one place where the
/// limits on numbers, texts, names, identities and times are enforced, for both readers (a share and a manual backup). A value
/// out of its limits is damage: it throws <see cref="FormatException"/>, and the reader refuses the file with that reason. A
/// name the format chooses from that this version does not know is not damage: it throws <see cref="NewerFormatException"/>
/// (<see cref="Unknown"/>).
/// </summary>
internal static class ExchangeJson
{
    /// <summary>A document's kind: one this version does not know is a newer Mindweave's.</summary>
    public static string Kind(JsonElement value)
    {
        var kind = Text(value);
        return kind is ExchangeDocument.StructureKind or ExchangeDocument.ContentKind or ExchangeDocument.DeviceKind
            ? kind
            : throw Unknown(kind, "A kind of document this version does not know.");
    }

    /// <summary>
    /// The form of every name the format chooses from, as the writers make them (docs/design/sharing-backup.md §9, 3a point 2):
    /// lower-case letters and digits from a letter on, words joined by "_".
    /// </summary>
    public static bool IsName(string text) =>
        text.Length > 0 && char.IsAsciiLetterLower(text[0]) && text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_');

    /// <summary>
    /// What a reader throws for a name the format chooses from that this version does not know: a newer Mindweave's when it has
    /// a name's form (<see cref="IsName"/>), damage when it has none, since no writer makes such a name.
    /// </summary>
    public static FormatException Unknown(string name, string message) =>
        IsName(name) ? new NewerFormatException(message) : new FormatException("A name is not in the form the format gives names.");

    public static int Number(JsonElement value, int most = ImportLimits.MaxNumber) =>
        value.GetInt32() is var number && number >= 0 && number <= most ? number : throw new FormatException("A number is out of range.");

    /// <summary>A text up to <see cref="ImportLimits.MaxTextLength"/>.</summary>
    public static string Body(JsonElement value)
    {
        var text = Text(value);
        return text.Length > ImportLimits.MaxTextLength ? throw new FormatException("A text is too long.") : text;
    }

    public static string? Optional(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? Body(value) : null;

    public static ConversationId Identity(JsonElement value) => new(Uuid(value));

    /// <summary>An identity in the "D" form, never empty.</summary>
    public static Guid Uuid(JsonElement value)
    {
        var id = Guid.ParseExact(Text(value), "D");
        return id == Guid.Empty ? throw new FormatException("An identity is never empty.") : id;
    }

    /// <summary>A text up to <see cref="ImportLimits.MaxNameLength"/>.</summary>
    public static string Name(JsonElement value)
    {
        var text = Text(value);
        return text.Length > ImportLimits.MaxNameLength ? throw new FormatException("A name is too long.") : text;
    }

    public static string NonEmpty(JsonElement value) => Name(value) is { Length: > 0 } text ? text : throw new FormatException("A name is empty.");

    /// <summary>A text as Markdown reads it: without the NUL character, which would also end it for the database's own checks.</summary>
    public static string Text(JsonElement value) => value.GetString()?.Replace('\0', '�') ?? throw new FormatException("A text is missing.");

    /// <summary>
    /// A quote (requirements §10.11.1): its number from 1, its text and note within their limits, a passage's place in the
    /// form a branch source's anchor has, and where a quote from outside came from. A picture quote's picture is read only
    /// with the <paramref name="material"/> it names (a manual backup); its text may then be empty.
    /// </summary>
    public static QuoteBlock Quote(JsonElement quote) => Quote(quote, null);

    public static QuoteBlock Quote(JsonElement quote, IReadOnlyDictionary<ResourceId, ExchangeResource>? material)
    {
        var text = Text(quote.GetProperty("text"));
        var note = quote.TryGetProperty("note", out var noted) ? Text(noted) : null;
        var picture = material is not null && quote.TryGetProperty("picture", out var pictured) ? Picture(pictured, material) : null;
        return new QuoteBlock(
            Number(quote.GetProperty("number")) is > 0 and var number ? number : throw new FormatException("A quote's number is from 1."),
            (string.IsNullOrWhiteSpace(text) && picture is null) || text.Length > QuoteBlock.MaxText ? throw new FormatException("A quote is empty or too long.") : text,
            note is { Length: > QuoteBlock.MaxNote } ? throw new FormatException("A quote's note is too long.") : note)
        {
            Passage = quote.TryGetProperty("passage", out var passage) ? Passage(passage) : null,
            From = quote.TryGetProperty("from", out var from)
                ? QuoteSource.Of(Name(from.GetProperty("application")), from.TryGetProperty("window", out var window) ? Name(window) : null)
                    ?? throw new FormatException("A quote's application has no name.")
                : null,
            Picture = picture,
        };
    }

    /// <summary>A picture quote's picture: an image the material describes, at the size it gives.</summary>
    private static QuotePicture Picture(JsonElement picture, IReadOnlyDictionary<ResourceId, ExchangeResource> material)
    {
        var id = new ResourceId(Uuid(picture.GetProperty("resource")));
        return material.TryGetValue(id, out var resource) && resource.MediaType.StartsWith("image/", StringComparison.Ordinal)
            ? new QuotePicture(id, resource.MediaType, resource.Size, Number(picture.GetProperty("width")), Number(picture.GetProperty("height")))
            : throw new FormatException("A picture quote names material that is not an image described here.");
    }

    /// <summary>
    /// A quote's passage, for both readers. An anchor over <see cref="Core.Branches.BranchRules.MaxAnchorLength"/> is read as
    /// none, empty as <see cref="WriteQuote"/> writes it: versions 0.7.5 to 0.9.1 wrote such an anchor whole, and the files they
    /// saved are read (sharing-import.md, 2b point 12). The quote keeps its text and its answer. A branch's anchor, checked when
    /// the branch is made, keeps the limit.
    /// </summary>
    private static QuotedPassage Passage(JsonElement passage)
    {
        var anchor = passage.GetProperty("anchor");
        var data = Text(anchor.GetProperty("data"));
        return new QuotedPassage(
            new MessageId(Uuid(passage.GetProperty("message"))),
            Number(passage.GetProperty("block")),
            data.Length > Core.Branches.BranchRules.MaxAnchorLength ? string.Empty : data,
            Number(anchor.GetProperty("version")),
            Name(anchor.GetProperty("profile")));
    }

    /// <summary>
    /// Writes a quote's fields into the object being written, in the form <see cref="Quote(JsonElement)"/> reads. A picture quote
    /// names its picture only <paramref name="withPicture"/> (a manual backup, which carries the material); elsewhere (a shared
    /// file) it is its recognized text, or a line that says a picture was left out, from the screen or the clipboard
    /// (<see cref="PictureSource.Of"/>). A passage's anchor over the limit travels empty: a quote's anchor, unlike a branch's,
    /// is not checked when it is sent, and the readers of 0.9.1 and before refuse the whole file for one such anchor (health
    /// 1.0 P2-2). The quote keeps its text and its answer; going to it falls back to the answer, as for any anchor that cannot
    /// be used.
    /// </summary>
    public static void WriteQuote(Utf8JsonWriter json, QuoteBlock quote, bool withPicture = false)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(quote);
        json.WriteNumber("number", quote.Number);
        json.WriteString("text", quote.Picture is not null && !withPicture && string.IsNullOrWhiteSpace(quote.Text) ? PictureLeftOut : quote.Text);
        if (!string.IsNullOrEmpty(quote.Note))
        {
            json.WriteString("note", quote.Note);
        }

        // A picture that does not travel leaves as its text, from the screen or the clipboard (PictureSource.Of): never with
        // the window an earlier version kept a rectangle with. A manual backup, the owner's own copy, keeps what is stored.
        var source = quote.Picture is not null && !withPicture && quote.From is { } kept ? PictureSource.Of(kept) : quote.From;
        if (source is { } from)
        {
            json.WriteStartObject("from");
            json.WriteString("application", from.Application);
            if (from.Window is { } window)
            {
                json.WriteString("window", window);
            }

            json.WriteEndObject();
        }

        if (withPicture && quote.Picture is { } picture)
        {
            json.WriteStartObject("picture");
            json.WriteString("resource", picture.Resource.ToString());
            json.WriteNumber("width", picture.Width);
            json.WriteNumber("height", picture.Height);
            json.WriteEndObject();
        }

        if (quote.Passage is { } passage)
        {
            json.WriteStartObject("passage");
            json.WriteString("message", passage.Message.ToString());
            json.WriteNumber("block", passage.Block);
            json.WriteStartObject("anchor");
            json.WriteNumber("version", passage.AnchorFormatVersion);
            json.WriteString("profile", passage.RenderProfile);
            json.WriteString("data", passage.AnchorJson.Length <= Core.Branches.BranchRules.MaxAnchorLength ? passage.AnchorJson : string.Empty);
            json.WriteEndObject();
            json.WriteEndObject();
        }
    }

    /// <summary>
    /// Quotes whose passage is not a message of their own conversation in the document keep their text and lose the place, so
    /// nothing points outside what arrived.
    /// </summary>
    public static IReadOnlyList<QuoteBlock> Within(IReadOnlyList<QuoteBlock> quotes, IReadOnlySet<MessageId> messages) =>
        [.. quotes.Select(q => q.Passage is { } p && !messages.Contains(p.Message) ? q with { Passage = null } : q)];

    /// <summary>What a shared file says for a picture quote with no recognized text: the picture itself does not travel.</summary>
    internal static string PictureLeftOut => Application.Languages.Bilingual.T(
        "(A picture of the screen, not included here.)", "（一张屏幕图片，未包含在此。）");

    public static DateTimeOffset Instant(JsonElement value)
    {
        var at = DateTimeOffset.Parse(Text(value), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        return at.Year is >= ImportLimits.FirstYear and <= ImportLimits.LastYear ? at : throw new FormatException("A time is out of range.");
    }
}

/// <summary>
/// A name the exchange format chooses from (a block's kind, a stored value, a message's role or state, a citation's or a
/// document's kind) that this version does not know. A newer Mindweave may add one within a format version (architecture
/// §16.2), so both readers refuse the file as made by a newer Mindweave, not as damaged. A name the format has for another
/// place, or a string not in a name's form (<see cref="ExchangeJson.IsName"/>), is damage: an ordinary
/// <see cref="FormatException"/>.
/// </summary>
internal sealed class NewerFormatException(string message) : FormatException(message);
