using System.Globalization;

namespace Mindweave.Application.Quotes;

/// <summary>The keys held with a shortcut's key.</summary>
[Flags]
public enum ShortcutModifiers
{
    None = 0,
    Control = 1,
    Option = 2,
    Shift = 4,
    Command = 8,
}

/// <summary>
/// A global shortcut: one key and the modifiers held with it. <see cref="Key"/> is a letter A–Z, a digit 0–9, F1–F12 or
/// Space. Stored as text ("Control+Option+Q").
/// </summary>
public readonly record struct Shortcut(ShortcutModifiers Modifiers, string Key)
{
    /// <summary>The shortcut until the user picks another (owner's decision pending; ⌃⌥Q, "Q for quote").</summary>
    public static Shortcut Default { get; } = new(ShortcutModifiers.Control | ShortcutModifiers.Option, "Q");

    private static readonly string[] Named = ["Space", .. Enumerable.Range(1, 12).Select(i => "F" + i.ToString(CultureInfo.InvariantCulture))];

    /// <summary>Whether <paramref name="key"/> is a key a shortcut can use.</summary>
    public static bool IsKey(string? key) =>
        key is { Length: 1 } single ? single[0] is >= 'A' and <= 'Z' or >= '0' and <= '9' : key is not null && Named.Contains(key, StringComparer.Ordinal);

    /// <summary>
    /// Whether the shortcut can be global: a known key, with Control, Option or Command (Shift alone would take a letter from
    /// every text field), except for F1–F12, which may stand alone.
    /// </summary>
    public bool IsValid =>
        IsKey(Key) && ((Modifiers & (ShortcutModifiers.Control | ShortcutModifiers.Option | ShortcutModifiers.Command)) != 0 || Key.StartsWith('F') && Key.Length > 1);

    public override string ToString() =>
        string.Join('+', Names(Modifiers).Append(Key));

    private static IEnumerable<string> Names(ShortcutModifiers modifiers) =>
        Enum.GetValues<ShortcutModifiers>().Where(m => m != ShortcutModifiers.None && modifiers.HasFlag(m)).Select(m => m.ToString());

    /// <summary>The shortcut written by <see cref="ToString"/>; null when the text is not one.</summary>
    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ShortcutModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!Enum.TryParse<ShortcutModifiers>(part, ignoreCase: false, out var modifier) || modifier == ShortcutModifiers.None || !Enum.IsDefined(modifier))
            {
                return null;
            }

            modifiers |= modifier;
        }

        var shortcut = new Shortcut(modifiers, parts[^1]);
        return shortcut.IsValid ? shortcut : null;
    }
}

/// <summary>Whether a shortcut could be registered.</summary>
public enum ShortcutRegistration
{
    Registered,

    /// <summary>Another application holds it; Settings ask for another (requirements §10.11.1).</summary>
    Taken,

    /// <summary>This platform has no global shortcut here.</summary>
    NotAvailable,
}

/// <summary>A shortcut that works in any application while Mindweave runs (architecture §18.1). One at a time.</summary>
public interface IGlobalShortcut : IDisposable
{
    bool IsAvailable { get; }

    /// <summary>Registers <paramref name="shortcut"/> in place of the one registered before, if any.</summary>
    ShortcutRegistration Register(Shortcut shortcut);

    void Unregister();

    /// <summary>Raised on the UI thread each time the shortcut is pressed.</summary>
    event EventHandler? Pressed;
}
