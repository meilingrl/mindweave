using Avalonia.Input;
using Mindweave.Application.Quotes;

namespace Mindweave.Desktop.Views.Pages;

/// <summary>The keys pressed on 设置 › 引用's shortcut box, as a <see cref="Shortcut"/>.</summary>
internal static class ShortcutKeys
{
    /// <summary>The shortcut the keys give; null when the key cannot be part of one.</summary>
    public static Shortcut? Of(Key key, KeyModifiers modifiers)
    {
        var name = key switch
        {
            >= Key.A and <= Key.Z => key.ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.F1 and <= Key.F12 => key.ToString(),
            Key.Space => "Space",
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        var held = ShortcutModifiers.None;
        held |= modifiers.HasFlag(KeyModifiers.Control) ? ShortcutModifiers.Control : ShortcutModifiers.None;
        held |= modifiers.HasFlag(KeyModifiers.Alt) ? ShortcutModifiers.Option : ShortcutModifiers.None;
        held |= modifiers.HasFlag(KeyModifiers.Shift) ? ShortcutModifiers.Shift : ShortcutModifiers.None;
        held |= modifiers.HasFlag(KeyModifiers.Meta) ? ShortcutModifiers.Command : ShortcutModifiers.None;
        return new Shortcut(held, name);
    }

    /// <summary>A modifier on its own: the key of the shortcut is still to come.</summary>
    public static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
}
