using System.Globalization;
using System.Text.Json;
using Mindweave.Application.Import;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Import;

/// <summary>
/// The checked reading of the exchange document's values (architecture §16, seam E5; health check C4-3): the one place where the
/// limits on numbers, texts, names, identities and times are enforced, for both readers (a share and a manual backup). A value
/// out of its limits is damage: it throws <see cref="FormatException"/>, and the reader refuses the file with that reason.
/// </summary>
internal static class ExchangeJson
{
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
    /// A quote (requirements §10.11.1): its number from 1, its text and note within their limits, and a passage's place in the
    /// form a branch source's anchor has.
    /// </summary>
    public static QuoteBlock Quote(JsonElement quote)
    {
        var text = Text(quote.GetProperty("text"));
        var note = quote.TryGetProperty("note", out var noted) ? Text(noted) : null;
        return new QuoteBlock(
            Number(quote.GetProperty("number")) is > 0 and var number ? number : throw new FormatException("A quote's number is from 1."),
            string.IsNullOrWhiteSpace(text) || text.Length > QuoteBlock.MaxText ? throw new FormatException("A quote is empty or too long.") : text,
            note is { Length: > QuoteBlock.MaxNote } ? throw new FormatException("A quote's note is too long.") : note)
        {
            Passage = quote.TryGetProperty("passage", out var passage) ? Passage(passage) : null,
        };
    }

    private static QuotedPassage Passage(JsonElement passage)
    {
        var anchor = passage.GetProperty("anchor");
        var data = Text(anchor.GetProperty("data"));
        return new QuotedPassage(
            new MessageId(Uuid(passage.GetProperty("message"))),
            Number(passage.GetProperty("block")),
            data.Length > Core.Branches.BranchRules.MaxAnchorLength ? throw new FormatException("An anchor is too long.") : data,
            Number(anchor.GetProperty("version")),
            Name(anchor.GetProperty("profile")));
    }

    /// <summary>Writes a quote's fields into the object being written, in the form <see cref="Quote"/> reads.</summary>
    public static void WriteQuote(Utf8JsonWriter json, QuoteBlock quote)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(quote);
        json.WriteNumber("number", quote.Number);
        json.WriteString("text", quote.Text);
        if (!string.IsNullOrEmpty(quote.Note))
        {
            json.WriteString("note", quote.Note);
        }

        if (quote.Passage is { } passage)
        {
            json.WriteStartObject("passage");
            json.WriteString("message", passage.Message.ToString());
            json.WriteNumber("block", passage.Block);
            json.WriteStartObject("anchor");
            json.WriteNumber("version", passage.AnchorFormatVersion);
            json.WriteString("profile", passage.RenderProfile);
            json.WriteString("data", passage.AnchorJson);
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

    public static DateTimeOffset Instant(JsonElement value)
    {
        var at = DateTimeOffset.Parse(Text(value), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        return at.Year is >= ImportLimits.FirstYear and <= ImportLimits.LastYear ? at : throw new FormatException("A time is out of range.");
    }
}
