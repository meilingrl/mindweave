using System.Text.Json;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// A quote's data (architecture §18.2) as stored with its text: in a 'quote' block of a message and in a quote that waits to be
/// sent (<c>pending_quote</c>), so both read and write it the same way. A picture's resource is the row's <c>resource_id</c>.
/// </summary>
internal static class QuoteJson
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static string Write(QuoteBlock quote) => JsonSerializer.Serialize(QuoteData.Of(quote), Options);

    /// <summary>The resource column of the row a quote is stored in: its picture's resource, if it has one.</summary>
    public static string? ResourceOf(QuoteBlock quote) => quote.Picture?.Resource.ToString();

    /// <summary>
    /// The quote stored with <paramref name="text"/>, <paramref name="data"/> and the row's <paramref name="resource"/>; null data
    /// reads as a quote with nothing more. A picture whose resource is gone reads as its recognized text.
    /// </summary>
    public static QuoteBlock Read(string text, string? data, string? resource = null) =>
        (data is null ? null : JsonSerializer.Deserialize<QuoteData>(data, Options))?.ToBlock(text, resource) ?? new QuoteBlock(0, text, null);

    /// <summary>Its number and note; for a passage of an answer where it is, for a quote from outside where it came from and its picture.</summary>
    private sealed record QuoteData(int Number, string? Note, PassageData? Passage, SourceData? From = null, PictureData? Picture = null)
    {
        public static QuoteData Of(QuoteBlock quote) => new(
            quote.Number,
            quote.Note,
            quote.Passage is { } p ? new PassageData(p.Message.ToString(), p.Block, p.AnchorJson, p.AnchorFormatVersion, p.RenderProfile) : null,
            quote.From is { } f ? new SourceData(f.Application, f.Window) : null,
            quote.Picture is { } picture ? new PictureData(picture.MediaType, picture.Size, picture.Width, picture.Height) : null);

        public QuoteBlock ToBlock(string text, string? resource) => new(Number, text, Note)
        {
            Passage = Passage is { } p ? new QuotedPassage(MessageId.Parse(p.Message), p.Block, p.Anchor, p.FormatVersion, p.RenderProfile) : null,
            From = From is { } f ? QuoteSource.Of(f.Application, f.Window) : null,
            Picture = Picture is { } picture && resource is not null
                ? new QuotePicture(ResourceId.Parse(resource), picture.MediaType, picture.Size, picture.Width, picture.Height)
                : null,
        };
    }

    private sealed record SourceData(string Application, string? Window);

    private sealed record PictureData(string MediaType, long Size, int Width, int Height);

    private sealed record PassageData(string Message, int Block, string Anchor, int FormatVersion, string RenderProfile);
}
