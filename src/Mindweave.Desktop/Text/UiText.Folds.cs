using System.Globalization;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Folding branches in the sidebar (requirements §6.1 folding points 6 and 7, D-059): the chevron after a row's title.
public static partial class UiText
{
    /// <summary>The chevron's tooltip on an unfolded row: what a click does.</summary>
    public static string FoldBranches => T("Hide branches", "收起分支");

    /// <summary>
    /// The chevron's tooltip on a folded row: how many conversations it hides, then what among them is running, needs
    /// attention or has a new answer, so the folded row's single mark is spelled out.
    /// </summary>
    public static string UnfoldBranches(int hidden, int answering, int summarizing, int attention, int unread)
    {
        List<string> parts = [FoldedCount(hidden)];
        if (answering > 0)
        {
            parts.Add(FoldedAnswering(answering));
        }

        if (summarizing > 0)
        {
            parts.Add(FoldedSummarizing(summarizing));
        }

        if (attention > 0)
        {
            parts.Add(FoldedAttention(attention));
        }

        if (unread > 0)
        {
            parts.Add(FoldedUnread(unread));
        }

        return string.Join(T(", ", "，"), parts);
    }

    private static string FoldedCount(int count) => T(
        string.Format(Culture, count == 1 ? "Show {0} branch" : "Show {0} branches", count),
        string.Format(CultureInfo.CurrentCulture, "展开 {0} 个分支", count));

    private static string FoldedAnswering(int count) => T(
        string.Format(Culture, "{0} answering", count),
        string.Format(CultureInfo.CurrentCulture, "{0} 个正在回答", count));

    private static string FoldedSummarizing(int count) => T(
        string.Format(Culture, "{0} summarizing", count),
        string.Format(CultureInfo.CurrentCulture, "{0} 个正在总结", count));

    private static string FoldedAttention(int count) => T(
        string.Format(Culture, count == 1 ? "{0} answer incomplete" : "{0} answers incomplete", count),
        string.Format(CultureInfo.CurrentCulture, "{0} 个回答未完成", count));

    private static string FoldedUnread(int count) => T(
        string.Format(Culture, count == 1 ? "{0} new answer" : "{0} new answers", count),
        string.Format(CultureInfo.CurrentCulture, "{0} 个有新回答", count));
}
