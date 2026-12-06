using Avalonia.Input;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Views;

/// <summary>
/// The zoom keys (requirements §10.12 item 3): ⌘ on macOS, Ctrl elsewhere, with + (also =, and the keypad's +), −
/// (also the keypad's −) and 0. Shift is allowed, since + is Shift and = on many keyboards.
/// </summary>
internal static class ZoomKeys
{
    private static KeyModifiers Command => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>The change <paramref name="key"/> with <paramref name="modifiers"/> asks for, or null when it is no zoom key.</summary>
    public static Action<Zoom>? Match(Key key, KeyModifiers modifiers)
    {
        if ((modifiers & ~KeyModifiers.Shift) != Command)
        {
            return null;
        }

        return key switch
        {
            Key.OemPlus or Key.Add => zoom => zoom.ZoomIn(),
            Key.OemMinus or Key.Subtract => zoom => zoom.ZoomOut(),
            Key.D0 or Key.NumPad0 => zoom => zoom.Reset(),
            _ => null,
        };
    }
}
