using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.Views.Conversations;

/// <summary>
/// One set of branch links. Keep them under the answer when text fills the pane. In the space beyond the
/// right-hand grip, line them up with their source passages without changing the width given to the answer.
/// </summary>
public sealed class BranchLayout : Panel
{
    private const double Gutter = 20;

    private Dictionary<BranchEntry, IReadOnlyList<ResolvedSegment>>? _positions;
    private MarkdownDocumentUpdate? _document;
    private BranchEntry? _active;
    private Button? _relatedNote;

    private Underlines? _underlines;
    private Underlines? _emphasis;

    public BranchLayout()
    {
        ActualThemeVariantChanged += (_, _) => RefreshMarks();
        ResourcesChanged += (_, _) => RefreshMarks();
    }

    internal bool InMargin { get; private set; }

    internal double ArrangedHeight { get; private set; }

    internal void Emphasize(BranchEntry entry, bool active)
    {
        if (active || _active == entry)
        {
            _active = active ? entry : null;
            RefreshEmphasis();
        }
    }

    // Pointing to the sentence also identifies its note. Leave presses, drags and the text cursor
    // entirely to the Markdown renderer, including when a selection starts inside a marked sentence.
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_positions is null)
        {
            return;
        }

        if ((e.Source as Visual)?.FindAncestorOfType<MarkdownTextBlock>(includeSelf: true) is { } block &&
            e.GetCurrentPoint(block) is { Properties.IsLeftButtonPressed: false } pointer)
        {
            foreach (var (entry, segments) in _positions)
            {
                foreach (var part in segments)
                {
                    if (part.Block == block && block.GetTextRangeBoundsInControl(part.Start, part.Length).Any(rect => rect.Contains(pointer.Position)))
                    {
                        ShowRelatedNote(entry);
                        return;
                    }
                }
            }
        }

        ShowRelatedNote(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowRelatedNote(null);
    }

    private void ShowRelatedNote(BranchEntry? entry)
    {
        if (entry is null ? _relatedNote is null : entry.Equals(_relatedNote?.DataContext))
        {
            return;
        }

        _relatedNote?.Classes.Remove("source-over");
        _relatedNote = entry is null ? null : Children[1].GetVisualDescendants().OfType<Button>().FirstOrDefault(b => entry.Equals(b.DataContext));
        _relatedNote?.Classes.Add("source-over");
        RefreshEmphasis();
    }

    private void RefreshMarks()
    {
        _underlines?.InvalidateVisual();
        _emphasis?.InvalidateVisual();
    }

    private void RefreshEmphasis()
    {
        if (_emphasis is not null)
        {
            _emphasis.IsVisible = _active is not null || _relatedNote is not null;
            _emphasis.InvalidateVisual();
        }
    }

    private sealed class Underlines(BranchLayout owner, bool emphasis) : Control
    {
        public override void Render(DrawingContext context) => owner.DrawLines(context, emphasis);
    }

    private void DrawLines(DrawingContext context, bool emphasis)
    {
        if (!InMargin || _positions is null || !this.TryFindResource("BranchMark", ActualThemeVariant, out var resource) || resource is not IBrush ink)
        {
            return;
        }

        // An independent stroke leaves return highlights and mouse selections intact.
        var pen = emphasis ? new Pen(ink, 1.5) : new Pen(ink, 1, new DashStyle([2, 2], 0));
        foreach (var (entry, segments) in _positions)
        {
            if (emphasis && _active != entry && !entry.Equals(_relatedNote?.DataContext))
            {
                continue;
            }

            foreach (var segment in segments)
            {
                if (segment.Block.TranslatePoint(default, this) is not { } origin)
                {
                    continue;
                }

                foreach (var rect in segment.Block.GetTextRangeBoundsInControl(segment.Start, segment.Length))
                {
                    var y = Math.Round(origin.Y + rect.Bottom) - 1.5;
                    context.DrawLine(pen, new Point(origin.X + rect.Left, y), new Point(origin.X + rect.Right, y));
                }
            }
        }
    }

    // Relative to the common parent: during arrange, the branch panel's old position may still be below the answer.
    internal double? TopOf(BranchEntry entry) =>
        _positions is not null && _positions.TryGetValue(entry, out var segments) ? SourceAnchors.TopOf(segments[0], this) : null;

    private bool LocatePassages()
    {
        if (Children[0] is not StackPanel body || body.Children.OfType<AnswerView>().FirstOrDefault() is not { IsLayoutCurrent: true } answer ||
            DataContext is not MessageItemViewModel item)
        {
            return false;
        }

        // Rewrapping changes the line boxes, not the text. Reuse validated ranges while the document,
        // its controls and the set of branches are the same. Always measure the boxes again after layout.
        if (_document is not null && ReferenceEquals(_document, answer.Renderer.DocumentUpdate) &&
            _positions is { Count: > 0 } known && item.Branches.Count == known.Count && item.Branches.All(known.ContainsKey) &&
            known.Values.All(parts => parts.All(part => part.Block.IsEffectivelyVisible && answer.Renderer.IsVisualAncestorOf(part.Block))))
        {
            return true;
        }

        ShowRelatedNote(null);
        _document = answer.Renderer.DocumentUpdate;
        _positions ??= [];
        _positions.Clear();
        foreach (var entry in item.Branches)
        {
            if (entry.Source is not { Quote: not null } source || answer.LocateSource(source) is not { Count: > 0 } segments)
            {
                return false;
            }

            _positions[entry] = segments;
        }

        return _positions.Count > 0;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var body = Children[0];
        var notes = Children[1];
        var width = Math.Max(0, availableSize.Width + Margin.Right);
        body.Measure(availableSize.WithWidth(width));
        InMargin = notes.IsVisible && Margin.Right < -Gutter && double.IsFinite(width) && LocatePassages();
        if (!InMargin)
        {
            _positions = null;
            _document = null;
        }

        notes.Measure(availableSize.WithWidth(InMargin ? -Margin.Right - Gutter : width));
        var height = InMargin
            ? Math.Max(body.DesiredSize.Height, notes.DesiredSize.Height)
            : body.DesiredSize.Height + notes.DesiredSize.Height;
        var wanted = InMargin ? availableSize.Width : Math.Max(body.DesiredSize.Width, notes.DesiredSize.Width) - Margin.Right;
        return new Size(wanted, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var body = Children[0];
        var notes = Children[1];
        var width = Math.Max(0, finalSize.Width + Margin.Right);
        body.Arrange(new Rect(0, 0, width, body.DesiredSize.Height));
        ArrangedHeight = finalSize.Height;
        if (InMargin && _underlines is null)
        {
            // Keep the resting dashes still and readable while just the traced sentence fills in.
            _underlines = new Underlines(this, emphasis: false);
            _emphasis = new Underlines(this, emphasis: true) { Name = "BranchEmphasis", IsVisible = false };
            Motion.SetAppear(_emphasis, AppearMotion.Fade);
            AdornerLayer.SetAdorner(this, new Panel { IsHitTestVisible = false, Children = { _underlines, _emphasis } });
            RefreshEmphasis();
        }
        else if (!InMargin && _underlines is not null)
        {
            ShowRelatedNote(null);
            AdornerLayer.SetAdorner(this, null);
            _underlines = null;
            _emphasis = null;
        }

        RefreshMarks();
        notes.Arrange(InMargin
            ? new Rect(width + Gutter, 0, -Margin.Right - Gutter, finalSize.Height)
            : new Rect(0, body.DesiredSize.Height, width, notes.DesiredSize.Height));
        return finalSize;
    }
}

/// <summary>Wrap short links at the foot of the answer. Margin notes follow reading order with room for recaps.</summary>
public sealed class BranchEntriesPanel : WrapPanel
{
    private const double Gap = 6;

    protected override Size MeasureOverride(Size constraint)
    {
        if (this.FindAncestorOfType<BranchLayout>() is not { InMargin: true })
        {
            return base.MeasureOverride(constraint);
        }

        var height = 0d;
        foreach (var child in Children)
        {
            child.Measure(constraint.WithHeight(double.PositiveInfinity));
            height += child.DesiredSize.Height + Gap;
        }

        return new Size(constraint.Width, Math.Max(0, height - Gap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (this.FindAncestorOfType<BranchLayout>() is not { InMargin: true } layout)
        {
            return base.ArrangeOverride(finalSize);
        }

        var inset = layout.ArrangedHeight - finalSize.Height;
        var rows = Children.Select(child =>
        {
            var top = child.DataContext is BranchEntry entry ? layout.TopOf(entry) : null;
            return (Child: child, Wanted: top - inset ?? finalSize.Height);
        }).OrderBy(row => row.Wanted).ToList();

        // Start each note on its line where possible. Reserve room for all later notes before moving this one down.
        var remaining = rows.Sum(row => row.Child.DesiredSize.Height + Gap) - Gap;
        var next = 0d;
        foreach (var (child, wanted) in rows)
        {
            var height = child.DesiredSize.Height;
            var y = Math.Max(next, Math.Min(wanted - 4, finalSize.Height - remaining));
            child.Arrange(new Rect(0, y, finalSize.Width, height));
            next = y + height + Gap;
            remaining -= height + Gap;
        }

        return finalSize;
    }
}
