using Mindweave.Application.Preferences;
using Mindweave.Application.Recaps;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Recaps (requirements v0.46 §10.10): the Settings switch, a dot's recap in the network details, the mark of questions left open.
public static partial class UiText
{
    // Settings (设置 › 通知与建议, beside 自动准备推荐): requirements v0.33 §10.10 common rules and §9.4.
    public static string WriteRecaps => T("Write recaps automatically", "自动写回顾");
    public static string RecapsCost => T("Short recaps of your conversations, shown in Mindweave; may cost a little.", "为会话写简短回顾，显示在 Mindweave 中，可能产生少量费用。");
    public static string RecapsHint => T(
        "The model writes a short recap of a conversation: one or two key points and up to two questions left open. It shows in the conversation’s details in Mindweave, on its entry under the answer it branched from, and its questions on the new exploration page. This may cost a little. With it off, no new recap is written; those already written stay.",
        "模型为会话写一份简短回顾：一两条要点和最多两个未解决的问题，显示在 Mindweave 中这个会话的详情里、它在来源回答下的入口上，问题也会列在新探索页。可能产生少量费用。关闭后不再写新回顾，已写的保留。");
    public static string RecapsSaveFailed => T(
        "Couldn’t save the recap setting. It still applies until you quit.",
        "回顾设置未能保存，本次运行中仍然有效。");

    // The details of a selected dot (requirements v0.33 §10.10.4) and the legend.
    public static string RecapHeading => T("Recap", "回顾");
    public static string RecapCaption => T("Written by AI from this conversation: a hint, not a summary.", "AI 根据这段会话写的提示，不是总结。");
    public static string RecapOlder => T("Written before the latest answers.", "写于最近的回答之前。");
    public static string RecapOpenQuestions(int count) => T($"Questions left open ({count})", $"未解决的问题（{count}）");

    // Why a recap was written (requirements §10.10.1, D-060), under its key points: the user's actions in a fixed order, or
    // that the user asked for it; a recap written before reasons were kept says "many questions".
    public static string RecapWhy(RecapReason? reason)
    {
        if (reason is { Asked: true })
        {
            return T("Why: you asked for it", "为什么写：你要求写的");
        }

        if (reason is null || reason.Count == 0)
        {
            return T("Why: many questions", "为什么写：提问较多");
        }

        var parts = new List<string>();
        if (reason.Summarized)
        {
            parts.Add(T("summarized", "已总结"));
        }

        if (reason.Branches > 0)
        {
            parts.Add(T(reason.Branches == 1 ? "1 branch" : $"{reason.Branches} branches", $"分出 {reason.Branches} 个探索"));
        }

        if (reason.CameBack > 0)
        {
            parts.Add(T("came back " + Times(reason.CameBack), $"隔段时间回来 {reason.CameBack} 次"));
        }

        if (reason.Quoted > 0)
        {
            parts.Add(T("quoted " + Times(reason.Quoted), $"在别处引用 {reason.Quoted} 次"));
        }

        return T("Why: ", "为什么写：") + string.Join(" · ", parts);

        static string Times(int n) => n switch { 1 => "once", 2 => "twice", _ => $"{n} times" };
    }

    // A question left open is asked in its own conversation (requirements §10.10.3): a click opens it with the question in the input.
    public static string AskOpenQuestionTip => T("Opens its conversation with this question in the input. Nothing is sent.", "打开所在会话，把这个问题放进输入框，不会发送。");
    public static string AskOpenQuestionName(string question) => T($"Ask in its conversation: {question}", $"在所在会话中提问：{question}");

    // A branch's entry under the answer it left from (R3): the recap's key points, then its questions in one line.
    public static string RecapPoint(string point) => "· " + point;
    public static string BranchOpenQuestions(IEnumerable<string> questions) =>
        T("Left open: " + string.Join("; ", questions), "未解决：" + string.Join("；", questions));

    // The new exploration page (requirements §10.10.3, R4): up to three, above the recommended questions.
    public static string OpenQuestionsHeading => T("Questions left open", "未解决的问题");
    public static string OpenQuestionsListName => T("Questions left open in your conversations", "会话中未解决的问题");
    public static string OpenQuestionFrom(string conversation) => T($"In: {conversation}", $"所在会话：{conversation}");

    // The legend's line for questions left open is also where their mark is chosen (D-056).
    public static string LegendOpenMark(OpenQuestionMark mark) => mark switch
    {
        OpenQuestionMark.SmallCircle => T("Small open circle: questions left open", "小空心点：有未解决的问题"),
        OpenQuestionMark.None => T("Questions left open: not marked", "未解决的问题：不标出"),
        _ => T("Dashed ring: questions left open", "虚线圈：有未解决的问题"),
    };

    public static string OpenMarkMenuName => T("Mark for questions left open", "未解决问题的标记");
    public static string OpenMarkMenuHelp => T(
        "Choose how the network marks a conversation whose recap left questions open. The questions are always in the dot's details.",
        "选择网络中如何标出回顾里有未解决问题的会话。问题总会显示在圆点的详情里。");
    public static string OpenMarkDashedRing => T("Dashed ring", "虚线圈");
    public static string OpenMarkSmallCircle => T("Small open circle", "小空心点");
    public static string OpenMarkNone => T("Don’t show", "不显示");
}
