using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// The theme colours a chart uses. A scene names them; <see cref="ChartCanvas"/> looks them up in the current theme when it
/// draws, so a theme change redraws the same scene in the new colours (requirements §10.4.7: the app's look).
/// </summary>
internal enum Ink
{
    None,

    /// <summary>The chart's own background, under edge labels so the line stops at the text.</summary>
    Background,
    Text,
    Muted,
    Line,
    NodeFill,
    NodeStroke,
    FrameFill,
    FrameStroke,
    NoteFill,
    NoteStroke,
    Grid,

    /// <summary>The colour of series <see cref="Item.Series"/> (pie slices, bars, lines, mind map branches).</summary>
    Series,

    /// <summary>A pale fill of series <see cref="Item.Series"/>, under text in the normal text colour.</summary>
    SeriesTint,
}

/// <summary>A text's size and weight relative to the chart's base font.</summary>
internal readonly record struct TextStyle(double Scale, bool Bold = false)
{
    public static readonly TextStyle Normal = new(1);
    public static readonly TextStyle Small = new(0.86);
    public static readonly TextStyle Strong = new(1, true);
    public static readonly TextStyle Title = new(1.15, true);
}

/// <summary>Measures text as the canvas will draw it, wrapped at <paramref name="maxWidth"/> (infinity: no wrapping).</summary>
internal delegate Size TextMeasure(string text, TextStyle style, double maxWidth);

/// <summary>Something drawn. <see cref="Series"/> picks the colour for <see cref="Ink.Series"/> and <see cref="Ink.SeriesTint"/>.</summary>
internal abstract record Item(int Series = 0);

/// <summary>A node's outline, filled and stroked.</summary>
internal sealed record ShapeItem(NodeShape Shape, Rect Bounds, Ink Fill, Ink Stroke, int Series = 0, bool Dashed = false, double Radius = 6) : Item(Series);

/// <summary>A line through <paramref name="Points"/>; <paramref name="Curved"/> draws a smooth curve through them.</summary>
internal sealed record LineItem(IReadOnlyList<Point> Points, Ink Stroke, LineKind Kind, LineEnd Start, LineEnd End, bool Curved = false, int Series = 0)
    : Item(Series);

/// <summary>Text wrapped inside <paramref name="Box"/> (the box is what <see cref="ITextMeasure"/> gave), aligned in it.</summary>
internal sealed record TextItem(string Text, Rect Box, Ink Color, TextStyle Style, TextAlign Align = TextAlign.Center, int Series = 0)
    : Item(Series);

/// <summary>A pie slice from <paramref name="Start"/> sweeping <paramref name="Sweep"/> radians, clockwise from twelve o'clock.</summary>
internal sealed record WedgeItem(Point Center, double Radius, double Start, double Sweep, int Series) : Item(Series);

/// <summary>A filled dot (a line chart's point, a sequence number's disc).</summary>
internal sealed record DotItem(Point Center, double Radius, Ink Fill, int Series = 0) : Item(Series);

internal enum TextAlign
{
    Left,
    Center,
    Right,
}

/// <summary>A laid-out chart: its size and what to draw, in drawing order.</summary>
internal sealed record Scene(Size Size, IReadOnlyList<Item> Items)
{
    /// <summary>How many series colours the theme defines; series numbers wrap around them.</summary>
    public const int SeriesColors = 8;
}
