using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Text that has to be read reaches WCAG AA, 4.5:1, in both themes (low finding a11y-i18n-5, raised 2026-12-07): the
/// placeholder in every text box as it is drawn, with the template's opacity, on the box at rest, under the pointer and
/// with the focus, the suggested question, primary actions and secondary reading text.
/// </summary>
public class TextContrastTests
{
    private static readonly string[] Boxes = ["TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused"];

    private static readonly string[] Placeholders =
        ["TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused"];

    private static readonly (string Text, string[] On)[] Pairs =
    [
        ("SuggestionGhostText", Boxes),
        ("ReadingSelectionText", ["ReadingSelection"]),
        ("OnAccentText", ["AccentBrush", "AccentHoverBrush", "AccentPressedBrush"]),
        ("TimestampText", ["WindowBackground", "QuestionBubbleBackground"]),
        ("MutedText", ["WindowBackground", "SidebarBackground", "PanelBackground", "CardBackground"]),
        ("LinkText", ["WindowBackground", "PanelBackground", "NoticeInfoBackground"]),
        ("SummaryNetworkCaption", ["SummaryNetworkBackground"]),
        ("SummaryNetworkLabelRead", ["SummaryNetworkBackground"]),
    ];

    [AvaloniaFact]
    public void A_text_boxs_placeholder_as_drawn_reaches_four_and_a_half_to_one()
    {
        var short_ = new List<string>();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var box = new TextBox { PlaceholderText = "查找设置", Width = 200 };
            var window = new Window { Content = box, RequestedThemeVariant = theme };
            window.Show();
            window.UpdateLayout();
            var placeholder = box.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "PART_Placeholder");
            Assert.True(placeholder.IsEffectivelyVisible);
            var opacity = placeholder.GetSelfAndVisualAncestors().TakeWhile(v => !ReferenceEquals(v, box)).Aggregate(1.0, (o, v) => o * v.Opacity);
            foreach (var colour in Placeholders)
            {
                foreach (var background in Boxes)
                {
                    var under = ThemeColour(background, theme);
                    var ratio = Colours.Contrast(Over(ThemeColour(colour, theme), opacity, under), under);
                    if (ratio < 4.5)
                    {
                        short_.Add($"{theme}: {colour} at opacity {opacity:0.##} on {background} is {ratio:0.00}:1");
                    }
                }
            }

            window.Close();
        }

        Assert.True(short_.Count == 0, string.Join("\n", short_));
    }

    [AvaloniaFact]
    public void Suggestions_actions_and_reading_text_reach_four_and_a_half_to_one()
    {
        var short_ = new List<string>();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            foreach (var (text, on) in Pairs)
            {
                foreach (var background in on)
                {
                    var ratio = Colours.Contrast(ThemeColour(text, theme), ThemeColour(background, theme));
                    if (ratio < 4.5)
                    {
                        short_.Add($"{theme}: {text} on {background} is {ratio:0.00}:1");
                    }
                }
            }
        }

        Assert.True(short_.Count == 0, string.Join("\n", short_));
    }

    private static Color Over(Color colour, double opacity, Color under)
    {
        static byte Mix(byte top, byte bottom, double alpha) => (byte)Math.Round((top * alpha) + (bottom * (1 - alpha)));
        return Color.FromRgb(Mix(colour.R, under.R, opacity), Mix(colour.G, under.G, opacity), Mix(colour.B, under.B, opacity));
    }
}
