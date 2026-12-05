using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;

namespace Mindweave.Infrastructure.Platform;

/// <summary>
/// A system-wide shortcut through <c>RegisterHotKey</c> (requirements §10.11.1 on Windows): it needs no permission, and the
/// system says when another application already holds the combination. The press arrives as <c>WM_HOTKEY</c> at a
/// message-only window made on the UI thread, whose messages Avalonia's loop already pumps, so <see cref="Pressed"/> is raised
/// on that thread. Must be used on that thread.
/// </summary>
/// <remarks>
/// The default ⌃⌥Q is Ctrl+Alt+Q here. Windows treats Ctrl+Alt as AltGr, so on a layout where AltGr+Q types a character
/// (German, Polish) the shortcut takes that character away. US and Chinese layouts are not affected. Kept for the trial;
/// the owner decides (docs/ideas/ask-anywhere-windows-trial.md, decision 1).
/// </remarks>
internal sealed partial class WindowsGlobalShortcut(ILogger logger, Func<IHotKeyWindow> window) : IGlobalShortcut
{
    /// <summary>The one hot key Mindweave registers.</summary>
    internal const int Id = 1;

    internal const uint ModAlt = 0x1;
    internal const uint ModControl = 0x2;
    internal const uint ModShift = 0x4;
    internal const uint ModWin = 0x8;

    /// <summary>A key held down presses the shortcut once, not again with each repeat.</summary>
    internal const uint ModNoRepeat = 0x4000;

    internal const int ErrorHotKeyAlreadyRegistered = 1409;

    private IHotKeyWindow? _window;
    private bool _registered;

    /// <summary>The shortcut with its message-only window, made at the first registration.</summary>
    [SupportedOSPlatform("windows")]
    public static WindowsGlobalShortcut Create(ILogger logger) => new(logger, () => new WindowsHotKeyWindow());

    public bool IsAvailable => true;

    public event EventHandler? Pressed;

    public ShortcutRegistration Register(Shortcut shortcut)
    {
        if (!shortcut.IsValid || VirtualKey(shortcut.Key) is not { } key)
        {
            return ShortcutRegistration.NotAvailable;
        }

        Unregister();
        if (_window is null)
        {
            _window = window();
            _window.HotKey += OnHotKey;
        }

        var error = _window.Register(Id, Modifiers(shortcut.Modifiers) | ModNoRepeat, key);
        if (error != 0)
        {
            LogRefused(logger, shortcut, error);
            return error == ErrorHotKeyAlreadyRegistered ? ShortcutRegistration.Taken : ShortcutRegistration.NotAvailable;
        }

        _registered = true;
        return ShortcutRegistration.Registered;
    }

    public void Unregister()
    {
        if (_registered)
        {
            _window?.Unregister(Id);
            _registered = false;
        }
    }

    public void Dispose()
    {
        Unregister();
        if (_window is not null)
        {
            _window.HotKey -= OnHotKey;
            _window.Dispose();
            _window = null;
        }
    }

    private void OnHotKey(object? sender, int id)
    {
        if (id != Id || !_registered)
        {
            return;
        }

        try
        {
            Pressed?.Invoke(this, EventArgs.Empty);
        }
#pragma warning disable CA1031 // An exception must not cross into the window procedure: it is logged, and the next press works.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogPressFailed(logger, failure);
        }
    }

    /// <summary>The modifiers of <c>RegisterHotKey</c>: Option is Alt and Command is the Windows key.</summary>
    internal static uint Modifiers(ShortcutModifiers modifiers) =>
        (modifiers.HasFlag(ShortcutModifiers.Control) ? ModControl : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Option) ? ModAlt : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Shift) ? ModShift : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Command) ? ModWin : 0);

    /// <summary>The virtual-key code of a key a shortcut may use (<c>VK_…</c>).</summary>
    internal static uint? VirtualKey(string key) => key switch
    {
        { Length: 1 } when key[0] is >= 'A' and <= 'Z' => key[0],
        { Length: 1 } when key[0] is >= '0' and <= '9' => key[0],
        "Space" => 0x20,
        ['F', .. var number] when int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 12 => (uint)(0x70 + n - 1),
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Windows did not register the shortcut {Shortcut} (error {Error})")]
    private static partial void LogRefused(ILogger logger, Shortcut shortcut, int error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling a press of the global shortcut failed")]
    private static partial void LogPressFailed(ILogger logger, Exception failure);
}

/// <summary>Where Windows delivers a registered hot key: a window of Mindweave's on the UI thread.</summary>
internal interface IHotKeyWindow : IDisposable
{
    /// <summary>Registers hot key <paramref name="id"/>; 0 when it worked, else the system's error code.</summary>
    int Register(int id, uint modifiers, uint virtualKey);

    void Unregister(int id);

    /// <summary>Raised on the UI thread with the id of the hot key pressed.</summary>
    event EventHandler<int>? HotKey;
}

/// <summary>
/// A message-only window (parent <c>HWND_MESSAGE</c>): never shown, it only receives <c>WM_HOTKEY</c>. Its window procedure
/// is a static function the system calls on the thread that made the window.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsHotKeyWindow : IHotKeyWindow
{
    private const string User32 = "user32.dll";
    private const uint WmHotKey = 0x0312;
    private const uint WmClose = 0x0010;
    private const uint WmDestroy = 0x0002;
    private const uint SendAbortIfHung = 0x0002;
    private const nint HwndMessage = -3;
    private static readonly string ClassName = "Mindweave.HotKey." + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static readonly Dictionary<nint, WindowsHotKeyWindow> Windows = [];
    private static bool _classRegistered;
    private readonly uint _thread = GetCurrentThreadId();
    private nint _handle;

    public WindowsHotKeyWindow()
    {
        var instance = GetModuleHandleW(null);
        if (!_classRegistered)
        {
            fixed (char* name = ClassName)
            {
                var type = new WindowClass
                {
                    Size = (uint)sizeof(WindowClass),
                    Procedure = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&Procedure,
                    Instance = instance,
                    ClassName = (nint)name,
                };
                if (RegisterClassExW(&type) == 0)
                {
                    throw new InvalidOperationException($"Windows refused the hot key window's class (error {Marshal.GetLastPInvokeError()}).");
                }
            }

            _classRegistered = true;
        }

        _handle = CreateWindowExW(0, ClassName, string.Empty, 0, 0, 0, 0, 0, HwndMessage, 0, instance, 0);
        if (_handle == 0)
        {
            throw new InvalidOperationException($"Windows refused the hot key window (error {Marshal.GetLastPInvokeError()}).");
        }

        lock (Windows)
        {
            Windows[_handle] = this;
        }
    }

    public event EventHandler<int>? HotKey;

    public int Register(int id, uint modifiers, uint virtualKey) =>
        RegisterHotKey(_handle, id, modifiers, virtualKey) ? 0 : Marshal.GetLastPInvokeError();

    public void Unregister(int id) => _ = UnregisterHotKey(_handle, id);

    /// <remarks>
    /// Only the thread that made the window may destroy it, and destroying it is what frees its hot key. A restore or "erase
    /// all" disposes the old session from a pool thread while the UI thread waits without blocking, so the window is asked
    /// to close itself on its own thread, and the next session can then register the same shortcut.
    /// </remarks>
    public void Dispose()
    {
        if (_handle == 0)
        {
            return;
        }

        if (GetCurrentThreadId() == _thread)
        {
            _ = DestroyWindow(_handle);
        }
        else
        {
            _ = SendMessageTimeoutW(_handle, WmClose, 0, 0, SendAbortIfHung, 2000, out _);
        }

        lock (Windows)
        {
            _ = Windows.Remove(_handle);
        }

        _handle = 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Procedure(nint window, uint message, nint wParam, nint lParam)
    {
        WindowsHotKeyWindow? target = null;
        if (message is WmHotKey or WmDestroy)
        {
            lock (Windows)
            {
                if (message == WmDestroy)
                {
                    _ = Windows.Remove(window);
                }
                else
                {
                    _ = Windows.TryGetValue(window, out target);
                }
            }
        }

        if (target is not null)
        {
            // The shortcut's own handler catches what fails in it; nothing else here can throw.
            target.HotKey?.Invoke(target, (int)wParam);
            return 0;
        }

        return DefWindowProcW(window, message, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;
        public nint ClassName;
        public nint SmallIcon;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? name);

    [LibraryImport(User32, SetLastError = true)]
    private static partial ushort RegisterClassExW(WindowClass* type);

    [LibraryImport(User32, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport(User32)]
    private static partial nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport(User32)]
    private static partial nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
