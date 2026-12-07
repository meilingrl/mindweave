using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Markdown;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Low finding dependencies-6: the render profile stored with every branch's source names the LiveMarkdown version it was
/// captured under, so a package upgrade has to be a deliberate choice of profile, and no profile a build ever stored is
/// dropped from the ones still tried.
/// </summary>
public class RenderProfileTests
{
    /// <summary>Every render profile a build has written into branch sources, oldest first.</summary>
    private static readonly string[] Shipped =
    [
        "livemarkdown-2.5.1/default-pipeline",
        "livemarkdown-2.5.1/math-1",
        "livemarkdown-2.5.1/math-2",
        "livemarkdown-2.5.1/math-3",
        "livemarkdown-2.5.1/cjk-emphasis-1",
    ];

    [Fact]
    public void The_profile_names_the_LiveMarkdown_version_the_build_loads()
    {
        var loaded = typeof(MarkdownRenderer).Assembly.GetName().Version!;

        Assert.Equal($"livemarkdown-{loaded.Major}.{loaded.Minor}.{loaded.Build}", SourceAnchors.RenderProfile.Split('/')[0]);
    }

    [Fact]
    public void Every_profile_a_build_wrote_is_still_tried()
    {
        Assert.Contains(SourceAnchors.RenderProfile, Shipped);
        Assert.All(Shipped, profile => Assert.Contains(profile, SourceAnchors.CompatibleProfiles));
    }
}
