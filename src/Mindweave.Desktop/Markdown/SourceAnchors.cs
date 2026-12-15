using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Mindweave.Core.Branches;

namespace Mindweave.Desktop.Markdown;

/// <summary>One rendered text block's share of a selection (format 1, verified in prototypes/livemarkdown-chat).</summary>
/// <param name="SourceStart">Start of the whole Markdown source block the control renders (inclusive).</param>
/// <param name="SourceEnd">End of that source block (inclusive).</param>
/// <param name="Ordinal">Index among visible controls with the same source block.</param>
/// <param name="LayoutHash">Hash of the control's displayed text, each line break as "\n" (<see cref="PortableLayoutText"/>), as are the offsets and quote.</param>
/// <param name="Start">Selection start in the displayed text (UTF-16).</param>
/// <param name="Length">Selection length in the displayed text.</param>
/// <param name="Quote">The selected displayed text.</param>
/// <param name="ExactRawStart">Raw Markdown offset, only when the source block and its displayed text are identical.</param>
/// <param name="Readable">
/// The quote with each formula (shown as one object character in the layout) replaced by its LaTeX source; null when
/// the selection has no formula. <paramref name="Quote"/> stays the displayed text, which restoring checks against.
/// </param>
/// <param name="FormulasAfter">
/// The LaTeX source, delimiters included, of the display formula blocks between this segment and the next, one per
/// line; null when there are none. Formula blocks are not text blocks and cannot hold a selection themselves, but a
/// selection running across one includes it. Only quoting uses it; restoring ignores it.
/// </param>
public sealed record AnchorSegment(int SourceStart, int SourceEnd, int Ordinal, string LayoutHash, int Start, int Length, string Quote, int? ExactRawStart = null, string? Readable = null, string? FormulasAfter = null);

/// <summary>A selection inside one Markdown text, checked against a prefix hash of the text it was captured from.</summary>
public sealed record SelectionAnchor(int Version, int SourceLength, string SourceHash, IReadOnlyList<AnchorSegment> Segments);

/// <summary>
/// A reading position inside one message: a character of a source block's control (counted with each line break as one
/// character, <see cref="PortableLayoutText"/>) and how far the reading line was below that character's top.
/// <see cref="SourceStart"/> is -1 when the position is the message itself (a question, or an answer whose text was not
/// under the reading line); <see cref="Within"/> is then measured from the message top.
/// </summary>
public sealed record ReadingLocator(int SourceStart, int SourceEnd, int Ordinal, int Character, double Within)
{
    public static ReadingLocator MessageTop(double within) => new(-1, -1, 0, 0, within);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMessageTop => SourceStart < 0;
}

/// <summary>A validated selection segment bound to the control that shows it now.</summary>
public sealed record ResolvedSegment(MarkdownTextBlock Block, int Start, int Length);

/// <summary>
/// The source adapter of architecture §5: turns native LiveMarkdown selections into versioned anchors and back,
/// and refuses rather than guesses. Uses public API only; it never searches the text for a similar passage.
/// </summary>
public static class SourceAnchors
{
    public const int FormatVersion = 1;
    public const int LocatorVersion = 1;

    /// <summary>Identity of the rendering setup anchors are valid for; a different profile may lay text out differently.</summary>
    public const string RenderProfile = "livemarkdown-2.5.1/cjk-emphasis-1";

    /// <summary>
    /// Profiles whose anchors are still worth trying. Before LaTeX rendering (and, in math-1, for backslash
    /// delimiters), formulas were shown as source text; answers without them lay out the same, and those with them
    /// fail the layout check and fall back. Since math-3 a paragraph holding only a one-line display formula is drawn
    /// as a formula block, not as a text block (<see cref="DisplayMathExtension"/>); every other text block keeps its
    /// source span, ordinal and displayed text, so math-2 anchors still restore unless they cover such a paragraph.
    /// Since cjk-emphasis-1 bold may open and close beside CJK punctuation (<see cref="MarkdownSetup"/>); a block that
    /// showed those asterisks as text now shows fewer characters and fails the layout check, every other block is
    /// unchanged, so math-3 anchors still restore elsewhere.
    /// </summary>
    public static readonly IReadOnlySet<string> CompatibleProfiles = new HashSet<string>(StringComparer.Ordinal)
    {
        RenderProfile,
        "livemarkdown-2.5.1/math-3",
        "livemarkdown-2.5.1/math-2",
        "livemarkdown-2.5.1/math-1",
        "livemarkdown-2.5.1/default-pipeline",
    };

    /// <summary>How a formula appears in a text block's layout text.</summary>
    private const char FormulaPlaceholder = '\uFFFC';


    private const string HighlightKey = "branch-source";

    /// <summary>
    /// Stored compactly (gap-branch-anchor-4): text as itself rather than \uXXXX escapes, which made each CJK character of a
    /// quote cost six, and no empty optional fields, so a selection over a few hundred small blocks stays under
    /// <see cref="Core.Branches.BranchRules.MaxAnchorLength"/>. Reading takes either form. The anchor is data in the store
    /// and in a share's JSON, whose own writer escapes it there; it is never put into markup as it is.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(SelectionAnchor anchor) => JsonSerializer.Serialize(anchor, Json);

    /// <summary>An anchor from a shared file can say anything (docs/design/sharing-import.md §4), so what it must hold is looked at.</summary>
    public static SelectionAnchor Deserialize(string json) =>
        JsonSerializer.Deserialize<SelectionAnchor>(json, Json) is { SourceHash: not null, Segments: { } segments } anchor && segments.All(s => s is { LayoutHash: not null, Quote: not null })
            ? anchor
            : throw new InvalidDataException("The anchor is empty.");

    public static string Serialize(ReadingLocator locator) => JsonSerializer.Serialize(locator, Json);

    public static ReadingLocator? DeserializeLocator(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ReadingLocator>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Visible text controls of a renderer, in document order.</summary>
    public static IReadOnlyList<MarkdownTextBlock> Blocks(Visual renderer) => renderer.GetVisualDescendants()
        .OfType<MarkdownTextBlock>().Where(x => x.IsVisible && x.GetVisualAncestors().All(a => a is not Visual v || v.IsVisible)).ToArray();

    public static bool HasSelection(Visual renderer) => Blocks(renderer).Any(b => b.SelectionStart != b.SelectionEnd);

    /// <summary>
    /// The selected text's line boxes relative to <paramref name="relativeTo"/>, in document order. Geometry only, for
    /// placing the selection's floating action; it reads the selection and never changes what an anchor records.
    /// </summary>
    public static IReadOnlyList<Rect> SelectionRects(Visual renderer, Visual relativeTo)
    {
        var rects = new List<Rect>();
        foreach (var block in Blocks(renderer))
        {
            var start = Math.Min(block.SelectionStart, block.SelectionEnd);
            var end = Math.Max(block.SelectionStart, block.SelectionEnd);
            if (start == end || block.TranslatePoint(default, relativeTo) is not { } origin)
            {
                continue;
            }

            foreach (var line in block.GetTextRangeBoundsInControl(start, end - start))
            {
                rects.Add(new Rect(line.X + origin.X, line.Y + origin.Y, line.Width, line.Height));
            }
        }

        return rects;
    }

    /// <summary>Captures the current selection. Throws <see cref="InvalidOperationException"/> when nothing is selected.</summary>
    public static SelectionAnchor Capture(string markdown, Visual renderer)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var segments = new List<AnchorSegment>();
        var ordinals = new Dictionary<(int, int), int>();

        // Several layout blocks can share one source span (table cells): their placeholders count in order across all of
        // them, as the span's parse lists its objects (review 2026-11-13).
        var placeholders = new Dictionary<(int, int), int>();
        foreach (var block in Blocks(renderer))
        {
            var span = block.SourceSpan;
            var key = (span.Start, span.End);
            var ordinal = ordinals.GetValueOrDefault(key);
            ordinals[key] = ordinal + 1;
            var earlier = placeholders.GetValueOrDefault(key);
            placeholders[key] = earlier + block.LayoutText.Count(c => c == FormulaPlaceholder);
            var start = Math.Min(block.SelectionStart, block.SelectionEnd);
            var end = Math.Max(block.SelectionStart, block.SelectionEnd);
            if (start != end && SegmentOf(markdown, span.Start, span.End, ordinal, new PortableLayoutText(block.LayoutText), start, end, earlier) is { } segment)
            {
                segments.Add(segment);
            }
        }

        if (segments.Count == 0)
        {
            throw new InvalidOperationException("Nothing is selected.");
        }

        return new(FormatVersion, markdown.Length, Hash(markdown), WithFormulaBlocks(markdown, segments));
    }

    /// <summary>
    /// One block's share of a selection from <paramref name="start"/> to <paramref name="end"/> (layout offsets), in the
    /// portable form (<see cref="PortableLayoutText"/>); null when it covers only part of one line break.
    /// <paramref name="earlierPlaceholders"/> counts the formula placeholders of earlier blocks with the same source span.
    /// </summary>
    internal static AnchorSegment? SegmentOf(string markdown, int sourceStart, int sourceEnd, int ordinal, PortableLayoutText text, int start, int end, int earlierPlaceholders)
    {
        if (sourceStart < 0 || sourceEnd < sourceStart || sourceEnd >= markdown.Length || start < 0 || end > text.Layout.Length)
        {
            throw new InvalidDataException("The control's source or selection is incomplete; refusing to guess.");
        }

        var shown = text.Text;
        start = text.ToPortable(start);
        end = text.ToPortable(end);
        if (start == end)
        {
            return null;
        }

        var quote = shown[start..end];
        var rawBlock = markdown[sourceStart..(sourceEnd + 1)];

        // A raw character offset is only asserted when source and displayed block are identical.
        int? exact = rawBlock == shown ? sourceStart + start : null;
        return new(sourceStart, sourceEnd, ordinal, Hash(shown), start, end - start, quote, exact, Readable(quote, earlierPlaceholders + shown[..start].Count(c => c == FormulaPlaceholder), rawBlock));
    }

    /// <summary>The selected text as the reader saw it, one line per text block and per display formula between them.</summary>
    public static string QuoteOf(SelectionAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        return string.Join('\n', anchor.Segments.Select(s => s.FormulasAfter is null ? s.Readable ?? s.Quote : $"{s.Readable ?? s.Quote}\n{s.FormulasAfter}")).Trim();
    }

    /// <summary>
    /// Attaches each display formula block lying between the first and last selected text blocks to the segment just
    /// before it, matched by source span in the shared pipeline's parse of the same text (the parse the renderer
    /// shows), so the quote keeps them in reading order, as <see cref="Readable"/> does for inline formulas.
    /// </summary>
    private static List<AnchorSegment> WithFormulaBlocks(string markdown, List<AnchorSegment> segments)
    {
        var first = segments[0].SourceEnd;
        var last = segments[^1].SourceStart;
        if (last <= first)
        {
            return segments;
        }

        var formulas = AnswerMarkdown.Parse(markdown).Descendants<MathBlock>()
            .Where(f => f.Span.Start > first && f.Span.End < last && f.Span.End < markdown.Length)
            .OrderBy(f => f.Span.Start);
        foreach (var formula in formulas)
        {
            var index = segments.FindLastIndex(s => s.SourceEnd < formula.Span.Start);
            var source = markdown[formula.Span.Start..(formula.Span.End + 1)].Trim();
            var before = segments[index];
            segments[index] = before with { FormulasAfter = before.FormulasAfter is null ? source : $"{before.FormulasAfter}\n{source}" };
        }

        return segments;
    }

    /// <summary>
    /// The quote with formulas restored: the n-th placeholder in the block is the n-th embedded object in the block's
    /// own parse, by the shared pipeline the renderer draws with (health check 2026-11-12, gap-branch-anchor-1: a regex
    /// over the source took prices, code spans and escaped dollars for formulas). A formula is put back as its source; a
    /// task-list box is dropped. Null when the quote has no placeholder; one without a matching object stays as it is.
    /// </summary>
    private static string? Readable(string quote, int index, string rawBlock)
    {
        if (!quote.Contains(FormulaPlaceholder, StringComparison.Ordinal))
        {
            return null;
        }

        var formulas = EmbeddedObjects(rawBlock);
        var readable = new StringBuilder(quote.Length);
        foreach (var c in quote)
        {
            readable.Append(c == FormulaPlaceholder && index < formulas.Count ? formulas[index++] : c.ToString());
        }

        return readable.ToString().Trim();
    }

    /// <summary>What each placeholder of a block stands for, in order: a formula's source, or nothing for a task-list box.</summary>
    private static List<string> EmbeddedObjects(string rawBlock) =>
        AnswerMarkdown.Parse(rawBlock)
            .Descendants<Markdig.Syntax.Inlines.Inline>()
            .Where(i => i is MathInline or Markdig.Extensions.TaskLists.TaskList)
            .OrderBy(i => i.Span.Start)
            .Select(i => i is MathInline && i.Span.Start >= 0 && i.Span.End < rawBlock.Length ? rawBlock[i.Span.Start..(i.Span.End + 1)] : string.Empty)
            .ToList();

    /// <summary>
    /// Validates every segment against the current text and layout, then — and only then — highlights (never selects)
    /// it. Throws <see cref="InvalidDataException"/> on any mismatch; a failed restore changes nothing.
    /// </summary>
    public static IReadOnlyList<ResolvedSegment> Restore(SelectionAnchor anchor, string markdown, Visual renderer, IBrush highlight) =>
        Restore(anchor, markdown, renderer, new SourceHighlightPaint(highlight));

    /// <inheritdoc cref="Restore(SelectionAnchor, string, Visual, IBrush)"/>
    public static IReadOnlyList<ResolvedSegment> Restore(SelectionAnchor anchor, string markdown, Visual renderer, SourceHighlightPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        var resolved = Resolve(anchor, markdown, renderer);
        Paint(renderer, resolved, paint);
        return resolved;
    }

    internal static ResolvedSegment? LocateSource(BranchSource source, string markdown, Visual renderer, SourceHighlightPaint? highlight)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is not { AnchorFormatVersion: FormatVersion, RenderProfile: { } profile, SourceBlock: 0 or null, AnchorJson: { } anchor } || !CompatibleProfiles.Contains(profile))
        {
            return null;
        }

        try
        {
            var stored = Deserialize(anchor);
            var resolved = highlight is not null
                ? Restore(stored, markdown, renderer, highlight)
                : Resolve(stored, markdown, renderer);
            return resolved[0];
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Verify a stored anchor without changing the user's selection or an existing return highlight.</summary>
    internal static IReadOnlyList<ResolvedSegment> Resolve(SelectionAnchor anchor, string markdown, Visual renderer)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(markdown);
        if (anchor.Version != FormatVersion || anchor.SourceLength < 0 || markdown.Length < anchor.SourceLength ||
            Hash(markdown[..anchor.SourceLength]) != anchor.SourceHash || anchor.Segments is not { Count: > 0 })
        {
            throw new InvalidDataException("The text the anchor was captured from has changed.");
        }

        var blocks = Blocks(renderer);
        var resolved = new List<ResolvedSegment>();
        foreach (var segment in anchor.Segments)
        {
            var matches = blocks.Where(x => x.SourceSpan.Start == segment.SourceStart && x.SourceSpan.End == segment.SourceEnd).ToArray();
            if (segment.Ordinal < 0 || segment.Ordinal >= matches.Length)
            {
                throw new InvalidDataException("The source block is no longer laid out the same way.");
            }

            var block = matches[segment.Ordinal];
            var (start, length) = Locate(segment, markdown, new PortableLayoutText(block.LayoutText));
            resolved.Add(new(block, start, length));
        }

        return resolved;
    }

    /// <summary>
    /// Where a stored segment lies in its block now, in the layout's own coordinates; throws <see cref="InvalidDataException"/>
    /// when the block's text or the range no longer matches. Anchors are stored in the portable form; Windows builds up to
    /// 0.8.13 stored the layout form (line breaks as "\r\n"), which still restores on Windows.
    /// </summary>
    internal static (int Start, int Length) Locate(AnchorSegment segment, string markdown, PortableLayoutText text)
    {
        if (Matches(segment, markdown, text.Text))
        {
            var start = text.ToLayout(segment.Start);
            return (start, text.ToLayout(segment.Start + segment.Length) - start);
        }

        if (text.Text != text.Layout && Matches(segment, markdown, text.Layout))
        {
            return (segment.Start, segment.Length);
        }

        throw new InvalidDataException("The displayed text, the selected range or the exact source range has changed.");
    }

    private static bool Matches(AnchorSegment segment, string markdown, string shown)
    {
        if (Hash(shown) != segment.LayoutHash || segment.Start < 0 || segment.Length <= 0 ||
            segment.Start > shown.Length - segment.Length || shown.Substring(segment.Start, segment.Length) != segment.Quote)
        {
            return false;
        }

        if (segment.ExactRawStart is not { } rawStart)
        {
            return true;
        }

        var rawBlock = markdown[segment.SourceStart..(segment.SourceEnd + 1)];
        return rawBlock == shown && rawStart == segment.SourceStart + segment.Start &&
            rawStart >= 0 && rawStart <= markdown.Length - segment.Length && markdown.Substring(rawStart, segment.Length) == segment.Quote;
    }

    /// <summary>
    /// Highlights, whole, the shown text blocks whose Markdown source overlaps characters <paramref name="start"/> to
    /// <paramref name="end"/> of the text (a passage a search found, requirements §10.11.3, item 6): by source position, never
    /// by looking for similar text. Returns the first, or null when no shown block overlaps.
    /// </summary>
    public static ResolvedSegment? HighlightRange(Visual renderer, int start, int end, SourceHighlightPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        List<ResolvedSegment> resolved = [.. Blocks(renderer)
            .Where(b => b.SourceSpan.Start < end && b.SourceSpan.End >= start && b.LayoutText.Length > 0)
            .Select(b => new ResolvedSegment(b, 0, b.LayoutText.Length))];
        if (resolved.Count == 0)
        {
            return null;
        }

        Paint(renderer, resolved, paint);
        return resolved[0];
    }

    private static void Paint(Visual renderer, IReadOnlyList<ResolvedSegment> resolved, SourceHighlightPaint paint)
    {
        ClearHighlight(renderer);
        foreach (var group in resolved.GroupBy(r => r.Block))
        {
            var block = group.Key;
            TextHighlightRange[] ranges = [.. group.Select(part => new TextHighlightRange(part.Start, part.Length))];
            var styles = block.HighlightStyles ?? new TextHighlightStyles();
            styles.Set(HighlightKey, StyleOf(paint));
            block.HighlightStyles = styles;
            block.Highlights.Set(HighlightKey, ranges, 20);
            AdornerLayer.SetAdorner(block, new SourceHighlightMark(block, ranges, paint.Mark));
        }
    }

    /// <summary>
    /// Gives the source highlight already shown (if any) the colours of <paramref name="paint"/>, e.g. after a theme
    /// switch: the tint, the text on it and the line under it; ranges stay.
    /// </summary>
    public static void RecolorHighlight(Visual renderer, SourceHighlightPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        foreach (var block in Blocks(renderer))
        {
            if (!block.Highlights.TryGetValue(HighlightKey, out _))
            {
                continue;
            }

            if (block.HighlightStyles is { } styles && styles.TryGetValue(HighlightKey, out var style) && style != StyleOf(paint))
            {
                styles.Set(HighlightKey, StyleOf(paint));
            }

            if (AdornerLayer.GetAdorner(block) is SourceHighlightMark mark)
            {
                mark.Brush = paint.Mark;
            }
        }
    }

    public static void ClearHighlight(Visual renderer)
    {
        foreach (var block in Blocks(renderer))
        {
            block.Highlights.Remove(HighlightKey);
            if (AdornerLayer.GetAdorner(block) is SourceHighlightMark)
            {
                AdornerLayer.SetAdorner(block, null);
            }
        }
    }

    private static TextHighlightStyle StyleOf(SourceHighlightPaint paint) =>
        new() { Background = paint.Background, Foreground = paint.Foreground, CornerRadius = new CornerRadius(3) };

    /// <summary>The vertical position of a resolved segment's first line, relative to <paramref name="relativeTo"/>.</summary>
    public static double? TopOf(ResolvedSegment segment, Visual relativeTo)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var bounds = segment.Block.GetTextRangeBoundsInControl(segment.Start, segment.Length);
        return bounds.Count > 0 && segment.Block.TranslatePoint(bounds[0].TopLeft, relativeTo) is { } point ? point.Y : null;
    }

    /// <summary>The character shown at <paramref name="y"/> (relative to <paramref name="relativeTo"/>) inside the renderer, if any.</summary>
    public static ReadingLocator? LocatorAt(Visual renderer, Visual relativeTo, double y)
    {
        var ordinals = new Dictionary<(int, int), int>();
        foreach (var block in Blocks(renderer))
        {
            var span = block.SourceSpan;
            var ordinal = ordinals.GetValueOrDefault((span.Start, span.End));
            ordinals[(span.Start, span.End)] = ordinal + 1;
            if (block.TranslatePoint(default, relativeTo) is not { } origin || origin.Y + block.Bounds.Height <= y)
            {
                continue;
            }

            var hit = block.TextLayout.HitTestPoint(new Point(0, Math.Max(0, y - origin.Y)));
            var bounds = block.GetTextRangeBoundsInControl(hit.TextPosition, Math.Min(1, block.LayoutText.Length - hit.TextPosition));
            var top = bounds.Count > 0 ? origin.Y + bounds[0].Y : origin.Y;
            return new ReadingLocator(span.Start, span.End, ordinal, new PortableLayoutText(block.LayoutText).ToPortable(hit.TextPosition), y - top);
        }

        return null;
    }

    /// <summary>
    /// Where the reading line should be now for this locator (relative to <paramref name="relativeTo"/>): the
    /// character's top plus the saved distance into it. Null if its block is gone.
    /// </summary>
    public static double? ReadingLineOf(ReadingLocator locator, Visual renderer, Visual relativeTo)
    {
        ArgumentNullException.ThrowIfNull(locator);
        var matches = Blocks(renderer).Where(b => b.SourceSpan.Start == locator.SourceStart && b.SourceSpan.End == locator.SourceEnd).ToArray();
        if (locator.Ordinal < 0 || locator.Ordinal >= matches.Length)
        {
            return null;
        }

        var block = matches[locator.Ordinal];
        var character = Math.Clamp(new PortableLayoutText(block.LayoutText).ToLayout(locator.Character), 0, Math.Max(0, block.LayoutText.Length - 1));
        var bounds = block.GetTextRangeBoundsInControl(character, Math.Min(1, block.LayoutText.Length));
        return bounds.Count > 0 && block.TranslatePoint(bounds[0].TopLeft, relativeTo) is { } point ? point.Y + locator.Within : null;
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
