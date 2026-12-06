namespace Mindweave.Desktop.Charts;

/// <summary>Reads <c>timeline</c> text (docs/design/charts.md §3.4): <c>period : event : event</c>, grouped by <c>section</c>.</summary>
internal static class TimelineReader
{
    public const int MaxPeriods = 60;
    public const int MaxEvents = 300;

    public static Timeline Read(List<SourceLine> lines, string? title)
    {
        var sections = new List<string>();
        var periods = new List<(string Label, List<string> Events, int Section)>();
        var events = 0;
        foreach (var line in lines.Skip(1))
        {
            var text = line.Trimmed;
            var keyword = MermaidText.Keyword(text);
            switch (keyword)
            {
                case "title":
                    title = MermaidText.Label(MermaidText.Rest(text, keyword));
                    continue;
                case "section":
                    sections.Add(MermaidText.Label(MermaidText.Rest(text, keyword)));
                    continue;
                case "accTitle" or "accDescr":
                    continue;
            }

            var parts = MermaidText.SplitOutsideQuotes(text, ':');
            var period = parts[0].Trim();
            var happenings = parts.Skip(1).Select(MermaidText.Label).Where(e => e.Length > 0).ToList();
            if (period.Length == 0)
            {
                // ": event" continues the period above.
                if (periods.Count == 0)
                {
                    throw new MermaidSyntaxException(line.Number);
                }

                periods[^1].Events.AddRange(happenings);
            }
            else
            {
                periods.Add((MermaidText.Label(period), happenings, sections.Count - 1));
                ChartTooLargeException.Check(periods.Count, MaxPeriods);
            }

            events += happenings.Count;
            ChartTooLargeException.Check(events, MaxEvents);
        }

        if (periods.Count == 0)
        {
            throw new MermaidSyntaxException(lines[^1].Number);
        }

        return new Timeline(title, sections, periods.Select(p => new TimePeriod(p.Label, p.Events, p.Section)).ToList());
    }
}
