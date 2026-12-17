using System.Globalization;

namespace Mindweave.Application.Preferences;

public enum AccentColour
{
    Blue,
    Graphite,
    Pine,
    Wine,
    System,
    Custom,
}

/// <summary>
/// An app-wide accent and the last custom RGB value. A single preference keeps them together when
/// switching between the system, a preset and a hand-picked colour. Alpha belongs to the UI.
/// </summary>
public readonly record struct AccentChoice(AccentColour Colour, int? CustomRgb = null)
{
    public static AccentChoice Default => new(AccentColour.Blue);

    public static AccentChoice Parse(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return Default;
        }

        if (stored[0] == '#' && stored.Length == 7 && TryHex(stored, out var custom))
        {
            return new(AccentColour.Custom, custom);
        }

        var split = stored.IndexOf(':', StringComparison.Ordinal);
        var name = split < 0 ? stored : stored[..split];
        var colour = name switch
        {
            "blue" => AccentColour.Blue,
            "graphite" => AccentColour.Graphite,
            "pine" => AccentColour.Pine,
            "wine" => AccentColour.Wine,
            "system" => AccentColour.System,
            _ => (AccentColour?)null,
        };
        if (colour is null)
        {
            return Default;
        }

        if (split < 0)
        {
            return new(colour.Value);
        }

        return stored.Length == split + 8 && stored[split + 1] == '#' && TryHex(stored[(split + 1)..], out var rgb)
            ? new(colour.Value, rgb)
            : Default;
    }

    public string Format()
    {
        var hex = CustomRgb is >= 0 and <= 0xFFFFFF ? $"#{CustomRgb:X6}" : null;
        if (Colour == AccentColour.Custom && hex is not null)
        {
            return hex;
        }

        var name = Colour switch
        {
            AccentColour.Graphite => "graphite",
            AccentColour.Pine => "pine",
            AccentColour.Wine => "wine",
            AccentColour.System => "system",
            _ => "blue",
        };
        return hex is null ? name : $"{name}:{hex}";
    }

    /// <summary>For pasting a web colour, including the short form. Refuse alpha and incomplete input.</summary>
    public static bool TryHex(string? input, out int rgb)
    {
        rgb = 0;
        var digits = input.AsSpan().Trim();
        if (digits.StartsWith("#", StringComparison.Ordinal))
        {
            digits = digits[1..];
        }

        if (digits.Length is not (3 or 6) || digits.Contains('\0') ||
            !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb))
        {
            return false;
        }

        if (digits.Length == 3)
        {
            rgb = (((rgb & 0xF00) << 8) | ((rgb & 0xF0) << 4) | (rgb & 0xF)) * 17;
        }

        return true;
    }
}
