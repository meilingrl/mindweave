namespace Mindweave.Desktop.Tests;

/// <summary>A picture to attach or paste.</summary>
internal static class SamplePicture
{
    /// <summary>A small picture: a sky, a hill and a sun.</summary>
    public static byte[] Png()
    {
        using var bitmap = new SkiaSharp.SKBitmap(240, 160);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(new SkiaSharp.SKColor(0x9C, 0xC9, 0xF0));
            using var hill = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(0x5E, 0x9E, 0x6B), IsAntialias = true };
            canvas.DrawOval(new SkiaSharp.SKRect(-40, 100, 280, 260), hill);
            using var sun = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(0xF6, 0xC2, 0x4A), IsAntialias = true };
            canvas.DrawCircle(180, 45, 22, sun);
        }

        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
