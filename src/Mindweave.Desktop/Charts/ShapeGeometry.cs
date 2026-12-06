using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>How big each node shape is around its text, and where a line meets its outline.</summary>
internal static class ShapeGeometry
{
    public const double PadX = 14;
    public const double PadY = 9;

    /// <summary>The node's size for text of size <paramref name="text"/>, so the text fits inside the outline.</summary>
    public static Size SizeFor(NodeShape shape, Size text)
    {
        double w = text.Width, h = text.Height;
        switch (shape)
        {
            case NodeShape.Stadium:
                return new Size(w + (2 * PadX) + h, h + (2 * PadY));
            case NodeShape.Subroutine:
                return new Size(w + (2 * PadX) + 16, h + (2 * PadY));
            case NodeShape.Asymmetric:
                return new Size(w + (2 * PadX) + 14, h + (2 * PadY));
            case NodeShape.Cylinder:
                return new Size(w + (2 * PadX), h + (2 * PadY) + 14);
            case NodeShape.Circle:
                {
                    var d = Math.Sqrt((w * w) + (h * h)) + (2 * PadY);
                    return new Size(d, d);
                }

            case NodeShape.DoubleCircle:
                {
                    var d = Math.Sqrt((w * w) + (h * h)) + (2 * PadY) + 10;
                    return new Size(d, d);
                }

            case NodeShape.Diamond:
                {
                    var width = (w * 1.5) + (2 * PadX);
                    var height = Math.Max(h + (2 * PadY), (h / (1 - (w / width))) + 6);
                    return new Size(width, height);
                }

            case NodeShape.Hexagon:
                return new Size(w + (2 * PadX) + h, h + (2 * PadY));
            case NodeShape.Parallelogram or NodeShape.ParallelogramAlt or NodeShape.Trapezoid or NodeShape.TrapezoidAlt:
                return new Size(w + (2 * PadX) + (h + (2 * PadY)), h + (2 * PadY));
            case NodeShape.Cloud or NodeShape.Bang:
                return new Size(w + (2 * PadX) + 20, h + (2 * PadY) + 14);
            case NodeShape.Plain:
                return new Size(w + 8, h + 10);
            default:
                return new Size(w + (2 * PadX), h + (2 * PadY));
        }
    }

    /// <summary>Where the line from the shape's centre towards <paramref name="toward"/> leaves the outline.</summary>
    public static Point Clip(NodeShape shape, Rect bounds, Point toward)
    {
        var center = bounds.Center;
        var v = toward - center;
        double hw = bounds.Width / 2, hh = bounds.Height / 2;
        if (Math.Abs(v.X) < 1e-9 && Math.Abs(v.Y) < 1e-9)
        {
            return center;
        }

        double t;
        switch (shape)
        {
            case NodeShape.Circle or NodeShape.DoubleCircle:
                t = 1 / Math.Sqrt(Math.Pow(v.X / hw, 2) + Math.Pow(v.Y / hh, 2));
                break;
            case NodeShape.Diamond:
                t = 1 / ((Math.Abs(v.X) / hw) + (Math.Abs(v.Y) / hh));
                break;
            default:
                t = Math.Min(Math.Abs(v.X) < 1e-9 ? double.MaxValue : hw / Math.Abs(v.X), Math.Abs(v.Y) < 1e-9 ? double.MaxValue : hh / Math.Abs(v.Y));
                break;
        }

        return center + (v * Math.Min(t, 1));
    }
}
