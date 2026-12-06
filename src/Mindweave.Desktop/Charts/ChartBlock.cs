using LiveMarkdown.Avalonia;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Mindweave.Desktop.Charts;

/// <summary>
/// A complete fenced block marked <c>mermaid</c> (architecture §15.15). It is still a <see cref="FencedCodeBlock"/>, so
/// its source span, anchors, the share page and every other reader of the document see an ordinary code block; only the
/// renderer draws it as a chart.
/// </summary>
public sealed class ChartBlock : FencedCodeBlock
{
    public ChartBlock()
        : base(null!)
    {
    }
}

/// <summary>
/// Turns each closed <c>mermaid</c> fence into a <see cref="ChartBlock"/> on every parse of the shared pipeline, as
/// <see cref="Markdown.DisplayMathExtension"/> does for formulas. A fence still being written stays a code block, so a
/// streaming answer shows the text until the block is complete (requirements §10.4.7 rule 3).
/// </summary>
public sealed class ChartExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        pipeline.DocumentProcessed -= Promote;
        pipeline.DocumentProcessed += Promote;
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <summary>True for a fence marked <c>mermaid</c>, the way models and Mermaid's own tools write it.</summary>
    internal static bool IsMermaid(FencedCodeBlock block) =>
        string.Equals(block.Info?.Trim(), "mermaid", StringComparison.OrdinalIgnoreCase);

    private static void Promote(MarkdownDocument document)
    {
        foreach (var fence in document.Descendants<FencedCodeBlock>().Where(f => f is not ChartBlock && !f.IsOpen && IsMermaid(f)).ToList())
        {
            if (fence.Parent is not { } parent)
            {
                continue;
            }

            var chart = Copy(fence, new ChartBlock());
            var index = parent.IndexOf(fence);
            parent.RemoveAt(index);
            parent.Insert(index, chart);
        }
    }

    /// <summary>The block as an ordinary fenced code block, for the node that shows its text.</summary>
    internal static FencedCodeBlock PlainCopy(ChartBlock block) => Copy(block, new FencedCodeBlock(null!));

    private static T Copy<T>(FencedCodeBlock fence, T copy)
        where T : FencedCodeBlock
    {
        copy.Info = fence.Info;
        copy.Arguments = fence.Arguments;
        copy.FencedChar = fence.FencedChar;
        copy.OpeningFencedCharCount = fence.OpeningFencedCharCount;
        copy.ClosingFencedCharCount = fence.ClosingFencedCharCount;
        copy.Line = fence.Line;
        copy.Column = fence.Column;
        copy.Span = fence.Span;
        copy.IsOpen = false;
        copy.IndentCount = fence.IndentCount;
        copy.Lines = fence.Lines;
        return copy;
    }
}

/// <summary>
/// Draws a <see cref="ChartBlock"/> with a <see cref="ChartView"/>. The block's text is shown by LiveMarkdown's own code
/// block node, fed a plain copy of the block, so the text reads, selects and anchors exactly as any code block does.
/// </summary>
public sealed class ChartBlockNode : BlockNode<ChartBlock>
{
    private readonly CodeBlockNode _text = new();
    private readonly ChartView _view;

    public ChartBlockNode()
    {
        _view = new ChartView(_text.Control);
    }

    public override Avalonia.Controls.Control Control => _view;

    protected override bool UpdateCore(DocumentNode documentNode, ChartBlock block, in ObservableStringBuilderChangedEventArgs change, CancellationToken cancellationToken)
    {
        _text.Update(documentNode, ChartExtension.PlainCopy(block), in change, cancellationToken);
        _view.Show(block);
        return true;
    }
}
