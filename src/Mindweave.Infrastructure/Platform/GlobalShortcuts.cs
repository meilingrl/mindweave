using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;

namespace Mindweave.Infrastructure.Platform;

/// <summary>The global shortcut of the platform Mindweave runs on (requirements §10.11.1: macOS first; Windows on trial).</summary>
public static class GlobalShortcuts
{
    /// <param name="logger">Where a press that failed in Mindweave is written, since it cannot go back to the system.</param>
    public static IGlobalShortcut ForPlatform(ILogger logger) =>
        OperatingSystem.IsMacOS() ? new MacGlobalShortcut(logger)
        : OperatingSystem.IsWindows() ? WindowsGlobalShortcut.Create(logger)
        : new NoGlobalShortcut();

    private sealed class NoGlobalShortcut : IGlobalShortcut
    {
        public bool IsAvailable => false;

        public event EventHandler? Pressed
        {
            add { }
            remove { }
        }

        public ShortcutRegistration Register(Shortcut shortcut) => ShortcutRegistration.NotAvailable;

        public void Unregister()
        {
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// A system-wide shortcut through Carbon's hot keys, which AppKit applications still use for this: it needs no permission, and
/// the system says when another application already holds the combination. The press arrives through the application's event
/// loop, on the main thread, which is Avalonia's UI thread on macOS. Must be used on that thread.
/// </summary>
internal sealed unsafe partial class MacGlobalShortcut(ILogger logger) : IGlobalShortcut
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    /// <summary>'Mwqt': marks Mindweave's own hot key among the events.</summary>
    private const uint Signature = 0x4D77_7174;
    private const uint KeyboardClass = 0x6B65_7962; // 'keyb'
    private const uint HotKeyPressed = 5;
    private const int HotKeyExists = -9878;

    private static MacGlobalShortcut? _current;
    private readonly ILogger _logger = logger;
    private nint _handler;
    private nint _hotKey;

    public bool IsAvailable => true;

    public event EventHandler? Pressed;

    public ShortcutRegistration Register(Shortcut shortcut)
    {
        if (!shortcut.IsValid || KeyCode(shortcut.Key) is not { } code)
        {
            return ShortcutRegistration.NotAvailable;
        }

        Unregister();
        InstallHandler();
        var id = new HotKeyId(Signature, 1);
        var status = RegisterEventHotKey(code, CarbonModifiers(shortcut.Modifiers), id, GetApplicationEventTarget(), 0, out var hotKey);
        if (status != 0)
        {
            return status == HotKeyExists ? ShortcutRegistration.Taken : ShortcutRegistration.NotAvailable;
        }

        _hotKey = hotKey;
        return ShortcutRegistration.Registered;
    }

    public void Unregister()
    {
        if (_hotKey != 0)
        {
            _ = UnregisterEventHotKey(_hotKey);
            _hotKey = 0;
        }
    }

    public void Dispose()
    {
        Unregister();
        if (_handler != 0)
        {
            _ = RemoveEventHandler(_handler);
            _handler = 0;
        }

        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }
    }

    private void InstallHandler()
    {
        if (_handler != 0)
        {
            return;
        }

        _current = this;
        var spec = new EventTypeSpec(KeyboardClass, HotKeyPressed);
        _ = InstallEventHandler(GetApplicationEventTarget(), (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, int>)&OnHotKey, 1, &spec, 0, out _handler);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnHotKey(nint call, nint @event, nint userData)
    {
        var current = _current;
        try
        {
            current?.Pressed?.Invoke(current, EventArgs.Empty);
        }
#pragma warning disable CA1031 // An exception must not cross into Carbon's event loop: it is logged, and the next press works.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            if (current is not null)
            {
                LogPressFailed(current._logger, failure);
            }
        }

        return 0;
    }

    private static uint CarbonModifiers(ShortcutModifiers modifiers) =>
        (modifiers.HasFlag(ShortcutModifiers.Command) ? 0x0100u : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Shift) ? 0x0200u : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Option) ? 0x0800u : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Control) ? 0x1000u : 0);

    /// <summary>The virtual key code of a key on the ANSI layout (<c>kVK_…</c>): the key's place, whatever letter it shows.</summary>
    internal static uint? KeyCode(string key) => key switch
    {
        "A" => 0x00,
        "S" => 0x01,
        "D" => 0x02,
        "F" => 0x03,
        "H" => 0x04,
        "G" => 0x05,
        "Z" => 0x06,
        "X" => 0x07,
        "C" => 0x08,
        "V" => 0x09,
        "B" => 0x0B,
        "Q" => 0x0C,
        "W" => 0x0D,
        "E" => 0x0E,
        "R" => 0x0F,
        "Y" => 0x10,
        "T" => 0x11,
        "1" => 0x12,
        "2" => 0x13,
        "3" => 0x14,
        "4" => 0x15,
        "6" => 0x16,
        "5" => 0x17,
        "9" => 0x19,
        "7" => 0x1A,
        "8" => 0x1C,
        "0" => 0x1D,
        "O" => 0x1F,
        "U" => 0x20,
        "I" => 0x22,
        "P" => 0x23,
        "L" => 0x25,
        "J" => 0x26,
        "K" => 0x28,
        "N" => 0x2D,
        "M" => 0x2E,
        "Space" => 0x31,
        "F1" => 0x7A,
        "F2" => 0x78,
        "F3" => 0x63,
        "F4" => 0x76,
        "F5" => 0x60,
        "F6" => 0x61,
        "F7" => 0x62,
        "F8" => 0x64,
        "F9" => 0x65,
        "F10" => 0x6D,
        "F11" => 0x67,
        "F12" => 0x6F,
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling a press of the global shortcut failed")]
    private static partial void LogPressFailed(ILogger logger, Exception failure);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct HotKeyId(uint Signature, uint Id);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct EventTypeSpec(uint EventClass, uint EventKind);

    [LibraryImport(Carbon)]
    private static partial nint GetApplicationEventTarget();

    [LibraryImport(Carbon)]
    private static partial int InstallEventHandler(nint target, nint handler, nuint count, EventTypeSpec* types, nint userData, out nint handlerRef);

    [LibraryImport(Carbon)]
    private static partial int RemoveEventHandler(nint handlerRef);

    [LibraryImport(Carbon)]
    private static partial int RegisterEventHotKey(uint keyCode, uint modifiers, HotKeyId id, nint target, uint options, out nint hotKey);

    [LibraryImport(Carbon)]
    private static partial int UnregisterEventHotKey(nint hotKey);
}
