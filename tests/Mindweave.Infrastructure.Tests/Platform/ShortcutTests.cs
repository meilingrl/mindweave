using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Platform;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>The global shortcut as it is stored and registered (requirements §10.11.1), and where a quote from outside came from.</summary>
public sealed class ShortcutTests
{
    [Fact]
    public void The_default_is_control_option_q_and_survives_being_stored()
    {
        Assert.True(Shortcut.Default.IsValid);
        Assert.Equal("Control+Option+Q", Shortcut.Default.ToString());
        Assert.Equal(Shortcut.Default, Shortcut.Parse(Shortcut.Default.ToString()));
        Assert.Equal(new Shortcut(ShortcutModifiers.Command | ShortcutModifiers.Shift, "Space"), Shortcut.Parse("Shift+Command+Space"));
        Assert.Equal(new Shortcut(ShortcutModifiers.None, "F5"), Shortcut.Parse("F5"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Q")]
    [InlineData("Shift+Q")]
    [InlineData("Control+Ä")]
    [InlineData("Control+Tab")]
    [InlineData("Hyper+Q")]
    [InlineData("Control+None+Q")]
    [InlineData("control+option+q")]
    public void A_shortcut_a_text_field_would_need_or_an_unknown_key_is_refused(string text) => Assert.Null(Shortcut.Parse(text));

    [Fact]
    public void Every_key_a_shortcut_may_use_has_a_key_code_on_macos()
    {
        var keys = Enumerable.Range('A', 26).Select(c => ((char)c).ToString())
            .Concat(Enumerable.Range('0', 10).Select(c => ((char)c).ToString()))
            .Concat(Enumerable.Range(1, 12).Select(i => $"F{i}"))
            .Append("Space")
            .ToList();
        Assert.All(keys, key => Assert.True(Shortcut.IsKey(key), key));
        Assert.All(keys, key => Assert.NotNull(MacGlobalShortcut.KeyCode(key)));
        Assert.Equal(keys.Count, keys.Select(k => MacGlobalShortcut.KeyCode(k)).Distinct().Count());
    }

    [Fact]
    public void Where_a_quote_came_from_is_kept_on_one_line_and_cut_and_needs_an_application()
    {
        Assert.Equal(new QuoteSource("Safari", "Gauge – Wikipedia"), QuoteSource.Of("  Safari ", "Gauge\n– Wikipedia\t"));
        Assert.Equal(new QuoteSource("Preview", null), QuoteSource.Of("Preview", "  "));
        Assert.Null(QuoteSource.Of(" ", "A window"));
        var long_ = QuoteSource.Of("Notes", new string('x', 500))!;
        Assert.Equal(QuoteSource.MaxLength + 1, long_.Window!.Length);
        Assert.EndsWith("…", long_.Window, StringComparison.Ordinal);
    }
}
