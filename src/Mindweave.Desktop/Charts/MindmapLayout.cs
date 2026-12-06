using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Lays out a mind map (docs/design/charts.md §5.3): the root in the middle, its branches shared between the right and
/// the left by height, each branch a tree growing outwards in its own colour.
/// </summary>
internal static class MindmapLayout
{
    private const double TextWidth = 170;
    private const double Across = 36;
    private const double Between = 12;

    public static Scene Lay(MindMap chart, SceneBuilder scene)
    {
        var root = Measure(chart.Root, scene, 0);
        var branches = root.Children;
        var total = branches.Sum(b => b.Height + Between);
        var right = new List<Box>();
        var left = new List<Box>();
        var used = 0.0;
        foreach (var branch in branches)
        {
            // Fill the right side first, up to half the height; the left takes the rest.
            if (used + (branch.Height / 2) <= total / 2 || right.Count == 0)
            {
                right.Add(branch);
                used += branch.Height + Between;
            }
            else
            {
                left.Add(branch);
            }
        }

        root.Center = default;
        Stack(right, root, +1);
        Stack(left, root, -1);

        for (var i = 0; i < branches.Count; i++)
        {
            Paint(branches[i], i);
        }

        Draw(scene, root, isRoot: true);
        return scene.Finish(chart.Title);
    }

    private static Box Measure(MindNode node, SceneBuilder scene, int depth)
    {
        var style = depth == 0 ? TextStyle.Title : depth == 1 ? TextStyle.Strong : TextStyle.Normal;
        var text = scene.Text(node.Label, style, TextWidth);
        var size = ShapeGeometry.SizeFor(node.Shape, text);
        if (depth == 0 && node.Shape is NodeShape.Rounded or NodeShape.Rect)
        {
            size = new Size(size.Width + 12, size.Height + 8);
        }

        var box = new Box(node, size, text, style, depth);
        foreach (var child in node.Children)
        {
            box.Children.Add(Measure(child, scene, depth + 1));
        }

        var children = box.Children.Sum(c => c.Height) + (Between * Math.Max(0, box.Children.Count - 1));
        box.Height = Math.Max(size.Height, children);
        return box;
    }

    /// <summary>Places <paramref name="children"/> beside <paramref name="parent"/>, on the side <paramref name="side"/>.</summary>
    private static void Stack(List<Box> children, Box parent, int side)
    {
        var height = children.Sum(c => c.Height) + (Between * Math.Max(0, children.Count - 1));
        var y = parent.Center.Y - (height / 2);
        foreach (var child in children)
        {
            var x = parent.Center.X + (side * ((parent.Size.Width / 2) + (parent.Depth == 0 ? Across + 14 : Across) + (child.Size.Width / 2)));
            child.Center = new Point(x, y + (child.Height / 2));
            child.Side = side;
            Stack(child.Children, child, side);
            y += child.Height + Between;
        }
    }

    private static void Paint(Box box, int series)
    {
        box.Series = series;
        foreach (var child in box.Children)
        {
            Paint(child, series);
        }
    }

    private static void Draw(SceneBuilder scene, Box box, bool isRoot)
    {
        foreach (var child in box.Children)
        {
            var from = new Point(box.Center.X + (child.Side * box.Size.Width / 2), box.Center.Y);
            if (isRoot)
            {
                from = ShapeGeometry.Clip(box.Node.Shape, box.Bounds, child.Center);
            }

            var to = new Point(child.Center.X - (child.Side * child.Size.Width / 2), child.Center.Y);
            var bend = (to.X - from.X) * 0.5;
            scene.Add(new LineItem(
                [from, from + new Vector(bend, 0), to - new Vector(bend, 0), to],
                Ink.Series,
                isRoot ? LineKind.Thick : LineKind.Solid,
                LineEnd.None,
                LineEnd.None,
                Curved: true,
                Series: child.Series));
            Draw(scene, child, isRoot: false);
        }

        var fill = isRoot ? Ink.NodeFill : Ink.SeriesTint;
        var stroke = isRoot ? Ink.NodeStroke : Ink.Series;
        if (box.Node.Shape == NodeShape.Plain)
        {
            scene.Add(new LineItem([box.Bounds.BottomLeft, box.Bounds.BottomRight], stroke, LineKind.Solid, LineEnd.None, LineEnd.None, Series: box.Series));
        }
        else
        {
            scene.Add(new ShapeItem(box.Node.Shape, box.Bounds, fill, stroke, box.Series, Radius: 8));
        }

        var c = box.Center;
        scene.Add(new TextItem(box.Node.Label, new Rect(c.X - (box.Text.Width / 2), c.Y - (box.Text.Height / 2), box.Text.Width, box.Text.Height), Ink.Text, box.Style));
    }

    private sealed class Box(MindNode node, Size size, Size text, TextStyle style, int depth)
    {
        public MindNode Node { get; } = node;

        public Size Size { get; } = size;

        public Size Text { get; } = text;

        public TextStyle Style { get; } = style;

        public int Depth { get; } = depth;

        public List<Box> Children { get; } = [];

        public double Height { get; set; }

        public Point Center { get; set; }

        public int Side { get; set; }

        public int Series { get; set; }

        public Rect Bounds => new(Center.X - (Size.Width / 2), Center.Y - (Size.Height / 2), Size.Width, Size.Height);
    }
}
