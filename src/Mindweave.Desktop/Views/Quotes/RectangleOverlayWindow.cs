using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Mindweave.Desktop.Views.Quotes;

/// <summary>
/// One screen's part of the rectangle on Windows (requirements §10.11.1): the picture of that screen taken a moment before,
/// dimmed, over the whole screen and above every window. A drag lights up the rectangle; letting go chooses it. Esc or a right
/// click leaves without one. A rectangle stays on the screen it began on (two screens at once are out of scope).
/// </summary>
internal sealed class RectangleOverlayWindow : Window
{
    private readonly PixelRect _screen;
    private readonly RectangleOverlayLayer _layer = new() { Name = "RectangleOverlayLayer" };
    private Point? _start;
    private bool _finished;

    /// <param name="picture">The screen as it was, in its own pixels.</param>
    /// <param name="screen">The screen's bounds in physical pixels.</param>
    public RectangleOverlayWindow(Bitmap picture, PixelRect screen)
    {
        _screen = screen;
        Title = UiText.RectangleOverlayName;
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = screen.Position;

        // Small at first, so all of it lies on its screen: full screen goes to the screen holding most of the window, and a
        // default-sized window at the corner of a small screen beside a large one would mostly lie on the large one.
        Width = 100;
        Height = 100;
        Background = Brushes.Black;
        Cursor = new Cursor(StandardCursorType.Cross);
        Content = new Panel
        {
            Children =
            {
                new Image { Source = picture, Stretch = Stretch.Fill },
                _layer,
            },
        };
    }

    /// <summary>Raised once: the rectangle chosen, in physical pixels of the whole desktop, or null when the user left.</summary>
    public event EventHandler<PixelRect?>? Finished;

    /// <summary>The screen this window covers, in physical pixels.</summary>
    public PixelRect Screen => _screen;

    /// <summary>The rectangle being dragged, in this window's own units; for tests.</summary>
    internal Rect? Selection => _layer.Selection;

    /// <summary>Covers the screen the window was placed on.</summary>
    public void ShowOverScreen()
    {
        Show();
        WindowState = WindowState.FullScreen;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed)
        {
            Finish(null);
            return;
        }

        if (point.Properties.IsLeftButtonPressed)
        {
            _start = point.Position;
            _layer.Selection = new Rect(point.Position, point.Position);
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_start is { } start)
        {
            _layer.Selection = new Rect(start, e.GetPosition(this)).Normalize();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_start is not { } start)
        {
            return;
        }

        _start = null;
        e.Pointer.Capture(null);
        var chosen = RectangleSelection.Of(this.PointToScreen(start), this.PointToScreen(e.GetPosition(this)), _screen);
        if (chosen is null)
        {
            // A click, not a drag: the user is still choosing.
            _layer.Selection = null;
            return;
        }

        Finish(chosen);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Finish(null);
        }
    }

    private void Finish(PixelRect? chosen)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Finished?.Invoke(this, chosen);
    }
}

/// <summary>The dimming over the picture, with the rectangle being dragged left clear, and a hint before a drag starts.</summary>
internal sealed class RectangleOverlayLayer : Control
{
    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0));
    private static readonly IPen Edge = new Pen(Brushes.White, 1);
    private static readonly IBrush HintBackground = new SolidColorBrush(Color.FromArgb(0xCC, 0x20, 0x20, 0x20));
    private Rect? _selection;

    public Rect? Selection
    {
        get => _selection;
        set
        {
            _selection = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var all = new Rect(Bounds.Size);
        if (_selection is { } chosen)
        {
            context.DrawGeometry(Dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(chosen)));
            context.DrawRectangle(null, Edge, chosen);
            return;
        }

        context.FillRectangle(Dim, all);
        var hint = new FormattedText(UiText.RectangleOverlayHint, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 14, Brushes.White);
        var box = new Rect((all.Width - hint.Width) / 2 - 12, 24, hint.Width + 24, hint.Height + 12);
        context.DrawRectangle(HintBackground, null, box, 6, 6);
        context.DrawText(hint, new Point(box.X + 12, box.Y + 6));
    }
}

/// <summary>The rules of a dragged rectangle, in physical pixels.</summary>
internal static class RectangleSelection
{
    /// <summary>The smallest side of a rectangle; anything smaller is a click.</summary>
    public const int MinimumSide = 4;

    /// <summary>
    /// The rectangle between two corners of a drag, inside <paramref name="screen"/>; null when it is smaller than
    /// <see cref="MinimumSide"/> on either side.
    /// </summary>
    public static PixelRect? Of(PixelPoint a, PixelPoint b, PixelRect screen)
    {
        var left = Math.Clamp(Math.Min(a.X, b.X), screen.X, screen.Right);
        var right = Math.Clamp(Math.Max(a.X, b.X), screen.X, screen.Right);
        var top = Math.Clamp(Math.Min(a.Y, b.Y), screen.Y, screen.Bottom);
        var bottom = Math.Clamp(Math.Max(a.Y, b.Y), screen.Y, screen.Bottom);
        return right - left < MinimumSide || bottom - top < MinimumSide ? null : new PixelRect(left, top, right - left, bottom - top);
    }
}
