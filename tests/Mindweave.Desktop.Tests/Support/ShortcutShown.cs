namespace Mindweave.Desktop.Tests;

/// <summary>
/// A shortcut as the tests write it, macOS's way (⌃⌥Q), shown as the platform the tests run on shows it: on Windows with
/// names and plus signs (Ctrl+Alt+Q), as UiText writes it there.
/// </summary>
internal static class ShortcutShown
{
    public static string Keys(string mac) =>
        !OperatingSystem.IsWindows() ? mac
        : mac.Replace("⌃", "Ctrl+", StringComparison.Ordinal)
            .Replace("⌥", "Alt+", StringComparison.Ordinal)
            .Replace("⇧", "Shift+", StringComparison.Ordinal)
            .Replace("⌘", "Win+", StringComparison.Ordinal);
}
