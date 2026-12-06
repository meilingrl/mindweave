namespace Mindweave.Application.Preferences;

/// <summary>The zoom steps, in percent (requirements §10.12 item 2): every window scales as a whole.</summary>
public static class ZoomLevel
{
    public const int Default = 100;

    public static IReadOnlyList<int> Steps { get; } = [80, 90, 100, 110, 125, 150, 175, 200];

    /// <summary>One step larger; the largest stays.</summary>
    public static int In(int percent) => Steps.FirstOrDefault(step => step > percent, Steps[^1]);

    /// <summary>One step smaller; the smallest stays.</summary>
    public static int Out(int percent)
    {
        for (var i = Steps.Count - 1; i >= 0; i--)
        {
            if (Steps[i] < percent)
            {
                return Steps[i];
            }
        }

        return Steps[0];
    }

    /// <summary>A stored value that is not a step means the default.</summary>
    public static int Normalize(int percent) => Steps.Contains(percent) ? percent : Default;
}

/// <summary>The text sizes, in pixels (requirements §10.12 item 7): the reading text only.</summary>
public static class TextSizeLevel
{
    public const int Default = 14;

    public static IReadOnlyList<int> Steps { get; } = [12, 13, 14, 15, 16, 17, 18, 20, 22, 24];

    /// <summary>A stored value that is not a size means the default.</summary>
    public static int Normalize(int pixels) => Steps.Contains(pixels) ? pixels : Default;
}

/// <summary>
/// Zoom and text size, kept on this device outside the database like the interface language (architecture §3.6): known
/// before the first window, not carried by a backup restore, an import or erasing all data. Missing or unreadable means
/// the default.
/// </summary>
public interface IViewSizeChoice
{
    /// <summary>The zoom in percent, one of <see cref="ZoomLevel.Steps"/>.</summary>
    int ReadZoom();

    /// <summary>The text size in pixels, one of <see cref="TextSizeLevel.Steps"/>.</summary>
    int ReadTextSize();

    /// <summary>Whether it was saved; a failure leaves the previous value in place.</summary>
    Task<bool> WriteZoomAsync(int percent);

    /// <summary>Whether it was saved; a failure leaves the previous value in place.</summary>
    Task<bool> WriteTextSizeAsync(int pixels);
}
