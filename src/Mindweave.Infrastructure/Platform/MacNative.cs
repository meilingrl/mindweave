using System.Runtime.InteropServices;

namespace Mindweave.Infrastructure.Platform;

/// <summary>
/// The few Core Foundation, accessibility and Objective-C calls quoting from outside needs on macOS (architecture §18.1). Every
/// <c>Copy…</c> and <c>Create…</c> result is owned and released here; nothing leaves this class but managed values.
/// </summary>
internal static partial class MacNative
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>The value an attribute of another application's element holds, as a managed string; null when it has none.</summary>
    public static string? CopyString(nint element, string attribute)
    {
        var value = CopyAttribute(element, attribute);
        try
        {
            return StringOf(value);
        }
        finally
        {
            Release(value);
        }
    }

    /// <summary>An attribute's value, owned by the caller (release it); 0 when it has none or the call failed.</summary>
    public static nint CopyAttribute(nint element, string attribute) => CopyAttribute(element, attribute, out _);

    /// <summary>The attribute's value, or 0; <paramref name="error"/> is the accessibility error (0 when it worked).</summary>
    public static nint CopyAttribute(nint element, string attribute, out int error)
    {
        if (element == 0)
        {
            error = NoElement;
            return 0;
        }

        var name = CreateString(attribute);
        try
        {
            error = AXUIElementCopyAttributeValue(element, name, out var value);
            return error == 0 ? value : 0;
        }
        finally
        {
            Release(name);
        }
    }

    /// <summary>Not an accessibility error: there was no element to ask.</summary>
    public const int NoElement = 1;

    /// <summary>A parameterized attribute's value as a string (a web view's text for a range); null when there is none.</summary>
    public static string? CopyParameterizedString(nint element, string attribute, nint parameter) =>
        CopyParameterizedString(element, attribute, parameter, out _);

    public static string? CopyParameterizedString(nint element, string attribute, nint parameter, out int error)
    {
        if (element == 0 || parameter == 0)
        {
            error = NoElement;
            return null;
        }

        var name = CreateString(attribute);
        try
        {
            error = AXUIElementCopyParameterizedAttributeValue(element, name, parameter, out var value);
            if (error != 0)
            {
                return null;
            }

            try
            {
                return StringOf(value);
            }
            finally
            {
                Release(value);
            }
        }
        finally
        {
            Release(name);
        }
    }

    /// <summary>Sets a true attribute; failures are ignored (an application that does not know it keeps working as before).</summary>
    public static void SetTrue(nint element, string attribute)
    {
        var name = CreateString(attribute);
        try
        {
            _ = AXUIElementSetAttributeValue(element, name, BooleanTrue);
        }
        finally
        {
            Release(name);
        }
    }

    public static nint CreateApplicationElement(int pid, float timeoutSeconds)
    {
        var element = AXUIElementCreateApplication(pid);
        if (element != 0)
        {
            _ = AXUIElementSetMessagingTimeout(element, timeoutSeconds);
        }

        return element;
    }

    public static bool IsTrusted() => AXIsProcessTrusted();

    /// <summary>The element that answers for the whole system (its focused application), owned by the caller.</summary>
    public static nint CreateSystemWideElement() => AXUIElementCreateSystemWide();

    /// <summary>The process an element belongs to; 0 when it cannot be told.</summary>
    public static int ProcessOf(nint element) => element != 0 && AXUIElementGetPid(element, out var pid) == 0 ? pid : 0;

    /// <summary>Sets how long a call to the element's application may wait for its answer.</summary>
    public static void SetTimeout(nint element, float timeoutSeconds)
    {
        if (element != 0)
        {
            _ = AXUIElementSetMessagingTimeout(element, timeoutSeconds);
        }
    }

    /// <summary>Asks the system to add Mindweave to the accessibility list, with its own prompt that leads to System Settings.</summary>
    public static bool AskForTrust()
    {
        var key = CreateString("AXTrustedCheckOptionPrompt");
        var keys = new[] { key };
        var values = new[] { BooleanTrue };
        var options = CFDictionaryCreate(0, keys, values, 1, Export(CoreFoundation, "kCFTypeDictionaryKeyCallBacks"), Export(CoreFoundation, "kCFTypeDictionaryValueCallBacks"));
        try
        {
            return AXIsProcessTrustedWithOptions(options);
        }
        finally
        {
            Release(options);
            Release(key);
        }
    }

    public static void Release(nint value)
    {
        if (value != 0)
        {
            CFRelease(value);
        }
    }

    /// <summary>The application in front: its process, its name; 0 and null when there is none.</summary>
    public static (int Pid, string? Name) FrontApplication()
    {
        var workspace = Send(Class("NSWorkspace"), "sharedWorkspace");
        var app = Send(workspace, "frontmostApplication");
        return app == 0 ? (0, null) : ((int)Send(app, "processIdentifier"), NSStringOf(Send(app, "localizedName")));
    }

    /// <summary>Brings the application of <paramref name="pid"/> forward again; nothing when it has gone.</summary>
    public static void Activate(int pid)
    {
        var app = SendInt(Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
        if (app != 0)
        {
            // NSApplicationActivateAllWindows: as a click in its Dock icon would.
            _ = SendNUInt(app, "activateWithOptions:", 1);
        }
    }

    private static nint BooleanTrue => Marshal.ReadIntPtr(Export(CoreFoundation, "kCFBooleanTrue"));

    private static nint Export(string library, string name) => NativeLibrary.GetExport(NativeLibrary.Load(library), name);

    private static unsafe nint CreateString(string value)
    {
        fixed (char* chars = value)
        {
            return CFStringCreateWithCharacters(0, chars, value.Length);
        }
    }

    public static unsafe string? StringOf(nint value)
    {
        if (value == 0 || CFGetTypeID(value) != CFStringGetTypeID())
        {
            return null;
        }

        var length = CFStringGetLength(value);
        if (length == 0)
        {
            return string.Empty;
        }

        var text = new string('\0', (int)length);
        fixed (char* chars = text)
        {
            CFStringGetCharacters(value, new CFRange(0, length), chars);
        }

        return text;
    }

    /// <summary><c>SMAppServiceStatusNotRegistered</c>: the application is not a login item.</summary>
    internal const nint LoginItemNotRegistered = 0;

    /// <summary><c>SMAppServiceStatusEnabled</c>.</summary>
    internal const nint LoginItemEnabled = 1;

    /// <summary><c>SMAppServiceStatusRequiresApproval</c>: registered, waiting for the user in System Settings.</summary>
    internal const nint LoginItemRequiresApproval = 2;

    /// <summary>
    /// <c>SMAppServiceStatusNotFound</c>: what macOS answers for an application that was never registered, so it means off
    /// for the main application; registering it works.
    /// </summary>
    internal const nint LoginItemNotFound = 3;

    /// <summary>Not one of the system's answers: ServiceManagement is missing, or this is not an application bundle.</summary>
    internal const nint LoginItemNotAvailable = -1;

    private const string ServiceManagement = "/System/Library/Frameworks/ServiceManagement.framework/ServiceManagement";

    /// <summary>The status of the main application as a login item, or <see cref="LoginItemNotAvailable"/>.</summary>
    internal static nint LoginItemStatus() => MainAppService() is var service and not 0 ? Send(service, "status") : LoginItemNotAvailable;

    /// <summary>Registers or unregisters the main application as a login item; false when the system refused.</summary>
    internal static bool SetLoginItem(bool on)
    {
        var service = MainAppService();
        if (service == 0)
        {
            return false;
        }

        // The error is not asked for (nil): the status read afterwards says what holds.
        var done = SendNUInt(service, on ? "registerAndReturnError:" : "unregisterAndReturnError:", 0);
        return (done & 0xFF) != 0;
    }

    /// <summary>System Settings › General › Login Items.</summary>
    internal static void OpenLoginItemsSettings()
    {
        if (LoadServiceManagement() && Class("SMAppService") is var type and not 0)
        {
            _ = Send(type, "openSystemSettingsLoginItems");
        }
    }

    /// <summary><c>SMAppService.mainAppService</c> when this process runs from an application bundle; 0 otherwise.</summary>
    private static nint MainAppService()
    {
        var bundle = Send(Class("NSBundle"), "mainBundle");
        if (NSStringOf(Send(bundle, "bundleIdentifier")) is null
            || NSStringOf(Send(bundle, "bundlePath")) is not { } path
            || !path.EndsWith(".app", StringComparison.Ordinal)
            || !LoadServiceManagement())
        {
            return 0;
        }

        return Send(Class("SMAppService"), "mainAppService");
    }

    private static bool LoadServiceManagement() => NativeLibrary.TryLoad(ServiceManagement, out _);

    /// <summary>An NSString's text (toll-free bridged with CFString); not owned, so not released.</summary>
    private static string? NSStringOf(nint value) => StringOf(value);

    private static nint Class(string name) => objc_getClass(name);

    private static nint Send(nint receiver, string selector) => receiver == 0 ? 0 : objc_msgSend(receiver, sel_registerName(selector));

    private static nint SendInt(nint receiver, string selector, int argument) => objc_msgSend_int(receiver, sel_registerName(selector), argument);

    private static nint SendNUInt(nint receiver, string selector, nuint argument) => objc_msgSend_nuint(receiver, sel_registerName(selector), argument);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct CFRange(nint Location, nint Length);

    [LibraryImport(CoreFoundation)]
    private static unsafe partial nint CFStringCreateWithCharacters(nint allocator, char* chars, nint length);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFStringGetLength(nint value);

    [LibraryImport(CoreFoundation)]
    private static unsafe partial void CFStringGetCharacters(nint value, CFRange range, char* buffer);

    [LibraryImport(CoreFoundation)]
    private static partial nuint CFGetTypeID(nint value);

    [LibraryImport(CoreFoundation)]
    private static partial nuint CFStringGetTypeID();

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint value);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFDictionaryCreate(nint allocator, nint[] keys, nint[] values, nint count, nint keyCallbacks, nint valueCallbacks);

    [LibraryImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool AXIsProcessTrusted();

    [LibraryImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool AXIsProcessTrustedWithOptions(nint options);

    [LibraryImport(ApplicationServices)]
    private static partial nint AXUIElementCreateApplication(int pid);

    [LibraryImport(ApplicationServices)]
    private static partial nint AXUIElementCreateSystemWide();

    [LibraryImport(ApplicationServices)]
    private static partial int AXUIElementGetPid(nint element, out int pid);

    [LibraryImport(ApplicationServices)]
    private static partial int AXUIElementSetMessagingTimeout(nint element, float timeoutSeconds);

    [LibraryImport(ApplicationServices)]
    private static partial int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint value);

    [LibraryImport(ApplicationServices)]
    private static partial int AXUIElementCopyParameterizedAttributeValue(nint element, nint attribute, nint parameter, out nint value);

    [LibraryImport(ApplicationServices)]
    private static partial int AXUIElementSetAttributeValue(nint element, nint attribute, nint value);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjC)]
    private static partial nint objc_msgSend(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_int(nint receiver, nint selector, int argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_nuint(nint receiver, nint selector, nuint argument);
}
