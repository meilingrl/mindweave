using System.Runtime.InteropServices;

namespace Mindweave.Desktop.Services;

/// <summary>Read the desktop animation preference on the UI thread at startup and on returning to the app.</summary>
internal static partial class SystemMotion
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static bool IsEnabled()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return SystemParametersInfoW(SpiGetClientAreaAnimation, 0, out var animations, 0) && animations != 0;
            }

            if (OperatingSystem.IsMacOS())
            {
                var workspace = SendObject(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
                return workspace != 0 && SendBool(workspace, sel_registerName("accessibilityDisplayShouldReduceMotion")) == 0;
            }

            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            DesktopLog.Swallowed(ex);
            return false;
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint param, out int enabled, uint flags);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendObject(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial byte SendBool(nint receiver, nint selector);
}
