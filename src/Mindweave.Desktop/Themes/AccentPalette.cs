using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Mindweave.Application.Preferences;

namespace Mindweave.Desktop.Themes;

/// <summary>
/// Both themes get complete sets of brushes. Stored custom colours and system colours use the same
/// lightness and gamut limits. The diagram, reading ink, source marker and warning colours stay independent.
/// </summary>
internal static class AccentPalette
{
    internal static void Apply(Avalonia.Application app, AccentChoice choice, Color? system, TimeSpan duration = default)
    {
        var fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var colours = Create(choice, theme, system);
            var resources = (ResourceDictionary)app.Resources.ThemeDictionaries[theme];
            // Reuse each brush while dragging. Controls already reference these brushes and update
            // their paint without re-resolving unrelated resources across the window.
            foreach (var (key, value) in colours)
            {
                if (resources.TryGetValue(key, out var existing) && existing is SolidColorBrush brush)
                {
                    // Only interpolate between opaque theme colours. Dragging, restoring or cancelling
                    // drops a pending transition immediately, even when it was heading for this same value.
                    if (duration == TimeSpan.Zero)
                    {
                        if (brush.Transitions is not null)
                        {
                            brush.Transitions = null;
                        }
                    }
                    else if (brush.Color != value)
                    {
                        brush.Transitions ??= new Transitions
                        {
                            new ColorTransition { Property = SolidColorBrush.ColorProperty, Duration = duration, Easing = new CubicEaseOut() },
                        };
                    }

                    brush.Color = value;
                }
                else
                {
                    resources[key] = new SolidColorBrush(value);
                }
            }

            if (fluent is not null && fluent.Palettes.TryGetValue(theme, out var palette))
            {
                palette.Accent = colours["LinkText"];
            }
        }
    }

    internal static void FinishTransitions(Avalonia.Application app)
    {
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var resources = (ResourceDictionary)app.Resources.ThemeDictionaries[theme];
            foreach (var key in Create(AccentChoice.Default, theme, null).Keys)
            {
                if (resources.TryGetValue(key, out var value) && value is SolidColorBrush { Transitions: not null } brush)
                {
                    brush.Transitions = null;
                }
            }
        }
    }

    internal static IReadOnlyDictionary<string, Color> Create(AccentChoice choice, ThemeVariant theme, Color? system)
    {
        var dark = theme == ThemeVariant.Dark;
        Color? seed = choice.Colour switch
        {
            AccentColour.Custom when choice.CustomRgb is >= 0 and <= 0xFFFFFF => Rgb(choice.CustomRgb.Value),
            AccentColour.System when system is { A: > 0 } => system,
            _ => null,
        };
        var tint = seed is { } colour ? new AccentTint(colour) : (AccentTint?)null;

        Color Preset(int blue, int graphite, int pine, int wine) => Rgb(choice.Colour switch
        {
            AccentColour.Graphite => graphite,
            AccentColour.Pine => pine,
            AccentColour.Wine => wine,
            _ => blue,
        });

        Color Shade(int blue, int graphite, int pine, int wine, double lightness, double chroma) =>
            tint?.Shade(lightness, chroma) ?? Preset(blue, graphite, pine, wine);

        var button = tint?.Button(dark);
        var onAccent = dark ? Shade(0x14263D, 0x212125, 0x1C2A22, 0x361A26, 0.225, 0.036) : Colors.White;

        // Each row lists the four presets, then the OKLCH lightness and chroma limit for other colours.
        return new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["AccentBrush"] = button?.Normal ?? (dark ? Preset(0xC2D9FA, 0xE2E1E1, 0xDCE6DE, 0xEFC9D3) : Preset(0x213F67, 0x2B2B2D, 0x25332D, 0x6A3046)),
            ["AccentHoverBrush"] = button?.Hover ?? (dark ? Preset(0xABC8ED, 0xD0D0D2, 0xC6D6C9, 0xDEB3C1) : Preset(0x355681, 0x404043, 0x374A40, 0x82445A)),
            ["AccentPressedBrush"] = button?.Pressed ?? (dark ? Preset(0x90B5DE, 0xBEBEC4, 0xACC4B3, 0xD597AC) : Preset(0x152D4D, 0x17171A, 0x17241D, 0x502337)),
            ["OnAccentText"] = onAccent,
            ["CheckBoxCheckGlyphForegroundChecked"] = onAccent,
            ["CheckBoxCheckGlyphForegroundCheckedPointerOver"] = onAccent,
            ["CheckBoxCheckGlyphForegroundCheckedPressed"] = onAccent,
            ["CheckBoxCheckGlyphForegroundIndeterminate"] = onAccent,
            ["CheckBoxCheckGlyphForegroundIndeterminatePointerOver"] = onAccent,
            ["CheckBoxCheckGlyphForegroundIndeterminatePressed"] = onAccent,
            ["LinkText"] = dark ? Shade(0xA4CAFB, 0xD3D4DB, 0xB6D5C6, 0xF0AFBF, 0.836, 0.105) : Shade(0x244F89, 0x44474D, 0x315D52, 0x7F3650, 0.423, 0.13),
            ["ReadingSelection"] = dark ? Shade(0x324F77, 0x53565D, 0x3C5B4D, 0x6B364B, 0.415, 0.102) : Shade(0xBED6F5, 0xCED0D4, 0xBED6C8, 0xF1C9D5, 0.85, 0.095),
            ["ReadingSelectionText"] = dark ? Shade(0xF5F9FF, 0xFCFCFF, 0xF1F5EF, 0xFFF4F6, 0.973, 0.012) : Shade(0x13243D, 0x1C1D20, 0x1B2820, 0x381523, 0.235, 0.037),
            ["SelectedRow"] = dark ? Shade(0x2E3C50, 0x3A3A3D, 0x373B36, 0x4B333D, 0.351, 0.04) : Shade(0xDDE5F0, 0xE4E3E2, 0xE3E4DE, 0xEEE0E4, 0.915, 0.029),
            ["BranchMark"] = dark ? Shade(0x89B2EB, 0xB5B6BC, 0x9CB8A7, 0xD899AC, 0.748, 0.115) : Shade(0x466DA2, 0x656871, 0x557564, 0x91576F, 0.51, 0.115),
            ["BranchMarkHover"] = dark ? Shade(0xC4DDFE, 0xE9E9ED, 0xD0E5D6, 0xF5C4D2, 0.897, 0.081) : Shade(0x173D6E, 0x303239, 0x233C30, 0x60283E, 0.325, 0.106),
            ["FocusRing"] = dark ? Shade(0x93BDF2, 0xC4C6CF, 0xB1D4BE, 0xE9B2BF, 0.795, 0.114) : Shade(0x345F97, 0x575B62, 0x416453, 0x884862, 0.471, 0.13),
            ["TextControlBorderBrushFocused"] = dark ? Shade(0x93BDF2, 0xC4C6CF, 0xABC8B6, 0xE9B2BF, 0.795, 0.114) : Shade(0x345F97, 0x555A61, 0x476553, 0x884862, 0.471, 0.13),
            ["BadgeAccentBackground"] = dark ? Shade(0x293B54, 0x393B41, 0x303E35, 0x4D303A, 0.35, 0.063) : Shade(0xE0EAF6, 0xE7E7EA, 0xE4ECE5, 0xF2E4E9, 0.93, 0.036),
            ["BadgeAccentText"] = dark ? Shade(0xB5D6FF, 0xD5D6DD, 0xBFDAC7, 0xF7C3D1, 0.862, 0.093) : Shade(0x284F7B, 0x40434A, 0x355B48, 0x76344F, 0.408, 0.115),
            ["CheckedRow"] = dark ? Shade(0x2C3E54, 0x383A3E, 0x303F39, 0x50313D, 0.367, 0.061) : Shade(0xD9E5F5, 0xDEDFE3, 0xDCE8DE, 0xEFD9E2, 0.9, 0.045),
            ["CheckedRowHover"] = dark ? Shade(0x354C66, 0x45464C, 0x3A4941, 0x613948, 0.428, 0.063) : Shade(0xCBDDF3, 0xD5D6DD, 0xD2E0D7, 0xEBCFDA, 0.862, 0.054),
            ["AccentBlueSample"] = Rgb(dark ? 0xC2D9FA : 0x213F67),
            ["AccentGraphiteSample"] = Rgb(dark ? 0xE2E1E1 : 0x2B2B2D),
            ["AccentPineSample"] = Rgb(dark ? 0xDCE6DE : 0x25332D),
            ["AccentWineSample"] = Rgb(dark ? 0xEFC9D3 : 0x6A3046),
        };
    }

    internal static Color Rgb(int value) => Color.FromUInt32(0xFF000000u | (uint)value);
}
