using System.Globalization;
using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>Lays out a pie chart (docs/design/charts.md §5.5): the pie on the left, a legend with the shares on the right.</summary>
internal static class PieLayout
{
    private const double Radius = 110;
    private const double LegendWidth = 240;

    public static Scene Lay(PieChart chart, SceneBuilder scene)
    {
        var total = chart.Slices.Sum(s => s.Value);
        var center = new Point(Radius, Radius);
        var start = 0.0;
        for (var i = 0; i < chart.Slices.Count; i++)
        {
            var sweep = chart.Slices[i].Value / total * Math.PI * 2;
            if (sweep > 0)
            {
                scene.Add(new WedgeItem(center, Radius, start, sweep, i));
            }

            start += sweep;
        }

        var x = (2 * Radius) + 32;
        var lines = chart.Slices.Select((s, i) =>
        {
            var share = (s.Value / total).ToString("P1", CultureInfo.InvariantCulture).Replace(" ", string.Empty, StringComparison.Ordinal);
            var value = chart.ShowValues ? $"  {s.Value.ToString("G6", CultureInfo.InvariantCulture)}" : string.Empty;
            return (Label: s.Label, Detail: $"{share}{value}", Series: i);
        }).ToList();
        var rows = lines.Select(l => (Label: scene.Text(l.Label, TextStyle.Normal, LegendWidth), Detail: scene.Text(l.Detail, TextStyle.Small))).ToList();
        var height = rows.Sum(r => Math.Max(r.Label.Height, r.Detail.Height) + 8) - 8;
        var y = center.Y - (height / 2);
        for (var i = 0; i < lines.Count; i++)
        {
            var (label, detail) = rows[i];
            var row = Math.Max(label.Height, detail.Height);
            var swatch = scene.Text("Ag", TextStyle.Normal).Height * 0.62;
            scene.Add(new ShapeItem(NodeShape.Rect, new Rect(x, y + ((Math.Min(row, label.Height) - swatch) / 2), swatch, swatch), Ink.Series, Ink.None, i, Radius: 2));
            scene.Add(new TextItem(lines[i].Label, new Rect(x + swatch + 8, y, label.Width, label.Height), Ink.Text, TextStyle.Normal, TextAlign.Left));
            scene.Add(new TextItem(lines[i].Detail, new Rect(x + swatch + 8 + label.Width + 10, y + ((label.Height - detail.Height) / 2), detail.Width, detail.Height), Ink.Muted, TextStyle.Small, TextAlign.Left));
            y += row + 8;
        }

        return scene.Finish(chart.Title);
    }
}
