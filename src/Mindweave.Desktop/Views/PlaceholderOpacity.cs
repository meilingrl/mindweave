using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Mindweave.Desktop.Views;

/// <summary>
/// A text box's placeholder draws its colour as it is (low finding a11y-i18n-5, 2026-12-07). Fluent's template draws it
/// at half opacity, and at half opacity no colour reaches 4.5:1 on the box; the colour itself stays quieter than typed
/// text (TextControlPlaceholderForeground in Themes/Colors.axaml). The template sets the opacity itself, which a style
/// cannot override, so it is set on the part when the template is applied.
/// </summary>
internal static class PlaceholderOpacity
{
    private static int _registered;

    /// <summary>Once per process, however many applications are created (tests create several).</summary>
    public static void EnsureRegistered()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 0)
        {
            TemplatedControl.TemplateAppliedEvent.AddClassHandler<TextBox>(OnTemplateApplied);
        }
    }

    private static void OnTemplateApplied(TextBox box, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<TextBlock>("PART_Placeholder") is { } placeholder)
        {
            placeholder.Opacity = 1;
        }
    }
}
