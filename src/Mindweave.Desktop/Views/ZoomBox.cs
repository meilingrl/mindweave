using Avalonia.Controls;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.Views;

/// <summary>
/// The root of a window's content, laid out at the zoom in effect (requirements §10.12, architecture §3.6): everything
/// inside is scaled as a whole, and layout sees the window as its size divided by the zoom. Popups opened from inside
/// take the same scale (Styles/Controls.axaml sets <c>Popup.InheritsTransform</c>).
/// </summary>
public sealed class ZoomBox : LayoutTransformControl
{
    public ZoomBox() => Bind(LayoutTransformProperty, this.GetResourceObservable(Zoom.TransformKey));
}
