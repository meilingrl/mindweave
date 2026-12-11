using Mindweave.Desktop.Charts;

namespace Mindweave.Desktop.Tests;

/// <summary>Reading Mermaid text into charts (requirements §10.4.7, docs/design/charts.md §3).</summary>
public class MermaidReaderTests
{
    private static T Read<T>(string text)
        where T : Chart
    {
        var (chart, error) = MermaidReader.Read(text);
        Assert.Null(error);
        return Assert.IsType<T>(chart);
    }

    private static ChartError Fails(string text)
    {
        var (chart, error) = MermaidReader.Read(text);
        Assert.Null(chart);
        return Assert.IsType<ChartError>(error);
    }

    [Fact]
    public void A_flowchart_has_its_nodes_shapes_and_labelled_edges()
    {
        var chart = Read<FlowChart>(ChartSamples.Flowchart);

        Assert.Equal(FlowDirection.TopDown, chart.Direction);
        Assert.Equal(["A", "B", "C", "D", "E", "F"], chart.Nodes.Select(n => n.Id));
        Assert.Equal(NodeShape.Diamond, chart.Nodes[1].Shape);
        Assert.Equal("需要图表吗？", chart.Nodes[1].Label);
        Assert.Equal(NodeShape.Stadium, chart.Nodes[4].Shape);
        Assert.Equal(NodeShape.Circle, chart.Nodes[5].Shape);
        Assert.Equal(6, chart.Edges.Count);
        Assert.Equal("是", chart.Edges.Single(e => e.From == "B" && e.To == "C").Label);
        Assert.All(chart.Edges, e => Assert.Equal(LineEnd.Arrow, e.End));
    }

    [Fact]
    public void Subgraphs_text_links_dotted_links_and_ignored_statements()
    {
        var chart = Read<FlowChart>(ChartSamples.FlowchartGroups);

        Assert.Equal(FlowDirection.LeftRight, chart.Direction);
        Assert.Equal(["客户端", "服务"], chart.Groups.Select(g => g.Label));
        Assert.Equal(["UI", "VM"], chart.Groups[0].Nodes);
        Assert.Equal(NodeShape.Subroutine, chart.Nodes.Single(n => n.Id == "API").Shape);
        Assert.Equal(NodeShape.Cylinder, chart.Nodes.Single(n => n.Id == "DB").Shape);
        var request = chart.Edges.Single(e => e.From == "VM" && e.To == "API");
        Assert.Equal("请求", request.Label);
        Assert.Equal(LineKind.Dotted, chart.Edges.Single(e => e.From == "DB").Line);
        Assert.Equal(4, chart.Edges.Count);
    }

    [Theory]
    [InlineData("A --> B", "Solid", "None", "Arrow", 1)]
    [InlineData("A --- B", "Solid", "None", "None", 1)]
    [InlineData("A -- t --- B", "Solid", "None", "None", 1)]
    [InlineData("A ---> B", "Solid", "None", "Arrow", 2)]
    [InlineData("A ==> B", "Thick", "None", "Arrow", 1)]
    [InlineData("A -.-> B", "Dotted", "None", "Arrow", 1)]
    [InlineData("A <--> B", "Solid", "Arrow", "Arrow", 1)]
    [InlineData("A --o B", "Solid", "None", "Circle", 1)]
    [InlineData("A --x B", "Solid", "None", "Cross", 1)]
    [InlineData("A ~~~ B", "Invisible", "None", "None", 1)]
    [InlineData("A-->B", "Solid", "None", "Arrow", 1)]
    public void Links(string statement, string kind, string start, string end, int length)
    {
        var edge = Assert.Single(Read<FlowChart>("graph TD\n" + statement).Edges);

        Assert.Equal(("A", "B"), (edge.From, edge.To));
        Assert.Equal((kind, start, end, length), (edge.Line.ToString(), edge.Start.ToString(), edge.End.ToString(), edge.Length));
    }

    [Fact]
    public void Chains_ampersands_semicolons_and_the_newer_shape_syntax()
    {
        var chart = Read<FlowChart>("graph TD; A & B --> C --> D; E@{ shape: cyl, label: \"存储\" }\nC -- 是 --> E");

        Assert.Equal(3, chart.Edges.Count(e => e.From is "A" or "B" or "C" && e.To is "C" or "D"));
        Assert.Equal(NodeShape.Cylinder, chart.Nodes.Single(n => n.Id == "E").Shape);
        Assert.Equal("存储", chart.Nodes.Single(n => n.Id == "E").Label);
        Assert.Equal("是", chart.Edges.Single(e => e.To == "E").Label);
    }

    [Theory]
    [InlineData("A[\"引号里 [括号] 也行\"]", "引号里 [括号] 也行")]
    [InlineData("A[第一行<br>第二行]", "第一行\n第二行")]
    [InlineData("A[\"`**粗体** 文字`\"]", "粗体 文字")]
    [InlineData("A[#quot;引号#quot;]", "\"引号\"")]
    [InlineData("A[<b>标签</b>被去掉]", "标签被去掉")]
    public void Labels_are_shown_as_text(string node, string label)
    {
        Assert.Equal(label, Assert.Single(Read<FlowChart>("flowchart LR\n" + node).Nodes).Label);
    }

    [Fact]
    public void Comments_settings_and_front_matter_are_dropped_and_the_front_title_kept()
    {
        var chart = Read<FlowChart>("---\ntitle: 流程\n---\n%%{init: {'theme':'dark'}}%%\nflowchart TD\n%% 注释\nA --> B");

        Assert.Equal("流程", chart.Title);
        Assert.Equal(2, chart.Nodes.Count);
    }

    [Fact]
    public void A_sequence_diagram_has_participants_messages_notes_and_blocks()
    {
        var chart = Read<SequenceChart>(ChartSamples.Sequence);

        Assert.True(chart.Numbered);
        Assert.Equal(["用户", "Mindweave", "模型"], chart.Participants.Select(p => p.Label));
        Assert.True(chart.Participants[0].IsActor);
        var messages = chart.Steps.OfType<SequenceMessage>().ToList();
        Assert.Equal(5, messages.Count);
        Assert.True(messages[2].Dashed);
        Assert.Equal(messages[3].From, messages[3].To);
        Assert.Equal(["loop", "alt"], chart.Steps.OfType<SequenceBlockStart>().Select(b => b.Keyword));
        Assert.Single(chart.Steps.OfType<SequenceBlockPart>());
        Assert.Equal(2, chart.Steps.OfType<SequenceBlockEnd>().Count());
        var note = Assert.Single(chart.Steps.OfType<SequenceNote>());
        Assert.Equal((1, 2, NotePlace.Over), (note.First, note.Last, note.Place));
    }

    [Theory]
    [InlineData("A->B: x", false, "None")]
    [InlineData("A-->>B: x", true, "Arrow")]
    [InlineData("A-xB: x", false, "Cross")]
    [InlineData("A-)B: x", false, "Open")]
    [InlineData("A->>+B: x", false, "Arrow")]
    public void Sequence_arrows(string line, bool dashed, string end)
    {
        var message = Assert.Single(Read<SequenceChart>("sequenceDiagram\n" + line).Steps.OfType<SequenceMessage>());

        Assert.Equal((0, 1, dashed, end), (message.From, message.To, message.Dashed, message.End.ToString()));
    }

    [Fact]
    public void A_mind_map_is_a_tree_by_indentation()
    {
        var chart = Read<MindMap>(ChartSamples.Mindmap);

        Assert.Equal("光合作用", chart.Root.Label);
        Assert.Equal(NodeShape.Circle, chart.Root.Shape);
        Assert.Equal(["原料", "条件", "产物", "意义"], chart.Root.Children.Select(c => c.Label));
        Assert.Equal(["二氧化碳", "水"], chart.Root.Children[0].Children.Select(c => c.Label));
    }

    [Fact]
    public void A_timeline_has_sections_periods_and_events()
    {
        var chart = Read<Timeline>(ChartSamples.Timeline + "\n          : 第二个事件");

        Assert.Equal("铁路的发展", chart.Title);
        Assert.Equal(["蒸汽时代", "电力与高速"], chart.Sections);
        Assert.Equal(["1825", "1830", "1964", "2008"], chart.Periods.Select(p => p.Label));
        Assert.Equal(["京津城际", "时速 350 公里", "第二个事件"], chart.Periods[3].Events);
        Assert.Equal(1, chart.Periods[3].Section);
    }

    [Fact]
    public void A_pie_chart_has_its_slices()
    {
        var chart = Read<PieChart>(ChartSamples.Pie);

        Assert.True(chart.ShowValues);
        Assert.Equal("一天的时间", chart.Title);
        Assert.Equal(24, chart.Slices.Sum(s => s.Value));
        Assert.Equal("通勤", chart.Slices[3].Label);
    }

    [Fact]
    public void A_bar_and_line_chart_has_its_axes_and_series()
    {
        var chart = Read<XyChart>(ChartSamples.XyChart);

        Assert.Equal("每月阅读时长", chart.Title);
        Assert.Equal(6, chart.Categories.Count);
        Assert.Equal("小时", chart.YTitle);
        Assert.Equal((0d, 40d), (chart.YMin, chart.YMax));
        Assert.Equal([true, false], chart.Series.Select(s => s.IsBar));
        Assert.False(chart.Horizontal);
        Assert.True(Read<XyChart>("xychart-beta horizontal\nbar [1, 2]").Horizontal);
    }

    [Theory]
    [InlineData("gantt\ntitle x", "gantt")]
    [InlineData("classDiagram\nA <|-- B", "classDiagram")]
    [InlineData("stateDiagram-v2\n[*] --> A", "stateDiagram-v2")]
    public void Kinds_the_app_does_not_draw_are_named(string text, string kind)
    {
        var error = Fails(text);

        Assert.Equal((ChartProblem.Kind, kind), (error.Problem, error.Detail));
    }

    [Theory]
    [InlineData("graph TD\nA --> B\nA -->", 3)]
    [InlineData("graph TD\nsubgraph S\nA --> B", 3)]
    [InlineData("graph XY\nA --> B", 1)]
    [InlineData("sequenceDiagram\nA ?? B", 2)]
    [InlineData("pie\n\"a\" : lots", 2)]
    [InlineData("xychart-beta\nbar [1, two]", 2)]
    [InlineData("mindmap\n  root\n  second root", 3)]
    public void A_line_that_is_not_understood_is_named(string text, int line)
    {
        var error = Fails(text);

        Assert.Equal((ChartProblem.Syntax, line), (error.Problem, error.Line));
    }

    [Fact]
    public void Empty_and_too_large_blocks_are_not_drawn()
    {
        Assert.Equal(ChartProblem.Empty, Fails("%% only a comment").Problem);
        var many = "graph TD\n" + string.Join('\n', Enumerable.Range(0, FlowchartReader.MaxNodes + 1).Select(i => $"N{i} --> N{i + 1}"));
        Assert.Equal(ChartProblem.TooLarge, Fails(many).Problem);
        Assert.Equal(ChartProblem.TooLarge, Fails("graph TD\nA --> B\n" + new string('%', MermaidReader.MaxLength)).Problem);
    }

    [Fact]
    public void A_link_longer_than_length_3_is_not_drawn()
    {
        Assert.Equal(3, Assert.Single(Read<FlowChart>("graph TD\nA ----> B").Edges).Length);
        Assert.Equal(ChartProblem.TooLarge, Fails("graph TD\nA -----> B").Problem);
        Assert.Equal(3, Assert.Single(Read<FlowChart>("graph TD\nA ----- B").Edges).Length);
        Assert.Equal(ChartProblem.TooLarge, Fails("graph TD\nA ------ B").Problem);
    }
}
