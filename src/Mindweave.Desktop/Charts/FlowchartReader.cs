using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>flowchart</c> and <c>graph</c> text (docs/design/charts.md §3.1).</summary>
internal static partial class FlowchartReader
{
    public const int MaxNodes = 150;
    public const int MaxEdges = 300;

    /// <summary>The longest link, in Mermaid's length (<c>--&gt;</c> is 1, each extra dash adds 1), the range Mermaid documents: the layout gives a link twice its length in ranks.</summary>
    public const int MaxLinkLength = 3;

    /// <summary>Statements that only style, name or link a chart, which the app does not take (requirements §10.4.7 rule 1, 2).</summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "style", "classDef", "class", "linkStyle", "click", "accTitle", "accDescr", "direction",
    };

    /// <summary>Node shapes by their opening and closing marks, longest first, so <c>((</c> is tried before <c>(</c>.</summary>
    private static readonly (string Open, string Close, NodeShape Shape)[] Shapes =
    [
        ("(((", ")))", NodeShape.DoubleCircle),
        ("((", "))", NodeShape.Circle),
        ("([", "])", NodeShape.Stadium),
        ("[[", "]]", NodeShape.Subroutine),
        ("[(", ")]", NodeShape.Cylinder),
        ("{{", "}}", NodeShape.Hexagon),
        ("[/", "/]", NodeShape.Parallelogram),
        ("[/", "\\]", NodeShape.Trapezoid),
        ("[\\", "\\]", NodeShape.ParallelogramAlt),
        ("[\\", "/]", NodeShape.TrapezoidAlt),
        (">", "]", NodeShape.Asymmetric),
        ("[", "]", NodeShape.Rect),
        ("(", ")", NodeShape.Rounded),
        ("{", "}", NodeShape.Diamond),
    ];

    public static FlowChart Read(List<SourceLine> lines, string? title)
    {
        var state = new State();
        var header = lines[0];
        var headerParts = MermaidText.SplitOutsideQuotes(header.Trimmed, ';');
        var words = headerParts[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var direction = words.Length > 1 ? DirectionOf(words[1]) ?? throw new MermaidSyntaxException(header.Number) : FlowDirection.TopDown;
        if (words.Length > 2)
        {
            throw new MermaidSyntaxException(header.Number);
        }

        foreach (var statement in headerParts.Skip(1))
        {
            state.Statement(statement.Trim(), header.Number);
        }

        foreach (var line in lines.Skip(1))
        {
            foreach (var statement in MermaidText.SplitOutsideQuotes(line.Trimmed, ';'))
            {
                state.Statement(statement.Trim(), line.Number);
            }
        }

        return state.Finish(title, direction, lines[^1].Number);
    }

    private static FlowDirection? DirectionOf(string word) => word.TrimEnd(';') switch
    {
        "TD" or "TB" => FlowDirection.TopDown,
        "BT" => FlowDirection.BottomUp,
        "LR" => FlowDirection.LeftRight,
        "RL" => FlowDirection.RightLeft,
        _ => null,
    };

    private sealed class State
    {
        private readonly Dictionary<string, FlowNode> _nodes = new(StringComparer.Ordinal);
        private readonly List<string> _order = [];
        private readonly HashSet<string> _shaped = new(StringComparer.Ordinal);
        private readonly List<FlowEdge> _edges = [];
        private readonly List<(string Id, string Label, List<string> Nodes, string? Parent)> _groups = [];
        private readonly Stack<int> _open = new();
        private readonly Dictionary<string, int> _groupOf = new(StringComparer.Ordinal);

        public void Statement(string statement, int line)
        {
            if (statement.Length == 0)
            {
                return;
            }

            var keyword = MermaidText.Keyword(statement);
            if (Ignored.Contains(keyword))
            {
                return;
            }

            if (keyword == "subgraph")
            {
                OpenGroup(MermaidText.Rest(statement, keyword), line);
                return;
            }

            if (keyword == "end" && statement == "end")
            {
                if (_open.Count == 0)
                {
                    throw new MermaidSyntaxException(line);
                }

                _open.Pop();
                return;
            }

            Chain(statement, line);
        }

        public FlowChart Finish(string? title, FlowDirection direction, int lastLine)
        {
            if (_open.Count > 0)
            {
                throw new MermaidSyntaxException(lastLine);
            }

            // A link to a subgraph's name goes to the subgraph: to its first node, or from its last.
            var groupIds = _groups.Where(g => g.Nodes.Count > 0).ToDictionary(g => g.Id, g => g.Nodes, StringComparer.Ordinal);
            var edges = new List<FlowEdge>(_edges.Count);
            foreach (var edge in _edges)
            {
                var from = !_shaped.Contains(edge.From) && groupIds.TryGetValue(edge.From, out var fromGroup) ? fromGroup[^1] : edge.From;
                var to = !_shaped.Contains(edge.To) && groupIds.TryGetValue(edge.To, out var toGroup) ? toGroup[0] : edge.To;
                edges.Add(edge with { From = from, To = to });
            }

            var used = new HashSet<string>(edges.SelectMany(e => new[] { e.From, e.To }), StringComparer.Ordinal);
            var nodes = _order.Where(id => !(groupIds.ContainsKey(id) && !_shaped.Contains(id)) || used.Contains(id)).Select(id => _nodes[id]).ToList();
            if (nodes.Count == 0)
            {
                throw new MermaidSyntaxException(lastLine);
            }

            var kept = nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
            var groups = _groups
                .Select(g => new FlowGroup(g.Id, g.Label, g.Nodes.Where(kept.Contains).ToList(), g.Parent))
                .ToList();
            return new FlowChart(title, direction, nodes, edges, groups);
        }

        private void OpenGroup(string rest, int line)
        {
            string id;
            string label;
            var match = GroupHeader().Match(rest);
            if (rest.Length == 0)
            {
                throw new MermaidSyntaxException(line);
            }

            if (rest.StartsWith('"'))
            {
                label = MermaidText.Label(rest);
                id = $"subgraph-{_groups.Count}";
            }
            else if (match.Success)
            {
                id = match.Groups["id"].Value;
                label = match.Groups["label"].Success ? MermaidText.Label(match.Groups["label"].Value) : id;
            }
            else
            {
                id = rest;
                label = MermaidText.Label(rest);
            }

            _groups.Add((id, label, [], _open.Count > 0 ? _groups[_open.Peek()].Id : null));
            _open.Push(_groups.Count - 1);
        }

        private void Chain(string statement, int line)
        {
            var scan = new Scanner(statement, line);
            var groups = new List<List<string>>();
            var links = new List<Link>();
            while (true)
            {
                groups.Add(NodeGroup(scan));
                scan.SkipSpaces();
                if (scan.AtEnd)
                {
                    break;
                }

                links.Add(ReadLink(scan));
                scan.SkipSpaces();
                if (scan.AtEnd)
                {
                    throw new MermaidSyntaxException(line);
                }
            }

            for (var i = 0; i < links.Count; i++)
            {
                foreach (var from in groups[i])
                {
                    foreach (var to in groups[i + 1])
                    {
                        _edges.Add(new FlowEdge(from, to, links[i].Text, links[i].Kind, links[i].Start, links[i].End, links[i].Length));
                        ChartTooLargeException.Check(_edges.Count, MaxEdges);
                    }
                }
            }
        }

        private List<string> NodeGroup(Scanner scan)
        {
            var ids = new List<string> { Node(scan) };
            while (true)
            {
                var save = scan.Position;
                scan.SkipSpaces();
                if (!scan.Take("&"))
                {
                    scan.Position = save;
                    return ids;
                }

                scan.SkipSpaces();
                ids.Add(Node(scan));
            }
        }

        private string Node(Scanner scan)
        {
            var id = scan.Match(NodeId()) ?? throw new MermaidSyntaxException(scan.Line);
            string? label = null;
            NodeShape? shape = null;
            if (scan.Take("@{"))
            {
                (label, shape) = ShapeData(scan.Until("}") ?? throw new MermaidSyntaxException(scan.Line), scan.Line);
                scan.Take("}");
            }
            else
            {
                foreach (var (open, close, candidate) in Shapes)
                {
                    if (!scan.Peek(open))
                    {
                        continue;
                    }

                    var save = scan.Position;
                    scan.Take(open);
                    if (ShapeText(scan, close) is { } text)
                    {
                        label = text;
                        shape = candidate;
                        break;
                    }

                    scan.Position = save;
                }
            }

            scan.Match(ClassSuffix());
            Define(id, label, shape);
            return id;
        }

        /// <summary>The text up to <paramref name="close"/>, quoted or not; null when <paramref name="close"/> does not follow.</summary>
        private static string? ShapeText(Scanner scan, string close)
        {
            if (scan.Peek("\""))
            {
                var save = scan.Position;
                scan.Take("\"");
                var quoted = scan.Until("\"");
                if (quoted is not null)
                {
                    scan.Take("\"");
                    if (scan.Take(close))
                    {
                        return MermaidText.Label(quoted);
                    }
                }

                scan.Position = save;
            }

            var text = scan.Until(close);
            if (text is null)
            {
                return null;
            }

            scan.Take(close);
            return MermaidText.Label(text);
        }

        private static (string? Label, NodeShape? Shape) ShapeData(string data, int line)
        {
            string? label = null;
            NodeShape? shape = null;
            foreach (var part in MermaidText.SplitOutsideQuotes(data, ','))
            {
                var colon = part.IndexOf(':', StringComparison.Ordinal);
                if (colon < 0)
                {
                    if (part.Trim().Length > 0)
                    {
                        throw new MermaidSyntaxException(line);
                    }

                    continue;
                }

                var key = part[..colon].Trim();
                var value = part[(colon + 1)..].Trim();
                if (key == "label")
                {
                    label = MermaidText.Label(value);
                }
                else if (key == "shape")
                {
                    shape = value switch
                    {
                        "rounded" or "event" => NodeShape.Rounded,
                        "stadium" or "pill" or "terminal" => NodeShape.Stadium,
                        "subroutine" or "subproc" or "fr-rect" or "framed-rectangle" => NodeShape.Subroutine,
                        "cyl" or "cylinder" or "database" or "db" => NodeShape.Cylinder,
                        "circle" or "circ" or "sm-circ" or "small-circle" or "start" => NodeShape.Circle,
                        "dbl-circ" or "double-circle" or "fr-circ" or "stop" => NodeShape.DoubleCircle,
                        "diamond" or "diam" or "decision" or "question" => NodeShape.Diamond,
                        "hex" or "hexagon" or "prepare" => NodeShape.Hexagon,
                        "lean-r" or "lean-right" or "in-out" => NodeShape.Parallelogram,
                        "lean-l" or "lean-left" or "out-in" => NodeShape.ParallelogramAlt,
                        "trap-b" or "trapezoid-bottom" or "priority" => NodeShape.Trapezoid,
                        "trap-t" or "trapezoid-top" or "manual" or "inv-trapezoid" => NodeShape.TrapezoidAlt,
                        "odd" or "flag" => NodeShape.Asymmetric,
                        _ => NodeShape.Rect,
                    };
                }
            }

            return (label, shape);
        }

        private void Define(string id, string? label, NodeShape? shape)
        {
            if (!_nodes.TryGetValue(id, out var node))
            {
                node = new FlowNode(id, id, NodeShape.Rect);
                _order.Add(id);
                ChartTooLargeException.Check(_order.Count, MaxNodes);
                if (_open.Count > 0)
                {
                    _groups[_open.Peek()].Nodes.Add(id);
                    _groupOf[id] = _open.Peek();
                }
            }
            else if (_open.Count > 0 && !_groupOf.ContainsKey(id) && !_groups.Any(g => g.Id == id))
            {
                // A node first named outside any subgraph and then listed in one belongs to it, as in Mermaid.
                _groups[_open.Peek()].Nodes.Add(id);
                _groupOf[id] = _open.Peek();
            }

            if (shape is not null || label is not null)
            {
                _shaped.Add(id);
                node = node with { Label = label ?? node.Label, Shape = shape ?? node.Shape };
            }

            _nodes[id] = node;
        }

        private static Link ReadLink(Scanner scan)
        {
            Link link;
            if (scan.Match(TextLink()) is not null)
            {
                var m = scan.LastMatch!;
                var kind = KindOf(m.Groups["open"].Value);
                var end = m.Groups["e"].Value;
                link = new Link(
                    kind,
                    EndOf(m.Groups["s"].Value),
                    EndOf(end),
                    LengthOf(kind, m.Groups["close"].Value, end),
                    MermaidText.Label(m.Groups["t"].Value));
            }
            else if (scan.Match(PlainLink()) is not null)
            {
                var m = scan.LastMatch!;
                var body = m.Groups["b"].Value;
                var end = m.Groups["e"].Value;
                var kind = KindOf(body);
                link = new Link(kind, EndOf(m.Groups["s"].Value), EndOf(end), LengthOf(kind, body, end), null);
            }
            else
            {
                throw new MermaidSyntaxException(scan.Line);
            }

            ChartTooLargeException.Check(link.Length, MaxLinkLength);
            var save = scan.Position;
            scan.SkipSpaces();
            if (scan.Take("|"))
            {
                var text = scan.Until("|") ?? throw new MermaidSyntaxException(scan.Line);
                scan.Take("|");
                link = link with { Text = MermaidText.Label(text) };
            }
            else
            {
                scan.Position = save;
            }

            return link;
        }

        /// <summary>
        /// A link's length from its line, the closing line of a labelled link included, as Mermaid reads it:
        /// a dotted link counts its dots; any other counts its marks less one, and less one more without an end mark,
        /// so <c>---</c> and <c>-- t ---</c> are 1 as <c>--&gt;</c> is.
        /// </summary>
        private static int LengthOf(LineKind kind, string line, string end) => Math.Max(1, kind switch
        {
            LineKind.Dotted => line.Count(c => c == '.'),
            LineKind.Invisible => line.Length - 2,
            _ => line.Length - (end.Length > 0 ? 1 : 2),
        });

        private static LineKind KindOf(string body) => body switch
        {
            _ when body.StartsWith('~') => LineKind.Invisible,
            _ when body.Contains('.', StringComparison.Ordinal) => LineKind.Dotted,
            _ when body.StartsWith('=') => LineKind.Thick,
            _ => LineKind.Solid,
        };

        private static LineEnd EndOf(string mark) => mark switch
        {
            ">" or "<" => LineEnd.Arrow,
            "o" => LineEnd.Circle,
            "x" => LineEnd.Cross,
            _ => LineEnd.None,
        };
    }

    private sealed record Link(LineKind Kind, LineEnd Start, LineEnd End, int Length, string? Text);

    /// <summary>A cursor over one statement.</summary>
    private sealed class Scanner(string text, int line)
    {
        public int Position { get; set; }

        public int Line { get; } = line;

        public bool AtEnd => Position >= text.Length;

        public Match? LastMatch { get; private set; }

        public void SkipSpaces()
        {
            while (Position < text.Length && char.IsWhiteSpace(text[Position]))
            {
                Position++;
            }
        }

        public bool Peek(string token) => string.CompareOrdinal(text, Position, token, 0, token.Length) == 0;

        public bool Take(string token)
        {
            if (!Peek(token))
            {
                return false;
            }

            Position += token.Length;
            return true;
        }

        /// <summary>The text up to <paramref name="token"/>, leaving the cursor on it; null when it does not occur.</summary>
        public string? Until(string token)
        {
            var at = text.IndexOf(token, Position, StringComparison.Ordinal);
            if (at < 0)
            {
                return null;
            }

            var found = text[Position..at];
            Position = at;
            return found;
        }

        public string? Match(Regex regex)
        {
            var m = regex.Match(text, Position);
            if (!m.Success || m.Index != Position)
            {
                return null;
            }

            LastMatch = m;
            Position += m.Length;
            return m.Value;
        }
    }

    /// <summary>A node name: letters, digits and underscores, with single hyphens or dots inside that do not start a link.</summary>
    [GeneratedRegex(@"\G[\p{L}\p{N}_](?:[\p{L}\p{N}_]|-(?![-.>=])|\.(?![-.]))*")]
    private static partial Regex NodeId();

    [GeneratedRegex(@"\G:::[\w-]+")]
    private static partial Regex ClassSuffix();

    /// <summary><c>-- text --&gt;</c>, <c>== text ==&gt;</c>, <c>-. text .-&gt;</c>.</summary>
    [GeneratedRegex(@"\G(?<s>[<ox])?(?:(?<open>--)\s+(?<t>.+?)\s*(?<close>-{2,})|(?<open>==)\s+(?<t>.+?)\s*(?<close>={2,})|(?<open>-\.)\s+(?<t>.+?)\s*(?<close>\.+-+))(?<e>>|[ox](?=[\s|]|$))?")]
    private static partial Regex TextLink();

    /// <summary><c>--&gt;</c>, <c>---</c>, <c>==&gt;</c>, <c>-.-&gt;</c>, <c>~~~</c>, with ends <c>&lt;</c>, <c>o</c>, <c>x</c>.</summary>
    [GeneratedRegex(@"\G(?<s><|[ox](?=[-=.]))?(?<b>-\.+-|-{2,}|={2,}|~{3,})(?<e>>|[ox](?=[\s|]|$))?")]
    private static partial Regex PlainLink();

    /// <summary><c>id[label]</c> or <c>id label</c> after <c>subgraph</c>.</summary>
    [GeneratedRegex(@"^(?<id>[^\s\[]+)\s*(?:\[(?<label>.*)\])?$")]
    private static partial Regex GroupHeader();
}
