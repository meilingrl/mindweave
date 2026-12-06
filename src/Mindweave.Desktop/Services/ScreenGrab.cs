using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;

namespace Mindweave.Desktop.Services;

/// <summary>
/// A picture of every screen at once, taken before the rectangle is dragged: <see cref="Bounds"/> is the area all screens
/// cover, in physical pixels from the top left of the main screen (it can start left of or above it), and
/// <see cref="Bgra"/> its pixels, row after row, four bytes each (blue, green, red, alpha 255).
/// </summary>
internal sealed record ScreenGrab(PixelRect Bounds, byte[] Bgra)
{
    /// <summary>The pixels of <paramref name="area"/> (in the same coordinates as <see cref="Bounds"/>), row after row.</summary>
    public byte[] Crop(PixelRect area)
    {
        var inside = area.Intersect(Bounds);
        var cut = new byte[inside.Width * inside.Height * 4];
        var row = inside.Width * 4;
        for (var y = 0; y < inside.Height; y++)
        {
            var from = ((inside.Y - Bounds.Y + y) * Bounds.Width + (inside.X - Bounds.X)) * 4;
            Buffer.BlockCopy(Bgra, from, cut, y * row, row);
        }

        return cut;
    }
}

/// <summary>Takes a <see cref="ScreenGrab"/> of every screen; null when the system gave none.</summary>
internal interface IScreenGrabber
{
    ScreenGrab? Grab();
}

/// <summary>
/// The screens through GDI: one <c>BitBlt</c> of the virtual screen into a bitmap of Mindweave's own. Mindweave runs aware of
/// each monitor's scale (Avalonia makes it so), so the picture has every screen's physical pixels. Layered windows are
/// included (<c>CAPTUREBLT</c>); protected content, such as some video, comes out black, and the blank check then refuses it.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsScreenGrabber : IScreenGrabber
{
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;

    public ScreenGrab? Grab()
    {
        var bounds = new PixelRect(
            GetSystemMetrics(SmXVirtualScreen),
            GetSystemMetrics(SmYVirtualScreen),
            GetSystemMetrics(SmCxVirtualScreen),
            GetSystemMetrics(SmCyVirtualScreen));
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        var screen = GetDC(0);
        if (screen == 0)
        {
            return null;
        }

        var memory = CreateCompatibleDC(screen);
        try
        {
            var header = new BitmapInfoHeader
            {
                Size = (uint)sizeof(BitmapInfoHeader),
                Width = bounds.Width,
                Height = -bounds.Height, // top-down rows
                Planes = 1,
                BitCount = 32,
            };
            nint bits;
            var bitmap = CreateDIBSection(screen, &header, 0, &bits, 0, 0);
            if (bitmap == 0)
            {
                return null;
            }

            try
            {
                var previous = SelectObject(memory, bitmap);
                var copied = BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt);
                _ = SelectObject(memory, previous);
                if (!copied)
                {
                    return null;
                }

                var pixels = new byte[bounds.Width * bounds.Height * 4];
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                for (var i = 3; i < pixels.Length; i += 4)
                {
                    pixels[i] = 255; // GDI leaves the alpha byte undefined.
                }

                return new ScreenGrab(bounds, pixels);
            }
            finally
            {
                _ = DeleteObject(bitmap);
            }
        }
        finally
        {
            _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, nint* bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
}
