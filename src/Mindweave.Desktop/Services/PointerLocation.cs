using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Mindweave.Desktop.Services;

/// <summary>
/// Where the pointer is on the screen when the shortcut is pressed in another application, which Avalonia does not report.
/// On macOS AppKit gives it in points from the bottom left of the main screen; Avalonia places windows in pixels from the top
/// left, so the point is turned over and scaled by the screen it is on. On Windows <c>GetCursorPos</c> gives physical pixels
/// from the top left of the main screen, which is what Avalonia uses, since it makes the process aware of each monitor's
/// scale. Elsewhere it is unknown (null).
/// </summary>
internal static partial class PointerLocation
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    public static PixelPoint? Current(Screens screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        if (OperatingSystem.IsWindows())
        {
            return GetCursorPos(out var cursor) ? new PixelPoint(cursor.X, cursor.Y) : null;
        }

        if (!OperatingSystem.IsMacOS() || screens.Primary is not { } primary)
        {
            return null;
        }

        var point = objc_msgSend_point(objc_getClass("NSEvent"), sel_registerName("mouseLocation"));
        return FromAppKit(point.X, point.Y, primary, screens.All);
    }

    /// <summary>
    /// A point in AppKit's screen coordinates (points, y up from the bottom of <paramref name="primary"/>) in Avalonia's (pixels,
    /// y down from its top), scaled by the screen it falls on.
    /// </summary>
    internal static PixelPoint FromAppKit(double x, double y, Screen primary, IReadOnlyList<Screen> all)
    {
        var top = primary.Bounds.Height / primary.Scaling - y;
        var screen = all.FirstOrDefault(s => Contains(s, x, top)) ?? primary;
        return new PixelPoint((int)Math.Round(x * screen.Scaling), (int)Math.Round(top * screen.Scaling));

        static bool Contains(Screen s, double x, double y)
        {
            var left = s.Bounds.X / s.Scaling;
            var upper = s.Bounds.Y / s.Scaling;
            return x >= left && x < left + s.Bounds.Width / s.Scaling && y >= upper && y < upper + s.Bounds.Height / s.Scaling;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NSPoint(double X, double Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Win32Point(int X, int Y);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Win32Point point);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial NSPoint objc_msgSend_point(nint receiver, nint selector);
}
