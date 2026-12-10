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
    /// Every package the desktop app restores has a section at the version it restores (health check 2026-12-08, P6-4):
    /// a package added or raised without running the script would otherwise ship with no notice or an old one.
    /// </summary>
    [Fact]
    public void Every_restored_package_has_a_section_at_its_version()
    {
        var assets = Path.Combine(LayeringTests.RepositoryRoot(), "src", "Mindweave.Desktop", "obj", "project.assets.json");
        if (!File.Exists(assets))
        {
            return; // the source package before a restore
        }

        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(assets));
        var heads = Sections().Select(section => section.Split('\n')[0]).ToHashSet(StringComparer.Ordinal);
        var missing = json.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Replace('/', ' '))
            .Where(package => !heads.Contains(package))
            .ToList();
        Assert.True(missing.Count == 0,
            "No section at this version (run python3 scripts/third-party-notices.py): " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("Copyright 2020 The Inter Project Authors")] // the font inside Avalonia.Fonts.Inter
    [InlineData("\nKaTeX 0.19.1\n")] // draws the formulas of a shared page; kept in the repository, not a package
    [InlineData("Copyright (c) 2013-2020 Khan Academy and other contributors")]
    [InlineData("It contains KaTeX fonts")]
    [InlineData("SIL OPEN FONT LICENSE")] // of Inter, and of the KaTeX fonts inside RaTeX.Avalonia
    public void The_embedded_fonts_are_named_with_their_licence(string text) => Assert.Contains(text, Notices(), StringComparison.Ordinal);
}
