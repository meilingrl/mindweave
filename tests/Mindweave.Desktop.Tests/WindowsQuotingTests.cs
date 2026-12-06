using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Mindweave.Application.Quotes;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Views.Quotes;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The desktop parts of quoting from outside on Windows (requirements §10.11.1, Windows trial) that run anywhere: Mindweave's
/// own rectangle over a faked picture of the screens, the tray icon for a light and a dark taskbar, and the shortcut as
/// Windows writes it. The real screen picture, the real tray and the real pointer are the hand test's.
/// </summary>
public sealed class WindowsQuotingTests
{
    [AvaloniaFact]
    public async Task A_drag_on_the_overlay_takes_that_rectangle_of_the_picture()
    {
        var grab = Grab();
        var capture = new OverlayScreenCapture(new FakeGrabber(grab));

        var taking = capture.CaptureAsync(TestContext.Current.CancellationToken);
        await UiWait.UntilAsync(() => capture.Open.Count > 0);
        var window = capture.Open[0];
        Assert.All(capture.Open, w => Assert.True(w.IsVisible));
        window.MouseDown(new Point(10, 20), MouseButton.Left);
        window.MouseMove(new Point(60, 45));
        Assert.Equal(new Rect(10, 20, 50, 25), window.Selection);
        window.MouseUp(new Point(110, 70), MouseButton.Left);

        var taken = await taking;

        Assert.Null(taken.Failure);
        using var picture = new Bitmap(new MemoryStream(taken.Png!));
        Assert.Equal(new PixelSize(100, 50), picture.PixelSize);
        var origin = window.Screen.Position;
        Assert.Equal(Colour(grab, origin.X + 10, origin.Y + 20), PixelOf(picture, 0, 0));
        Assert.Equal(Colour(grab, origin.X + 109, origin.Y + 69), PixelOf(picture, 99, 49));
        Assert.Empty(capture.Open);
    }

    [AvaloniaFact]
    public async Task Esc_leaves_without_a_rectangle_and_a_click_is_not_a_drag()
    {
        var capture = new OverlayScreenCapture(new FakeGrabber(Grab()));
        var taking = capture.CaptureAsync(TestContext.Current.CancellationToken);
        await UiWait.UntilAsync(() => capture.Open.Count > 0);
        var window = capture.Open[0];

        window.MouseDown(new Point(30, 30), MouseButton.Left);
        window.MouseUp(new Point(31, 32), MouseButton.Left);
        Assert.False(taking.IsCompleted);
        Assert.Null(window.Selection);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        var taken = await taking;

        Assert.Equal(CaptureFailure.Cancelled, taken.Failure);
        Assert.Empty(capture.Open);
    }

    [AvaloniaFact]
    public async Task No_picture_of_the_screens_is_a_failure_and_nothing_opens()
    {
        var capture = new OverlayScreenCapture(new FakeGrabber(null));

        var taken = await capture.CaptureAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CaptureFailure.Failed, taken.Failure);
        Assert.Empty(capture.Open);
        Assert.True(capture.IsAvailable);
        Assert.True(capture.IsAllowed);
    }

    [Fact]
    public void A_rectangle_stays_on_its_screen_and_a_small_one_is_a_click()
    {
        var screen = new PixelRect(-1920, 0, 1920, 1080);
        Assert.Equal(new PixelRect(-1900, 10, 100, 50), RectangleSelection.Of(new PixelPoint(-1800, 60), new PixelPoint(-1900, 10), screen));
        Assert.Equal(new PixelRect(-100, 1000, 100, 80), RectangleSelection.Of(new PixelPoint(-100, 1000), new PixelPoint(300, 1500), screen));
        Assert.Null(RectangleSelection.Of(new PixelPoint(-500, 500), new PixelPoint(-497, 700), screen));
        Assert.Null(RectangleSelection.Of(new PixelPoint(100, 100), new PixelPoint(200, 200), screen));
    }

    [Fact]
    public void A_part_of_the_picture_is_cut_row_by_row_from_screens_left_of_the_main_one()
    {
        var bounds = new PixelRect(-4, -2, 8, 4);
        var pixels = new byte[8 * 4 * 4];
        for (var i = 0; i < pixels.Length / 4; i++)
        {
            pixels[i * 4] = (byte)i;
        }

        var cut = new ScreenGrab(bounds, pixels).Crop(new PixelRect(-2, -1, 3, 2));

        Assert.Equal(3 * 2 * 4, cut.Length);
        Assert.Equal([10, 11, 12, 18, 19, 20], Enumerable.Range(0, 6).Select(i => (int)cut[i * 4]));
    }

    [AvaloniaFact]
    public void The_tray_icon_is_white_on_a_dark_taskbar_and_black_on_a_light_one()
    {
        var dark = Opaque(MenuBarIcon.ForTray(0, lightTaskbar: false));
        var light = Opaque(MenuBarIcon.ForTray(0, lightTaskbar: true));

        Assert.NotEmpty(dark);
        Assert.All(dark, p => Assert.True(p.Colour.R > 200 && p.Colour.G > 200 && p.Colour.B > 200, $"{p.Colour} at {p.X},{p.Y}"));
        Assert.All(light, p => Assert.True(p.Colour.R < 60 && p.Colour.G < 60 && p.Colour.B < 60, $"{p.Colour} at {p.X},{p.Y}"));
    }

    [AvaloniaFact]
    public void The_tray_icon_is_square_and_shows_the_waiting_count_as_a_badge()
    {
        using var none = MenuBarIcon.ForTray(0, lightTaskbar: false);
        using var three = MenuBarIcon.ForTray(3, lightTaskbar: false);
        using var twenty = MenuBarIcon.ForTray(20, lightTaskbar: false);

        Assert.Equal(new PixelSize(MenuBarIcon.TraySide, MenuBarIcon.TraySide), three.PixelSize);
        Assert.Equal(three.PixelSize, twenty.PixelSize);
        static int Corner(RenderTargetBitmap icon) => Opaque(icon).Count(p => p.X >= 22 && p.Y >= 22);
        Assert.True(Corner(three) > Corner(none) + 20, $"{Corner(three)} against {Corner(none)}");
        Assert.True(Corner(twenty) >= Corner(three));
    }

    [Fact]
    public void Windows_writes_a_shortcut_with_names_and_plus_signs_and_macos_with_its_symbols()
    {
        Assert.Equal("Ctrl+Alt+Q", UiText.WindowsShortcutText(Shortcut.Default));
        Assert.Equal("Ctrl+Shift+Win+F5", UiText.WindowsShortcutText(new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Shift | ShortcutModifiers.Command, "F5")));
        Assert.Equal("F9", UiText.WindowsShortcutText(new Shortcut(ShortcutModifiers.None, "F9")));
        Assert.Equal("⌃⌥Q", UiText.MacShortcutText(Shortcut.Default));
        Assert.Equal(OperatingSystem.IsWindows() ? "Ctrl+Alt+Q" : "⌃⌥Q", UiText.ShortcutText(Shortcut.Default));
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Windows_pictures_every_screen_at_once()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        var grab = new WindowsScreenGrabber().Grab();

        Assert.SkipWhen(grab is null, "This session has no desktop to picture (a service session).");
        Assert.True(grab.Bounds.Width > 0 && grab.Bounds.Height > 0);
        Assert.Equal(grab.Bounds.Width * grab.Bounds.Height * 4, grab.Bgra.Length);
        Assert.All(Enumerable.Range(0, Math.Min(1000, grab.Bgra.Length / 4)), i => Assert.Equal(255, grab.Bgra[(i * 4) + 3]));
    }

    /// <summary>A picture of the screens the headless platform has, each pixel coloured by where it is.</summary>
    private static ScreenGrab Grab()
    {
        var probe = new Window();
        var all = probe.Screens.All.Select(s => s.Bounds).Aggregate((a, b) => a.Union(b));
        probe.Close();
        var pixels = new byte[all.Width * all.Height * 4];
        for (var y = 0; y < all.Height; y++)
        {
            for (var x = 0; x < all.Width; x++)
            {
                var i = ((y * all.Width) + x) * 4;
                pixels[i] = (byte)(all.X + x);
                pixels[i + 1] = (byte)(all.Y + y);
                pixels[i + 2] = 0x80;
                pixels[i + 3] = 255;
            }
        }

        return new ScreenGrab(all, pixels);
    }

    private static (byte B, byte G, byte R) Colour(ScreenGrab grab, int x, int y)
    {
        var i = (((y - grab.Bounds.Y) * grab.Bounds.Width) + (x - grab.Bounds.X)) * 4;
        return (grab.Bgra[i], grab.Bgra[i + 1], grab.Bgra[i + 2]);
    }

    private static (byte B, byte G, byte R) PixelOf(Bitmap bitmap, int x, int y)
    {
        var pixel = Copy(bitmap, new PixelRect(x, y, 1, 1));

        // A decoded PNG may come back as RGBA rather than BGRA.
        return bitmap.Format == PixelFormats.Rgba8888 ? (pixel[2], pixel[1], pixel[0]) : (pixel[0], pixel[1], pixel[2]);
    }

    /// <summary>The pixels at least half covered, with their colour un-premultiplied.</summary>
    private static List<(int X, int Y, Avalonia.Media.Color Colour)> Opaque(RenderTargetBitmap icon)
    {
        var size = icon.PixelSize;
        var pixels = Copy(icon, new PixelRect(size));

        var found = new List<(int, int, Avalonia.Media.Color)>();
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var i = ((y * size.Width) + x) * 4;
                var a = pixels[i + 3];
                if (a >= 128)
                {
                    found.Add((x, y, Avalonia.Media.Color.FromArgb(a, (byte)(pixels[i + 2] * 255 / a), (byte)(pixels[i + 1] * 255 / a), (byte)(pixels[i] * 255 / a))));
                }
            }
        }

        return found;
    }

    /// <summary>The pixels of <paramref name="area"/> as BGRA rows.</summary>
    private static byte[] Copy(Bitmap bitmap, PixelRect area)
    {
        var bytes = new byte[area.Width * area.Height * 4];
        var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes.Length);
        try
        {
            bitmap.CopyPixels(area, buffer, bytes.Length, area.Width * 4);
            System.Runtime.InteropServices.Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
        }
    }

    private sealed class FakeGrabber(ScreenGrab? grab) : IScreenGrabber
    {
        public ScreenGrab? Grab() => grab;
    }
}
