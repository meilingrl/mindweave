using System.Text.RegularExpressions;

namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>sequenceDiagram</c> text (docs/design/charts.md §3.2).</summary>
internal static partial class SequenceReader
{
    public const int MaxParticipants = 20;
    public const int MaxSteps = 300;

    private static readonly HashSet<string> Blocks = new(StringComparer.Ordinal) { "loop", "alt", "opt", "par", "critical", "break", "rect" };
    private static readonly HashSet<string> Parts = new(StringComparer.Ordinal) { "else", "and", "option" };
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "activate", "deactivate", "accTitle", "accDescr", "destroy", "link", "links", "properties", "details",
    };

    public static SequenceChart Read(List<SourceLine> lines, string? title)
    {
        var participants = new List<Participant>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var steps = new List<SequenceStep>();
        var open = new Stack<bool>(); // true: a block drawn as a frame; false: a box around participants, not drawn
        var numbered = false;

        int Find(string id, int line)
        {
            id = id.Trim();
            if (id.Length == 0)
            {
                throw new MermaidSyntaxException(line);
            }

            if (!index.TryGetValue(id, out var at))
            {
                at = participants.Count;
                participants.Add(new Participant(id, MermaidText.Label(id), false));
                index[id] = at;
                ChartTooLargeException.Check(participants.Count, MaxParticipants);
            }

            return at;
        }

        foreach (var line in lines.Skip(1))
        {
            var text = line.Trimmed.TrimEnd(';');
            var keyword = MermaidText.Keyword(text);
            if (Ignored.Contains(keyword))
            {
                continue;
            }

            switch (keyword)
            {
                case "title":
                    title = MermaidText.Label(MermaidText.Rest(text, keyword).TrimStart(':'));
                    continue;
                case "autonumber":
                    numbered = true;
                    continue;
                case "participant" or "actor":
                    Declare(MermaidText.Rest(text, keyword), keyword == "actor", line.Number);
                    continue;
                case "create":
                    var created = MermaidText.Rest(text, keyword);
                    var kind = MermaidText.Keyword(created);
                    if (kind is not ("participant" or "actor"))
                    {
                        throw new MermaidSyntaxException(line.Number);
                    }

                    Declare(MermaidText.Rest(created, kind), kind == "actor", line.Number);
                    continue;
                case "box":
                    open.Push(false);
                    continue;
                case "end":
                    if (open.Count == 0)
                    {
                        throw new MermaidSyntaxException(line.Number);
                    }

                    if (open.Pop())
                    {
                        steps.Add(new SequenceBlockEnd());
                    }

                    continue;
            }

            if (Blocks.Contains(keyword))
            {
                open.Push(true);
                var label = keyword == "rect" ? string.Empty : MermaidText.Label(MermaidText.Rest(text, keyword));
                steps.Add(new SequenceBlockStart(keyword, label));
            }
            else if (Parts.Contains(keyword))
            {
                if (!open.TryPeek(out var drawn) || !drawn)
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                steps.Add(new SequenceBlockPart(MermaidText.Label(MermaidText.Rest(text, keyword))));
            }
            else if (keyword.Equals("note", StringComparison.OrdinalIgnoreCase))
            {
                var m = NoteLine().Match(text);
                if (!m.Success)
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                var place = m.Groups["place"].Value.ToLowerInvariant() switch
                {
                    "left of" => NotePlace.LeftOf,
                    "right of" => NotePlace.RightOf,
                    _ => NotePlace.Over,
                };
                var who = m.Groups["who"].Value.Split(',');
                if (who.Length > 2 || (who.Length == 2 && place != NotePlace.Over))
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                var first = Find(who[0], line.Number);
                var last = who.Length == 2 ? Find(who[1], line.Number) : first;
                steps.Add(new SequenceNote(Math.Min(first, last), Math.Max(first, last), place, MermaidText.Label(m.Groups["text"].Value)));
            }
            else
            {
                var m = MessageLine().Match(text);
                if (!m.Success)
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                var arrow = m.Groups["arrow"].Value;
                var from = Find(m.Groups["from"].Value, line.Number);
                var to = Find(m.Groups["to"].Value, line.Number);
                var both = arrow.StartsWith("<<", StringComparison.Ordinal);
                var body = both ? arrow[2..] : arrow;
                var end = body.EndsWith(">>", StringComparison.Ordinal) ? LineEnd.Arrow
                    : body.EndsWith('x') ? LineEnd.Cross
                    : body.EndsWith(')') ? LineEnd.Open
                    : LineEnd.None;
                steps.Add(new SequenceMessage(from, to, MermaidText.Label(m.Groups["text"].Value), body.StartsWith("--", StringComparison.Ordinal), end, both));
            }

            ChartTooLargeException.Check(steps.Count, MaxSteps);
        }

        if (open.Count > 0 || participants.Count == 0)
        {
            throw new MermaidSyntaxException(lines[^1].Number);
        }

        return new SequenceChart(title, participants, steps, numbered);

        void Declare(string rest, bool actor, int line)
        {
            var m = Declaration().Match(rest);
            if (!m.Success)
            {
                throw new MermaidSyntaxException(line);
            }

            var id = m.Groups["id"].Value;
            var label = m.Groups["alias"].Success ? MermaidText.Label(m.Groups["alias"].Value) : MermaidText.Label(id);
            var at = Find(id, line);
            participants[at] = new Participant(id, label, actor);
        }
    }

    [GeneratedRegex(@"^(?<id>[^\s@]+?)(?:@\{.*\})?(?:\s+as\s+(?<alias>.+))?$")]
    private static partial Regex Declaration();

    [GeneratedRegex(@"^note\s+(?<place>left of|right of|over)\s+(?<who>[^:]+?)\s*:\s*(?<text>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex NoteLine();

    /// <summary>
    /// <c>A-&gt;&gt;B: text</c>, with the arrows <c>-&gt;</c>, <c>--&gt;</c>, <c>-&gt;&gt;</c>, <c>--&gt;&gt;</c>, <c>-x</c>, <c>--x</c>,
    /// <c>-)</c>, <c>--)</c> and the two-way <c>&lt;&lt;-&gt;&gt;</c>, <c>&lt;&lt;--&gt;&gt;</c>; a <c>+</c> or <c>-</c> before the
    /// receiver (activation) is dropped.
    /// </summary>
    [GeneratedRegex(@"^(?<from>[^\s\-<>+]+?)\s*(?<arrow><<--?>>|--?>>|--?>|--?x|--?\))\s*[+-]?\s*(?<to>[^\s:+\-][^:]*?)\s*(?::\s*(?<text>.*))?$")]
    private static partial Regex MessageLine();
}
