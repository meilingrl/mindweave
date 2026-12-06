using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>mindmap</c> text (docs/design/charts.md §3.3): indentation makes the tree.</summary>
internal static partial class MindmapReader
{
    public const int MaxNodes = 200;

    private static readonly (Regex Pattern, NodeShape Shape)[] Shapes =
    [
        (Circle(), NodeShape.Circle),
        (Bang(), NodeShape.Bang),
        (Cloud(), NodeShape.Cloud),
        (Hexagon(), NodeShape.Hexagon),
        (Square(), NodeShape.Rect),
        (Rounded(), NodeShape.Rounded),
    ];

    public static MindMap Read(List<SourceLine> lines, string? title)
    {
        Builder? root = null;
        var stack = new Stack<(int Indent, Builder Node)>();
        var count = 0;
        foreach (var line in lines.Skip(1))
        {
            var text = line.Trimmed;
            if (text.StartsWith("::icon(", StringComparison.Ordinal) || text.StartsWith(":::", StringComparison.Ordinal))
            {
                continue;
            }

            var indent = Indent(line.Text);
            var node = new Builder(Node(ClassSuffix().Replace(text, string.Empty).Trim()));
            ChartTooLargeException.Check(++count, MaxNodes);
            while (stack.Count > 0 && stack.Peek().Indent >= indent)
            {
                stack.Pop();
            }

            if (stack.Count == 0)
            {
                if (root is not null)
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                root = node;
            }
            else
            {
                stack.Peek().Node.Children.Add(node);
            }

            stack.Push((indent, node));
        }

        if (root is null)
        {
            throw new MermaidSyntaxException(lines[0].Number);
        }

        return new MindMap(title, root.Build());
    }

    private static (string Label, NodeShape Shape) Node(string text)
    {
        foreach (var (pattern, shape) in Shapes)
        {
            var m = pattern.Match(text);
            if (m.Success)
            {
                return (MermaidText.Label(m.Groups["text"].Value), shape);
            }
        }

        return (MermaidText.Label(text), NodeShape.Rounded);
    }

    private static int Indent(string line)
    {
        var indent = 0;
        foreach (var c in line)
        {
            if (c == ' ')
            {
                indent++;
            }
            else if (c == '\t')
            {
                indent += 4;
            }
            else
            {
                break;
            }
        }

        return indent;
    }

    private sealed class Builder((string Label, NodeShape Shape) node)
    {
        public List<Builder> Children { get; } = [];

        public MindNode Build() => new(node.Label, node.Shape, Children.Select(c => c.Build()).ToList());
    }

    [GeneratedRegex(@"^[^\s(\[{)]*\(\((?<text>.*)\)\)$")]
    private static partial Regex Circle();

    [GeneratedRegex(@"^[^\s(\[{)]*\)\)(?<text>.*)\(\($")]
    private static partial Regex Bang();

    [GeneratedRegex(@"^[^\s(\[{)]*\)(?<text>.*)\($")]
    private static partial Regex Cloud();

    [GeneratedRegex(@"^[^\s(\[{)]*\{\{(?<text>.*)\}\}$")]
    private static partial Regex Hexagon();

    [GeneratedRegex(@"^[^\s(\[{)]*\[(?<text>.*)\]$")]
    private static partial Regex Square();

    [GeneratedRegex(@"^[^\s(\[{)]*\((?<text>.*)\)$")]
    private static partial Regex Rounded();

    [GeneratedRegex(@"\s*:::[\w\s-]+$")]
    private static partial Regex ClassSuffix();
}
