using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Mindweave.Desktop.Tests;

/// <summary>Colours as the tests compare them: contrast, nearness, and a pixel of a rendered frame.</summary>
internal static class Colours
{
    /// <summary>WCAG contrast ratio of two opaque colours.</summary>
    public static double Contrast(Color a, Color b)
    {
        static double Channel(byte c)
        {
            var v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color c) => (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
        var (high, low) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (high + 0.05) / (low + 0.05);
    }

    /// <summary>Whether two colours differ by at most <paramref name="tolerance"/> in each channel.</summary>
    public static bool Near(Color a, Color b, int tolerance = 12) =>
        Math.Abs(a.R - b.R) <= tolerance && Math.Abs(a.G - b.G) <= tolerance && Math.Abs(a.B - b.B) <= tolerance;

    /// <summary>The colour of a rendered frame at <paramref name="point"/> of <paramref name="visual"/>.</summary>
    public static Color Pixel(Avalonia.Media.Imaging.WriteableBitmap frame, Visual visual, Point point)
    {
        var at = visual.TranslatePoint(point, TopLevel.GetTopLevel(visual)!)!.Value;
        using var buffer = frame.Lock();
        var x = (int)Math.Round(at.X * frame.Dpi.X / 96);
        var y = (int)Math.Round(at.Y * frame.Dpi.Y / 96);
        var value = Marshal.ReadInt32(buffer.Address, (y * buffer.RowBytes) + (x * 4));
        var b = (byte)(value & 0xFF);
        var g = (byte)((value >> 8) & 0xFF);
        var r = (byte)((value >> 16) & 0xFF);
        return buffer.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(b, g, r) : Color.FromRgb(r, g, b);
    }
}
