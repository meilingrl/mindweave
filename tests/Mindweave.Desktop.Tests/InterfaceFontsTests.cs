using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Chinese is drawn in one Simplified-Chinese face across the window (low finding cross-platform-9): the font manager
/// tries the pinned list before the system's own fallback, and answers name the same list.
/// </summary>
public class InterfaceFontsTests
{
    [Fact]
    public void The_font_manager_is_given_the_chinese_faces_to_try_first()
    {
        var fallbacks = InterfaceFonts.Options().FontFallbacks;
        Assert.NotNull(fallbacks);
        Assert.Equal(InterfaceFonts.Chinese, fallbacks.Select(f => f.FontFamily.Name));
    }

    /// <summary>
    /// A Han character in the interface font, under a Japanese culture where a system fallback would pick a Japanese
    /// face, comes from the first face of the list this machine has (PingFang SC on macOS, Microsoft YaHei UI on Windows).
    /// </summary>
    [AvaloniaFact]
    public void A_chinese_character_the_interface_font_lacks_comes_from_the_first_installed_chinese_face()
    {
        var fonts = FontManager.Current;
        var installed = fonts.SystemFonts.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var first = InterfaceFonts.Chinese.FirstOrDefault(installed.Contains);
        Assert.SkipWhen(first is null, "None of the Chinese faces is installed here.");
        Assert.True(fonts.TryMatchCharacter('骨', FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, new FontFamily("fonts:Inter#Inter"), CultureInfo.GetCultureInfo("ja-JP"), out var typeface));
        Assert.Equal(first, typeface.FontFamily.Name, StringComparer.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public void Answers_name_the_same_chinese_faces_first()
    {
        Assert.True(Avalonia.Application.Current!.TryGetResource("AnswerFontFamily", null, out var value));
        var names = Assert.IsType<FontFamily>(value).FamilyNames.ToList();
        Assert.Equal(InterfaceFonts.Chinese, names.Take(InterfaceFonts.Chinese.Count));
        Assert.Equal(["$Default"], names.Skip(InterfaceFonts.Chinese.Count));
    }
}
