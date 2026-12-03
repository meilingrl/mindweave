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

    public static DateTimeOffset Instant(JsonElement value)
    {
        var at = DateTimeOffset.Parse(Text(value), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        return at.Year is >= ImportLimits.FirstYear and <= ImportLimits.LastYear ? at : throw new FormatException("A time is out of range.");
    }
}
