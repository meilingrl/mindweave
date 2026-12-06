using Mindweave.Core.Branches;
using Mindweave.Desktop.Markdown;

namespace Mindweave.Desktop.Tests;

/// <summary>Stored selection anchors (architecture §5): their size and their round trip.</summary>
public class SourceAnchorTests
{
    /// <summary>
    /// gap-branch-anchor-4: a whole 36 by 8 table of short Chinese values is some 1,200 characters of quote, far below the
    /// quote limit, but its anchor was over the size limit, so the branch was refused as spanning too much.
    /// </summary>
    [Fact]
    public void A_selection_over_a_large_table_of_short_chinese_cells_fits_the_anchor_limit()
    {
        var hash = new string('a', 64);
        var segments = Enumerable.Range(0, 36 * 8)
            .Select(i => new AnchorSegment(i * 12, i * 12 + 10, 0, hash, 0, 4, "数值" + (i % 100).ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();
        var anchor = new SelectionAnchor(SourceAnchors.FormatVersion, 4000, hash, segments);

        var json = SourceAnchors.Serialize(anchor);

        Assert.True(json.Length <= BranchRules.MaxAnchorLength, $"{json.Length} characters");
        Assert.Contains("数值", json, StringComparison.Ordinal);
        var back = SourceAnchors.Deserialize(json);
        Assert.Equal(segments, back.Segments);
    }

    /// <summary>Anchors stored before (every character escaped, empty fields written) still read the same.</summary>
    [Fact]
    public void An_anchor_stored_in_the_earlier_form_still_reads()
    {
        const string stored = """{"version":1,"sourceLength":20,"sourceHash":"ab","segments":[{"sourceStart":0,"sourceEnd":6,"ordinal":0,"layoutHash":"cd","start":0,"length":2,"quote":"火车","exactRawStart":null,"readable":null,"formulasAfter":null}]}""";

        var anchor = SourceAnchors.Deserialize(stored);

        var segment = Assert.Single(anchor.Segments);
        Assert.Equal("火车", segment.Quote);
        Assert.Null(segment.Readable);
        Assert.Equal(segment, Assert.Single(SourceAnchors.Deserialize(SourceAnchors.Serialize(anchor)).Segments));
    }
}
