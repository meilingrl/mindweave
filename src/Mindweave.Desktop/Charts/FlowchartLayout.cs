using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Lays out a flowchart in ranks (docs/design/charts.md §5.1): a layered layout in the manner of Sugiyama. Cycles are
/// broken by turning back edges round, ranks are the longest path with the sources pulled down to their first child, long
/// edges get a waypoint on every rank they cross, an edge's label takes a waypoint of its own on a half rank (so labels
/// get room as nodes do), crossings are reduced by barycentre sweeps, and positions along a rank are the least-squares fit
/// to the neighbours that keeps the order and the gaps. The work is done top-down and turned for the other directions.
/// </summary>
internal static class FlowchartLayout
{
    public const double LabelWidth = 200;
    private const double NodeGap = 30;
    private const double DummyGap = 14;
    private const double RankGap = 48;
    private const double GroupPad = 12;

    public static Scene Lay(FlowChart chart, SceneBuilder scene)
    {
        var horizontal = chart.Direction is FlowDirection.LeftRight or FlowDirection.RightLeft;
        var index = chart.Nodes.Select((n, i) => (n.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
        var groupOf = TopGroups(chart, index);
        var hasGroups = chart.Groups.Any(g => g.Nodes.Count > 0);
        var groupTitle = hasGroups ? scene.Text("Ag", TextStyle.Small).Height + 6 : 0;

        // Nodes: final size, and breadth (along a rank) and depth (across ranks) in the top-down frame.
        var sizes = chart.Nodes.Select(n => ShapeGeometry.SizeFor(n.Shape, scene.Text(n.Label, TextStyle.Normal, LabelWidth))).ToList();
        var graph = new Layered();
        for (var i = 0; i < chart.Nodes.Count; i++)
        {
            var size = sizes[i];
            graph.Add(new LNode { Node = i, Breadth = horizontal ? size.Height : size.Width, Depth = horizontal ? size.Width : size.Height, Group = groupOf[i] });
        }

        var edges = chart.Edges.Select(e => (From: index[e.From], To: index[e.To], Edge: e)).ToList();
        var ranked = edges.Where(e => e.From != e.To).ToList();
        var reversed = BackEdges(chart.Nodes.Count, ranked);
        Rank(graph, chart.Nodes.Count, ranked, reversed);

        // Chains of waypoints, from the lower rank to the higher.
        var chains = new List<(int[] Chain, bool Reversed, FlowEdge Edge, int LabelAt)>();
        for (var e = 0; e < ranked.Count; e++)
        {
            var (from, to, edge) = ranked[e];
            if (reversed[e])
            {
                (from, to) = (to, from);
            }

            var chain = new List<int> { from };
            var span = graph.Nodes[to].Rank - graph.Nodes[from].Rank;
            var labelRank = graph.Nodes[from].Rank + (span / 2);
            var labelAt = -1;
            for (var r = graph.Nodes[from].Rank + 1; r < graph.Nodes[to].Rank; r++)
            {
                var dummy = new LNode { Node = -1, Rank = r, Group = -1 };
                if (r == labelRank && !string.IsNullOrEmpty(edge.Label) && edge.Line != LineKind.Invisible)
                {
                    var label = scene.Text(edge.Label, TextStyle.Small, LabelWidth * 0.8);
                    dummy.Breadth = (horizontal ? label.Height : label.Width) + 8;
                    dummy.Depth = (horizontal ? label.Width : label.Height) + 6;
                    dummy.IsLabel = true;
                    labelAt = chain.Count;
                }

                chain.Add(graph.Add(dummy));
            }

            chain.Add(to);
            for (var i = 0; i + 1 < chain.Count; i++)
            {
                graph.Nodes[chain[i]].Down.Add(chain[i + 1]);
                graph.Nodes[chain[i + 1]].Up.Add(chain[i]);
            }

            chains.Add((chain.ToArray(), reversed[e], edge, labelAt));
        }

        var layers = Order(graph);
        var gap = hasGroups ? groupTitle + (2 * GroupPad) : 0;
        Place(graph, layers, gap);
        Depths(graph, layers, RankGap + gap);

        // Turn into the chart's direction.
        Point Turn(Point p) => chart.Direction switch
        {
            FlowDirection.BottomUp => new Point(p.X, -p.Y),
            FlowDirection.LeftRight => new Point(p.Y, p.X),
            FlowDirection.RightLeft => new Point(-p.Y, p.X),
            _ => p,
        };

        Rect BoxOf(int node)
        {
            var center = Turn(new Point(graph.Nodes[node].X, graph.Nodes[node].Y));
            var size = sizes[node];
            return new Rect(center.X - (size.Width / 2), center.Y - (size.Height / 2), size.Width, size.Height);
        }

        var boxes = Enumerable.Range(0, chart.Nodes.Count).Select(BoxOf).ToList();
        foreach (var frame in Frames(chart, index, boxes, groupTitle))
        {
            scene.Add(new ShapeItem(NodeShape.Rect, frame.Box, Ink.FrameFill, Ink.FrameStroke, Radius: 8));
            var title = scene.Text(frame.Label, TextStyle.Small, frame.Box.Width - 16);
            scene.Add(new TextItem(frame.Label, new Rect(frame.Box.X + 10, frame.Box.Y + 5, title.Width, title.Height), Ink.Muted, TextStyle.Small, TextAlign.Left));
        }

        var axis = chart.Direction switch
        {
            FlowDirection.BottomUp => new Vector(0, -1),
            FlowDirection.LeftRight => new Vector(1, 0),
            FlowDirection.RightLeft => new Vector(-1, 0),
            _ => new Vector(0, 1),
        };

        var labels = new List<Item>();
        foreach (var (chain, isReversed, edge, labelAt) in chains)
        {
            if (edge.Line == LineKind.Invisible)
            {
                continue;
            }

            var points = chain.Select(n => Turn(new Point(graph.Nodes[n].X, graph.Nodes[n].Y))).ToList();
            var first = chain[0];
            var last = chain[^1];
            points[0] = ShapeGeometry.Clip(chart.Nodes[first].Shape, boxes[first], points.Count > 2 ? points[1] : boxes[last].Center);
            points[^1] = ShapeGeometry.Clip(chart.Nodes[last].Shape, boxes[last], points.Count > 2 ? points[^2] : boxes[first].Center);
            var curve = Curve(points, axis);
            if (isReversed)
            {
                curve.Reverse();
            }

            scene.Add(new LineItem(curve, Ink.Line, edge.Line, edge.Start, edge.End, Curved: true));
            if (labelAt >= 0)
            {
                var at = points[labelAt];
                var size = scene.Text(edge.Label!, TextStyle.Small, LabelWidth * 0.8);
                var box = new Rect(at.X - (size.Width / 2), at.Y - (size.Height / 2), size.Width, size.Height);
                labels.Add(new ShapeItem(NodeShape.Rect, box.Inflate(new Thickness(4, 1)), Ink.Background, Ink.None, Radius: 3));
                labels.Add(new TextItem(edge.Label!, box, Ink.Muted, TextStyle.Small));
            }
        }

        foreach (var (from, _, edge) in edges.Where(e => e.From == e.To))
        {
            SelfLoop(scene, chart.Nodes[from], boxes[from], edge, labels);
        }

        for (var i = 0; i < chart.Nodes.Count; i++)
        {
            var node = chart.Nodes[i];
            scene.Add(new ShapeItem(node.Shape, boxes[i], Ink.NodeFill, Ink.NodeStroke));
            var text = scene.Text(node.Label, TextStyle.Normal, LabelWidth);
            var center = boxes[i].Center;
            scene.Add(new TextItem(node.Label, new Rect(center.X - (text.Width / 2), center.Y - (text.Height / 2), text.Width, text.Height), Ink.Text, TextStyle.Normal));
        }

        foreach (var label in labels)
        {
            scene.Add(label);
        }

        return scene.Finish(chart.Title);
    }

    // ---- Ranks ----------------------------------------------------------------------------------------------------

    /// <summary>Edges that close a cycle in a depth-first walk in the order the text gives, to be turned round for ranking.</summary>
    private static bool[] BackEdges(int count, List<(int From, int To, FlowEdge Edge)> edges)
    {
        var outgoing = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        for (var e = 0; e < edges.Count; e++)
        {
            outgoing[edges[e].From].Add(e);
        }

        var state = new int[count]; // 0 new, 1 on the path, 2 done
        var back = new bool[edges.Count];
        for (var start = 0; start < count; start++)
        {
            if (state[start] != 0)
            {
                continue;
            }

            var stack = new Stack<(int Node, int Next)>();
            stack.Push((start, 0));
            state[start] = 1;
            while (stack.Count > 0)
            {
                var (node, next) = stack.Pop();
                if (next < outgoing[node].Count)
                {
                    stack.Push((node, next + 1));
                    var e = outgoing[node][next];
                    var to = edges[e].To;
                    if (state[to] == 1)
                    {
                        back[e] = true;
                    }
                    else if (state[to] == 0)
                    {
                        state[to] = 1;
                        stack.Push((to, 0));
                    }
                }
                else
                {
                    state[node] = 2;
                }
            }
        }

        return back;
    }

    /// <summary>Longest-path ranks on doubled ranks (labels sit on the odd ones), sources pulled down to their first child.</summary>
    private static void Rank(Layered graph, int count, List<(int From, int To, FlowEdge Edge)> edges, bool[] reversed)
    {
        var outgoing = Enumerable.Range(0, count).Select(_ => new List<(int To, int Min)>()).ToArray();
        var incoming = new int[count];
        for (var e = 0; e < edges.Count; e++)
        {
            var (from, to) = reversed[e] ? (edges[e].To, edges[e].From) : (edges[e].From, edges[e].To);
            outgoing[from].Add((to, 2 * edges[e].Edge.Length));
            incoming[to]++;
        }

        var order = new List<int>(count);
        var left = (int[])incoming.Clone();
        var ready = new Queue<int>(Enumerable.Range(0, count).Where(n => left[n] == 0));
        while (ready.Count > 0)
        {
            var node = ready.Dequeue();
            order.Add(node);
            foreach (var (to, _) in outgoing[node])
            {
                if (--left[to] == 0)
                {
                    ready.Enqueue(to);
                }
            }
        }

        var rank = new int[count];
        foreach (var node in order)
        {
            foreach (var (to, min) in outgoing[node])
            {
                rank[to] = Math.Max(rank[to], rank[node] + min);
            }
        }

        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            if (incoming[node] == 0 && outgoing[node].Count > 0)
            {
                rank[node] = outgoing[node].Min(o => rank[o.To] - o.Min);
            }
        }

        var lowest = rank.Length == 0 ? 0 : rank.Min();
        for (var n = 0; n < count; n++)
        {
            graph.Nodes[n].Rank = rank[n] - lowest;
        }
    }

    // ---- Order along ranks ----------------------------------------------------------------------------------------

    private static List<List<int>> Order(Layered graph)
    {
        var depth = graph.Nodes.Max(n => n.Rank) + 1;
        var layers = Enumerable.Range(0, depth).Select(_ => new List<int>()).ToList();

        // First order: a depth-first walk from the nodes in text order, so related nodes start close together.
        var seen = new bool[graph.Nodes.Count];
        void Visit(int start)
        {
            var stack = new Stack<int>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (seen[n])
                {
                    continue;
                }

                seen[n] = true;
                layers[graph.Nodes[n].Rank].Add(n);
                for (var i = graph.Nodes[n].Down.Count - 1; i >= 0; i--)
                {
                    stack.Push(graph.Nodes[n].Down[i]);
                }
            }
        }

        for (var n = 0; n < graph.Nodes.Count; n++)
        {
            if (graph.Nodes[n].Up.Count == 0)
            {
                Visit(n);
            }
        }

        for (var n = 0; n < graph.Nodes.Count; n++)
        {
            Visit(n);
        }

        var best = layers.Select(l => l.ToList()).ToList();
        var bestCrossings = Crossings(graph, layers);
        for (var sweep = 0; sweep < 12 && bestCrossings > 0; sweep++)
        {
            var down = sweep % 2 == 0;
            for (var k = 1; k < layers.Count; k++)
            {
                var r = down ? k : layers.Count - 1 - k;
                var other = down ? r - 1 : r + 1;
                Sort(graph, layers[r], layers[other], down);
            }

            var crossings = Crossings(graph, layers);
            if (crossings < bestCrossings)
            {
                bestCrossings = crossings;
                best = layers.Select(l => l.ToList()).ToList();
            }
        }

        for (var r = 0; r < best.Count; r++)
        {
            for (var i = 0; i < best[r].Count; i++)
            {
                graph.Nodes[best[r][i]].Order = i;
            }
        }

        return best;
    }

    /// <summary>Sorts a rank by the mean position of each node's neighbours on the other rank, subgraph members kept together.</summary>
    private static void Sort(Layered graph, List<int> layer, List<int> other, bool usingUp)
    {
        var position = new Dictionary<int, int>();
        for (var i = 0; i < other.Count; i++)
        {
            position[other[i]] = i;
        }

        var own = new Dictionary<int, double>();
        for (var i = 0; i < layer.Count; i++)
        {
            var n = layer[i];
            var neighbours = (usingUp ? graph.Nodes[n].Up : graph.Nodes[n].Down).Where(position.ContainsKey).ToList();
            own[n] = neighbours.Count > 0 ? neighbours.Average(m => position[m]) : i * ((double)Math.Max(1, other.Count) / Math.Max(1, layer.Count));
        }

        var groupKey = layer.Where(n => graph.Nodes[n].Group >= 0).GroupBy(n => graph.Nodes[n].Group).ToDictionary(g => g.Key, g => g.Average(n => own[n]));
        var sorted = layer.Select((n, i) => (n, i))
            .OrderBy(p => graph.Nodes[p.n].Group >= 0 ? groupKey[graph.Nodes[p.n].Group] : own[p.n])
            .ThenBy(p => own[p.n])
            .ThenBy(p => p.i)
            .Select(p => p.n)
            .ToList();
        layer.Clear();
        layer.AddRange(sorted);
    }

    private static int Crossings(Layered graph, List<List<int>> layers)
    {
        var total = 0;
        for (var r = 0; r + 1 < layers.Count; r++)
        {
            var below = new Dictionary<int, int>();
            for (var i = 0; i < layers[r + 1].Count; i++)
            {
                below[layers[r + 1][i]] = i;
            }

            var segments = new List<(int A, int B)>();
            for (var i = 0; i < layers[r].Count; i++)
            {
                foreach (var d in graph.Nodes[layers[r][i]].Down)
                {
                    if (below.TryGetValue(d, out var j))
                    {
                        segments.Add((i, j));
                    }
                }
            }

            for (var a = 0; a < segments.Count; a++)
            {
                for (var b = a + 1; b < segments.Count; b++)
                {
                    if ((segments[a].A - segments[b].A) * (segments[a].B - segments[b].B) < 0)
                    {
                        total++;
                    }
                }
            }
        }

        return total;
    }

    // ---- Positions ------------------------------------------------------------------------------------------------

    private static void Place(Layered graph, List<List<int>> layers, double groupGap)
    {
        double Separation(int a, int b)
        {
            var na = graph.Nodes[a];
            var nb = graph.Nodes[b];
            var both = na.IsReal && nb.IsReal;
            var gap = both ? NodeGap : DummyGap;
            if (na.Group != nb.Group && (na.Group >= 0 || nb.Group >= 0))
            {
                gap += groupGap;
            }

            return ((na.Breadth + nb.Breadth) / 2) + gap;
        }

        foreach (var layer in layers)
        {
            var x = 0.0;
            for (var i = 0; i < layer.Count; i++)
            {
                if (i > 0)
                {
                    x += Separation(layer[i - 1], layer[i]);
                }

                graph.Nodes[layer[i]].X = x;
            }

            foreach (var n in layer)
            {
                graph.Nodes[n].X -= x / 2;
            }
        }

        for (var round = 0; round < 10; round++)
        {
            var down = round % 2 == 0;
            var both = round >= 8;
            for (var k = 0; k < layers.Count; k++)
            {
                var layer = layers[down ? k : layers.Count - 1 - k];
                if (layer.Count == 0)
                {
                    continue;
                }

                var targets = new double[layer.Count];
                var weights = new double[layer.Count];
                var offsets = new double[layer.Count];
                for (var i = 0; i < layer.Count; i++)
                {
                    var node = graph.Nodes[layer[i]];
                    IEnumerable<int> neighbours = both ? node.Up.Concat(node.Down) : down ? node.Up : node.Down;
                    var list = neighbours.ToList();
                    var desired = list.Count > 0 ? list.Average(m => graph.Nodes[m].X) : node.X;
                    offsets[i] = i == 0 ? 0 : offsets[i - 1] + Separation(layer[i - 1], layer[i]);
                    targets[i] = desired - offsets[i];
                    weights[i] = list.Count == 0 ? 0.2 : node.IsReal ? 1 : 2;
                }

                var fit = Isotonic(targets, weights);
                for (var i = 0; i < layer.Count; i++)
                {
                    graph.Nodes[layer[i]].X = fit[i] + offsets[i];
                }
            }
        }
    }

    /// <summary>The least-squares non-decreasing fit of <paramref name="targets"/> (pool adjacent violators).</summary>
    internal static double[] Isotonic(double[] targets, double[] weights)
    {
        var values = new List<double>();
        var mass = new List<double>();
        var counts = new List<int>();
        for (var i = 0; i < targets.Length; i++)
        {
            values.Add(targets[i]);
            mass.Add(weights[i]);
            counts.Add(1);
            while (values.Count > 1 && values[^2] > values[^1])
            {
                var w = mass[^2] + mass[^1];
                var v = w > 0 ? ((values[^2] * mass[^2]) + (values[^1] * mass[^1])) / w : (values[^2] + values[^1]) / 2;
                var c = counts[^2] + counts[^1];
                values.RemoveAt(values.Count - 1);
                mass.RemoveAt(mass.Count - 1);
                counts.RemoveAt(counts.Count - 1);
                values[^1] = v;
                mass[^1] = w;
                counts[^1] = c;
            }
        }

        var fit = new double[targets.Length];
        var at = 0;
        for (var b = 0; b < values.Count; b++)
        {
            for (var k = 0; k < counts[b]; k++)
            {
                fit[at++] = values[b];
            }
        }

        return fit;
    }

    private static void Depths(Layered graph, List<List<int>> layers, double rankGap)
    {
        var top = 0.0;
        foreach (var layer in layers)
        {
            var thickness = layer.Count == 0 ? 0 : layer.Max(n => graph.Nodes[n].Depth);
            foreach (var n in layer)
            {
                graph.Nodes[n].Y = top + (thickness / 2);
            }

            top += thickness + (rankGap / 2);
        }
    }

    // ---- Lines ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// A smooth curve through the points as a chain of cubic segments (start, control, control, end, …): Catmull-Rom
    /// through the waypoints, with the ends leaving along the chart's direction when the line runs that way.
    /// </summary>
    private static List<Point> Curve(List<Point> points, Vector axis)
    {
        if (points.Count == 2)
        {
            var span = points[1] - points[0];
            var along = (span.X * axis.X) + (span.Y * axis.Y);
            if (along <= 1)
            {
                return [points[0], points[0], points[1], points[1]];
            }

            return [points[0], points[0] + (axis * along * 0.45), points[1] - (axis * along * 0.45), points[1]];
        }

        var result = new List<Point> { points[0] };
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var before = i > 0 ? points[i - 1] : points[i] - (points[i + 1] - points[i]);
            var after = i + 2 < points.Count ? points[i + 2] : points[i + 1] + (points[i + 1] - points[i]);
            result.Add(points[i] + ((points[i + 1] - before) / 6));
            result.Add(points[i + 1] - ((after - points[i]) / 6));
            result.Add(points[i + 1]);
        }

        return result;
    }

    private static void SelfLoop(SceneBuilder scene, FlowNode node, Rect box, FlowEdge edge, List<Item> labels)
    {
        var right = box.Right;
        var top = box.Center.Y - (box.Height / 4);
        var bottom = box.Center.Y + (box.Height / 4);
        var reach = 26.0;
        var start = ShapeGeometry.Clip(node.Shape, box, new Point(right + 10, top));
        var end = ShapeGeometry.Clip(node.Shape, box, new Point(right + 10, bottom));
        var curve = new List<Point>
        {
            start, start + new Vector(reach, -10), new Point(right + reach, box.Center.Y - 4), new Point(right + reach, box.Center.Y),
            new Point(right + reach, box.Center.Y + 4), end + new Vector(reach, 10), end,
        };
        scene.Add(new LineItem(curve, Ink.Line, edge.Line, edge.Start, edge.End, Curved: true));
        if (!string.IsNullOrEmpty(edge.Label))
        {
            var size = scene.Text(edge.Label, TextStyle.Small, LabelWidth * 0.8);
            var at = new Rect(right + reach + 6, box.Center.Y - (size.Height / 2), size.Width, size.Height);
            labels.Add(new ShapeItem(NodeShape.Rect, at.Inflate(new Thickness(4, 1)), Ink.Background, Ink.None, Radius: 3));
            labels.Add(new TextItem(edge.Label, at, Ink.Muted, TextStyle.Small));
        }
    }

    // ---- Subgraphs ------------------------------------------------------------------------------------------------

    /// <summary>Each node's outermost subgraph, or -1.</summary>
    private static int[] TopGroups(FlowChart chart, Dictionary<string, int> index)
    {
        var top = Enumerable.Repeat(-1, chart.Nodes.Count).ToArray();
        var ids = chart.Groups.Select((g, i) => (g.Id, i)).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
        for (var g = 0; g < chart.Groups.Count; g++)
        {
            var outer = g;
            var guard = 0;
            while (chart.Groups[outer].Parent is { } parent && ids.TryGetValue(parent, out var p) && guard++ < 64)
            {
                outer = p;
            }

            foreach (var id in chart.Groups[g].Nodes)
            {
                top[index[id]] = outer;
            }
        }

        return top;
    }

    /// <summary>Frames around subgraphs, outer ones first so inner ones are drawn over them.</summary>
    private static List<(Rect Box, string Label)> Frames(FlowChart chart, Dictionary<string, int> index, List<Rect> boxes, double titleHeight)
    {
        var frames = new Dictionary<int, Rect>();
        var depth = new Dictionary<int, int>();
        var ids = chart.Groups.Select((g, i) => (g.Id, i)).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
        int Depth(int g)
        {
            var d = 0;
            while (chart.Groups[g].Parent is { } parent && ids.TryGetValue(parent, out var p) && d < 64)
            {
                g = p;
                d++;
            }

            return d;
        }

        foreach (var g in Enumerable.Range(0, chart.Groups.Count).OrderByDescending(Depth))
        {
            var group = chart.Groups[g];
            var parts = group.Nodes.Select(id => boxes[index[id]]).ToList();
            parts.AddRange(Enumerable.Range(0, chart.Groups.Count)
                .Where(c => frames.ContainsKey(c) && chart.Groups[c].Parent == group.Id)
                .Select(c => frames[c]));
            if (parts.Count == 0)
            {
                continue;
            }

            var box = parts.Aggregate((a, b) => a.Union(b));
            frames[g] = new Rect(box.X - GroupPad, box.Y - GroupPad - titleHeight, box.Width + (2 * GroupPad), box.Height + (2 * GroupPad) + titleHeight);
            depth[g] = Depth(g);
        }

        return frames.OrderBy(f => depth[f.Key]).Select(f => (f.Value, chart.Groups[f.Key].Label)).ToList();
    }

    private sealed class LNode
    {
        public int Node { get; init; }

        public bool IsReal => Node >= 0 || IsLabel;

        public bool IsLabel { get; set; }

        public int Rank { get; set; }

        public int Order { get; set; }

        public int Group { get; init; }

        public double Breadth { get; set; }

        public double Depth { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public List<int> Up { get; } = [];

        public List<int> Down { get; } = [];
    }

    private sealed class Layered
    {
        public List<LNode> Nodes { get; } = [];

        public int Add(LNode node)
        {
            Nodes.Add(node);
            return Nodes.Count - 1;
        }
    }
}
