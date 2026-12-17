using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Views.Pages;

/// <summary>
/// Renders the shown version with the same Markdown pipeline as answers, and reports how far its body has been in
/// view. The position is the scroll offset, saved per version; summaries are not anchored to like answers are.
/// </summary>
public sealed partial class SummaryView : UserControl
{
    private readonly MarkdownRenderer _renderer = new();

    /// <summary>Shows the body as plain text when its formulas or formatting cannot be drawn (D2 §2.5).</summary>
    private readonly RenderGuard _guard;
    private readonly DispatcherTimer _report;
    private SummaryViewModel? _page;
    private string? _restoreLocator;
    private PassageFocus? _passage;

    public SummaryView()
    {
        InitializeComponent();
        _guard = new RenderGuard(_renderer);
        BodyHost.Content = _guard;
        AttachTextColumn();
        ComparisonColumn.SizeChanged += (_, e) => ComparisonColumn.Classes.Set("compact", e.NewSize.Width < 620);
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape && _page is { IsComparing: true, Confirmation: null } page)
            {
                page.CloseComparison();
                CompareCandidate.Focus();
                e.Handled = true;
            }
        };
        _renderer.LinkClick += (_, e) => e.Handled = true;
        _report = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) => Report());
        Scroller.ScrollChanged += (_, _) => _report.Start();
        Scroller.LayoutUpdated += (_, _) => RestoreOnce();

        // The export options close when the export starts; the save dialog takes over from there.
        ExportRunButton.Click += (_, _) => ExportButton.Flyout?.Hide();
    }

    internal MarkdownRenderer Renderer => _renderer;

    /// <summary>The guard around the renderer (tests).</summary>
    internal RenderGuard Guard => _guard;

    /// <summary>How much of the body has been in view, 0–1 (1 when it fits on one screen).</summary>
    internal double Progress =>
        Scroller.Extent.Height <= 0 ? 0 : Math.Clamp((Scroller.Offset.Y + Scroller.Viewport.Height) / Scroller.Extent.Height, 0, 1);

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_page is not null)
        {
            _page.PropertyChanged -= OnPageChanged;
        }

        _page = DataContext as SummaryViewModel;
        FollowTextWidth(_page?.TextWidth);
        if (_page is not null)
        {
            _page.PropertyChanged += OnPageChanged;
            Render();
        }

        base.OnDataContextChanged(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Report();
        _report.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SummaryViewModel.Shown))
        {
            Render();
        }
        else if (e.PropertyName == nameof(SummaryViewModel.Changes))
        {
            ComparisonScroll.Offset = default;
            if (_page?.IsComparing == true)
            {
                _report.Stop();
            }
            else
            {
                if (Motion.Enabled)
                {
                    _ = Motion.Play(Scroller, AppearMotion.Fade);
                }

                _report.Start();
            }
        }
        else if (e.PropertyName == nameof(SummaryViewModel.IsEditing) && _page is { IsEditing: false })
        {
            _report.Start();
        }
    }

    private void Render()
    {
        if (_page?.Shown is not { } version)
        {
            _guard.Show(string.Empty, r => r.DocumentUpdate = null);
            return;
        }

        _guard.Show(version.Body, r => r.DocumentUpdate = new MarkdownDocumentUpdate.Full(AnswerMarkdown.Parse(version.Body)));
        _restoreLocator = _page.ShownLocator;
        _passage = _page.TakePassageFocus();
        Scroller.Offset = default;

        // A short body is fully in view at once; report it so the minimum visible time can start counting.
        _report.Start();
    }

    private void RestoreOnce()
    {
        // A passage a search found: its paragraphs highlighted and in view, instead of the place last read.
        if (_passage is { } passage && SourceAnchors.HighlightRange(_renderer, passage.Start, passage.End, HighlightPaint()) is { } first)
        {
            _passage = null;
            _restoreLocator = null;
            if (SourceAnchors.TopOf(first, Scroller) is { } top)
            {
                Scroller.Offset = new Vector(0, Math.Clamp(Scroller.Offset.Y + top - PassageContext, 0, Math.Max(0, Scroller.Extent.Height - Scroller.Viewport.Height)));
            }

            return;
        }

        if (_restoreLocator is { } locator && Scroller.Extent.Height > Scroller.Viewport.Height &&
            double.TryParse(locator, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
        {
            _restoreLocator = null;
            Scroller.Offset = new Vector(0, Math.Min(y, Scroller.Extent.Height - Scroller.Viewport.Height));
        }
    }

    /// <summary>Room left above a passage brought into view, as for a branch's source.</summary>
    private const double PassageContext = 80;

    private SourceHighlightPaint HighlightPaint() =>
        new(ThemeBrush("SourceHighlight") ?? Avalonia.Media.Brushes.Transparent, ThemeBrush("SourceHighlightText"), ThemeBrush("SourceHighlightMark"));

    private Avalonia.Media.IBrush? ThemeBrush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as Avalonia.Media.IBrush : null;

    private void Report()
    {
        _report.Stop();
        if (_page is { IsEditing: false, IsComparing: false, Shown: not null } page && IsVisible)
        {
            _ = page.ReportProgressAsync(Progress, Scroller.Offset.Y.ToString("0.#", CultureInfo.InvariantCulture));
        }
    }
}
