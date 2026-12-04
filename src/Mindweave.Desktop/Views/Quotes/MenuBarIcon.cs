using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The menu-bar item's image (requirements §10.11.1): the quote mark, and beside it how many quotes wait. Drawn black on clear
/// at twice the size; macOS takes it as a template and colours it for a light or dark menu bar.
/// </summary>
internal static class MenuBarIcon
{
    private const double Height = 18;
    private const double Scale = 2;

    public static WindowIcon For(int waiting)
    {
        var glyph = Avalonia.Application.Current?.FindResource("IconQuote") as Geometry;
        var count = waiting > 0
            ? new FormattedText(waiting.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 12, Brushes.Black)
            : null;
        var width = Height + (count is null ? 0 : count.Width + 3);
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(width * Scale), (int)(Height * Scale)), new Vector(96 * Scale, 96 * Scale));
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

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        stream.Position = 0;
        return new WindowIcon(stream);
    }
}
