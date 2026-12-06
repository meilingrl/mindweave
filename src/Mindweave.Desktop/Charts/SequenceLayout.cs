using Avalonia;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// Lays out a sequence diagram (docs/design/charts.md §5.2): a column per participant, far enough apart for the widest
/// message between each pair, then one row per message, note and block line, top to bottom. Participants are drawn above
/// and below their lifelines.
/// </summary>
internal static class SequenceLayout
{
    private const double TextWidth = 220;
    private const double ColumnGap = 40;
    private const double MinColumn = 110;
    private const double RowGap = 14;
    private const double SelfWidth = 36;

    public static Scene Lay(SequenceChart chart, SceneBuilder scene)
    {
        var count = chart.Participants.Count;
        var heads = chart.Participants.Select(p => ShapeGeometry.SizeFor(NodeShape.Rect, scene.Text(p.Label, TextStyle.Strong, TextWidth))).ToList();
        var actorHeight = scene.Text("Ag", TextStyle.Normal).Height;
        var headHeight = heads.Max(h => h.Height);
        if (chart.Participants.Any(p => p.IsActor))
        {
            headHeight = Math.Max(headHeight, 34 + actorHeight + 4);
        }

        // Centres of the columns: wide enough for every participant and every message, note and self call between them.
        var need = new double[count, count];
        void Need(int a, int b, double distance)
        {
            if (a > b)
            {
                (a, b) = (b, a);
            }

            need[a, b] = Math.Max(need[a, b], distance);
        }

        for (var i = 0; i + 1 < count; i++)
        {
            Need(i, i + 1, Math.Max(MinColumn, ((heads[i].Width + heads[i + 1].Width) / 2) + ColumnGap));
        }

        var leftRoom = 0.0;
        var rightRoom = 0.0;
        foreach (var step in chart.Steps)
        {
            switch (step)
            {
                case SequenceMessage m when m.From != m.To:
                    Need(m.From, m.To, scene.Text(m.Text, TextStyle.Small, TextWidth).Width + 30);
                    break;
                case SequenceMessage m:
                    var self = scene.Text(m.Text, TextStyle.Small, TextWidth).Width + SelfWidth + 16;
                    if (m.From + 1 < count)
                    {
                        Need(m.From, m.From + 1, self);
                    }
                    else
                    {
                        rightRoom = Math.Max(rightRoom, self);
                    }

                    break;
                case SequenceNote n:
                    var width = scene.Text(n.Text, TextStyle.Small, TextWidth).Width + 20;
                    if (n.Place == NotePlace.Over && n.First == n.Last)
                    {
                        if (n.First > 0)
                        {
                            Need(n.First - 1, n.First, (width / 2) + 50);
                        }

                        if (n.First + 1 < count)
                        {
                            Need(n.First, n.First + 1, (width / 2) + 50);
                        }
                    }
                    else if (n.Place == NotePlace.LeftOf)
                    {
                        if (n.First > 0)
                        {
                            Need(n.First - 1, n.First, width + 24);
                        }
                        else
                        {
                            leftRoom = Math.Max(leftRoom, width + 10);
                        }
                    }
                    else if (n.Place == NotePlace.RightOf)
                    {
                        if (n.First + 1 < count)
                        {
                            Need(n.First, n.First + 1, width + 24);
                        }
                        else
                        {
                            rightRoom = Math.Max(rightRoom, width + 10);
                        }
                    }

                    break;
            }
        }

        var x = new double[count];
        for (var b = 1; b < count; b++)
        {
            for (var a = 0; a < b; a++)
            {
                x[b] = Math.Max(x[b], x[a] + need[a, b]);
            }
        }

        // Rows.
        var y = headHeight + 18;
        var number = 0;
        var frames = new Stack<(double Top, string Keyword, string Text, List<double> Dividers, List<string> Parts, int Lo, int Hi)>();
        var lines = new List<Item>();
        var front = new List<Item>();
        var frameItems = new List<(int Level, List<Item> Items)>();

        void Touch(int a, int b)
        {
            if (frames.Count == 0)
            {
                return;
            }

            var top = frames.Pop();
            frames.Push(top with { Lo = Math.Min(top.Lo, Math.Min(a, b)), Hi = Math.Max(top.Hi, Math.Max(a, b)) });
        }

        foreach (var step in chart.Steps)
        {
            switch (step)
            {
                case SequenceMessage m:
                    {
                        Touch(m.From, m.To);
                        number++;
                        var text = m.Text.Length > 0 ? scene.Text(m.Text, TextStyle.Small, TextWidth) : default;
                        var kind = m.Dashed ? LineKind.Dotted : LineKind.Solid;
                        var label = chart.Numbered ? $"{number}" : null;
                        if (m.From == m.To)
                        {
                            var cx = x[m.From];
                            if (text.Height > 0)
                            {
                                front.Add(new TextItem(m.Text, new Rect(cx + SelfWidth + 8, y, text.Width, text.Height), Ink.Text, TextStyle.Small, TextAlign.Left));
                            }

                            var top = y + Math.Max(0, (text.Height - 20) / 2);
                            lines.Add(new LineItem(
                                [new Point(cx, top), new Point(cx + SelfWidth, top), new Point(cx + SelfWidth, top + 20), new Point(cx + 2, top + 20)],
                                Ink.Text, kind, m.BothEnds ? m.End : LineEnd.None, m.End));
                            if (label is not null)
                            {
                                Number(front, scene, label, new Point(cx, top));
                            }

                            y += Math.Max(text.Height, 20) + RowGap + 6;
                        }
                        else
                        {
                            var x1 = x[m.From];
                            var x2 = x[m.To];
                            if (text.Height > 0)
                            {
                                front.Add(new TextItem(m.Text, new Rect(((x1 + x2) / 2) - (text.Width / 2), y, text.Width, text.Height), Ink.Text, TextStyle.Small));
                            }

                            var lineY = y + text.Height + 5;
                            lines.Add(new LineItem([new Point(x1, lineY), new Point(x2, lineY)], Ink.Text, kind, m.BothEnds ? m.End : LineEnd.None, m.End));
                            if (label is not null)
                            {
                                Number(front, scene, label, new Point(x1, lineY));
                            }

                            y = lineY + RowGap + 4;
                        }

                        break;
                    }

                case SequenceNote n:
                    {
                        Touch(n.First, n.Last);
                        var text = scene.Text(n.Text, TextStyle.Small, TextWidth);
                        var width = text.Width + 20;
                        double left = n.Place switch
                        {
                            NotePlace.LeftOf => x[n.First] - 12 - width,
                            NotePlace.RightOf => x[n.First] + 12,
                            _ when n.First == n.Last => x[n.First] - (width / 2),
                            _ => x[n.First] - 20,
                        };
                        if (n.Place == NotePlace.Over && n.First != n.Last)
                        {
                            width = Math.Max(width, x[n.Last] - x[n.First] + 40);
                            left = ((x[n.First] + x[n.Last]) / 2) - (width / 2);
                        }

                        var box = new Rect(left, y, width, text.Height + 12);
                        front.Add(new ShapeItem(NodeShape.Rect, box, Ink.NoteFill, Ink.NoteStroke, Radius: 3));
                        front.Add(new TextItem(n.Text, new Rect(box.Center.X - (text.Width / 2), box.Y + 6, text.Width, text.Height), Ink.Text, TextStyle.Small));
                        y = box.Bottom + RowGap;
                        break;
                    }

                case SequenceBlockStart b:
                    frames.Push((y, b.Keyword, b.Text, [], [], int.MaxValue, int.MinValue));
                    y += scene.Text("Ag", TextStyle.Small).Height + 14;
                    break;
                case SequenceBlockPart p:
                    {
                        var top = frames.Pop();
                        top.Dividers.Add(y);
                        top.Parts.Add(p.Text);
                        frames.Push(top);
                        y += scene.Text("Ag", TextStyle.Small).Height + 12;
                        break;
                    }

                case SequenceBlockEnd:
                    {
                        var frame = frames.Pop();
                        var level = frames.Count;
                        var lo = frame.Lo == int.MaxValue ? 0 : frame.Lo;
                        var hi = frame.Hi == int.MinValue ? count - 1 : frame.Hi;
                        var inset = 0;
                        var left = x[lo] - 50 + (level * 6) - inset;
                        var right = x[hi] + 50 - (level * 6);
                        if (lo == hi)
                        {
                            right = Math.Max(right, x[hi] + SelfWidth + 60);
                        }

                        var box = new Rect(left, frame.Top, right - left, y - frame.Top + 2);
                        var items = new List<Item> { new ShapeItem(NodeShape.Rect, box, frame.Keyword == "rect" ? Ink.FrameFill : Ink.None, Ink.FrameStroke, Radius: 3) };
                        if (frame.Keyword != "rect")
                        {
                            var tag = scene.Text(frame.Keyword, TextStyle.Small);
                            var tagBox = new Rect(box.X, box.Y, tag.Width + 14, tag.Height + 6);
                            items.Add(new ShapeItem(NodeShape.Rect, tagBox, Ink.FrameFill, Ink.FrameStroke, Radius: 3));
                            items.Add(new TextItem(frame.Keyword, new Rect(tagBox.X + 7, tagBox.Y + 3, tag.Width, tag.Height), Ink.Muted, TextStyle.Small));
                            if (frame.Text.Length > 0)
                            {
                                items.Add(Condition(scene, frame.Text, new Point(tagBox.Right + 8, tagBox.Y + 3), right - tagBox.Right - 16));
                            }
                        }

                        for (var i = 0; i < frame.Dividers.Count; i++)
                        {
                            var at = frame.Dividers[i];
                            items.Add(new LineItem([new Point(box.X, at), new Point(box.Right, at)], Ink.FrameStroke, LineKind.Dotted, LineEnd.None, LineEnd.None));
                            if (frame.Parts[i].Length > 0)
                            {
                                items.Add(Condition(scene, frame.Parts[i], new Point(box.X + 10, at + 4), box.Width - 20));
                            }
                        }

                        frameItems.Add((level, items));
                        y += 12;
                        if (frames.Count > 0)
                        {
                            Touch(lo, hi);
                        }

                        break;
                    }
            }
        }

        var bottom = y + 6;

        // Frames go under the lines; outer frames first.
        foreach (var (_, items) in frameItems.OrderBy(f => f.Level))
        {
            foreach (var item in items)
            {
                scene.Add(item);
            }
        }

        for (var i = 0; i < count; i++)
        {
            scene.Add(new LineItem([new Point(x[i], headHeight), new Point(x[i], bottom)], Ink.Line, LineKind.Dotted, LineEnd.None, LineEnd.None));
        }

        foreach (var item in lines)
        {
            scene.Add(item);
        }

        foreach (var item in front)
        {
            scene.Add(item);
        }

        for (var i = 0; i < count; i++)
        {
            Head(scene, chart.Participants[i], x[i], 0, heads[i], headHeight);
            Head(scene, chart.Participants[i], x[i], bottom, heads[i], headHeight);
        }

        if (leftRoom > 0)
        {
            scene.Add(new ShapeItem(NodeShape.Rect, new Rect(x[0] - (heads[0].Width / 2) - leftRoom, 0, 1, 1), Ink.None, Ink.None));
        }

        if (rightRoom > 0)
        {
            scene.Add(new ShapeItem(NodeShape.Rect, new Rect(x[^1] + rightRoom, 0, 1, 1), Ink.None, Ink.None));
        }

        return scene.Finish(chart.Title);
    }

    private static TextItem Condition(SceneBuilder scene, string text, Point at, double width)
    {
        var bracketed = $"[{text}]";
        var size = scene.Text(bracketed, TextStyle.Small, Math.Max(60, width));
        return new TextItem(bracketed, new Rect(at.X, at.Y, size.Width, size.Height), Ink.Muted, TextStyle.Small, TextAlign.Left);
    }

    private static void Number(List<Item> items, SceneBuilder scene, string label, Point at)
    {
        var size = scene.Text(label, new TextStyle(0.72, true));
        var radius = Math.Max(size.Width, size.Height) / 2 + 2;
        items.Add(new DotItem(at, radius, Ink.Text));
        items.Add(new TextItem(label, new Rect(at.X - (size.Width / 2), at.Y - (size.Height / 2), size.Width, size.Height), Ink.Background, new TextStyle(0.72, true)));
    }

    private static void Head(SceneBuilder scene, Participant participant, double cx, double top, Size size, double height)
    {
        var text = scene.Text(participant.Label, TextStyle.Strong, TextWidth);
        if (participant.IsActor)
        {
            // A stick figure above the name.
            var head = new Point(cx, top + 7);
            scene.Add(new ShapeItem(NodeShape.Circle, new Rect(head.X - 6, head.Y - 6, 12, 12), Ink.NodeFill, Ink.NodeStroke));
            scene.Add(new LineItem([new Point(cx, top + 13), new Point(cx, top + 24)], Ink.NodeStroke, LineKind.Solid, LineEnd.None, LineEnd.None));
            scene.Add(new LineItem([new Point(cx - 9, top + 17), new Point(cx + 9, top + 17)], Ink.NodeStroke, LineKind.Solid, LineEnd.None, LineEnd.None));
            scene.Add(new LineItem([new Point(cx - 8, top + 33), new Point(cx, top + 24), new Point(cx + 8, top + 33)], Ink.NodeStroke, LineKind.Solid, LineEnd.None, LineEnd.None));
            scene.Add(new TextItem(participant.Label, new Rect(cx - (text.Width / 2), top + 36, text.Width, text.Height), Ink.Text, TextStyle.Strong));
            return;
        }

        var box = new Rect(cx - (size.Width / 2), top, size.Width, height);
        scene.Add(new ShapeItem(NodeShape.Rect, box, Ink.NodeFill, Ink.NodeStroke, Radius: 4));
        scene.Add(new TextItem(participant.Label, new Rect(cx - (text.Width / 2), box.Center.Y - (text.Height / 2), text.Width, text.Height), Ink.Text, TextStyle.Strong));
    }
}
