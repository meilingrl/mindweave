using Avalonia;
using Avalonia.Media;

namespace Mindweave.Desktop;

/// <summary>
/// The faces the interface draws with (low finding cross-platform-9, 2026-12-07): Latin letters and digits in Inter, as
/// before, and Chinese in the first Simplified-Chinese face of <see cref="Chinese"/> that the system has, everywhere in
/// the window, not only in answers. Without the list, characters Inter lacks went to the system's own fallback, which on
/// Windows or Linux, in a display language other than Simplified Chinese, can pick a Japanese or Traditional-Chinese
/// face, so the sidebar and the answers beside it drew some characters differently.
/// </summary>
internal static class InterfaceFonts
{
    /// <summary>
    /// The Simplified-Chinese faces, in order: macOS, Windows, then Linux. Answers name the same list first in
    /// <c>AnswerFontFamily</c> (App.axaml), so their Chinese matches the rest of the window.
    /// </summary>
    public static readonly IReadOnlyList<string> Chinese =
        ["PingFang SC", "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC"];

    /// <summary>Inter, then the Chinese faces before the system's own fallback.</summary>
    public static AppBuilder WithInterfaceFonts(this AppBuilder builder) => builder.WithInterFont().With(Options());

    /// <summary>The font manager's options: the Chinese faces are tried before anything else for a character Inter lacks.</summary>
    internal static FontManagerOptions Options() => new()
    {
        FontFallbacks = [.. Chinese.Select(name => new FontFallback { FontFamily = new FontFamily(name) })],
    };
}
