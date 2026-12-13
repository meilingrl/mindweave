using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Mindweave.Application.Quotes;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// The rectangle on Windows (requirements §10.11.1): Mindweave's own overlay, since Windows has no command that lets the user
/// drag a rectangle and hands back its picture. Every screen is pictured first; then each screen shows its picture, dimmed,
/// in a window of its own, and a drag on one of them chooses the rectangle, which is cut from the picture. Screens with
/// different scales each keep their own pixels. No permission is needed.
/// </summary>
/// <remarks>
/// The other way, the Snipping Tool's <c>ms-screenclip:</c> link, puts its picture on the clipboard: Mindweave would have to
/// watch the clipboard, could not tell Esc from slowness, and would take a picture copied there by chance. The overlay is
/// the estimate's reliable way (docs/design/ask-anywhere-windows.md, decision 2); the owner decides.
/// </remarks>
internal sealed class OverlayScreenCapture(IScreenGrabber grabber) : IScreenCapture
{
    private List<RectangleOverlayWindow>? _open;

    [SupportedOSPlatform("windows")]
    public static OverlayScreenCapture ForWindows() => new(new WindowsScreenGrabber());

    public bool IsAvailable => true;

    public bool AsksPermission => false;

    public bool IsAllowed => true;

    public void AskToAllow()
    {
    }

    public void OpenSystemSettings()
    {
    }

    /// <summary>The overlay windows while the user chooses; for tests.</summary>
    internal IReadOnlyList<RectangleOverlayWindow> Open => _open ?? [];

    /// <summary>Must be called on the UI thread; returns once the user has chosen a rectangle or left.</summary>
    public async Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken)
    {
        if (_open is not null)
        {
            return ScreenCapture.Failed(CaptureFailure.Cancelled);
        }

        var grab = grabber.Grab();
        if (grab is null)
        {
            return ScreenCapture.Failed(CaptureFailure.Failed);
        }

        var chosen = new TaskCompletionSource<PixelRect?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = new List<RectangleOverlayWindow>();
        var pictures = new List<WriteableBitmap>();
        var probe = new Window();
        _open = windows;
        try
        {
            foreach (var screen in probe.Screens.All)
            {
                var part = screen.Bounds.Intersect(grab.Bounds);
                if (part.Width <= 0 || part.Height <= 0)
                {
                    continue;
                }

                var picture = Picture(grab.Crop(part), part.Size);
                pictures.Add(picture);
                var window = new RectangleOverlayWindow(picture, part);
                window.Finished += (_, rectangle) => chosen.TrySetResult(rectangle);
                windows.Add(window);
            }

            if (windows.Count == 0)
            {
                return ScreenCapture.Failed(CaptureFailure.Failed);
            }

            foreach (var window in windows)
            {
                window.ShowOverScreen();
            }

            // The keyboard goes to the screen the pointer is on, so Esc works at once.
            var pointer = PointerLocation.Current(probe.Screens);
            (windows.FirstOrDefault(w => pointer is { } p && w.Screen.Contains(p)) ?? windows[0]).Activate();

            await using var registration = cancellationToken.Register(() => chosen.TrySetResult(null));
            var rectangle = await chosen.Task;
            cancellationToken.ThrowIfCancellationRequested();
            return rectangle is { } area ? ScreenCapture.Of(Png(grab.Crop(area), area.Size)) : ScreenCapture.Failed(CaptureFailure.Cancelled);
        }
        finally
        {
            foreach (var window in windows)
            {
                window.Close();
            }

            foreach (var picture in pictures)
            {
                picture.Dispose();
            }

            probe.Close();

            _open = null;
        }
    }

    private static WriteableBitmap Picture(byte[] bgra, PixelSize size)
    {
        var bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var locked = bitmap.Lock();
        var row = size.Width * 4;
        for (var y = 0; y < size.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, y * row, locked.Address + y * locked.RowBytes, row);
        }

        return bitmap;
    }

    private static byte[] Png(byte[] bgra, PixelSize size)
    {
        using var bitmap = Picture(bgra, size);
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }
}
