namespace Mindweave.Desktop.Charts;

/// <summary>
/// Reads the Mermaid text of one block into a <see cref="Chart"/> (docs/design/charts.md §3). The text is data: nothing in
/// it runs, no address in it is followed, and colours or settings in it are dropped. Anything outside the subset the app
/// draws, or beyond its limits, gives a <see cref="ChartError"/>, and the block is shown as its text.
/// </summary>
internal static class MermaidReader
{
    /// <summary>The longest block the app tries to draw, in characters.</summary>
    public const int MaxLength = 20_000;

    /// <summary>The kinds the app draws, by the keyword that starts them.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["flowchart", "graph", "sequenceDiagram", "mindmap", "timeline", "pie", "xychart-beta", "xychart"];

    /// <summary>The chart, or why it is not drawn.</summary>
    public static (Chart? Chart, ChartError? Error) Read(string source)
    {
        if (source.Length > MaxLength)
        {
            return (null, new ChartError(ChartProblem.TooLarge));
        }

        var (lines, title) = MermaidText.Prepare(source);
        if (lines.Count == 0)
        {
            return (null, new ChartError(ChartProblem.Empty));
        }

        var header = lines[0].Trimmed;
        var keyword = MermaidText.Keyword(header).TrimEnd(';');
        try
        {
            Chart? chart = keyword switch
            {
                "flowchart" or "graph" => FlowchartReader.Read(lines, title),
                "sequenceDiagram" => SequenceReader.Read(lines, title),
                "mindmap" => MindmapReader.Read(lines, title),
                "timeline" => TimelineReader.Read(lines, title),
                "pie" => PieReader.Read(lines, title),
                "xychart-beta" or "xychart" => XyChartReader.Read(lines, title),
                _ => null,
            };
            return chart is null ? (null, new ChartError(ChartProblem.Kind, Detail: keyword)) : (chart, null);
        }
        catch (MermaidSyntaxException ex)
        {
            return (null, new ChartError(ChartProblem.Syntax, ex.Line));
        }
        catch (ChartTooLargeException)
        {
            return (null, new ChartError(ChartProblem.TooLarge));
        }
    }
}

/// <summary>Thrown by a reader when the chart has more parts, or longer links, than the app lays out (docs/design/charts.md §4).</summary>
internal sealed class ChartTooLargeException() : Exception("The chart is larger than the app lays out.")
{
    /// <summary>Throws when <paramref name="count"/> is over <paramref name="limit"/>.</summary>
    public static void Check(int count, int limit)
    {
        if (count > limit)
        {
            throw new ChartTooLargeException();
        }
    }
}
