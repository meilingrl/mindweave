namespace Mindweave.Desktop.Charts;

/// <summary>Lays out any chart the reader gives (docs/design/charts.md §5).</summary>
internal static class ChartLayout
{
    public static Scene Lay(Chart chart, TextMeasure measure)
    {
        var scene = new SceneBuilder(measure);
        return chart switch
        {
            FlowChart flow => FlowchartLayout.Lay(flow, scene),
            SequenceChart sequence => SequenceLayout.Lay(sequence, scene),
            MindMap map => MindmapLayout.Lay(map, scene),
            Timeline timeline => TimelineLayout.Lay(timeline, scene),
            PieChart pie => PieLayout.Lay(pie, scene),
            XyChart xy => XyChartLayout.Lay(xy, scene),
            _ => throw new ArgumentOutOfRangeException(nameof(chart), chart.GetType().Name, "Not a chart the app lays out."),
        };
    }
}
