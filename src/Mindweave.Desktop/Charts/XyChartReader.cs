using System.Globalization;
using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>xychart-beta</c> text (docs/design/charts.md §3.6): bar and line charts.</summary>
internal static partial class XyChartReader
{
    public const int MaxCategories = 100;
    public const int MaxSeries = 10;

    public static XyChart Read(List<SourceLine> lines, string? title)
    {
        var header = lines[0].Trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var horizontal = header.Length == 2 && header[1] == "horizontal";
        if (header.Length > 2 || (header.Length == 2 && !horizontal))
        {
            throw new MermaidSyntaxException(lines[0].Number);
        }

        string? xTitle = null, yTitle = null;
        List<string>? categories = null;
        double? xMin = null, xMax = null, yMin = null, yMax = null;
        var series = new List<XySeries>();
        foreach (var line in lines.Skip(1))
        {
            var text = line.Trimmed;
            var keyword = MermaidText.Keyword(text);
            var rest = MermaidText.Rest(text, keyword);
            switch (keyword)
            {
                case "title":
                    title = MermaidText.Label(rest);
                    break;
                case "x-axis":
                    {
                        var m = Axis().Match(rest);
                        if (!m.Success)
                        {
                            throw new MermaidSyntaxException(line.Number);
                        }

                        xTitle = m.Groups["title"].Success ? MermaidText.Label(m.Groups["title"].Value) : null;
                        if (m.Groups["list"].Success)
                        {
                            categories = MermaidText.SplitOutsideQuotes(m.Groups["list"].Value, ',').Select(MermaidText.Label).ToList();
                            ChartTooLargeException.Check(categories.Count, MaxCategories);
                        }
                        else if (m.Groups["min"].Success)
                        {
                            (xMin, xMax) = (Value(m.Groups["min"].Value, line.Number), Value(m.Groups["max"].Value, line.Number));
                        }

                        break;
                    }

                case "y-axis":
                    {
                        var m = Axis().Match(rest);
                        if (!m.Success || m.Groups["list"].Success)
                        {
                            throw new MermaidSyntaxException(line.Number);
                        }

                        yTitle = m.Groups["title"].Success ? MermaidText.Label(m.Groups["title"].Value) : null;
                        if (m.Groups["min"].Success)
                        {
                            (yMin, yMax) = (Value(m.Groups["min"].Value, line.Number), Value(m.Groups["max"].Value, line.Number));
                        }

                        break;
                    }

                case "bar" or "line":
                    {
                        var m = Values().Match(rest);
                        if (!m.Success)
                        {
                            throw new MermaidSyntaxException(line.Number);
                        }

                        var values = m.Groups["list"].Value.Split(',', StringSplitOptions.TrimEntries)
                            .Select(v => Value(v, line.Number)).ToList();
                        ChartTooLargeException.Check(values.Count, MaxCategories);
                        series.Add(new XySeries(keyword == "bar", m.Groups["name"].Success ? MermaidText.Label(m.Groups["name"].Value) : null, values));
                        ChartTooLargeException.Check(series.Count, MaxSeries);
                        break;
                    }

                case "accTitle" or "accDescr":
                    break;
                default:
                    throw new MermaidSyntaxException(line.Number);
            }
        }

        if (series.Count == 0)
        {
            throw new MermaidSyntaxException(lines[^1].Number);
        }

        var count = Math.Max(categories?.Count ?? 0, series.Max(s => s.Values.Count));
        if (categories is null)
        {
            categories = Enumerable.Range(0, count).Select(i => xMin is { } min && xMax is { } max
                ? (count == 1 ? min : min + ((max - min) * i / (count - 1))).ToString("G4", CultureInfo.InvariantCulture)
                : (i + 1).ToString(CultureInfo.InvariantCulture)).ToList();
        }
        else
        {
            while (categories.Count < count)
            {
                categories.Add(string.Empty);
            }
        }

        if (yMin is { } low && yMax is { } high && high <= low)
        {
            throw new MermaidSyntaxException(lines[0].Number);
        }

        return new XyChart(title, horizontal, xTitle, categories, yTitle, yMin, yMax, series);
    }

    private static double Value(string text, int line) => MermaidText.Number(text) ?? throw new MermaidSyntaxException(line);

    /// <summary>An axis: an optional title, then either <c>[a, b, c]</c> or <c>min --&gt; max</c>.</summary>
    [GeneratedRegex(@"^(?:(?<title>""[^""]*""|[^\s\[""]+)\s*)?(?:\[(?<list>.*)\]|(?<min>-?[\d.]+(?:[eE][-+]?\d+)?)\s*-->\s*(?<max>-?[\d.]+(?:[eE][-+]?\d+)?))?$")]
    private static partial Regex Axis();

    /// <summary>A series: an optional name, then <c>[1, 2, 3]</c>.</summary>
    [GeneratedRegex(@"^(?:(?<name>""[^""]*""|[^\s\[""]+)\s*)?\[(?<list>[^\]]*)\]$")]
    private static partial Regex Values();
}
