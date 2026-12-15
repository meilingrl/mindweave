using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.Views.Conversations;

public sealed partial class ConversationView
{
    private CancellationTokenSource? _previewRequest;

    private void AttachSourcePreview()
    {
        var flyout = PreviewSource.Flyout!;
        flyout.Opened += (_, _) => _ = ShowSourceAsync();
        flyout.Closed += (_, _) =>
        {
            _previewRequest?.Cancel();
            SourcePreviewScroll.Content = null;
            SourcePreviewScroll.Offset = default;
        };
        CloseSourcePreview.Click += (_, _) => flyout.Hide();
        DataContextChanged += (_, _) => flyout.Hide();
    }

    private async Task ShowSourceAsync()
    {
        if (DataContext is not ConversationViewModel page)
        {
            return;
        }

        _previewRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _previewRequest = request;
        SourcePreviewPanel.Width = Math.Clamp(Bounds.Width - 48, 220, 584);
        SourcePreviewScroll.MaxHeight = Math.Clamp(Bounds.Height / 2, 100, 310);
        ShowNote(UiText.ReadingSource);
        try
        {
            var result = await page.ReadSourceAsync(request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (result is not { } preview)
            {
                ShowNote(UiText.SourcePreviewUnavailable);
                return;
            }

            var renderer = new MarkdownRenderer();
            renderer.LinkClick += (_, e) => e.Handled = true;
            var guard = new RenderGuard(renderer);
            SourcePreviewScroll.Content = guard;
            guard.Show(preview.Markdown, r => r.DocumentUpdate = new MarkdownDocumentUpdate.Full(AnswerMarkdown.Parse(preview.Markdown)));
            await Dispatcher.UIThread.InvokeAsync(() => SourcePreviewScroll.UpdateLayout(), DispatcherPriority.Loaded);
            request.Token.ThrowIfCancellationRequested();

            // Use exactly the same validation and ink as returning to the source. A similar sentence is never a match.
            var paint = new SourceHighlightPaint(BrushFor("SourceHighlight") ?? Brushes.Transparent,
                BrushFor("SourceHighlightText"), BrushFor("SourceHighlightMark"));
            if (guard.IsPlain || SourceAnchors.LocateSource(preview.Source, preview.Markdown, renderer, paint) is not [var first, ..] ||
                SourceAnchors.TopOf(first, SourcePreviewScroll) is not { } top)
            {
                ShowNote(UiText.SourcePreviewUnavailable);
                return;
            }

            var viewport = SourcePreviewScroll.Viewport.Height;
            var offset = SourcePreviewScroll.Offset.Y + top - (viewport / 3);
            SourcePreviewScroll.Offset = new Vector(0, Math.Clamp(offset, 0, Math.Max(0, SourcePreviewScroll.Extent.Height - viewport)));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // The reader has closed the preview or left the page.
        }
        catch (Exception ex) when (!UiExceptionGuard.IsFatal(ex))
        {
            DesktopLog.Swallowed(ex);
            if (!request.IsCancellationRequested)
            {
                ShowNote(UiText.SourcePreviewUnavailable);
            }
        }
        finally
        {
            if (_previewRequest == request)
            {
                _previewRequest = null;
            }
        }

        void ShowNote(string text) => SourcePreviewScroll.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        IBrush? BrushFor(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
    }
}
