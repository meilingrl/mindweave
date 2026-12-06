using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using LiveMarkdown.Avalonia;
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

    /// <summary>
    /// gap-branch-anchor-2: anchors over every kind of text block, as captured when the whole document is selected under
    /// the current render profile (livemarkdown-2.5.1/cjk-emphasis-1). A new version of the Markdown libraries or a new
    /// render step that changes a block's source span, ordinal or displayed text fails here, before every branch made
    /// from such a block shows "cannot locate". When a change is meant, the anchors stored before it must still restore
    /// (add the old profile to <see cref="SourceAnchors.CompatibleProfiles"/>) or be listed here as an accepted loss.
    /// </summary>
    public static TheoryData<string, string, string> Corpus => new()
    {
        // a table, two of its rows the same
        { "table", "| 名称 | 值 |\n|---|---|\n| 甲 | 1 |\n| 乙 | 2 |\n| 甲 | 1 |",
            """
            {"version":1,"sourceLength":50,"sourceHash":"BD41CB7219F40C13173146DFEEC9AB3D09E1D401CAAC5B57C5A9A8B0273AD7B9","segments":[{"sourceStart":1,"sourceEnd":4,"ordinal":0,"layoutHash":"D44E9B3D3B31D37B4F0CD94F7861383519F9EC0CF59B953596627A3E7706BFBC","start":0,"length":2,"quote":"名称"},{"sourceStart":6,"sourceEnd":8,"ordinal":0,"layoutHash":"CDA1D55C5231B853CD7C8D49F2440EC35B8267B97B848865DE889E53C8FE47CE","start":0,"length":1,"quote":"值"},{"sourceStart":22,"sourceEnd":24,"ordinal":0,"layoutHash":"33E3580C093111E1C4CAC922872C40371F7896BB3FA4E23BE5840BD1834FC622","start":0,"length":1,"quote":"甲"},{"sourceStart":26,"sourceEnd":28,"ordinal":0,"layoutHash":"6B86B273FF34FCE19D6B804EFF5A3F5747ADA4EAA22F1D49C01E52DDB7875B4B","start":0,"length":1,"quote":"1"},{"sourceStart":32,"sourceEnd":34,"ordinal":0,"layoutHash":"71530D4C49F12C489DCFC7D6D1B46D53546CA05BFD1775392C9A42B9B7944BBB","start":0,"length":1,"quote":"乙"},{"sourceStart":36,"sourceEnd":38,"ordinal":0,"layoutHash":"D4735E3A265E16EEE03F59718B9B5D03019C07D8B6C51F90DA3A666EEC13AB35","start":0,"length":1,"quote":"2"},{"sourceStart":42,"sourceEnd":44,"ordinal":0,"layoutHash":"33E3580C093111E1C4CAC922872C40371F7896BB3FA4E23BE5840BD1834FC622","start":0,"length":1,"quote":"甲"},{"sourceStart":46,"sourceEnd":48,"ordinal":0,"layoutHash":"6B86B273FF34FCE19D6B804EFF5A3F5747ADA4EAA22F1D49C01E52DDB7875B4B","start":0,"length":1,"quote":"1"}]}
            """ },
        // a fenced code block between paragraphs
        { "code", "前文。\n\n```csharp\nvar x = 1;\nvar y = 2;\n```\n\n后文。",
            """
            {"version":1,"sourceLength":45,"sourceHash":"315B38B422078009E4861B5FD857719F22D794003C1586F5FAD929FA372C6BE1","segments":[{"sourceStart":0,"sourceEnd":2,"ordinal":0,"layoutHash":"AB2B3330539E886901611E0E51D1DEA9181C0925C96A32D6895144F4312E19AB","start":0,"length":3,"quote":"前文。","exactRawStart":0},{"sourceStart":5,"sourceEnd":39,"ordinal":0,"layoutHash":"A6EEA6982E941B15DD4BF4EE574A4D229531BC0669A9AD1BBEA7DE0E59BB345A","start":0,"length":21,"quote":"var x = 1;\nvar y = 2;"},{"sourceStart":42,"sourceEnd":44,"ordinal":0,"layoutHash":"DF64468FE7DE9AFB2E8ED60214A884B23BC4564B18530449DF8AE3919DE1AF41","start":0,"length":3,"quote":"后文。","exactRawStart":42}]}
            """ },
        // a nested list
        { "list", "1. 一级 A\n   - 二级 a1\n   - 二级 a2\n2. 一级 B",
            """
            {"version":1,"sourceLength":37,"sourceHash":"A370EFA1A4EF6D110C6750333D21142B644110049C60C36A3B515C2B754BD64F","segments":[{"sourceStart":3,"sourceEnd":6,"ordinal":0,"layoutHash":"9F0EB79AC7DD287CDF8AC9C698A096424B5226A8F44674E199D5155DCA719966","start":0,"length":4,"quote":"一级 A","exactRawStart":3},{"sourceStart":13,"sourceEnd":17,"ordinal":0,"layoutHash":"9E0F5F70EBCA45370AD2C09FB2E820F7500BBFC2042098297141DA768393DA0D","start":0,"length":5,"quote":"二级 a1","exactRawStart":13},{"sourceStart":24,"sourceEnd":28,"ordinal":0,"layoutHash":"80180118C9AA383AC3D0D80166D1574D8F01F0F576F13588831938B665C85698","start":0,"length":5,"quote":"二级 a2","exactRawStart":24},{"sourceStart":33,"sourceEnd":36,"ordinal":0,"layoutHash":"1B9A4E231E037684A9AC497F0B47C5F06050D351C6CC0412AF1D8F25BCF5A163","start":0,"length":4,"quote":"一级 B","exactRawStart":33}]}
            """ },
        // text with CRLF line ends
        { "crlf", "第一段第一行\r\n第一段第二行\r\n\r\n第二段。",
            """
            {"version":1,"sourceLength":22,"sourceHash":"5ACB0539C8199D96E8559DD7DA7F87A5B1CF06006296D8537FAAF83B335AF5A1","segments":[{"sourceStart":0,"sourceEnd":13,"ordinal":0,"layoutHash":"7D043394034FF07E9DB9EEEE1C994C0601E8DE829CBC27CA5B1B84FB25D00348","start":0,"length":13,"quote":"第一段第一行\n第一段第二行"},{"sourceStart":18,"sourceEnd":21,"ordinal":0,"layoutHash":"4140B4993A44564D92A712B651AACD0655DAE5BAFAB88D31D9AA1736CC6154D9","start":0,"length":4,"quote":"第二段。","exactRawStart":18}]}
            """ },
        // emoji, one with a skin-tone modifier
        { "emoji", "火车 🚂 来了 👍🏽 好的。",
            """
            {"version":1,"sourceLength":17,"sourceHash":"0D960F0CFF6BF6B35EE771A376CCC0D747A4D3E144AA66066C350243A4E7501D","segments":[{"sourceStart":0,"sourceEnd":16,"ordinal":0,"layoutHash":"0D960F0CFF6BF6B35EE771A376CCC0D747A4D3E144AA66066C350243A4E7501D","start":0,"length":17,"quote":"火车 \uD83D\uDE82 来了 \uD83D\uDC4D\uD83C\uDFFD 好的。","exactRawStart":0}]}
            """ },
        // a heading, inline formatting and a quote
        { "blocks", "# 标题\n\n段落一，有**粗体**和`代码`。\n\n> 引用段落。",
            """
            {"version":1,"sourceLength":32,"sourceHash":"66F6695ED0861E4191009B54DD7086D41CFEEB90DB7C4D55D6EB72BDAC0B1D76","segments":[{"sourceStart":0,"sourceEnd":3,"ordinal":0,"layoutHash":"C3405F8C7D9D392AA3E2D073D5793BCE795353C5F7EF0D27F3D6C1C8D2832681","start":0,"length":2,"quote":"标题"},{"sourceStart":6,"sourceEnd":22,"ordinal":0,"layoutHash":"2C6AC5B57893CDFF332ADBB80CF3535AFEF6038DD69CE100E93C68B303ACE5BE","start":0,"length":11,"quote":"段落一，有粗体和代码。"},{"sourceStart":27,"sourceEnd":31,"ordinal":0,"layoutHash":"B9A06A29692A1E7B3D25BCE86F7DE26BBC093CB992FB7184FD6B3A233FC393D8","start":0,"length":5,"quote":"引用段落。","exactRawStart":27}]}
            """ },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Corpus))]
    public void A_stored_anchor_of_each_block_kind_is_captured_the_same_and_restores(string kind, string markdown, string stored)
    {
        var (window, renderer) = Render(markdown);
        try
        {
            foreach (var block in SourceAnchors.Blocks(renderer))
            {
                block.SelectionStart = 0;
                block.SelectionEnd = block.LayoutText.Length;
            }

            Assert.True(SourceAnchors.Serialize(SourceAnchors.Capture(markdown, renderer)) == stored.Trim(), $"{kind}: captured differently now");
            foreach (var block in SourceAnchors.Blocks(renderer))
            {
                block.SelectionStart = block.SelectionEnd = 0;
            }

            var anchor = SourceAnchors.Deserialize(stored);
            var restored = SourceAnchors.Restore(anchor, markdown, renderer, Brushes.Yellow);
            Assert.Equal(anchor.Segments.Select(s => s.Quote), restored.Select(r => ShownText.Of(r.Block, r.Start, r.Length)));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// The renderer writes a line break as <see cref="Environment.NewLine"/>, so a code block's lines and a paragraph's soft
    /// breaks are "\r\n" in a Windows layout and "\n" in a macOS one, and the corpus above failed on Windows only (CI
    /// 2026-12-06). Anchors sync between the two: each block is laid out here in both forms, and a whole-block selection
    /// in either must be stored as the corpus anchor and restore onto the whole block, which read in the stored form
    /// (<see cref="ShownText"/>) is the quote. The corpus test above checks its restore the same way.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Corpus))]
    public void A_stored_anchor_is_captured_the_same_and_restores_whichever_line_breaks_the_platform_lays_out(string kind, string markdown, string stored)
    {
        var (window, renderer) = Render(markdown);
        try
        {
            var expected = SourceAnchors.Deserialize(stored).Segments;
            foreach (var newline in new[] { "\n", "\r\n" })
            {
                var captured = new List<AnchorSegment>();
                var ordinals = new Dictionary<(int, int), int>();
                foreach (var block in SourceAnchors.Blocks(renderer))
                {
                    var span = (block.SourceSpan.Start, block.SourceSpan.End);
                    var ordinal = ordinals.GetValueOrDefault(span);
                    ordinals[span] = ordinal + 1;
                    var layout = block.LayoutText.Replace(Environment.NewLine, "\n", StringComparison.Ordinal).Replace("\n", newline, StringComparison.Ordinal);
                    var text = new PortableLayoutText(layout, newline);
                    if (SourceAnchors.SegmentOf(markdown, span.Start, span.End, ordinal, text, 0, layout.Length, 0) is { } segment)
                    {
                        captured.Add(segment);
                        var anchored = expected[captured.Count - 1];
                        var (start, length) = SourceAnchors.Locate(anchored, markdown, text);
                        Assert.Equal((0, layout.Length), (start, length));
                        Assert.Equal(anchored.Quote, ShownText.Of(layout, newline, start, length));
                    }
                }

                Assert.True(expected.SequenceEqual(captured), $"{kind}, line break {newline.Length}: captured differently");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Offsets_convert_between_a_layout_with_two_character_line_breaks_and_the_stored_form()
    {
        var text = new PortableLayoutText("ab\r\ncd\r\n\r\ne", "\r\n");

        Assert.Equal("ab\ncd\n\ne", text.Text);
        int[] layout = [0, 2, 4, 6, 8, 10, 11];
        int[] portable = [0, 2, 3, 5, 6, 7, 8];
        Assert.Equal(portable, layout.Select(text.ToPortable));
        Assert.Equal(layout, portable.Select(text.ToLayout));
        Assert.Equal(2, text.ToPortable(3));

        var same = new PortableLayoutText("ab\ncd", "\n");
        Assert.Equal("ab\ncd", same.Text);
        Assert.Equal([0, 3, 5], new[] { 0, 3, 5 }.Select(same.ToPortable));
    }

    /// <summary>Windows builds up to 0.8.13 stored a block's text and offsets with its line breaks as "\r\n"; such an anchor still restores there.</summary>
    [Fact]
    public void An_anchor_a_windows_build_stored_with_two_character_line_breaks_still_restores_there()
    {
        const string markdown = "第一行\n第二行";
        var layout = "第一行\r\n第二行";
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layout)));
        var old = new AnchorSegment(0, markdown.Length - 1, 0, hash, 2, 4, "行\r\n第");

        Assert.Equal((2, 4), SourceAnchors.Locate(old, markdown, new PortableLayoutText(layout, "\r\n")));
        Assert.Throws<InvalidDataException>(() => SourceAnchors.Locate(old, markdown, new PortableLayoutText("第一行\n第二行", "\n")));
    }

    /// <summary>Every render profile a build has written anchors under (git history of <see cref="SourceAnchors.RenderProfile"/>).</summary>
    [Fact]
    public void Every_profile_anchors_were_ever_written_under_is_still_tried()
    {
        string[] written =
        [
            "livemarkdown-2.5.1/default-pipeline",
            "livemarkdown-2.5.1/math-1",
            "livemarkdown-2.5.1/math-2",
            "livemarkdown-2.5.1/math-3",
            "livemarkdown-2.5.1/cjk-emphasis-1",
        ];

        Assert.Contains(SourceAnchors.RenderProfile, written);
        Assert.All(written, profile => Assert.Contains(profile, SourceAnchors.CompatibleProfiles));
    }

    private static (Window Window, MarkdownRenderer Renderer) Render(string markdown)
    {
        MarkdownSetup.EnsureRegistered();
        var renderer = new MarkdownRenderer { DocumentUpdate = new MarkdownDocumentUpdate.Full(Markdig.Markdown.Parse(markdown, MarkdownUpdateProducer.DefaultPipeline)) };
        var window = new Window { Content = renderer, Width = 800, Height = 600 };
        window.Show();
        window.UpdateLayout();
        return (window, renderer);
    }
}
