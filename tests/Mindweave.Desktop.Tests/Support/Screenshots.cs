using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Mindweave.Desktop.Tests;

internal static class Screenshots
{
    /// <summary>Writes a rendered frame when MINDWEAVE_SCREENSHOT_DIR is set, for visual review.</summary>
    public static void Capture(Window window, string name)
    {
        if (Target() is not { } target)
        {
            return;
        }

        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(target, name + ".png"), new PngBitmapEncoderOptions());
    }

    /// <summary>Writes the part of a rendered frame around one control, with some room on each side, for a close look.</summary>
    public static void Capture(Window window, Control part, string name, int room = 12)
    {
        if (Target() is not { } target)
        {
            return;
        }

        using var frame = window.CaptureRenderedFrame();
        if (frame is null || part.TranslatePoint(default, window) is not { } origin)
        {
            return;
        }

        var scale = frame.PixelSize.Width / window.Bounds.Width;
        var area = new PixelRect(
                (int)(origin.X * scale) - room,
                (int)(origin.Y * scale) - room,
                (int)(part.Bounds.Width * scale) + 2 * room,
                (int)(part.Bounds.Height * scale) + 2 * room)
            .Intersect(new PixelRect(frame.PixelSize));
        using var source = frame.Lock();
        using var crop = new WriteableBitmap(area.Size, frame.Dpi, source.Format, AlphaFormat.Premul);
        using (var copy = crop.Lock())
        {
            var bytesPerPixel = source.Format.BitsPerPixel / 8;
            var row = new byte[area.Width * bytesPerPixel];
            for (var y = 0; y < area.Height; y++)
            {
                Marshal.Copy(source.Address + (area.Y + y) * source.RowBytes + area.X * bytesPerPixel, row, 0, row.Length);
                Marshal.Copy(row, 0, copy.Address + y * copy.RowBytes, row.Length);
            }
        }

        crop.Save(Path.Combine(target, name + ".png"), new PngBitmapEncoderOptions());
    }

    private static string? Target()
    {
        var target = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(target))
        {
            return null;
        }

        Directory.CreateDirectory(target);
        return target;
    }
}
