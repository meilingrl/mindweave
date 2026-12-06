using System.Globalization;
using Mindweave.Desktop.Charts;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Charts in answers (requirements §10.4.7, docs/design/charts.md): the tools above a drawn chart and the line under one
// that could not be drawn.
public static partial class UiText
{
    public static string ChartCopy => T("Copy", "复制");

    public static string ChartSaveImage => T("Save as image", "存为图片");

    public static string ChartShowText => T("Show text", "显示文字");

    public static string ChartShowChart => T("Show chart", "显示图表");

    /// <summary>The file name the save panel suggests for a chart without a title.</summary>
    public static string ChartFileName => T("Chart", "图表");

    public static string PngFileType => T("PNG image", "PNG 图像");

    public static string ChartSaveFailed => T("The image could not be saved.", "图片未能保存。");

    /// <summary>The quiet line above a Mermaid block shown as its text: that it could not be drawn, and why.</summary>
    internal static string ChartNotDrawn(ChartProblem? problem, int line, string? kind) => problem switch
    {
        ChartProblem.Empty => T("Not drawn: the diagram is empty.", "未绘制：图是空的。"),
        ChartProblem.Kind => T(
            $"Not drawn: Mindweave does not draw “{kind}” diagrams.",
            $"未绘制：Mindweave 不绘制“{kind}”类型的图。"),
        ChartProblem.Syntax => T(
            $"Not drawn: line {line.ToString(CultureInfo.InvariantCulture)} is not understood.",
            $"未绘制：第 {line.ToString(CultureInfo.InvariantCulture)} 行无法识别。"),
        ChartProblem.TooLarge => T("Not drawn: the diagram is too large.", "未绘制：图太大。"),
        _ => T("Not drawn: something went wrong while drawing it.", "未绘制：绘制时出了问题。"),
    };
}
