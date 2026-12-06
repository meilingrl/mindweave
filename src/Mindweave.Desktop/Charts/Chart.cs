namespace Mindweave.Desktop.Charts;

/// <summary>
/// A chart read from Mermaid text (requirements §10.4.7, docs/design/charts.md): what to draw, without positions. Only the
/// kinds the app draws exist; anything else is a <see cref="ChartError"/>.
/// </summary>
internal abstract record Chart(string? Title);

/// <summary>Why a Mermaid block is shown as its text.</summary>
internal enum ChartProblem
{
    /// <summary>The block has no diagram in it.</summary>
    Empty,

    /// <summary>A kind of Mermaid diagram the app does not draw (<see cref="ChartError.Detail"/> names it).</summary>
    Kind,

    /// <summary>A line the reader does not understand (<see cref="ChartError.Line"/>).</summary>
    Syntax,

    /// <summary>More than the app lays out (docs/design/charts.md §4).</summary>
    TooLarge,
}

/// <summary>A block that is not drawn, and why.</summary>
/// <param name="Line">The 1-based line of the block, for <see cref="ChartProblem.Syntax"/>.</param>
internal sealed record ChartError(ChartProblem Problem, int Line = 0, string? Detail = null);

// ---- Flowchart ----------------------------------------------------------------------------------------------------

internal enum FlowDirection
{
    TopDown,
    BottomUp,
    LeftRight,
    RightLeft,
}

internal enum NodeShape
{
    Rect,
    Rounded,
    Stadium,
    Subroutine,
    Cylinder,
    Circle,
    DoubleCircle,
    Asymmetric,
    Diamond,
    Hexagon,
    Parallelogram,
    ParallelogramAlt,
    Trapezoid,
    TrapezoidAlt,

    /// <summary>Mind maps only: a cloud.</summary>
    Cloud,

    /// <summary>Mind maps only: a bang (a jagged burst), drawn as a hexagon-like star.</summary>
    Bang,

    /// <summary>Mind maps only: text with a line under it and no box.</summary>
    Plain,
}

internal enum LineKind
{
    Solid,
    Dotted,
    Thick,
    Invisible,
}

internal enum LineEnd
{
    None,
    Arrow,
    Circle,
    Cross,

    /// <summary>Sequence diagrams: an open arrow head (an asynchronous message).</summary>
    Open,
}

internal sealed record FlowNode(string Id, string Label, NodeShape Shape);

/// <param name="Length">How many ranks the edge spans at least (extra dashes in Mermaid make it longer).</param>
internal sealed record FlowEdge(string From, string To, string? Label, LineKind Line, LineEnd Start, LineEnd End, int Length);

/// <summary>A subgraph: a framed group of nodes.</summary>
internal sealed record FlowGroup(string Id, string Label, IReadOnlyList<string> Nodes, string? Parent);

internal sealed record FlowChart(string? Title, FlowDirection Direction, IReadOnlyList<FlowNode> Nodes, IReadOnlyList<FlowEdge> Edges, IReadOnlyList<FlowGroup> Groups)
    : Chart(Title);

// ---- Sequence diagram ---------------------------------------------------------------------------------------------

internal sealed record Participant(string Id, string Label, bool IsActor);

internal abstract record SequenceStep;

/// <param name="Dashed">A reply (<c>--&gt;&gt;</c>) rather than a call.</param>
internal sealed record SequenceMessage(int From, int To, string Text, bool Dashed, LineEnd End, bool BothEnds) : SequenceStep;

internal enum NotePlace
{
    LeftOf,
    RightOf,
    Over,
}

internal sealed record SequenceNote(int First, int Last, NotePlace Place, string Text) : SequenceStep;

/// <summary>The start of a <c>loop</c>, <c>alt</c>, <c>opt</c>, <c>par</c>, <c>critical</c>, <c>break</c> or <c>rect</c> block.</summary>
internal sealed record SequenceBlockStart(string Keyword, string Text) : SequenceStep;

/// <summary>An <c>else</c>, <c>and</c> or <c>option</c> line: a new part of the open block.</summary>
internal sealed record SequenceBlockPart(string Text) : SequenceStep;

internal sealed record SequenceBlockEnd : SequenceStep;

internal sealed record SequenceChart(string? Title, IReadOnlyList<Participant> Participants, IReadOnlyList<SequenceStep> Steps, bool Numbered) : Chart(Title);

// ---- Mind map -----------------------------------------------------------------------------------------------------

internal sealed record MindNode(string Label, NodeShape Shape, IReadOnlyList<MindNode> Children);

internal sealed record MindMap(string? Title, MindNode Root) : Chart(Title);

// ---- Timeline -----------------------------------------------------------------------------------------------------

internal sealed record TimePeriod(string Label, IReadOnlyList<string> Events, int Section);

internal sealed record Timeline(string? Title, IReadOnlyList<string> Sections, IReadOnlyList<TimePeriod> Periods) : Chart(Title);

// ---- Pie ----------------------------------------------------------------------------------------------------------

internal sealed record PieSlice(string Label, double Value);

internal sealed record PieChart(string? Title, IReadOnlyList<PieSlice> Slices, bool ShowValues) : Chart(Title);

// ---- Bar and line (xychart) ---------------------------------------------------------------------------------------

internal sealed record XySeries(bool IsBar, string? Name, IReadOnlyList<double> Values);

/// <param name="Categories">The x-axis labels; for a numeric x-axis, the values spread evenly between its ends.</param>
/// <param name="YMin">The y-axis's lower end when the text sets one.</param>
internal sealed record XyChart(
    string? Title,
    bool Horizontal,
    string? XTitle,
    IReadOnlyList<string> Categories,
    string? YTitle,
    double? YMin,
    double? YMax,
    IReadOnlyList<XySeries> Series) : Chart(Title);
