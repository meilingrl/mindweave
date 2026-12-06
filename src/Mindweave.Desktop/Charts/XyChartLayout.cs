using System.Globalization;
using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Lays out bar and line charts (docs/design/charts.md §5.6): categories along one axis, values along the other with even
/// ticks at round numbers, bars of several series side by side, lines through the middle of each category.
/// </summary>
internal static class XyChartLayout
{
    private const double PlotLength = 240;
    private const double MinBand = 46;
    private const double MaxBand = 90;

    public static Scene Lay(XyChart chart, SceneBuilder scene)
    {
        var count = chart.Categories.Count;
        var values = chart.Series.SelectMany(s => s.Values).ToList();
        var hasBars = chart.Series.Any(s => s.IsBar);
        var low = chart.YMin ?? Math.Min(values.Min(), hasBars ? 0 : values.Min());
        var high = chart.YMax ?? Math.Max(values.Max(), hasBars ? 0 : values.Max());
        if (high <= low)
        {
            high = low + 1;
        }

        var (ticks, from, to) = Ticks(low, high, chart.YMin is not null, chart.YMax is not null);
        var labels = ticks.Select(Format).ToList();
        var tickSizes = labels.Select(l => scene.Text(l, TextStyle.Small)).ToList();
        var categorySizes = chart.Categories.Select(c => scene.Text(c, TextStyle.Small)).ToList();

        // The band each category gets, wide enough for its label where it can be.
        double band;
        if (chart.Horizontal)
        {
            band = Math.Max(categorySizes.Max(s => s.Height) + 14, Math.Min(MaxBand, 28 * Math.Max(1, chart.Series.Count(s => s.IsBar))));
        }
        else
        {
            band = Math.Clamp(categorySizes.Max(s => s.Width) + 12, MinBand, MaxBand);
            band = Math.Max(band, 18 * Math.Max(1, chart.Series.Count(s => s.IsBar)));
        }

        var categoryLength = band * count;
        var valueLength = chart.Horizontal ? Math.Max(PlotLength * 1.4, 280) : PlotLength;
        double Value(double v) => (v - from) / (to - from) * valueLength;

        var bars = chart.Series.Select((s, i) => (s, i)).Where(p => p.s.IsBar).ToList();
        var barWidth = Math.Min(36, band * 0.72 / Math.Max(1, bars.Count));
        var zero = Value(Math.Clamp(0, from, to));

        if (!chart.Horizontal)
        {
            // Value axis on the left, upwards; categories along the bottom.
            var plot = new Rect(0, 0, categoryLength, valueLength);
            for (var t = 0; t < ticks.Count; t++)
            {
                var y = plot.Bottom - Value(ticks[t]);
                scene.Add(new LineItem([new Point(plot.Left, y), new Point(plot.Right, y)], Ink.Grid, LineKind.Solid, LineEnd.None, LineEnd.None));
                scene.Add(new TextItem(labels[t], new Rect(plot.Left - 8 - tickSizes[t].Width, y - (tickSizes[t].Height / 2), tickSizes[t].Width, tickSizes[t].Height), Ink.Muted, TextStyle.Small, TextAlign.Right));
            }

            for (var b = 0; b < bars.Count; b++)
            {
                var (series, index) = bars[b];
                for (var c = 0; c < series.Values.Count && c < count; c++)
                {
                    var x = (c * band) + ((band - (barWidth * bars.Count)) / 2) + (b * barWidth);
                    var v = plot.Bottom - Value(Math.Clamp(series.Values[c], from, to));
                    var z = plot.Bottom - zero;
                    scene.Add(new ShapeItem(NodeShape.Rect, new Rect(x + 1, Math.Min(v, z), barWidth - 2, Math.Abs(z - v)), Ink.Series, Ink.None, index, Radius: 2));
                }
            }

            foreach (var (series, index) in chart.Series.Select((s, i) => (s, i)).Where(p => !p.s.IsBar))
            {
                var points = series.Values.Take(count).Select((v, c) => new Point((c + 0.5) * band, plot.Bottom - Value(Math.Clamp(v, from, to)))).ToList();
                scene.Add(new LineItem(points, Ink.Series, LineKind.Thick, LineEnd.None, LineEnd.None, Series: index));
                foreach (var p in points)
                {
                    scene.Add(new DotItem(p, 3.5, Ink.Series, index));
                }
            }

            scene.Add(new LineItem([new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom)], Ink.Line, LineKind.Solid, LineEnd.None, LineEnd.None));
            var every = Math.Max(1, (int)Math.Ceiling(categorySizes.Max(s => s.Width) / (band * 1.6)));
            var labelBottom = plot.Bottom;
            for (var c = 0; c < count; c += 1)
            {
                var size = scene.Text(chart.Categories[c], TextStyle.Small, band - 4);
                if (c % every == 0)
                {
                    var box = new Rect(((c + 0.5) * band) - (size.Width / 2), plot.Bottom + 6, size.Width, size.Height);
                    scene.Add(new TextItem(chart.Categories[c], box, Ink.Muted, TextStyle.Small));
                    labelBottom = Math.Max(labelBottom, box.Bottom);
                }
            }

            if (chart.XTitle is { Length: > 0 } xTitle)
            {
                scene.AddText(xTitle, new Point(plot.Center.X, labelBottom + 14), TextStyle.Normal, Ink.Text);
            }

            if (chart.YTitle is { Length: > 0 } yTitle)
            {
                var size = scene.Text(yTitle, TextStyle.Normal);
                scene.Add(new TextItem(yTitle, new Rect(plot.Left - 8 - tickSizes.Max(s => s.Width), plot.Top - size.Height - 12, size.Width, size.Height), Ink.Text, TextStyle.Normal, TextAlign.Left));
            }
        }
        else
        {
            // Categories down the left; value axis along the bottom, rightwards.
            var plot = new Rect(0, 0, valueLength, categoryLength);
            for (var t = 0; t < ticks.Count; t++)
            {
                var x = plot.Left + Value(ticks[t]);
                scene.Add(new LineItem([new Point(x, plot.Top), new Point(x, plot.Bottom)], Ink.Grid, LineKind.Solid, LineEnd.None, LineEnd.None));
                scene.Add(new TextItem(labels[t], new Rect(x - (tickSizes[t].Width / 2), plot.Bottom + 6, tickSizes[t].Width, tickSizes[t].Height), Ink.Muted, TextStyle.Small));
            }

            for (var b = 0; b < bars.Count; b++)
            {
                var (series, index) = bars[b];
                for (var c = 0; c < series.Values.Count && c < count; c++)
                {
                    var y = (c * band) + ((band - (barWidth * bars.Count)) / 2) + (b * barWidth);
                    var v = Value(Math.Clamp(series.Values[c], from, to));
                    scene.Add(new ShapeItem(NodeShape.Rect, new Rect(Math.Min(v, zero), y + 1, Math.Abs(v - zero), barWidth - 2), Ink.Series, Ink.None, index, Radius: 2));
                }
            }

            foreach (var (series, index) in chart.Series.Select((s, i) => (s, i)).Where(p => !p.s.IsBar))
            {
                var points = series.Values.Take(count).Select((v, c) => new Point(Value(Math.Clamp(v, from, to)), (c + 0.5) * band)).ToList();
                scene.Add(new LineItem(points, Ink.Series, LineKind.Thick, LineEnd.None, LineEnd.None, Series: index));
                foreach (var p in points)
                {
                    scene.Add(new DotItem(p, 3.5, Ink.Series, index));
                }
            }

            scene.Add(new LineItem([new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom)], Ink.Line, LineKind.Solid, LineEnd.None, LineEnd.None));
            for (var c = 0; c < count; c++)
            {
                var size = scene.Text(chart.Categories[c], TextStyle.Small, 160);
                scene.Add(new TextItem(chart.Categories[c], new Rect(plot.Left - 8 - size.Width, ((c + 0.5) * band) - (size.Height / 2), size.Width, size.Height), Ink.Muted, TextStyle.Small, TextAlign.Right));
            }

            if (chart.YTitle is { Length: > 0 } valueTitle)
            {
                scene.AddText(valueTitle, new Point(plot.Center.X, plot.Bottom + tickSizes.Max(s => s.Height) + 20), TextStyle.Normal, Ink.Text);
            }

            if (chart.XTitle is { Length: > 0 } categoryTitle)
            {
                var size = scene.Text(categoryTitle, TextStyle.Normal);
                scene.Add(new TextItem(categoryTitle, new Rect(plot.Left - size.Width, plot.Top - size.Height - 12, size.Width, size.Height), Ink.Text, TextStyle.Normal, TextAlign.Right));
            }
        }

        Legend(chart, scene);
        return scene.Finish(chart.Title);
    }

    private static void Legend(XyChart chart, SceneBuilder scene)
    {
        if (chart.Series.All(s => string.IsNullOrEmpty(s.Name)))
        {
            return;
        }

        // Below everything drawn so far, left to right.
        var below = scene.Bounds;
        var x = below.Left;
        var y = below.Bottom + 16;
        var swatch = scene.Text("Ag", TextStyle.Small).Height * 0.7;
        for (var i = 0; i < chart.Series.Count; i++)
        {
            var name = chart.Series[i].Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var size = scene.Text(name, TextStyle.Small);
            scene.Add(new ShapeItem(NodeShape.Rect, new Rect(x, y + ((size.Height - swatch) / 2), swatch, swatch), Ink.Series, Ink.None, i, Radius: 2));
            scene.Add(new TextItem(name, new Rect(x + swatch + 6, y, size.Width, size.Height), Ink.Text, TextStyle.Small, TextAlign.Left));
            x += swatch + 6 + size.Width + 18;
        }
    }

    /// <summary>Round tick values covering <paramref name="low"/> to <paramref name="high"/>, about five of them.</summary>
    private static readonly double[] RoundSteps = [1, 2, 5, 10];

    internal static (List<double> Ticks, double From, double To) Ticks(double low, double high, bool fixedLow, bool fixedHigh)
    {
        var rough = (high - low) / 6;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = RoundSteps.Select(m => m * magnitude).First(s => s >= rough);
        var from = fixedLow ? low : Math.Floor(low / step) * step;
        var to = fixedHigh ? high : Math.Ceiling(high / step) * step;
        var ticks = new List<double>();
        for (var t = Math.Ceiling(from / step) * step; t <= to + (step * 1e-9); t += step)
        {
            ticks.Add(Math.Round(t / step) * step);
            if (ticks.Count > 20)
            {
                break;
            }
        }

        return (ticks, from, to);
    }

    private static string Format(double value) =>
        Math.Abs(value) >= 10000 && value == Math.Round(value)
            ? value.ToString("N0", CultureInfo.InvariantCulture)
            : value.ToString("G6", CultureInfo.InvariantCulture);
}
