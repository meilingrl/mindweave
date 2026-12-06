using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Markdown;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The text a range of a block shows, in the form anchors store their quotes: each line break as "\n"
/// (<see cref="PortableLayoutText"/>). Restored segments and highlights give layout offsets, and a layout writes a line
/// break as <see cref="Environment.NewLine"/>, so comparing a stored quote with the layout's own substring holds on
/// macOS and fails on Windows for any range across a line break (CI 2026-12-06).
/// </summary>
internal static class ShownText
{
    /// <summary>Characters <paramref name="start"/> to <paramref name="start"/> + <paramref name="length"/> of the block's layout, as stored.</summary>
    public static string Of(MarkdownTextBlock block, int start, int length) => Of(block.LayoutText, Environment.NewLine, start, length);

    /// <summary>The same for a layout that writes each line break as <paramref name="newline"/> (tests lay out the Windows form anywhere).</summary>
    public static string Of(string layout, string newline, int start, int length)
    {
        var text = new PortableLayoutText(layout, newline);
        var from = text.ToPortable(start);
        return text.Text[from..text.ToPortable(start + length)];
    }
}
