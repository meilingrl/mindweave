using System.Text;
using System.Text.RegularExpressions;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// A global style whose selector ends, after a space, on a part without a name is tried on every control of that part's
/// type in the window, walks up through each one's ancestors, and watches the classes of every ancestor its first part
/// matches; a container inside a Viewbox never stops watching, so whatever held one stayed in memory (share-0.6.13-5). A
/// long answer holds thousands of text blocks, borders, panels and buttons (perf-100k-20261212). A selector in the global
/// styles ends on a name, or reaches its last part through "&gt;" only, unless that part's type is one an answer never
/// holds.
/// </summary>
public partial class StyleSelectorTests
{
    // Types no answer holds: a selector may still reach them through a space.
    private static readonly HashSet<string> NotInAnswers = new(StringComparer.Ordinal)
    {
        "CheckBox", "ComboBox", "ComboBoxItem", "Ellipse", "Image", "ListBox", "ListBoxItem", "MenuItem", "PathIcon",
        "SelectableTextBlock", "Separator", "TextBox", "UniformGrid", "WrapPanel",
    };

    [Fact]
    public void No_global_style_walks_up_from_the_controls_an_answer_holds()
    {
        var styles = Path.Combine(Repository.Root(), "src", "Mindweave.Desktop", "Styles");
        var wide = new List<string>();
        foreach (var file in Directory.EnumerateFiles(styles, "*.axaml").Order(StringComparer.Ordinal))
        {
            foreach (Match selector in SelectorAttribute().Matches(File.ReadAllText(file)))
            {
                foreach (var alternative in TopLevel(selector.Groups[1].Value, ','))
                {
                    if (Walks(alternative))
                    {
                        wide.Add($"{Path.GetFileName(file)}: {alternative}");
                    }
                }
            }
        }

        Assert.True(wide.Count == 0, "End these selectors on a name, or reach the last part through \">\" only:\n" + string.Join('\n', wide));
    }

    [Theory]
    [InlineData("Border.notice TextBlock", true)]
    [InlineData("Border.chart :is(Button).chart-tool", true)]
    [InlineData("Border.chart md|CodeBlock", true)]
    [InlineData("Border.notice TextBlock:not(Button TextBlock)", true)]
    [InlineData("Border.notice > :is(Panel) > TextBlock", false)]
    [InlineData("StackPanel.message StackPanel#AnswerActions", false)]
    [InlineData("Button.attach PathIcon", false)]
    [InlineData("Button.quiet:pointerover /template/ ContentPresenter#PART_ContentPresenter", false)]
    [InlineData("TextBlock.dialog-title", false)]
    public void A_selector_walks_up_when_it_ends_after_a_space_on_a_part_without_a_name(string selector, bool walks) =>
        Assert.Equal(walks, Walks(selector));

    private static bool Walks(string alternative)
    {
        if (alternative.Contains("/template/", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = TopLevel(alternative.Replace(">", " > ", StringComparison.Ordinal), ' ').Where(p => p.Length > 0).ToList();
        if (parts.Count < 2 || parts[^2] == ">")
        {
            return false;
        }

        var last = parts[^1];
        var type = LeadingType().Match(last).Value;
        return !TopLevel(last, '#').Skip(1).Any() && !NotInAnswers.Contains(type);
    }

    // Splits on a separator outside parentheses (":not(Button TextBlock)" and ":is(Panel)" stay whole).
    private static List<string> TopLevel(string text, char separator)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var depth = 0;
        foreach (var c in text)
        {
            depth += c switch { '(' => 1, ')' => -1, _ => 0 };
            if (c == separator && depth == 0)
            {
                parts.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        parts.Add(current.ToString().Trim());
        return parts;
    }

    [GeneratedRegex("Selector=\"([^\"]*)\"")]
    private static partial Regex SelectorAttribute();

    [GeneratedRegex(@"^[A-Za-z|]*")]
    private static partial Regex LeadingType();
}
