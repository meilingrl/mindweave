using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Draws a <see cref="Scene"/> in the theme's colours and the answer's font (docs/design/charts.md §6). The same drawing
/// goes to the screen and to a bitmap for copying and saving. It also measures text for the layout, so text is laid out
/// and drawn by the same means.
/// </summary>
internal sealed class ChartCanvas : Control
{
    /// <summary>The scale a saved or copied image is drawn at, so it stays sharp on high-density screens.</summary>
    public const double ImageScale = 2;

    private readonly Dictionary<(string, double, bool, double), TextLayout> _layouts = [];
    private Scene? _scene;

    public ChartCanvas()
    {
        // The scene names theme colours; they are looked up again when the theme changes.
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public Scene? Scene
    {
        get => _scene;
        set
        {
            _scene = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>The size of the chart's ordinary text, from the answer's font size.</summary>
    public double BaseSize => TextElement.GetFontSize(this);

    /// <summary>Measures text as <see cref="Render"/> draws it (<see cref="TextMeasure"/>).</summary>
    public Size MeasureText(string text, TextStyle style, double maxWidth)
    {
        var layout = Layout(text, style, maxWidth, TextAlignment.Left);
        return new Size(Math.Ceiling(layout.WidthIncludingTrailingWhitespace), Math.Ceiling(layout.Height));
    }

    /// <summary>Forgets measured text, after the font or the theme changed.</summary>
    public void ForgetText()
    {
        foreach (var layout in _layouts.Values)
        {
            layout.Dispose();
        }

        _layouts.Clear();
    }

    /// <summary>The chart as a PNG-ready bitmap on the theme's chart background, at <see cref="ImageScale"/>.</summary>
    public RenderTargetBitmap? ToBitmap()
    {
        if (_scene is not { } scene || scene.Size.Width < 1 || scene.Size.Height < 1)
        {
            return null;
        }

        var pixels = new PixelSize((int)Math.Ceiling(scene.Size.Width * ImageScale), (int)Math.Ceiling(scene.Size.Height * ImageScale));
        var bitmap = new RenderTargetBitmap(pixels, new Vector(96 * ImageScale, 96 * ImageScale));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(Brush(Ink.Background, 0) ?? Brushes.White, new Rect(scene.Size));
            Paint(context, scene);
        }

        return bitmap;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_scene is { } scene)
        {
            Paint(context, scene);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => _scene?.Size ?? default;

    private void Paint(DrawingContext context, Scene scene)
    {
        foreach (var item in scene.Items)
        {
            switch (item)
            {
                case ShapeItem shape:
                    DrawShape(context, shape);
                    break;
                case LineItem line:
                    DrawLine(context, line);
                    break;
                case TextItem text:
                    DrawText(context, text);
                    break;
                case WedgeItem wedge:
                    DrawWedge(context, wedge);
                    break;
                case DotItem dot:
                    if (Brush(dot.Fill, dot.Series) is { } fill)
                    {
                        context.DrawEllipse(fill, null, dot.Center, dot.Radius, dot.Radius);
                    }

                    break;
            }
        }
    }

    // ---- Colours ----------------------------------------------------------------------------------------------------

    private IBrush? Brush(Ink ink, int series)
    {
        if (ink == Ink.None)
        {
            return null;
        }

        if (ink is Ink.Series or Ink.SeriesTint)
        {
            var key = $"ChartSeries{((series % Scene.SeriesColors) + Scene.SeriesColors) % Scene.SeriesColors}";
            if (Find(key) is not ISolidColorBrush solid)
            {
                return null;
            }

            if (ink == Ink.Series)
            {
                return solid;
            }

            var tint = Find("ChartTintOpacity") is double opacity ? opacity : 0.16;
            return new SolidColorBrush(solid.Color, tint);
        }

        return Find(ink switch
        {
            Ink.Background => "ChartBackground",
            Ink.Text => "PrimaryText",
            Ink.Muted => "MutedText",
            Ink.Line => "ChartLine",
            Ink.NodeFill => "ChartNodeFill",
            Ink.NodeStroke => "ChartNodeStroke",
            Ink.FrameFill => "ChartFrameFill",
            Ink.FrameStroke => "ChartFrameStroke",
            Ink.NoteFill => "ChartNoteFill",
            Ink.NoteStroke => "ChartNoteStroke",
            Ink.Grid => "ChartGrid",
            _ => "PrimaryText",
        }) as IBrush;
    }

    private static double Length(Point v) => Math.Sqrt((v.X * v.X) + (v.Y * v.Y));

    private object? Find(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value : null;

    // ---- Shapes -----------------------------------------------------------------------------------------------------

    private void DrawShape(DrawingContext context, ShapeItem shape)
    {
        var fill = Brush(shape.Fill, shape.Series);
        var strokeBrush = Brush(shape.Stroke, shape.Series);
        if (fill is null && strokeBrush is null)
        {
            return;
        }

        var pen = strokeBrush is null ? null : new Pen(strokeBrush, 1.2, shape.Dashed ? new DashStyle([4, 3], 0) : null);
        var b = shape.Bounds;
        switch (shape.Shape)
        {
            case NodeShape.Rect:
                context.DrawRectangle(fill, pen, b, shape.Radius, shape.Radius);
                break;
            case NodeShape.Rounded:
                {
                    var r = Math.Min(12, b.Height / 3);
                    context.DrawRectangle(fill, pen, b, r, r);
                    break;
                }

            case NodeShape.Stadium:
                context.DrawRectangle(fill, pen, b, b.Height / 2, b.Height / 2);
                break;
            case NodeShape.Subroutine:
                context.DrawRectangle(fill, pen, b, 2, 2);
                if (pen is not null)
                {
                    context.DrawLine(pen, new Point(b.Left + 8, b.Top), new Point(b.Left + 8, b.Bottom));
                    context.DrawLine(pen, new Point(b.Right - 8, b.Top), new Point(b.Right - 8, b.Bottom));
                }

                break;
            case NodeShape.Circle:
                context.DrawEllipse(fill, pen, b);
                break;
            case NodeShape.DoubleCircle:
                context.DrawEllipse(fill, pen, b);
                context.DrawEllipse(null, pen, b.Deflate(4));
                break;
            case NodeShape.Cylinder:
                DrawCylinder(context, fill, pen, b);
                break;
            case NodeShape.Plain:
                break;
            default:
                context.DrawGeometry(fill, pen, Outline(shape.Shape, b));
                break;
        }
    }

    private static void DrawCylinder(DrawingContext context, IBrush? fill, Pen? pen, Rect b)
    {
        const double ry = 7;
        var rx = b.Width / 2;
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(b.Left, b.Top + ry), true);
            g.ArcTo(new Point(b.Right, b.Top + ry), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
            g.LineTo(new Point(b.Right, b.Bottom - ry));
            g.ArcTo(new Point(b.Left, b.Bottom - ry), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
            g.EndFigure(true);
        }

        context.DrawGeometry(fill, pen, body);
        var rim = new StreamGeometry();
        using (var g = rim.Open())
        {
            g.BeginFigure(new Point(b.Left, b.Top + ry), false);
            g.ArcTo(new Point(b.Right, b.Top + ry), new Size(rx, ry), 0, false, SweepDirection.CounterClockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, rim);
    }

    private static StreamGeometry Outline(NodeShape shape, Rect b)
    {
        double l = b.Left, t = b.Top, r = b.Right, btm = b.Bottom, cx = b.Center.X, cy = b.Center.Y;
        var slant = Math.Min(b.Height * 0.5, b.Width / 4);
        Point[] points = shape switch
        {
            NodeShape.Diamond => [new(cx, t), new(r, cy), new(cx, btm), new(l, cy)],
            NodeShape.Hexagon => [new(l + slant, t), new(r - slant, t), new(r, cy), new(r - slant, btm), new(l + slant, btm), new(l, cy)],
            NodeShape.Parallelogram => [new(l + slant, t), new(r, t), new(r - slant, btm), new(l, btm)],
            NodeShape.ParallelogramAlt => [new(l, t), new(r - slant, t), new(r, btm), new(l + slant, btm)],
            NodeShape.Trapezoid => [new(l + slant, t), new(r - slant, t), new(r, btm), new(l, btm)],
            NodeShape.TrapezoidAlt => [new(l, t), new(r, t), new(r - slant, btm), new(l + slant, btm)],
            NodeShape.Asymmetric => [new(l, t), new(r, t), new(r, btm), new(l, btm), new(l + 12, cy)],
            NodeShape.Bang => Burst(b),
            NodeShape.Cloud => [],
            _ => [b.TopLeft, b.TopRight, b.BottomRight, b.BottomLeft],
        };

        if (shape == NodeShape.Cloud)
        {
            return Cloud(b);
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], true);
            foreach (var p in points.Skip(1))
            {
                g.LineTo(p);
            }

            g.EndFigure(true);
        }

        return geometry;
    }

    private static Point[] Burst(Rect b)
    {
        const int spikes = 14;
        var points = new Point[spikes * 2];
        for (var i = 0; i < points.Length; i++)
        {
            var angle = Math.PI * i / spikes;
            var scale = i % 2 == 0 ? 1.0 : 0.82;
            points[i] = new Point(b.Center.X + (Math.Cos(angle) * b.Width / 2 * scale), b.Center.Y + (Math.Sin(angle) * b.Height / 2 * scale));
        }

        return points;
    }

    private static StreamGeometry Cloud(Rect b)
    {
        // Bumps along an ellipse through the box.
        const int bumps = 10;
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        Point At(int i)
        {
            var angle = (Math.PI * 2 * i / bumps) - (Math.PI / 2);
            return new Point(b.Center.X + (Math.Cos(angle) * b.Width / 2 * 0.92), b.Center.Y + (Math.Sin(angle) * b.Height / 2 * 0.86));
        }

        g.BeginFigure(At(0), true);
        for (var i = 1; i <= bumps; i++)
        {
            var to = At(i % bumps);
            var chord = Length(to - At(i - 1));
            g.ArcTo(to, new Size(chord * 0.58, chord * 0.58), 0, false, SweepDirection.Clockwise);
        }

        g.EndFigure(true);
        return geometry;
    }

    private void DrawWedge(DrawingContext context, WedgeItem wedge)
    {
        var fill = Brush(Ink.Series, wedge.Series);
        var pen = Brush(Ink.Background, 0) is { } background ? new Pen(background, 1.5) : null;
        if (wedge.Sweep >= (Math.PI * 2) - 1e-6)
        {
            context.DrawEllipse(fill, pen, wedge.Center, wedge.Radius, wedge.Radius);
            return;
        }

        Point On(double angle) => wedge.Center + new Vector(Math.Sin(angle) * wedge.Radius, -Math.Cos(angle) * wedge.Radius);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(wedge.Center, true);
            g.LineTo(On(wedge.Start));
            g.ArcTo(On(wedge.Start + wedge.Sweep), new Size(wedge.Radius, wedge.Radius), 0, wedge.Sweep > Math.PI, SweepDirection.Clockwise);
            g.EndFigure(true);
        }

        context.DrawGeometry(fill, pen, geometry);
    }

    // ---- Lines ------------------------------------------------------------------------------------------------------

    private void DrawLine(DrawingContext context, LineItem line)
    {
        if (line.Kind == LineKind.Invisible || line.Points.Count < 2 || Brush(line.Stroke, line.Series) is not { } brush)
        {
            return;
        }

        var width = line.Kind == LineKind.Thick ? 2.6 : 1.4;
        var pen = new Pen(brush, width, line.Kind == LineKind.Dotted ? new DashStyle([3, 2.5], 0) : null, PenLineCap.Round, PenLineJoin.Round);
        var points = line.Points.ToList();
        var endDirection = Direction(points, fromEnd: true);
        var startDirection = Direction(points, fromEnd: false);

        // The line stops where a filled arrow head begins, so a thick line does not show through its point.
        if (line.End == LineEnd.Arrow && endDirection is { } end)
        {
            points[^1] -= end * Math.Min(7, Length(points[^1] - points[0]) / 2);
        }

        if (line.Start == LineEnd.Arrow && startDirection is { } start)
        {
            points[0] -= start * Math.Min(7, Length(points[^1] - points[0]) / 2);
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], false);
            if (line.Curved && (points.Count - 1) % 3 == 0)
            {
                for (var i = 1; i + 2 < points.Count; i += 3)
                {
                    g.CubicBezierTo(points[i], points[i + 1], points[i + 2]);
                }
            }
            else
            {
                foreach (var p in points.Skip(1))
                {
                    g.LineTo(p);
                }
            }

            g.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
        if (endDirection is { } e)
        {
            DrawEnd(context, brush, line.End, line.Points[^1], e, width);
        }

        if (startDirection is { } s)
        {
            DrawEnd(context, brush, line.Start, line.Points[0], s, width);
        }
    }

    /// <summary>The unit direction a line arrives at its end (or, read backwards, at its start).</summary>
    private static Vector? Direction(List<Point> points, bool fromEnd)
    {
        var tip = fromEnd ? points[^1] : points[0];
        for (var i = 1; i < points.Count; i++)
        {
            var other = fromEnd ? points[^(i + 1)] : points[i];
            var v = (Vector)(tip - other);
            if (v.Length > 0.5)
            {
                return v / v.Length;
            }
        }

        return null;
    }

    private void DrawEnd(DrawingContext context, IBrush brush, LineEnd end, Point tip, Vector direction, double width)
    {
        var normal = new Vector(-direction.Y, direction.X);
        var length = 9 + width;
        var half = 4 + (width / 2);
        switch (end)
        {
            case LineEnd.Arrow:
                {
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        g.BeginFigure(tip, true);
                        g.LineTo(tip - (direction * length) + (normal * half));
                        g.LineTo(tip - (direction * length) - (normal * half));
                        g.EndFigure(true);
                    }

                    context.DrawGeometry(brush, null, geometry);
                    break;
                }

            case LineEnd.Open:
                {
                    var pen = new Pen(brush, 1.4, lineCap: PenLineCap.Round);
                    context.DrawLine(pen, tip, tip - (direction * length) + (normal * half));
                    context.DrawLine(pen, tip, tip - (direction * length) - (normal * half));
                    break;
                }

            case LineEnd.Circle:
                context.DrawEllipse(Brush(Ink.Background, 0), new Pen(brush, 1.4), tip - (direction * 4.5), 4, 4);
                break;
            case LineEnd.Cross:
                {
                    var pen = new Pen(brush, 1.6, lineCap: PenLineCap.Round);
                    var center = tip - (direction * 5);
                    var a = (direction + normal) * 4;
                    var b = (direction - normal) * 4;
                    context.DrawLine(pen, center - a, center + a);
                    context.DrawLine(pen, center - b, center + b);
                    break;
                }
        }
    }

    // ---- Text -------------------------------------------------------------------------------------------------------

    private void DrawText(DrawingContext context, TextItem text)
    {
        if (Brush(text.Color, text.Series) is not { } brush)
        {
            return;
        }

        var alignment = text.Align switch
        {
            TextAlign.Left => TextAlignment.Left,
            TextAlign.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };
        using var layout = new TextLayout(
            text.Text,
            Typeface(text.Style),
            BaseSize * text.Style.Scale,
            brush,
            alignment,
            TextWrapping.Wrap,
            maxWidth: text.Box.Width + 1);
        layout.Draw(context, new Point(text.Box.X - 0.5, text.Box.Y));
    }

    private TextLayout Layout(string text, TextStyle style, double maxWidth, TextAlignment alignment)
    {
        var key = (text, style.Scale, style.Bold, maxWidth);
        if (!_layouts.TryGetValue(key, out var layout))
        {
            layout = new TextLayout(text, Typeface(style), BaseSize * style.Scale, Brushes.Black, alignment, TextWrapping.Wrap, maxWidth: maxWidth);
            _layouts[key] = layout;
        }

        return layout;
    }

    private Typeface Typeface(TextStyle style) =>
        new(TextElement.GetFontFamily(this), FontStyle.Normal, style.Bold ? FontWeight.SemiBold : FontWeight.Normal);
}
