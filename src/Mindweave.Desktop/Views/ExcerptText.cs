using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Views;

/// <summary>
/// An excerpt with the words searched for marked as the jump's highlight is (SourceHighlight), so a found word looks the
/// same in the results and where they lead. Styled as a plain <see cref="TextBlock"/>.
/// </summary>
public sealed class ExcerptText : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<ExcerptPiece>?> PiecesProperty =
        AvaloniaProperty.Register<ExcerptText, IReadOnlyList<ExcerptPiece>?>(nameof(Pieces));

    public IReadOnlyList<ExcerptPiece>? Pieces
    {
        get => GetValue(PiecesProperty);
        set => SetValue(PiecesProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PiecesProperty)
        {
            Build();
        }
    }

    private void Build()
    {
        var inlines = new InlineCollection();
        foreach (var piece in Pieces ?? [])
        {
            var run = new Run(piece.Text);
            if (piece.IsMark)
            {
                run.Bind(TextElement.BackgroundProperty, this.GetResourceObservable("SourceHighlight"));
                run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("SourceHighlightText"));
            }

            inlines.Add(run);
        }

        Inlines = inlines;
    }
}
