using System.Text.Json;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// A quote's data (architecture §18.2) as stored with its text: in a 'quote' block of a message and in a quote that waits to be
/// sent (<c>pending_quote</c>), so both read and write it the same way.
/// </summary>
internal static class QuoteJson
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static string Write(QuoteBlock quote) => JsonSerializer.Serialize(QuoteData.Of(quote), Options);

    /// <summary>The quote stored with <paramref name="text"/> and <paramref name="data"/>; null data reads as a quote with nothing more.</summary>
    public static QuoteBlock Read(string text, string? data) =>
        (data is null ? null : JsonSerializer.Deserialize<QuoteData>(data, Options))?.ToBlock(text) ?? new QuoteBlock(0, text, null);

    /// <summary>Its number and note; for a passage of an answer where it is, for a quote from outside where it came from.</summary>
    private sealed record QuoteData(int Number, string? Note, PassageData? Passage, SourceData? From = null)
    {
        public static QuoteData Of(QuoteBlock quote) => new(
            quote.Number,
            quote.Note,
            quote.Passage is { } p ? new PassageData(p.Message.ToString(), p.Block, p.AnchorJson, p.AnchorFormatVersion, p.RenderProfile) : null,
            quote.From is { } f ? new SourceData(f.Application, f.Window) : null);

        public QuoteBlock ToBlock(string text) => new(Number, text, Note)
        {
            Passage = Passage is { } p ? new QuotedPassage(MessageId.Parse(p.Message), p.Block, p.Anchor, p.FormatVersion, p.RenderProfile) : null,
            From = From is { } f ? QuoteSource.Of(f.Application, f.Window) : null,
        };
    }

    private sealed record SourceData(string Application, string? Window);

    private sealed record PassageData(string Message, int Block, string Anchor, int FormatVersion, string RenderProfile);
}
