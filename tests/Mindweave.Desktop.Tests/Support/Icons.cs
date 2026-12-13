using System.Text.RegularExpressions;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>The icons the app defines.</summary>
internal static partial class Icons
{
    /// <summary>The icon keys Themes/Icons.axaml defines.</summary>
    public static HashSet<string> Keys() =>
        IconKey().Matches(File.ReadAllText(Path.Combine(Repository.Root(), "src", "Mindweave.Desktop", "Themes", "Icons.axaml")))
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"<StreamGeometry x:Key=""(Icon\w+)"">")]
    private static partial Regex IconKey();
}
