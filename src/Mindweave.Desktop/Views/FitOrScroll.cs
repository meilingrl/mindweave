using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Mindweave.Desktop.Views;

/// <summary>
/// A page's rows inside its <see cref="ScrollViewer"/>, docked as in a <see cref="DockPanel"/> (<see cref="DockPanel.DockProperty"/>
/// Top or Bottom, the last child filling the rest), laid out in the viewer's height so the filling part keeps its own
/// scrolling. The fill keeps its <see cref="Layoutable.MinHeight"/>: when it would get less, a row with a
/// <see cref="LeastProperty"/> gives up its height down to that, and when that is not enough the page grows past the
/// viewer, which scrolls it as a whole. A desired height is capped at the height offered, so the least heights are
/// declared rather than measured.
/// </summary>
public sealed class FitOrScroll : Panel
{
    /// <summary>The least height a row can be given (it scrolls the rest); unset, a row keeps the height it asks for.</summary>
    public static readonly AttachedProperty<double> LeastProperty =
        AvaloniaProperty.RegisterAttached<FitOrScroll, Control, double>("Least", double.NaN);

    private ScrollViewer? _viewer;
    private double[] _heights = [];

    static FitOrScroll() => AffectsParentMeasure<FitOrScroll>(LeastProperty);

    public static double GetLeast(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.GetValue(LeastProperty);
    }

    public static void SetLeast(Control control, double value)
    {
        ArgumentNullException.ThrowIfNull(control);
        control.SetValue(LeastProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewer = this.FindAncestorOfType<ScrollViewer>();
        if (_viewer is not null)
        {
            _viewer.PropertyChanged += OnViewerChanged;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_viewer is not null)
        {
            _viewer.PropertyChanged -= OnViewerChanged;
            _viewer = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void OnViewerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.ViewportProperty)
        {
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The viewer offers an endless height; the room is its viewport (none before its first arrange).
        var room = double.IsInfinity(availableSize.Height) ? _viewer?.Viewport.Height ?? 0 : availableSize.Height;
        var count = Children.Count;
        if (count == 0)
        {
            return new Size(0, room);
        }

        // Each row at the height it asks for, then the fill's least: what does not fit comes off the rows that can give.
        _heights = new double[count - 1];
        var width = 0.0;
        for (var i = 0; i < count - 1; i++)
        {
            Children[i].Measure(availableSize.WithHeight(double.PositiveInfinity));
            _heights[i] = Children[i].DesiredSize.Height;
            width = Math.Max(width, Children[i].DesiredSize.Width);
        }

        var fill = Children[count - 1];
        var over = _heights.Sum() + (fill.IsVisible ? fill.MinHeight : 0) - room;
        for (var i = 0; i < count - 1 && over > 0; i++)
        {
            if (GetLeast(Children[i]) is var least && !double.IsNaN(least) && _heights[i] > least)
            {
                var given = Math.Min(over, _heights[i] - least);
                _heights[i] -= given;
                over -= given;
                Children[i].Measure(availableSize.WithHeight(_heights[i]));
            }
        }

        var page = room + Math.Max(0, over);
        fill.Measure(availableSize.WithHeight(Math.Max(0, page - _heights.Sum())));
        return new Size(Math.Max(width, fill.DesiredSize.Width), page);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Children.Count;
        if (count == 0 || _heights.Length != count - 1)
        {
            return finalSize;
        }

        var (top, bottom) = (0.0, finalSize.Height);
        for (var i = 0; i < count - 1; i++)
        {
            if (DockPanel.GetDock(Children[i]) == Dock.Bottom)
            {
                bottom -= _heights[i];
                Children[i].Arrange(new Rect(0, bottom, finalSize.Width, _heights[i]));
            }
            else
            {
                Children[i].Arrange(new Rect(0, top, finalSize.Width, _heights[i]));
                top += _heights[i];
            }
        }

        Children[count - 1].Arrange(new Rect(0, top, finalSize.Width, Math.Max(0, bottom - top)));
        return finalSize;
    }
}
