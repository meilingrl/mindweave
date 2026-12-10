namespace Mindweave.Architecture.Tests;

/// <summary>
/// THIRD-PARTY-NOTICES.txt (written by scripts/third-party-notices.py) holds the licence text of everything the app ships:
/// a name or an address alone is not what the licences ask for, and an embedded font has a licence of its own.
/// </summary>
public class ThirdPartyNoticesTests
{
    private static string Notices() => File.ReadAllText(Path.Combine(LayeringTests.RepositoryRoot(), "THIRD-PARTY-NOTICES.txt"));

    private static string[] Sections() => Notices().Split("\n\n" + new string('=', 100) + "\n\n");

    [Fact]
    public void Every_package_has_its_licence_text()
    {
        var without = Sections()
            .Where(section => section.Contains("see the licence or URL above", StringComparison.Ordinal))
            .Select(section => section.Split('\n')[0])
            .ToList();
        Assert.True(without.Count == 0, "No licence text (add it to scripts/licences and to the script): " + string.Join(", ", without));
    }

    /// <summary>
    /// The sections are the packages the desktop app restores and the KaTeX it embeds, each at the version that ships
    /// (health check 2026-12-08, P6-4): a package added or raised, or katex.min.js replaced, without running the script would
    /// otherwise ship with no notice or an old one, and a package dropped would keep a notice for a library the app no longer
    /// ships. The other sections are the preamble and the standard licence texts. With no restore output there is nothing to
    /// compare, so the test fails rather than passing unseen.
    /// </summary>
    [Fact]
    public void The_sections_are_the_restored_packages_and_KaTeX_at_their_versions()
    {
        var root = LayeringTests.RepositoryRoot();
        var assets = Path.Combine(root, "src", "Mindweave.Desktop", "obj", "project.assets.json");
        Assert.True(File.Exists(assets), "No " + assets + " to compare the notices with (restore the solution first)");

        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(assets));
        var shipped = json.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Replace('/', ' '))
            .ToHashSet(StringComparer.Ordinal);
        var katex = System.Text.RegularExpressions.Regex.Match(
            File.ReadAllText(Path.Combine(root, "src", "Mindweave.Infrastructure", "Share", "katex", "katex.min.js")), "version:\"([^\"]+)\"");
        Assert.True(katex.Success, "No version:\"…\" in katex.min.js (scripts/third-party-notices.py reads it there too)");
        shipped.Add("KaTeX " + katex.Groups[1].Value);
        var heads = Sections().Skip(1).Select(section => section.Split('\n')[0])
            .Where(head => !head.StartsWith("Standard licence text: ", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        const string Run = " (run python3 scripts/third-party-notices.py): ";
        var missing = shipped.Where(item => !heads.Contains(item)).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "No section at this version" + Run + string.Join(", ", missing));
        var extra = heads.Where(head => !shipped.Contains(head)).Order(StringComparer.Ordinal).ToList();
        Assert.True(extra.Count == 0, "A section for nothing the app ships" + Run + string.Join(", ", extra));
    }

    [Theory]
    [InlineData("Copyright 2020 The Inter Project Authors")] // the font inside Avalonia.Fonts.Inter
    [InlineData("Copyright (c) 2013-2020 Khan Academy and other contributors")] // KaTeX, which draws the formulas of a shared page
    [InlineData("It contains KaTeX fonts")]
    [InlineData("SIL OPEN FONT LICENSE")] // of Inter, and of the KaTeX fonts inside RaTeX.Avalonia
    public void The_embedded_fonts_are_named_with_their_licence(string text) => Assert.Contains(text, Notices(), StringComparison.Ordinal);
}
