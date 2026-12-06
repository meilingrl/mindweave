using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Markdig.Syntax;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// One Mermaid block in an answer (requirements §10.4.7, docs/design/charts.md §6): the drawn chart with “复制” (Copy),
/// “存为图片” (Save as image) and “显示文字” (Show text), or, when it cannot be drawn, its text as a code block with one
/// quiet line saying why. The text is shown in LiveMarkdown's own code block, so it reads and selects as any code does.
/// </summary>
internal sealed class ChartView : Border
{
    private static readonly TimeSpan CopiedTime = TimeSpan.FromSeconds(1.5);

    private readonly ChartCanvas _canvas = new() { Name = "ChartCanvas", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroll;
    private readonly Control _code;
    private readonly TextBlock _note = new() { Name = "ChartNote", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly StackPanel _tools;
    private readonly Button _copy;
    private readonly Button _save;
    private readonly Button _toggle;
    private readonly PathIcon _copyIcon = new() { Width = 13, Height = 13 };
    private readonly TextBlock _toggleText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _copied;
    private string _source = string.Empty;
    private Chart? _chart;
    private ChartError? _error;
    private bool _failed;
    private bool _showText;
    private (double Size, FontFamily? Family)? _laidOutWith;

    /// <param name="code">The control that shows the block's text: LiveMarkdown's own code block, filled by its node.</param>
    public ChartView(Control code)
    {
        _code = code;
        Classes.Add("chart");
        _note.Classes.Add("caption");
        _scroll = new ScrollViewer
        {
            Name = "ChartScroll",
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _canvas,
        };

        _copy = Tool("ChartCopy", _copyIcon, UiText.ChartCopy, "IconCopy");
        _copy.Click += async (_, _) => await CopyAsync();
        _save = Tool("ChartSave", new PathIcon { Width = 13, Height = 13 }, UiText.ChartSaveImage, "IconDownload");
        _save.Click += async (_, _) => await SaveAsync();
        _toggle = new Button { Name = "ChartToggle", Classes = { "quiet", "small", "chart-tool" }, Content = _toggleText };
        _toggle.Click += (_, _) => ShowText(!_showText);
        _tools = new StackPanel
        {
            Name = "ChartTools",
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 2,
            Children = { _copy, _save, _toggle },
        };

        _copied = new DispatcherTimer { Interval = CopiedTime };
        _copied.Tick += (_, _) => ShowCopied(false);

        var panel = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_tools, Dock.Top);
        DockPanel.SetDock(_note, Dock.Top);
        panel.Children.Add(_tools);
        panel.Children.Add(_note);
        panel.Children.Add(new Panel { Children = { _scroll, _code } });
        Child = panel;
        ShowCopied(false);
        Refresh();
    }

    /// <summary>The Mermaid text this view shows.</summary>
    public string Source => _source;

    /// <summary>True when the text could not be drawn and is shown as text with the note.</summary>
    public bool IsFallback => _error is not null || _failed;

    /// <summary>True while the chart is drawn (not its text).</summary>
    public bool ShowsChart => !IsFallback && !_showText;

    internal ChartCanvas Canvas => _canvas;

    /// <summary>True for a moment after a copy, while the check is shown.</summary>
    internal bool ShowsCopied { get; private set; }

    /// <summary>Shows <paramref name="block"/>'s text, drawn when it can be.</summary>
    public void Show(FencedCodeBlock block)
    {
        var source = Lines(block);
        if (source == _source && (_chart is not null || _error is not null))
        {
            return;
        }

        _source = source;
        (_chart, _error) = MermaidReader.Read(source);
        _failed = false;
        _laidOutWith = null;
        _canvas.Scene = null;
        Refresh();
        LayOut();
    }

    /// <summary>Switches between the drawing and its text (“显示文字” / “显示图表”).</summary>
    public void ShowText(bool show)
    {
        _showText = show;
        Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayOut();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _copied.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.FontSizeProperty || change.Property == TextElement.FontFamilyProperty)
        {
            LayOut();
        }
    }

    /// <summary>Lays the chart out for the current font, once it is in a window (text is measured there).</summary>
    private void LayOut()
    {
        if (_chart is null || _failed || VisualRoot is null)
        {
            return;
        }

        var font = (_canvas.BaseSize, TextElement.GetFontFamily(_canvas));
        if (_laidOutWith == font && _canvas.Scene is not null)
        {
            return;
        }

        _laidOutWith = font;
        _canvas.ForgetText();
        try
        {
            _canvas.Scene = ChartLayout.Lay(_chart, _canvas.MeasureText);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A chart the layout cannot handle is shown as its text, as one it cannot read is (requirements §10.4.7 rule 3).
            DesktopLog.LogDrawingFailure(ex);
            _failed = true;
            _canvas.Scene = null;
        }

        Refresh();
    }

    private void Refresh()
    {
        var fallback = IsFallback;
        _note.IsVisible = fallback;
        _note.Text = fallback ? UiText.ChartNotDrawn(_error?.Problem, _error?.Line ?? 0, _error?.Detail) : null;
        _scroll.IsVisible = !fallback && !_showText;
        _code.IsVisible = fallback || _showText;
        _tools.IsVisible = !fallback;
        _toggleText.Text = _showText ? UiText.ChartShowChart : UiText.ChartShowText;
        Avalonia.Automation.AutomationProperties.SetName(_toggle, _toggleText.Text);
        _copy.IsEnabled = _save.IsEnabled = _chart is not null && !_failed;
    }

    private async Task CopyAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        using var bitmap = _canvas.ToBitmap();
        var item = new DataTransferItem();
        item.SetText(_source);
        if (bitmap is not null)
        {
            item.SetBitmap(bitmap);
        }

        var data = new DataTransfer();
        data.Add(item);
        try
        {
            await clipboard.SetDataAsync(data);
            await clipboard.FlushAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or TimeoutException)
        {
            // Another program can hold the system clipboard for a moment; nothing was copied, so no check.
            DesktopLog.Swallowed(ex);
            return;
        }

        ShowCopied(true);
        _copied.Stop();
        _copied.Start();
    }

    private async Task SaveAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(_chart?.Title) ? UiText.ChartFileName : _chart.Title.Trim();
        var kind = new FileKind(UiText.PngFileType, ["png"], "image/png", "public.png");
        var destination = await FilePanels.SaveAsync(window, UiText.ChartSaveImage, SafeName(name) + ".png", kind);
        if (destination is null)
        {
            return;
        }

        using var bitmap = _canvas.ToBitmap();
        if (bitmap is null)
        {
            return;
        }

        try
        {
            await using var stream = destination.LocalPath is { } path
                ? File.Create(path)
                : await destination.OpenWrite!(CancellationToken.None);
            bitmap.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DesktopLog.Swallowed(ex);
            _note.Text = UiText.ChartSaveFailed;
            _note.IsVisible = true;
        }
    }

    private void ShowCopied(bool copied)
    {
        ShowsCopied = copied;
        _copyIcon.Bind(PathIcon.DataProperty, this.GetResourceObservable(copied ? "IconCheck" : "IconCopy"));
        if (copied)
        {
            _copyIcon.Bind(PathIcon.ForegroundProperty, this.GetResourceObservable("AccentBrush"));
        }
        else
        {
            _copyIcon.ClearValue(PathIcon.ForegroundProperty);
        }

        ToolTip.SetTip(_copy, copied ? UiText.Copied : UiText.ChartCopy);
    }

    private Button Tool(string name, PathIcon icon, string label, string iconKey)
    {
        icon.Bind(PathIcon.DataProperty, this.GetResourceObservable(iconKey));
        var button = new Button
        {
            Name = name,
            Classes = { "quiet", "small", "chart-tool" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children = { icon, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        Avalonia.Automation.AutomationProperties.SetName(button, label);
        return button;
    }

    private static string Lines(FencedCodeBlock block)
    {
        var lines = block.Lines;
        return string.Join('\n', Enumerable.Range(0, lines.Count).Select(i => lines.Lines[i].Slice.ToString()));
    }

    private static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return clean.Length == 0 ? UiText.ChartFileName : clean.Length > 80 ? clean[..80].Trim() : clean;
    }
}
