using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The menu-bar item's image (requirements §10.11.1): the quote mark, and beside it how many quotes wait. Drawn black on clear
/// at twice the size; macOS takes it as a template and colours it for a light or dark menu bar.
/// On Windows the item sits in the notification area, which wants a square icon and does not colour it: the mark is drawn
/// white for a dark taskbar and black for a light one, and the count sits on it as a small badge.
/// </summary>
internal static class MenuBarIcon
{
    private const double Height = 18;
    private const double Scale = 2;

    /// <summary>The side of the Windows icon in pixels: 16 at 100 % scale, drawn at twice that so it stays sharp at 200 %.</summary>
    internal const int TraySide = 32;

    public static WindowIcon For(int waiting) => OperatingSystem.IsWindows() ? Icon(ForTray(waiting, TaskbarTheme.IsLight())) : Icon(ForMenuBar(waiting));

    private static RenderTargetBitmap ForMenuBar(int waiting)
    {
        var glyph = Glyph();
        var count = waiting > 0
            ? new FormattedText(waiting.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 12, Brushes.Black)
            : null;
        var width = Height + (count is null ? 0 : count.Width + 3);
        var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(width * Scale), (int)(Height * Scale)), new Vector(96 * Scale, 96 * Scale));
        using (var context = bitmap.CreateDrawingContext())
        {
            if (glyph is not null)
            {
                // The glyph is drawn on a 16-unit square; it sits in the middle of the item's height.
                using (context.PushTransform(Matrix.CreateTranslation(1, 1)))
                {
                    context.DrawGeometry(Brushes.Black, null, glyph);
                }
            }

            if (count is not null)
            {
                context.DrawText(count, new Point(Height + 1, (Height - count.Height) / 2));
            }
        }

        return bitmap;
    }

    /// <summary>
    /// The Windows icon: the mark in the taskbar's text colour on clear, and when quotes wait, their number cut out of a round
    /// badge in the lower right corner (up to "20", the most that can wait).
    /// </summary>
    internal static RenderTargetBitmap ForTray(int waiting, bool lightTaskbar)
    {
        var ink = lightTaskbar ? Brushes.Black : Brushes.White;
        var paper = lightTaskbar ? Brushes.White : Brushes.Black;
        var glyph = Glyph();
        const double side = TraySide / Scale;
        var bitmap = new RenderTargetBitmap(new PixelSize(TraySide, TraySide), new Vector(96 * Scale, 96 * Scale));
        using (var context = bitmap.CreateDrawingContext())
        {
            if (glyph is not null)
            {
                context.DrawGeometry(ink, null, glyph);
            }

            if (waiting > 0)
            {
                var count = new FormattedText(waiting.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), 7.5, paper);
                var diameter = Math.Max(10, count.Width + 3);
                var badge = new Rect(side - diameter, side - 10, diameter, 10);
                context.DrawRectangle(ink, new Pen(paper, 1), badge, 5, 5);
                context.DrawText(count, new Point(badge.X + (badge.Width - count.Width) / 2, badge.Y + (badge.Height - count.Height) / 2));
            }
        }

        return bitmap;
    }

    private static Geometry? Glyph() => Avalonia.Application.Current?.FindResource("IconQuote") as Geometry;

    private static WindowIcon Icon(RenderTargetBitmap bitmap)
    {
        using (bitmap)
        {
            using var stream = new MemoryStream();
            bitmap.Save(stream, new PngBitmapEncoderOptions());
            stream.Position = 0;
            return new WindowIcon(stream);
        }
    }
}
