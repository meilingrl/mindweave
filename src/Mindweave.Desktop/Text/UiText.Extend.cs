using Mindweave.Application.Recommendations;
using Mindweave.Core.Conversations;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// “延伸” (Extend) in the details of a dot (requirements §10.10.5, return-and-review.md R7).
public static partial class UiText
{
    public static string Extend => T("Extend", "延伸");

    public static string ExtendTip => T(
        "Recommend up to 3 directions beside this dot from its summary or recap; sends one request",
        "按这段会话的总结或回顾，在旁边推荐最多 3 个探索方向，会发一次请求");

    /// <summary>The tip while the dot already has directions beside it: a second 延伸 replaces them.</summary>
    public static string ExtendAgainTip => T(
        "Replace the directions beside this dot with new ones; sends one request",
        "把这段会话旁边的推荐换一批，会发一次请求");

    public static string Extending => T("Recommending directions beside it…", "正在为它推荐探索方向…");

    public static string ExtendAgainName => T("Extend again", "重新延伸");

    /// <summary>The line under the action once directions are beside the dot.</summary>
    public static string ExtendedBeside(int count) => T(
        count == 1 ? "1 direction is recommended beside it." : $"{count} directions are recommended beside it.",
        $"旁边有 {count} 个推荐的探索方向。");

    /// <summary>Why 延伸 brought nothing: its own words where the network's would mislead, else theirs.</summary>
    public static string ExtendProblemText(RecommendationProblem problem, GenerationErrorKind? error) => problem switch
    {
        RecommendationProblem.NoContent => T(
            "This conversation has no summary or recap yet, so there is nothing to extend.",
            "这段会话还没有总结或回顾，没有可延伸的内容。"),
        RecommendationProblem.Empty => T(
            "No usable new directions came back this time. You can try again.",
            "这次没有得到可用的新方向，可以再试一次。"),
        _ => RecommendedNodesProblemText(problem, error),
    };
}
