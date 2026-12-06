using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Preferences;

namespace Mindweave.Desktop.Services;

/// <summary>
/// The zoom in effect (requirements §10.12 items 1–5, architecture §3.6): one scale for every window, set through the
/// application resource <see cref="TransformKey"/> that each window's root content is laid out with. Read from its file
/// when made; put into effect by <see cref="ViewSizesInEffect.Apply"/> before the first window; kept there when changed.
/// </summary>
public sealed class Zoom : ObservableObject
{
    /// <summary>The <see cref="ScaleTransform"/> the root of each window lays its content out with (Views/ZoomBox.cs).</summary>
    public const string TransformKey = "ZoomTransform";

    private readonly IViewSizeChoice _store;
    private int _percent;

    public Zoom(IViewSizeChoice store)
    {
        _store = store;
        _percent = store.ReadZoom();
    }

    /// <summary>One of <see cref="ZoomLevel.Steps"/>.</summary>
    public int Percent => _percent;

    public bool CanZoomIn => _percent < ZoomLevel.Steps[^1];

    public bool CanZoomOut => _percent > ZoomLevel.Steps[0];

    public bool IsDefault => _percent == ZoomLevel.Default;

    /// <summary>Raised after every change made by a key, so the window can show the new percentage briefly (item 4).</summary>
    public event EventHandler? ChangedByKey;

    /// <summary>Completes when the last change has been written (or failed); tests await it.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    public void ZoomIn() => Set(ZoomLevel.In(_percent));

    public void ZoomOut() => Set(ZoomLevel.Out(_percent));

    public void Reset() => Set(ZoomLevel.Default);

    /// <summary>A key (⌘+, ⌘−, ⌘0) changes the zoom: the same change, then the brief percentage, even at an end.</summary>
    internal void ByKey(Action change)
    {
        var before = _percent;
        change();
        if (_percent != before)
        {
            ChangedByKey?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Set(int percent)
    {
        percent = ZoomLevel.Normalize(percent);
        if (percent == _percent)
        {
            return;
        }

        _percent = percent;
        Apply(percent);
        OnPropertyChanged(nameof(Percent));
        OnPropertyChanged(nameof(CanZoomIn));
        OnPropertyChanged(nameof(CanZoomOut));
        OnPropertyChanged(nameof(IsDefault));
        Saving = ViewSizeSaving.After(Saving, () => _store.WriteZoomAsync(percent));
    }

    /// <summary>Puts <paramref name="percent"/> into the application's resources; nothing else is rebuilt.</summary>
    internal static void Apply(int percent)
    {
        if (Avalonia.Application.Current is { } app)
        {
            var scale = percent / 100.0;
            app.Resources[TransformKey] = new ScaleTransform(scale, scale);
        }
    }
}

/// <summary>
/// The text size in effect (requirements §10.12 items 6–9): the reading text of questions, answers, summaries and the
/// input box, and the sizes derived from it with today's proportions, as application resources the styles refer to.
/// </summary>
public sealed class TextSize : ObservableObject
{
    /// <summary>The reading text (questions, answers, summaries, the input box).</summary>
    public const string FontSizeKey = "ReadingFontSize";

    /// <summary>The line height of answer paragraphs and list markers: 24 at 14, chosen 2026-11-21.</summary>
    public const string LineHeightKey = "AnswerLineHeight";

    /// <summary>A display formula: 17 at 14 (s7-ui-polish).</summary>
    public const string FormulaKey = "DisplayFormulaFontSize";

    private readonly IViewSizeChoice _store;
    private int _pixels;

    public TextSize(IViewSizeChoice store)
    {
        _store = store;
        _pixels = store.ReadTextSize();
    }

    /// <summary>One of <see cref="TextSizeLevel.Steps"/>.</summary>
    public int Pixels
    {
        get => _pixels;
        set
        {
            value = TextSizeLevel.Normalize(value);
            if (value == _pixels)
            {
                return;
            }

            _pixels = value;
            Apply(value);
            OnPropertyChanged();
            Saving = ViewSizeSaving.After(Saving, () => _store.WriteTextSizeAsync(value));
        }
    }

    /// <summary>Completes when the last change has been written (or failed); tests await it.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>The resources for <paramref name="pixels"/>, rounded to whole pixels where the default was whole.</summary>
    internal static void Apply(int pixels)
    {
        if (Avalonia.Application.Current is { } app)
        {
            var ratio = pixels / (double)TextSizeLevel.Default;
            app.Resources[FontSizeKey] = (double)pixels;
            app.Resources[LineHeightKey] = Math.Round(24 * ratio);
            app.Resources[FormulaKey] = Math.Round(17 * ratio);
            app.Resources["ReadingEditLineHeight"] = Math.Round(22 * ratio);
            app.Resources["ReadingHeading1FontSize"] = Math.Round(24 * ratio);
            app.Resources["ReadingHeading2FontSize"] = Math.Round(20 * ratio);
            app.Resources["ReadingHeading3FontSize"] = Math.Round(18 * ratio);
            app.Resources["ReadingHeading4FontSize"] = Math.Round(16 * ratio);
        }
    }
}

/// <summary>
/// Puts a session's zoom and text size into the application's resources. They are read when the session is made, which at
/// startup is before Avalonia runs (Program), and the resources belong to the UI thread: so the window applies them, on
/// that thread, before it shows a session's first view (App) and again when a restore replaces the session (MainWindow).
/// </summary>
internal static class ViewSizesInEffect
{
    public static void Apply(IServiceProvider root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Zoom.Apply(root.GetRequiredService<Zoom>().Percent);
        TextSize.Apply(root.GetRequiredService<TextSize>().Pixels);
    }
}

/// <summary>One write after another, so the last change made is the one that stays; a failed write is only logged.</summary>
internal static class ViewSizeSaving
{
    public static async Task After(Task previous, Func<Task<bool>> write)
    {
        await previous.ConfigureAwait(false);
        try
        {
            await write().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A lost size is not worth an error: it stays as it is for this run.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }
}
