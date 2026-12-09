using Avalonia;
using Mindweave.Desktop.Charts;

namespace Mindweave.Desktop.Tests;

/// <summary>Laying out charts (docs/design/charts.md §5), measured with fixed-width text.</summary>
public class ChartLayoutTests
{
    private static Scene Lay(string text) => ChartLayout.Lay(MermaidReader.Read(text).Chart!, ChartSamples.FixedMeasure.Measure);

    public static TheoryData<string> Samples => new(ChartSamples.All.Select(s => s.Name));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Every_kind_lays_out_inside_its_scene(string name)
    {
        var scene = Lay(ChartSamples.All.Single(s => s.Name == name).Text);

        Assert.InRange(scene.Size.Width, 60, 2000);
        Assert.InRange(scene.Size.Height, 40, 2000);
        var area = new Rect(scene.Size).Inflate(1);
        Assert.All(scene.Items, item => Assert.True(area.Contains(SceneBuilder.BoundsOf(item)), $"{item} lies outside {scene.Size}"));
    }

    [Theory]
    [InlineData("A {0}> B", '-')]
    [InlineData("A {0}> B", '=')]
    [InlineData("A -{0}-> B", '.')]
    [InlineData("A -- t {0}> B", '-')]
    [InlineData("A {0} B", '~')]
    public void A_very_long_link_is_refused_or_kept_small(string link, char dash)
    {
        var text = "graph TD\n" + link.Replace("{0}", new string(dash, 2000), StringComparison.Ordinal);
        var (chart, error) = MermaidReader.Read(text);
        if (chart is null)
        {
            Assert.Equal(ChartProblem.TooLarge, error!.Problem);
            return;
        }

        var scene = ChartLayout.Lay(chart, ChartSamples.FixedMeasure.Measure);
        Assert.InRange(scene.Size.Height, 40, 4000);
        if (dash != '~')
        {
            var points = scene.Items.OfType<LineItem>().Single().Points.Count;
            Assert.True(points < 400, $"The link has {points} points.");
        }
    }

    [Theory]
    [InlineData("flowchart TD")]
    [InlineData("flowchart LR")]
    [InlineData("flowchart BT")]
    [InlineData("flowchart RL")]
    public void Flowchart_nodes_never_overlap(string header)
    {
        var text = header + "\n" + string.Join('\n', ChartSamples.Flowchart.Split('\n').Skip(1))
            + "\nA --> G[一个很长的节点标签，长到需要折行才能放下]\nG --> F\nC --> A";
        var boxes = Lay(text).Items.OfType<ShapeItem>().Where(s => s.Fill == Ink.NodeFill).Select(s => s.Bounds).ToList();

        Assert.Equal(7, boxes.Count);
        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                Assert.False(boxes[i].Intersects(boxes[j]), $"{boxes[i]} overlaps {boxes[j]}");
            }
        }
    }

    [Fact]
    public void Top_down_flowcharts_go_down_and_left_right_ones_go_right()
    {
        static (Rect A, Rect B) Ends(Scene scene)
        {
            var nodes = scene.Items.OfType<ShapeItem>().Where(s => s.Fill == Ink.NodeFill).ToList();
            return (nodes[0].Bounds, nodes[1].Bounds);
        }

        var (a, b) = Ends(Lay("flowchart TD\nA --> B"));
        Assert.True(b.Top > a.Bottom);
        (a, b) = Ends(Lay("flowchart LR\nA --> B"));
        Assert.True(b.Left > a.Right);
        (a, b) = Ends(Lay("flowchart BT\nA --> B"));
        Assert.True(b.Bottom < a.Top);
    }

    [Fact]
    public void A_cycle_is_drawn_with_its_arrow_pointing_back()
    {
        var scene = Lay("graph TD\nA --> B\nB --> C\nC --> A");
        var nodes = scene.Items.OfType<ShapeItem>().Where(s => s.Fill == Ink.NodeFill).Select(s => s.Bounds).ToList();
        var lines = scene.Items.OfType<LineItem>().ToList();

        Assert.Equal(3, lines.Count);
        var back = lines.Single(l => nodes[2].Inflate(2).Contains(l.Points[0]));
        Assert.True(nodes[0].Inflate(2).Contains(back.Points[^1]), "The edge from C ends at A.");
    }

    [Fact]
    public void Edge_labels_do_not_cover_nodes()
    {
        var scene = Lay(ChartSamples.Flowchart);
        var nodes = scene.Items.OfType<ShapeItem>().Where(s => s.Fill == Ink.NodeFill).Select(s => s.Bounds).ToList();
        var labels = scene.Items.OfType<ShapeItem>().Where(s => s.Fill == Ink.Background).Select(s => s.Bounds).ToList();

        Assert.Equal(2, labels.Count);
        Assert.All(labels, l => Assert.DoesNotContain(nodes, n => n.Intersects(l)));
    }

    [Fact]
    public void Pie_slices_make_a_whole_circle()
    {
        var wedges = Lay(ChartSamples.Pie).Items.OfType<WedgeItem>().ToList();

        Assert.Equal(5, wedges.Count);
        Assert.Equal(Math.PI * 2, wedges.Sum(w => w.Sweep), 6);
    }

    [Theory]
    [InlineData(0, 37, 0, 40)]
    [InlineData(4000, 11000, 4000, 12000)]
    [InlineData(-3.2, 7.9, -4, 8)]
    public void Value_axes_end_on_round_numbers(double low, double high, double from, double to)
    {
        var (ticks, start, end) = XyChartLayout.Ticks(low, high, false, false);

        Assert.Equal((from, to), (start, end));
        Assert.InRange(ticks.Count, 4, 12);
        Assert.Equal(from, ticks[0]);
        Assert.Equal(to, ticks[^1]);
    }

    [Fact]
    public void Positions_keep_their_order_and_come_closest_to_where_they_want_to_be()
    {
        var fit = FlowchartLayout.Isotonic([3, 1, 2, 5], [1, 1, 1, 1]);

        Assert.Equal([2, 2, 2, 5], fit);
    }
}
