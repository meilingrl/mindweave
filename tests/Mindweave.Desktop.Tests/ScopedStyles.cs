using Avalonia;
using Avalonia.Markup.Xaml.Styling;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The area styles that only the views using them include (Styles/Scoped, docs/reviews/perf-wide-20261213). A test that
/// builds a bare control with one of their classes brings them along, as those views do.
/// </summary>
public static class ScopedStyles
{
    public static T With<T>(this T target, params string[] areas)
        where T : StyledElement
    {
        foreach (var area in areas)
        {
            target.Styles.Add(new StyleInclude(new Uri("avares://Mindweave/")) { Source = new Uri($"avares://Mindweave/Styles/Scoped/{area}.axaml") });
        }

        return target;
    }
}
