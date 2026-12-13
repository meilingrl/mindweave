using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Mindweave.Application.Resources;
using Mindweave.Core.Resources;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Util;

namespace Mindweave.Infrastructure.Resources;

/// <summary>
/// The text layer of a PDF (requirements §10.4.3, architecture §15.1), page by page in content order; the lines a
/// paragraph wraps over are one line (<see cref="PageText"/>), and pages are separated by a blank line. At most
/// <see cref="ResourceLimits.MaxPdfPages"/> pages are read. A PDF that needs a password is
/// <see cref="ExtractionFailure.Encrypted"/>; one that opens but has fewer than
/// <see cref="MinCharactersPerPage"/> visible characters per page on average has no text layer worth sending (a scanned
/// document; no OCR is attempted) and is <see cref="ExtractionFailure.NoText"/>.
/// </summary>
internal sealed partial class PdfTextExtractor : ITextExtractor
{
    /// <summary>Visible characters a page must average; below this the few found are page numbers or scanner stamps.</summary>
    internal const int MinCharactersPerPage = 4;

    /// <summary>
    /// A line is full when, with the next line's first word, it is at least this share of the widest line on its page in
    /// its size or smaller: the word did not fit, so the next line continues it. The rest leaves room for an indent.
    /// </summary>
    internal const double FullShare = 0.9;

    /// <summary>Two letters of a line further apart than this many times the larger one's size are table cells, not words.</summary>
    internal const double CellGap = 1.0;

    /// <summary>Two lines whose largest letters differ by more than this share are in different sizes (a heading, a note).</summary>
    private const double SizeTolerance = 0.1;

    private readonly int _maxPages;

    public PdfTextExtractor()
        : this(ResourceLimits.MaxPdfPages)
    {
    }

    internal PdfTextExtractor(int maxPages) => _maxPages = maxPages;

    /// <summary>Version 2 joins the lines a paragraph wraps over; version 1 kept each line of the page.</summary>
    public string Producer => "pdfpig/2";

    public bool CanExtract(string mediaType) => string.Equals(mediaType, MediaTypes.Pdf, StringComparison.Ordinal);

    public TextExtraction Extract(byte[] original, string mediaType)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (!HasPdfHeader(original))
        {
            return TextExtraction.Failed(ExtractionFailure.NotReadable);
        }

        try
        {
            using var document = PdfDocument.Open(original, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            var pages = Math.Min(document.NumberOfPages, _maxPages);
            var cut = document.NumberOfPages > pages;
            var text = new StringBuilder();
            var visible = 0L;
            for (var number = 1; number <= pages; number++)
            {
                var pageText = PageText(document.GetPage(number));
                if (pageText.Length == 0)
                {
                    continue;
                }

                visible += pageText.Count(c => !char.IsWhiteSpace(c));
                if (text.Length > 0)
                {
                    text.Append("\n\n");
                }

                text.Append(pageText);
                if (text.Length > ResourceLimits.MaxExtractedCharacters)
                {
                    cut |= number < pages;
                    break;
                }
            }

            if (visible == 0 || visible < (long)MinCharactersPerPage * Math.Max(pages, 1))
            {
                return TextExtraction.Failed(ExtractionFailure.NoText);
            }

            var bounded = ResourceLimits.Bounded(text.ToString());
            return cut ? bounded with { Truncated = true } : bounded;
        }
        catch (PdfDocumentEncryptedException)
        {
            return TextExtraction.Failed(ExtractionFailure.Encrypted);
        }
#pragma warning disable CA1031 // A damaged file can fail anywhere inside the parser; every such failure means "not readable".
        catch (Exception)
#pragma warning restore CA1031
        {
            return TextExtraction.Failed(ExtractionFailure.NotReadable);
        }
    }

    /// <summary>
    /// A page's text: its lines in content order, the lines a paragraph wraps over joined into one, and a blank line where
    /// the page sets a paragraph apart by a gap. A PDF breaks a line where the column is full, not where the writer meant,
    /// and a passage search ranks each line as a paragraph (as a web page's one line break is one the page meant), so a
    /// wrapped sentence would reach it in pieces. A line continues the one before it only when that one is full
    /// (<see cref="FullShare"/>), neither is a table row (<see cref="CellGap"/>), both are in one size, the one before does
    /// not end in a colon and this one starts with no list mark: a heading, a table row, a list item and a paragraph's last
    /// line keep lines of their own. Lines join as <see cref="Joint"/> says.
    /// </summary>
    internal static string PageText(Page page)
    {
        var lines = Lines(page);
        var text = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (i > 0)
            {
                var before = lines[i - 1];
                text.Append(line.AfterGap ? "\n\n" : Continues(lines, before, line) ? Joint(before.Text, line.Text) : "\n");
            }

            text.Append(line.Text);
        }

        return text.ToString();
    }

    /// <summary>
    /// What joins two lines of a paragraph: a space, or nothing where Chinese or Japanese text meets Chinese or Japanese
    /// text or a mark that text shares with others (quotes, dashes, ellipsis, middle dot), since that script parts no words.
    /// </summary>
    internal static string Joint(string before, string after)
    {
        if (Rune.DecodeLastFromUtf16(before, out var last, out _) != OperationStatus.Done
            || Rune.DecodeFromUtf16(after, out var first, out _) != OperationStatus.Done)
        {
            return " ";
        }

        return (IsCjk(last) && (IsCjk(first) || IsSharedMark(first))) || (IsSharedMark(last) && IsCjk(first)) ? "" : " ";
    }

    /// <summary>
    /// The lines of a page in content order, broken and spaced as PdfPig's content-order reader does: a new line where the
    /// baseline moves by more than 0.9 of the smaller letter size, after a gap where it moves down by more than 1.7 of it;
    /// a space where the page has one or where two letters stand a space apart.
    /// </summary>
    private static List<Line> Lines(Page page)
    {
        var lines = new List<Line>();
        var text = new StringBuilder();
        Letter? previous = null;
        bool afterGap = false, cells = false, space = false;
        double left = 0, right = 0, size = 0, firstWordRight = double.NaN;
        foreach (var letter in page.Letters)
        {
            if (string.IsNullOrWhiteSpace(letter.Value))
            {
                space |= letter.Value?.Length > 0 && previous is not null;
                continue;
            }

            var start = Math.Min(letter.StartBaseLine.X, letter.EndBaseLine.X);
            var end = Math.Max(letter.StartBaseLine.X, letter.EndBaseLine.X);
            var breakable = Rune.DecodeFromUtf16(letter.Value, out var rune, out _) == OperationStatus.Done && (IsCjk(rune) || IsSharedMark(rune));
            var gap = false;
            if (previous is null || NewLine(previous, letter, out gap))
            {
                if (previous is not null)
                {
                    lines.Add(new Line(text.ToString(), afterGap, left, right, double.IsNaN(firstWordRight) ? right : firstWordRight, size, cells));
                    text.Clear();
                }

                (afterGap, cells, left, right, size) = (gap, false, start, end, 0);
                firstWordRight = breakable ? end : double.NaN;
            }
            else
            {
                var apart = letter.StartBaseLine.X - previous.EndBaseLine.X;
                cells |= apart > CellGap * Math.Max(previous.PointSize, letter.PointSize);
                var spaced = space || WhitespaceSizeStatistics.IsProbablyWhitespace(apart, previous);
                if (spaced)
                {
                    text.Append(' ');
                }

                // A line may break at a space, or before any Chinese or Japanese letter.
                if (double.IsNaN(firstWordRight) && (spaced || breakable))
                {
                    firstWordRight = right;
                }
            }

            space = false;
            text.Append(letter.Value);
            (left, right, size) = (Math.Min(left, start), Math.Max(right, end), Math.Max(size, letter.PointSize));
            previous = letter;
        }

        if (previous is not null)
        {
            lines.Add(new Line(text.ToString(), afterGap, left, right, double.IsNaN(firstWordRight) ? right : firstWordRight, size, cells));
        }

        return lines;
    }

    private static bool NewLine(Letter previous, Letter letter, out bool gap)
    {
        var size = Math.Min(Math.Round(previous.PointSize), Math.Round(letter.PointSize));
        var drop = previous.StartBaseLine.Y - letter.StartBaseLine.Y;
        gap = drop > 1.7 * size;
        return Math.Abs(drop) > 0.9 * size;
    }

    private static bool Continues(List<Line> lines, Line before, Line line)
    {
        if (before.Cells || line.Cells || Math.Abs(before.Size - line.Size) > SizeTolerance * before.Size
            || before.Text.EndsWith(':') || before.Text.EndsWith('：') || ListMark().IsMatch(line.Text))
        {
            return false;
        }

        var widest = 0.0;
        foreach (var other in lines)
        {
            if (!other.Cells && other.Size <= before.Size * (1 + SizeTolerance))
            {
                widest = Math.Max(widest, other.Right - other.Left);
            }
        }

        return before.Right - before.Left + Math.Max(line.FirstWordRight - line.Left, 0) >= FullShare * widest;
    }

    // A bullet or a dash and a space; 1. 1) a. a) iv. and a space; (1); and Chinese 一、 1、 （一）.
    [GeneratedRegex(@"^(?:[•◦▪▫‣⁃●○■□►▶➢✓✔·*\-–—]\s|\(?(?:\d{1,3}|[a-zA-Z]|[ivxIVX]{2,4})[.)]\s|\(\d{1,3}\)|[(（][一二三四五六七八九十\d]{1,3}[)）]|[一二三四五六七八九十\d]{1,3}[、．])")]
    private static partial Regex ListMark();

    // Han and kana, with CJK punctuation and full-width forms; not Hangul, whose words a space parts.
    private static bool IsCjk(Rune rune) =>
        rune.Value is (>= 0x2E80 and <= 0x2FDF) or (>= 0x3000 and <= 0x30FF) or (>= 0x31F0 and <= 0x31FF) or (>= 0x3400 and <= 0x4DBF)
            or (>= 0x4E00 and <= 0x9FFF) or (>= 0xF900 and <= 0xFAFF) or (>= 0xFF00 and <= 0xFFEF) or (>= 0x20000 and <= 0x323AF);

    // Dashes, quotes, ellipsis (U+2010 to U+2027) and the middle dot: General Punctuation that Chinese text uses too.
    private static bool IsSharedMark(Rune rune) => rune.Value is (>= 0x2010 and <= 0x2027) or 0x00B7;

    /// <summary>
    /// A line of a page: its text, the left and right ends of its letters and of its first word (in points), its largest
    /// letter size, whether a gap sets it apart from the line before, and whether it is a table row.
    /// </summary>
    private sealed record Line(string Text, bool AfterGap, double Left, double Right, double FirstWordRight, double Size, bool Cells);

    /// <summary>"%PDF-" within the first kilobyte, where readers look for it (some files carry a few bytes before it).</summary>
    private static bool HasPdfHeader(ReadOnlySpan<byte> bytes) => bytes[..Math.Min(bytes.Length, 1024)].IndexOf("%PDF-"u8) >= 0;
}
