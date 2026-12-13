using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Summaries;

/// <summary>
/// The words for what a summary version covers besides its conversation's messages: the branches it covers (§10.10.6)
/// and earlier messages read as context summaries (health check P5-1). The version's label in the app and an exported
/// file's source note both take them from here, so the two say the same (health check 1.0 P9-2). Read in the language of
/// the moment; each follows "覆盖到第 N 条消息 · ", so in English it starts in lower case.
/// </summary>
public static class SummaryCoverageWords
{
    /// <summary>
    /// "含 3 个分支（1 个按总结或回顾读入，1 个已删除）": how many branches, how many went to the model as their summary or
    /// recap, and how many were deleted since.
    /// </summary>
    public static string CoveredBranches(int count, int shortened, int deleted)
    {
        var parts = new List<string>();
        if (shortened > 0)
        {
            parts.Add(T(string.Format(Culture, "{0} read as its summary or recap", shortened), string.Format(Culture, "{0} 个按总结或回顾读入", shortened)));
        }

        if (deleted > 0)
        {
            parts.Add(T(string.Format(Culture, "{0} since deleted", deleted), string.Format(Culture, "{0} 个已删除", deleted)));
        }

        var detail = parts.Count == 0 ? string.Empty : T(" (" + string.Join(", ", parts) + ")", "（" + string.Join("，", parts) + "）");
        return T(
            string.Format(Culture, count == 1 ? "with {0} branch{1}" : "with {0} branches{1}", count, detail),
            string.Format(Culture, "含 {0} 个分支{1}", count, detail));
    }

    /// <summary>The conversation was too long for the summary request: its earlier part was read as context summaries.</summary>
    public static string FromContextSummaries => T("earlier messages read as compressed summaries", "较早的对话按压缩摘要读入");
}
