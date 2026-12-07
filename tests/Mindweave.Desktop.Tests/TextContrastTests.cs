using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Text that has to be read reaches WCAG AA, 4.5:1, in both themes (low finding a11y-i18n-5, raised 2026-12-07): the
/// placeholder in every text box and the recommended question drawn in an empty input, on the box at rest, under the
/// pointer and with the focus; and the primary button's label while the pointer is over it or it is pressed.
/// </summary>
public class TextContrastTests
{
    private static readonly string[] Boxes = ["TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused"];

    private static readonly (string Text, string[] On)[] Pairs =
    [
        ("TextControlPlaceholderForeground", Boxes),
        ("TextControlPlaceholderForegroundPointerOver", Boxes),
        ("TextControlPlaceholderForegroundFocused", Boxes),
        ("SuggestionGhostText", Boxes),
        ("OnAccentText", ["AccentHoverBrush", "AccentPressedBrush"]),
    ];

    [AvaloniaFact]
    public void Placeholders_suggestions_and_the_primary_buttons_label_reach_four_and_a_half_to_one()
    {
        var short_ = new List<string>();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            foreach (var (text, on) in Pairs)
            {
                foreach (var background in on)
                {
                    var ratio = SourceHighlightThemeTests.Contrast(ThemeColour(text, theme), ThemeColour(background, theme));
                    if (ratio < 4.5)
                    {
                        short_.Add($"{theme}: {text} on {background} is {ratio:0.00}:1");
                    }
                }
            }
        }

        Assert.True(short_.Count == 0, string.Join("\n", short_));
    }
}
