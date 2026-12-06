using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>Collects a chart's items in any coordinates, then moves them into a scene with a margin and the title on top.</summary>
internal sealed class SceneBuilder(TextMeasure measure)
{
    public const double Margin = 16;

    private readonly List<Item> _items = [];

    public Size Text(string text, TextStyle style, double maxWidth = double.PositiveInfinity) => measure(text, style, maxWidth);

    public void Add(Item item) => _items.Add(item);

    /// <summary>The bounds of everything added so far.</summary>
    public Rect Bounds => _items.Count == 0 ? default : _items.Select(BoundsOf).Aggregate((a, b) => a.Union(b));

    /// <summary>Text centred on <paramref name="center"/>, measured here.</summary>
    public TextItem AddText(string text, Point center, TextStyle style, Ink color, double maxWidth = double.PositiveInfinity, int series = 0)
    {
        var size = Text(text, style, maxWidth);
        var item = new TextItem(text, new Rect(center.X - (size.Width / 2), center.Y - (size.Height / 2), size.Width, size.Height), color, style, TextAlign.Center, series);
        _items.Add(item);
        return item;
    }

    /// <summary>The scene: everything moved so it starts at the margin, with <paramref name="title"/> centred above it.</summary>
    public Scene Finish(string? title)
    {
        var bounds = Bounds;
        var top = Margin;
        TextItem? heading = null;
        var width = bounds.Width;
        if (!string.IsNullOrWhiteSpace(title))
        {
            var size = Text(title, TextStyle.Title, Math.Max(240, width));
            width = Math.Max(width, size.Width);
            heading = new TextItem(title, new Rect(Margin + ((width - size.Width) / 2), Margin, size.Width, size.Height), Ink.Text, TextStyle.Title);
            top += size.Height + 12;
        }

        var dx = Margin + ((width - bounds.Width) / 2) - bounds.X;
        var dy = top - bounds.Y;
        var items = new List<Item>(_items.Count + 1);
        items.AddRange(_items.Select(i => Move(i, dx, dy)));
        if (heading is not null)
        {
            items.Add(heading);
        }

        return new Scene(new Size(Math.Ceiling(width + (2 * Margin)), Math.Ceiling(top + bounds.Height + Margin)), items);
    }

    public static Rect BoundsOf(Item item) => item switch
    {
        ShapeItem s => s.Bounds,
        TextItem t => t.Box,
        LineItem l => PointBounds(l.Points).Inflate(l.End != LineEnd.None || l.Start != LineEnd.None ? 6 : 1),
        WedgeItem w => new Rect(w.Center.X - w.Radius, w.Center.Y - w.Radius, 2 * w.Radius, 2 * w.Radius),
        DotItem d => new Rect(d.Center.X - d.Radius, d.Center.Y - d.Radius, 2 * d.Radius, 2 * d.Radius),
        _ => default,
    };

    private static Rect PointBounds(IReadOnlyList<Point> points)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (var p in points)
        {
            left = Math.Min(left, p.X);
            top = Math.Min(top, p.Y);
            right = Math.Max(right, p.X);
            bottom = Math.Max(bottom, p.Y);
        }

        return points.Count == 0 ? default : new Rect(left, top, right - left, bottom - top);
    }

    private static Item Move(Item item, double dx, double dy)
    {
        var by = new Vector(dx, dy);
        return item switch
        {
            ShapeItem s => s with { Bounds = s.Bounds.Translate(by) },
            TextItem t => t with { Box = t.Box.Translate(by) },
            LineItem l => l with { Points = l.Points.Select(p => p + by).ToList() },
            WedgeItem w => w with { Center = w.Center + by },
            DotItem d => d with { Center = d.Center + by },
            _ => item,
        };
    }
}
