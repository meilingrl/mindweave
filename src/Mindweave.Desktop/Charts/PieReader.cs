using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>pie</c> text (docs/design/charts.md §3.5): <c>"label" : value</c> lines.</summary>
internal static partial class PieReader
{
    public const int MaxSlices = 40;

    public static PieChart Read(List<SourceLine> lines, string? title)
    {
        var header = MermaidText.Rest(lines[0].Trimmed, "pie");
        var showValues = false;
        if (header.StartsWith("showData", StringComparison.Ordinal))
        {
            showValues = true;
            header = header["showData".Length..].Trim();
        }

        if (header.StartsWith("title", StringComparison.Ordinal))
        {
            title = MermaidText.Label(header["title".Length..]);
        }
        else if (header.Length > 0)
        {
            throw new MermaidSyntaxException(lines[0].Number);
        }

        var slices = new List<PieSlice>();
        foreach (var line in lines.Skip(1))
        {
            var text = line.Trimmed;
            var keyword = MermaidText.Keyword(text);
            if (keyword == "title")
            {
                title = MermaidText.Label(MermaidText.Rest(text, keyword));
                continue;
            }

            if (keyword == "showData")
            {
                showValues = true;
                continue;
            }

            if (keyword is "accTitle" or "accDescr")
            {
                continue;
            }

            var m = SliceLine().Match(text);
            if (!m.Success || MermaidText.Number(m.Groups["value"].Value) is not { } value || value < 0)
            {
                throw new MermaidSyntaxException(line.Number);
            }

            slices.Add(new PieSlice(MermaidText.Label(m.Groups["label"].Value), value));
            ChartTooLargeException.Check(slices.Count, MaxSlices);
        }

        if (slices.Count == 0 || slices.Sum(s => s.Value) <= 0)
        {
            throw new MermaidSyntaxException(lines[^1].Number);
        }

        return new PieChart(title, slices, showValues);
    }

    [GeneratedRegex(@"^(?<label>""[^""]*""|[^:]+?)\s*:\s*(?<value>\S+)$")]
    private static partial Regex SliceLine();
}
