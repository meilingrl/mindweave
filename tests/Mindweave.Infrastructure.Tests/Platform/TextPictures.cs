using SkiaSharp;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>Pictures of text for the text recognition tests, drawn with Skia.</summary>
internal static class TextPictures
{
    /// <summary>Dark lines of text on a light ground, as a PNG.</summary>
    public static byte[] Picture(params string[] lines) => Picture(SKColors.White, lines);

    public static byte[] Picture(SKColor background, params string[] lines)
    {
        using var surface = SKSurface.Create(new SKImageInfo(640, 60 + 70 * lines.Length));
        surface.Canvas.Clear(background);
        using var typeface = SKTypeface.FromFamilyName("PingFang SC") ?? SKTypeface.Default;
        using var font = new SKFont(typeface, 40);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (var i = 0; i < lines.Length; i++)
        {
            surface.Canvas.DrawText(lines[i], 30, 70 + 70 * i, font, paint);
        }

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
