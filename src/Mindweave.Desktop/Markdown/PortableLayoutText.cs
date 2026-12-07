namespace Mindweave.Desktop.Markdown;

/// <summary>
/// A text block's displayed text in the form anchors and reading positions store it: every line break as "\n".
/// The renderer writes a line break (a code block's line end, a paragraph's soft break) as <see cref="Environment.NewLine"/>,
/// both in the text it lays out (Avalonia's <c>LineBreak</c>) and in <c>MarkdownTextBlock.LayoutText</c>, so on Windows
/// it takes two characters and on macOS one. What is stored syncs between the two, so an anchor captured on one must
/// restore on the other (CI on Windows, 2026-12-06): quotes, hashes and offsets are kept in this form, and offsets are
/// converted to the layout's own coordinates only to select, highlight or measure.
/// </summary>
internal sealed class PortableLayoutText
{
    private readonly string _newline;

    /// <summary>Where each of the layout's line breaks starts, in the layout's coordinates; empty when the two forms are the same.</summary>
    private readonly int[] _breaks;

    public PortableLayoutText(string layout)
        : this(layout, Environment.NewLine)
    {
    }

    /// <param name="layout">The displayed text as the control lays it out.</param>
    /// <param name="newline">How the renderer writes a line break on this platform (a parameter so tests can use the Windows form anywhere).</param>
    internal PortableLayoutText(string layout, string newline)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentException.ThrowIfNullOrEmpty(newline);
        Layout = layout;
        _newline = newline;
        if (newline == "\n" || !layout.Contains(newline, StringComparison.Ordinal))
        {
            Text = layout;
            _breaks = [];
            return;
        }

        var breaks = new List<int>();
        for (var at = layout.IndexOf(newline, StringComparison.Ordinal); at >= 0; at = layout.IndexOf(newline, at + newline.Length, StringComparison.Ordinal))
        {
            breaks.Add(at);
        }

        _breaks = [.. breaks];
        Text = layout.Replace(newline, "\n", StringComparison.Ordinal);
    }

    /// <summary>The text as the control lays it out.</summary>
    public string Layout { get; }

    /// <summary>The text with each line break as "\n", the same on every platform.</summary>
    public string Text { get; }

    /// <summary>The offset in <see cref="Text"/> of a layout offset; one inside a line break counts as its start.</summary>
    public int ToPortable(int layoutOffset)
    {
        var offset = layoutOffset;
        foreach (var at in _breaks)
        {
            if (at >= layoutOffset)
            {
                break;
            }

            var past = layoutOffset - at;
            offset -= past >= _newline.Length ? _newline.Length - 1 : past;
        }

        return offset;
    }

    /// <summary>The layout offset of an offset in <see cref="Text"/>.</summary>
    public int ToLayout(int portableOffset)
    {
        var offset = portableOffset;
        for (var i = 0; i < _breaks.Length; i++)
        {
            if (_breaks[i] - (i * (_newline.Length - 1)) >= portableOffset)
            {
                break;
            }

            offset += _newline.Length - 1;
        }

        return offset;
    }
}
