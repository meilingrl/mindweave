using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Lays out a timeline (docs/design/charts.md §5.4): periods side by side along an axis, each with its events below, in
/// the colour of its section (or its own, without sections); sections as bands above their periods.
/// </summary>
internal static class TimelineLayout
{
    private const double MinColumn = 110;
    private const double MaxColumn = 180;
    private const double ColumnGap = 14;
    private const double EventGap = 8;

    public static Scene Lay(Timeline chart, SceneBuilder scene)
    {
        var columns = chart.Periods.Select(p =>
        {
            var widest = new[] { scene.Text(p.Label, TextStyle.Strong).Width }
                .Concat(p.Events.Select(e => scene.Text(e, TextStyle.Small).Width))
                .Max();
            return Math.Clamp(widest + 24, MinColumn, MaxColumn);
        }).ToList();
        var lefts = new double[columns.Count];
        for (var i = 1; i < columns.Count; i++)
        {
            lefts[i] = lefts[i - 1] + columns[i - 1] + ColumnGap;
        }

        var hasSections = chart.Sections.Count > 0;
        var top = 0.0;
        if (hasSections)
        {
            var bandHeight = chart.Sections.Select((s, i) => scene.Text(s, TextStyle.Strong, Span(i).Width - 16).Height).DefaultIfEmpty(0).Max() + 12;
            for (var s = 0; s < chart.Sections.Count; s++)
            {
                var span = Span(s);
                if (span.Width <= 0)
                {
                    continue;
                }

                var band = new Rect(span.Left, 0, span.Width, bandHeight);
                scene.Add(new ShapeItem(NodeShape.Rect, band, Ink.SeriesTint, Ink.None, s, Radius: 6));
                var text = scene.Text(chart.Sections[s], TextStyle.Strong, band.Width - 16);
                scene.Add(new TextItem(chart.Sections[s], new Rect(band.Center.X - (text.Width / 2), band.Center.Y - (text.Height / 2), text.Width, text.Height), Ink.Text, TextStyle.Strong));
            }

            top = bandHeight + 10;
        }

        var periodHeight = chart.Periods.Select((p, i) => scene.Text(p.Label, TextStyle.Strong, columns[i] - 20).Height).Max() + 16;
        var axis = top + periodHeight + 22;
        var right = lefts[^1] + columns[^1];
        scene.Add(new LineItem([new Point(-10, axis), new Point(right + 18, axis)], Ink.Line, LineKind.Solid, LineEnd.None, LineEnd.Arrow));

        for (var i = 0; i < chart.Periods.Count; i++)
        {
            var period = chart.Periods[i];
            var series = hasSections ? Math.Max(0, period.Section) : i;
            var box = new Rect(lefts[i], top, columns[i], periodHeight);
            scene.Add(new ShapeItem(NodeShape.Rect, box, Ink.SeriesTint, Ink.Series, series, Radius: 6));
            var label = scene.Text(period.Label, TextStyle.Strong, columns[i] - 20);
            scene.Add(new TextItem(period.Label, new Rect(box.Center.X - (label.Width / 2), box.Center.Y - (label.Height / 2), label.Width, label.Height), Ink.Text, TextStyle.Strong));
            scene.Add(new LineItem([new Point(box.Center.X, box.Bottom), new Point(box.Center.X, axis)], Ink.Series, LineKind.Solid, LineEnd.None, LineEnd.None, Series: series));
            scene.Add(new DotItem(new Point(box.Center.X, axis), 4.5, Ink.Series, series));

            // Events hang below the axis, joined by short dotted links that stop at each card.
            var y = axis + 16;
            var above = axis + 4;
            foreach (var happening in period.Events)
            {
                var text = scene.Text(happening, TextStyle.Small, columns[i] - 20);
                var card = new Rect(box.X, y, columns[i], text.Height + 12);
                scene.Add(new LineItem([new Point(box.Center.X, above), new Point(box.Center.X, card.Y)], Ink.Series, LineKind.Dotted, LineEnd.None, LineEnd.None, Series: series));
                scene.Add(new ShapeItem(NodeShape.Rect, card, Ink.Background, Ink.Series, series, Radius: 5));
                scene.Add(new TextItem(happening, new Rect(card.Center.X - (text.Width / 2), card.Y + 6, text.Width, text.Height), Ink.Text, TextStyle.Small));
                above = card.Bottom;
                y = card.Bottom + EventGap;
            }
        }

        return scene.Finish(chart.Title);

        (double Left, double Width) Span(int section)
        {
            var members = Enumerable.Range(0, chart.Periods.Count).Where(i => chart.Periods[i].Section == section).ToList();
            return members.Count == 0 ? (0, 0) : (lefts[members[0]], lefts[members[^1]] + columns[members[^1]] - lefts[members[0]]);
        }
    }
}
