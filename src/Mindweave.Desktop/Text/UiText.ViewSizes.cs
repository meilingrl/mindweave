using System.Globalization;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Zoom and text size (requirements §10.12): 设置 › 外观 and the brief percentage after a key.
public static partial class UiText
{
    public static string ZoomLabel => T("Zoom", "缩放");
    public static string ZoomOutTip => T("Zoom out (⌘−)", "缩小（⌘−）").Replace("⌘", CommandKeyName, StringComparison.Ordinal);
    public static string ZoomInTip => T("Zoom in (⌘+)", "放大（⌘+）").Replace("⌘", CommandKeyName, StringComparison.Ordinal);
    public static string ZoomReset => T("Actual size", "实际大小");
    public static string ZoomResetTip => T("Back to 100% (⌘0)", "恢复到 100%（⌘0）").Replace("⌘", CommandKeyName, StringComparison.Ordinal);

    public static string ZoomPercent(int percent) => percent.ToString(CultureInfo.InvariantCulture) + "%";

    public static string TextSizeLabel => T("Text size", "正文字号");
    public static string TextSizeSmallerTip => T("Smaller text", "字号减小");
    public static string TextSizeLargerTip => T("Larger text", "字号增大");

    public static string TextSizePixels(int pixels) => T($"{pixels} px", $"{pixels} 像素");

    /// <summary>The sample line under the text size, in the reading text's font.</summary>
    public static string TextSizeSample => T("Branch off from any sentence and come back when you are done.", "从任何一句话分出去追问，问完再回来。");

    /// <summary>⌘ on macOS; Ctrl+ elsewhere, as the shortcut is written there.</summary>
    private static string CommandKeyName => OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
}
