using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Mindweave.Desktop.Views.Pages.Settings;

/// <summary>One hue strip or one saturation/value plane in the custom accent flyout.</summary>
public sealed class ColourSurface : Control
{
    private const double Inset = 6;
    private readonly LinearGradientBrush _rainbow = new() { EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
    private readonly LinearGradientBrush _shade = new()
    {
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) },
    };

    private HsvColor _colour;
    private IPointer? _drag;

    public ColourSurface()
    {
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        for (var step = 0; step <= 6; step++)
        {
            _rainbow.GradientStops.Add(new GradientStop(HsvColor.FromHsv(step * 60, 1, 1).ToRgb(), step / 6d));
        }
    }

    public bool HueOnly { get; set; }

    public HsvColor Colour
    {
        get => _colour;
        set
        {
            _colour = value;
            InvalidateVisual();
        }
    }

    public event EventHandler<HsvColor>? Changed;

    private Rect Field => new(Inset, Inset, Math.Max(1, Bounds.Width - 2 * Inset), Math.Max(1, Bounds.Height - 2 * Inset));

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);
        // Include the inset around the field so the ends of the hue strip are easy to grab.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var rect = Field;
        var area = new RoundedRect(rect, HueOnly ? rect.Height / 2 : 6);
        Point point;
        if (HueOnly)
        {
            context.DrawRectangle(_rainbow, null, area);
            point = new Point(rect.X + (rect.Width * Colour.H / 360), rect.Center.Y);
        }
        else
        {
            var tint = new LinearGradientBrush
            {
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Colors.White, 0),
                    new GradientStop(HsvColor.FromHsv(Colour.H, 1, 1).ToRgb(), 1),
                },
            };
            context.DrawRectangle(tint, null, area);
            context.DrawRectangle(_shade, null, area);
            point = new Point(rect.X + (rect.Width * Colour.S), rect.Y + (rect.Height * (1 - Colour.V)));
        }

        // Both rims remain visible across the whole colour range.
        var swatch = HueOnly ? HsvColor.FromHsv(Colour.H, 1, 1) : Colour;
        context.DrawEllipse(new SolidColorBrush(swatch.ToRgb()), new Pen(Brushes.Black, 1), point, 6, 6);
        context.DrawEllipse(null, new Pen(Brushes.White, 2), point, 4.5, 4.5);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Focus();
            _drag = e.Pointer;
            e.Pointer.Capture(this);
            Pick(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_drag == e.Pointer)
        {
            Pick(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        if (_drag == e.Pointer)
        {
            Pick(e.GetPosition(this));
            e.Pointer.Capture(null);
            _drag = null;
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = null;
    }

    private void Pick(Point pointer)
    {
        var rect = Field;
        var x = Math.Clamp((pointer.X - rect.Left) / rect.Width, 0, 1);
        var y = Math.Clamp((pointer.Y - rect.Top) / rect.Height, 0, 1);
        Change(HueOnly ? x * 359.999 : Colour.H, HueOnly ? Colour.S : x, HueOnly ? Colour.V : 1 - y);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        var dx = e.Key switch { Key.Right => step, Key.Left => -step, _ => 0 };
        var dy = e.Key switch { Key.Up => step, Key.Down => -step, _ => 0 };
        if (dx == 0 && dy == 0)
        {
            return;
        }

        e.Handled = true;
        if (HueOnly)
        {
            Change((Colour.H + dx + dy + 360) % 360, Colour.S, Colour.V);
        }
        else
        {
            Change(Colour.H, Math.Clamp(Colour.S + (dx / 100d), 0, 1), Math.Clamp(Colour.V + (dy / 100d), 0, 1));
        }
    }

    private void Change(double hue, double saturation, double value)
    {
        Colour = HsvColor.FromHsv(hue, saturation, value);
        Changed?.Invoke(this, Colour);
    }
}
