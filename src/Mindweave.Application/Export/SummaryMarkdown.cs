using System.Globalization;
using System.Text;
using Mindweave.Core.Summaries;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Export;

/// <summary>The optional source note of an exported version: where it came from, without any internal identity.</summary>
/// <param name="CoveredMessages">How many messages of the source conversation the version covers, counted from 1.</param>
/// <param name="CreatedAt">When the version was created, in the time zone it is to be shown in.</param>
/// <param name="Branches">The branches the version covers with its conversation (§10.10.6), as counts; null for a version of the conversation alone.</param>
/// <param name="FromContextSummaries">The conversation's earlier messages reached the model as context summaries (health check P5-1).</param>
public sealed record ExportSource(
    string ConversationName,
    int CoveredMessages,
    int VersionSeq,
    SummaryOrigin Origin,
    DateTimeOffset CreatedAt,
    ExportBranches? Branches = null,
    bool FromContextSummaries = false);

/// <summary>
/// The covered branches of an exported version as the app's label counts them: how many, how many went to the model as
/// their summary or recap, and how many were deleted since. Counts only, so no branch's identity reaches the file.
/// </summary>
public sealed record ExportBranches(int Count, int Shortened, int Deleted)
{
    /// <summary>The counts of a version's covered branches; null when it covers none.</summary>
    public static ExportBranches? Of(IReadOnlyList<SummaryCoveredBranch> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);
        return branches.Count == 0 ? null : new(branches.Count, branches.Count(b => b.Shortened), branches.Count(b => b.Deleted));
    }
}

/// <summary>
/// What goes into an exported file: a format of its own, never a stored record (E5's rule for anything leaving the
/// app). It holds no model, connection, address, credential or ID, so the file cannot contain them (architecture §8.1).
/// </summary>
public sealed record SummaryExportDocument(string Title, string Body, ExportSource? Source);

/// <summary>
/// Formats an exported summary version (§8.3): <c># title</c>, the source note as a one-line quote, then the body
/// verbatim (formula delimiters such as <c>\(</c> and <c>\[</c> are not rewritten). UTF-8 without BOM, LF line ends,
/// ending in a line break.
/// </summary>
public static class SummaryMarkdown
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] Encode(SummaryExportDocument document) => Utf8NoBom.GetBytes(Format(document));

    public static string Format(SummaryExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var text = new StringBuilder().Append("# ").Append(Plain(document.Title)).Append('\n');
        if (document.Source is { } source)
        {
            text.Append("\n> ").Append(SourceLine(source)).Append('\n');
        }

        var body = Lf(document.Body);
        if (body.Length > 0)
        {
            text.Append('\n').Append(body);
            if (!body.EndsWith('\n'))
            {
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The source note, in the interface language at the time of the export. Its coverage says what the version's label
    /// in the app says (health check 1.0 P9-2): the branches it covers and whether earlier messages were read as context
    /// summaries, in the same words.
    /// </summary>
    private static string SourceLine(ExportSource source)
    {
        var name = Plain(source.ConversationName);
        var edited = source.Origin == SummaryOrigin.Edited;
        var coverage = (source.Branches is { } branches ? " · " + CoveredBranches(branches) : string.Empty)
            + (source.FromContextSummaries ? T(" · earlier messages read as compressed summaries", " · 较早的对话按压缩摘要读入") : string.Empty);
        return T(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Source conversation: {name} · covers up to message {source.CoveredMessages}{coverage} · version {source.VersionSeq} ({(edited ? "edited" : "generated")}) · created {source.CreatedAt:yyyy-MM-dd HH:mm} · exported from Mindweave"),
            string.Format(
                CultureInfo.InvariantCulture,
                "来源会话：{0} · 覆盖到第 {1} 条消息{2} · 第 {3} 版（{4}） · 创建于 {5:yyyy-MM-dd HH:mm} · 导出自 Mindweave",
                name,
                source.CoveredMessages,
                coverage,
                source.VersionSeq,
                edited ? "手改" : "生成",
                source.CreatedAt));
    }

    /// <summary>"含 3 个分支（1 个按总结或回顾读入，1 个已删除）", as the app's version label words it.</summary>
    private static string CoveredBranches(ExportBranches branches)
    {
        var parts = new List<string>();
        if (branches.Shortened > 0)
        {
            parts.Add(T(
                string.Create(CultureInfo.InvariantCulture, $"{branches.Shortened} read as its summary or recap"),
                string.Create(CultureInfo.InvariantCulture, $"{branches.Shortened} 个按总结或回顾读入")));
        }

        if (branches.Deleted > 0)
        {
            parts.Add(T(
                string.Create(CultureInfo.InvariantCulture, $"{branches.Deleted} since deleted"),
                string.Create(CultureInfo.InvariantCulture, $"{branches.Deleted} 个已删除")));
        }

        var detail = parts.Count == 0 ? string.Empty : T(" (" + string.Join(", ", parts) + ")", "（" + string.Join("，", parts) + "）");
        return T(
            string.Create(CultureInfo.InvariantCulture, $"with {branches.Count} {(branches.Count == 1 ? "branch" : "branches")}{detail}"),
            string.Create(CultureInfo.InvariantCulture, $"含 {branches.Count} 个分支{detail}"));
    }

    /// <summary>
    /// Text the app shows as plain text (a title, a conversation name), as one line with what Markdown would read as markup
    /// escaped, so it reads the same in any Markdown viewer (gap-summary-5): <c>List&lt;T&gt;</c> is no tag, <c>__init__</c>
    /// no emphasis, a closing <c>#</c> stays.
    /// </summary>
    private static string Plain(string text)
    {
        var line = OneLine(text);
        var escaped = new StringBuilder(line.Length);
        foreach (var c in line)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '&' or '#' or '|' or '~')
            {
                escaped.Append('\\');
            }

            escaped.Append(c);
        }

        return escaped.ToString();
    }

    /// <summary>A heading or a quote line must stay one line, or the rest would fall out of it.</summary>
    private static string OneLine(string text) => Lf(text).Replace('\n', ' ').Trim();

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
}

/// <summary>The file name the save dialog suggests: the version title made safe on every platform, Windows included.</summary>
public static class ExportFileName
{
    /// <summary>Characters (text elements) kept from the title, well inside every file system's name limit.</summary>
    public const int MaxLength = 80;

    public const int MaxBytes = 240;

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>
    /// Drops characters Windows refuses (<c>&lt;&gt;:"/\|?*</c>), turns control characters into spaces, cuts at
    /// <see cref="MaxLength"/>, strips leading dots (hidden files elsewhere) and trailing dots and spaces (which Windows
    /// drops), and keeps a device name (<c>CON</c>, <c>nul.txt</c>) from being one. Without an extension; empty becomes
    /// <c>summary-v{n}</c>.
    /// </summary>
    public static string Suggest(string title, int versionSeq)
    {
        var name = Clean(title);
        if (name.Length == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"summary-v{versionSeq}");
        }

        // The dialog adds ".md"; a title that already ends with it would otherwise give "x.md.md".
        return Safe(name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && name.Length > 3 ? Trim(name[..^3]) : name);
    }

    /// <summary>
    /// A title without what a file name may not hold, cut to fit with <paramref name="room"/> bytes left over; empty when
    /// nothing of it is left. Device names are still in it (<see cref="Safe"/>).
    /// </summary>
    internal static string Clean(string title, int room = 0)
    {
        ArgumentNullException.ThrowIfNull(title);
        var cleaned = new StringBuilder(title.Length);
        foreach (var c in title)
        {
            if (c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*')
            {
                continue;
            }

            cleaned.Append(char.IsControl(c) ? ' ' : c);
        }

        var name = string.Join(' ', cleaned.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return Trim(Cut(Trim(name), MaxBytes - room));
    }

    /// <summary>Keeps a device name from being one. Windows ignores spaces before the extension, so "AUX .txt" is still the device.</summary>
    internal static string Safe(string name)
    {
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        return ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase) ? stem + "_" + name[stem.Length..] : name;
    }

    private static string Trim(string name) => name.TrimStart('.', ' ').TrimEnd('.', ' ');

    private static string Cut(string name, int maxBytes)
    {
        // At most MaxLength characters as the reader sees them, and at most MaxBytes in UTF-8 (file systems limit
        // names to 255 bytes, and the temporary name and extension need room too).
        var elements = StringInfo.GetTextElementEnumerator(name);
        var count = 0;
        var bytes = 0;
        while (elements.MoveNext())
        {
            bytes += Encoding.UTF8.GetByteCount(elements.GetTextElement());
            if (++count > MaxLength || bytes > maxBytes)
            {
                return name[..elements.ElementIndex];
            }
        }

        return name;
    }
}
