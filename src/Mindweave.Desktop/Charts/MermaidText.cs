using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>One line of a Mermaid block: its 1-based number and its text, untrimmed (mind maps read the indentation).</summary>
internal readonly record struct SourceLine(int Number, string Text)
{
    public string Trimmed => Text.Trim();
}

/// <summary>Thrown by a reader for a line it does not understand; <see cref="MermaidReader"/> turns it into a <see cref="ChartError"/>.</summary>
internal sealed class MermaidSyntaxException(int line) : Exception($"Mermaid line {line} is not understood.")
{
    public int Line { get; } = line;
}

/// <summary>Text handling every Mermaid reader shares: comments, settings, front matter and labels.</summary>
internal static partial class MermaidText
{
    /// <summary>
    /// The block's lines without comments (<c>%%</c>), settings (<c>%%{…}%%</c>, which may set colours or fonts the app
    /// does not take) and front matter, whose <c>title:</c> is returned. Blank lines are dropped.
    /// </summary>
    public static (List<SourceLine> Lines, string? Title) Prepare(string source)
    {
        var raw = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var lines = new List<SourceLine>(raw.Length);
        string? title = null;
        var start = 0;
        while (start < raw.Length && string.IsNullOrWhiteSpace(raw[start]))
        {
            start++;
        }

        if (start < raw.Length && raw[start].Trim() == "---")
        {
            var end = Array.FindIndex(raw, start + 1, l => l.Trim() == "---");
            if (end > 0)
            {
                foreach (var line in raw[(start + 1)..end])
                {
                    var trimmed = line.Trim();
                    if (trimmed.StartsWith("title:", StringComparison.Ordinal))
                    {
                        title = Label(trimmed["title:".Length..]);
                    }
                }

                start = end + 1;
            }
        }

        var inSettings = false;
        for (var i = start; i < raw.Length; i++)
        {
            var trimmed = raw[i].Trim();
            if (inSettings)
            {
                inSettings = !trimmed.EndsWith("}%%", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.StartsWith("%%{", StringComparison.Ordinal))
            {
                inSettings = !trimmed.EndsWith("}%%", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.Length == 0 || trimmed.StartsWith("%%", StringComparison.Ordinal))
            {
                continue;
            }

            lines.Add(new SourceLine(i + 1, raw[i].TrimEnd()));
        }

        return (lines, title);
    }

    /// <summary>
    /// A label as it is shown: surrounding quotes and Markdown-string backticks removed, <c>**</c> and <c>*</c> emphasis
    /// marks dropped, <c>&lt;br&gt;</c> as a line break, other HTML tags removed, and Mermaid's <c>#quot;</c> and HTML
    /// entities decoded. The text is never interpreted beyond that.
    /// </summary>
    public static string Label(string raw)
    {
        var text = raw.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            text = text[1..^1].Trim();
        }

        if (text.Length >= 2 && text[0] == '`' && text[^1] == '`')
        {
            text = text[1..^1].Trim();
        }

        text = LineBreak().Replace(text, "\n");
        text = Tag().Replace(text, string.Empty);
        text = text.Replace("**", string.Empty, StringComparison.Ordinal).Replace("__", string.Empty, StringComparison.Ordinal);
        text = Emphasis().Replace(text, "$1");
        text = MermaidEntity().Replace(text, m => Entity(m.Groups[1].Value) ?? m.Value);
        text = System.Net.WebUtility.HtmlDecode(text);
        var lines = text.Split('\n').Select(l => Spaces().Replace(l, " ").Trim());
        return string.Join('\n', lines).Trim();
    }

    /// <summary>
    /// Splits on <paramref name="separator"/> outside double quotes and brackets. A <c>;</c> that ends an entity such as
    /// <c>#quot;</c> or <c>&amp;amp;</c> is part of the text, not a separator.
    /// </summary>
    public static List<string> SplitOutsideQuotes(string text, char separator)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var depth = 0;
        foreach (var c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c is '[' or '(' or '{')
            {
                depth++;
            }
            else if (!quoted && c is ']' or ')' or '}')
            {
                depth = Math.Max(0, depth - 1);
            }

            if (c == separator && !quoted && depth == 0 && !(c == ';' && EndsWithEntityName(current)))
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        parts.Add(current.ToString());
        return parts;
    }

    private static bool EndsWithEntityName(StringBuilder text)
    {
        var i = text.Length - 1;
        while (i >= 0 && char.IsAsciiLetterOrDigit(text[i]))
        {
            i--;
        }

        return i >= 0 && i < text.Length - 1 && text[i] is '#' or '&';
    }

    /// <summary>A number as Mermaid writes one (<c>42</c>, <c>-3.5</c>, <c>1e3</c>); null when it is not one.</summary>
    public static double? Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    /// <summary>The first word of a line, the keyword most Mermaid statements start with.</summary>
    public static string Keyword(string trimmed)
    {
        var end = 0;
        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]) && trimmed[end] != ':')
        {
            end++;
        }

        return trimmed[..end];
    }

    /// <summary>What follows the first word, trimmed.</summary>
    public static string Rest(string trimmed, string keyword) => trimmed[keyword.Length..].Trim();

    private static string? Entity(string name) => name switch
    {
        "quot" => "\"",
        "amp" => "&",
        "lt" => "<",
        "gt" => ">",
        "nbsp" => " ",
        _ when int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var code) && code is > 0 and < 0x110000 && code is < 0xD800 or > 0xDFFF
            => char.ConvertFromUtf32(code),
        _ => null,
    };

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"</?[A-Za-z][^<>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"(?<![\w*])\*(?!\s)([^*\n]+?)(?<!\s)\*(?![\w*])")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"#([A-Za-z]+|\d+);")]
    private static partial Regex MermaidEntity();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex Spaces();
}
