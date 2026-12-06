using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Preferences;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// The zoom and text size rows of 设置 › 外观 (requirements §10.12 items 5 and 8): each a step down, the value and a step
/// up; zoom also returns to 100 percent. A change takes effect at once and is kept on this device.
/// </summary>
public sealed partial class ViewSizesPanel : ViewModelBase, IDisposable
{
    private readonly Zoom _zoom;
    private readonly TextSize _textSize;

    public ViewSizesPanel(Zoom zoom, TextSize textSize)
    {
        ArgumentNullException.ThrowIfNull(zoom);
        ArgumentNullException.ThrowIfNull(textSize);
        _zoom = zoom;
        _textSize = textSize;
        _zoom.PropertyChanged += OnZoomChanged;
        _textSize.PropertyChanged += OnTextSizeChanged;
    }

    public string ZoomText => UiText.ZoomPercent(_zoom.Percent);

    public string TextSizeText => UiText.TextSizePixels(_textSize.Pixels);

    /// <summary>The sample line's size: the chosen one.</summary>
    public double SampleFontSize => _textSize.Pixels;

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => _zoom.ZoomOut();

    private bool CanZoomOut() => _zoom.CanZoomOut;

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => _zoom.ZoomIn();

    private bool CanZoomIn() => _zoom.CanZoomIn;

    [RelayCommand(CanExecute = nameof(CanResetZoom))]
    private void ResetZoom() => _zoom.Reset();

    private bool CanResetZoom() => !_zoom.IsDefault;

    [RelayCommand(CanExecute = nameof(CanTextSmaller))]
    private void TextSmaller() => _textSize.Pixels = Step(-1);

    private bool CanTextSmaller() => _textSize.Pixels > TextSizeLevel.Steps[0];

    [RelayCommand(CanExecute = nameof(CanTextLarger))]
    private void TextLarger() => _textSize.Pixels = Step(+1);

    private bool CanTextLarger() => _textSize.Pixels < TextSizeLevel.Steps[^1];

    private int Step(int by)
    {
        var steps = TextSizeLevel.Steps;
        var index = Math.Max(0, Math.Min(steps.Count - 1, IndexOf(steps, _textSize.Pixels) + by));
        return steps[index];
    }

    private static int IndexOf(IReadOnlyList<int> steps, int value)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] == value)
            {
                return i;
            }
        }

        return IndexOf(steps, TextSizeLevel.Default);
    }

    private void OnZoomChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ZoomText));
        ZoomOutCommand.NotifyCanExecuteChanged();
        ZoomInCommand.NotifyCanExecuteChanged();
        ResetZoomCommand.NotifyCanExecuteChanged();
    }

    private void OnTextSizeChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(TextSizeText));
        OnPropertyChanged(nameof(SampleFontSize));
        TextSmallerCommand.NotifyCanExecuteChanged();
        TextLargerCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _zoom.PropertyChanged -= OnZoomChanged;
        _textSize.PropertyChanged -= OnTextSizeChanged;
    }
}
