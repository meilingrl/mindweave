using Mindweave.Application.Conversations;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Recaps (requirements v0.46 §10.10): the Settings switch, a dot's recap in the network details, the mark of questions left open.
public static partial class UiText
{
    // Settings (设置 › 通知与建议, beside 自动准备推荐): requirements v0.33 §10.10 common rules and §9.4.
    public static string WriteRecaps => T("Write recaps automatically", "自动写回顾");
    public static string RecapsCost => T("May cost a little.", "可能产生少量费用。");
    public static string RecapsHint => T(
        "The model writes a short recap of a conversation: one or two key points and up to two questions left open. It shows in the conversation’s details in Mindweave, on its entry under the answer it branched from, and its questions on the new exploration page. This may cost a little. With it off, no new recap is written; those already written stay.",
        "模型为会话写一份简短回顾：一两条要点和最多两个未解决的问题，显示在 Mindweave 中这个会话的详情里、它在来源回答下的入口上，问题也会列在新探索页。可能产生少量费用。关闭后不再写新回顾，已写的保留。");
    public static string RecapsSaveFailed => T(
        "Couldn’t save the recap setting. It still applies until you quit.",
        "回顾设置未能保存，本次运行中仍然有效。");

    // The details of a selected dot (requirements v0.33 §10.10.4) and the legend.
    public static string RecapHeading => T("Recap", "回顾");

    // The summary network's filter (requirements §10.10.4): how many dots it keeps.
    public static string RecapFilter(int count) => T($"With recaps ({count})", $"有回顾 ({count})");

    public static string RecapFilterTip => T("Fade the dots without a recap", "淡化没有回顾的点");

    // A recap on request (requirements §10.10.8): the action, what it says while it runs, and why nothing came.
    public static string WriteRecap => T("Write a recap", "写回顾");

    public static string WriteRecapTip => T("Write a recap of this conversation now", "现在为这段会话写回顾");

    public static string RecapWriting => T("Writing a recap…", "正在写回顾…");

    public static string RecapUpToDate => T("The recap is up to date.", "回顾已是最新。");

    public static string RecapWritten => T("Recap written.", "回顾已写好。");

    public static string RecapAnswerRunning => T("An answer is still running. Write the recap once it has finished.", "回答还在进行，完成后再写回顾。");

    public static string RecapNotWritten(RecapRequestOutcome outcome) => outcome.Problem switch
    {
        RecapRequestProblem.UpToDate => RecapUpToDate,
        RecapRequestProblem.NothingToRecap => T("Nothing to recap yet: the conversation has no finished answer.", "还没有可回顾的内容：这段会话还没有完成的回答。"),
        RecapRequestProblem.NotConfigured => T("No model is set up yet. Connect a model to write a recap.", "还没有配置模型，连接模型后才能写回顾。"),
        RecapRequestProblem.StoragePaused => RowStoragePaused,
        RecapRequestProblem.Failed when outcome.Error is { } fixable && TransientResult.FixedInSettings(fixable)
            => T($"Couldn’t write the recap: {ErrorKind(fixable)}. {FailureAdvice(fixable)}", $"没能写回顾：{ErrorKind(fixable)}。{FailureAdvice(fixable)}"),
        RecapRequestProblem.Failed when outcome.Error is { } kind => T($"Couldn’t write the recap: {ErrorKind(kind)}.", $"没能写回顾：{ErrorKind(kind)}。"),
        RecapRequestProblem.Unusable => T("The answer had no usable key point. Try again.", "回答里没有可用的要点，请重试。"),
        RecapRequestProblem.MovedOn => T("A new answer came while it was being written. Write it again.", "写的时候会话有了新回答，请再写一次。"),
        _ => RecapNotWrittenAtAll,
    };
    public static string RecapNotWrittenAtAll => T("Couldn’t write the recap. Try again.", "没能写回顾，请重试。");
    public static string WriteRecapAgainName => T("Write the recap again", "重新写回顾");
    public static string RecapCaption => T("Written by AI; not a summary.", "由 AI 写成，不是总结。");
    public static string RecapOlder => T("Written before the latest answers.", "写于最近的回答之前。");
    public static string RecapOpenQuestions(int count) => T($"Questions left open ({count})", $"未解决的问题（{count}）");

    // A question left open is asked in its own conversation (requirements §10.10.3): a click opens it with the question in the input.
    public static string AskOpenQuestionTip => T("Opens its conversation with this question in the input. Nothing is sent.", "打开所在会话，把这个问题放进输入框，不会发送。");
    public static string AskOpenQuestionName(string question, bool mayBeAnswered = false) => mayBeAnswered
        ? T($"Ask in its conversation: {question} (may have been answered since)", $"在所在会话中提问：{question}（之后可能已经回答过）")
        : T($"Ask in its conversation: {question}", $"在所在会话中提问：{question}");

    // A recap older than its conversation keeps its questions listed, said to be perhaps answered (requirements v0.66
    // §10.10.3): on the new exploration page, on a branch's entry and in the network's details. Nothing guesses which.
    public static string MayBeAnsweredSince => T("May have been answered since", "之后可能已经回答过");
    public static string MayBeAnsweredSinceNote => T("May have been answered since.", "之后可能已经回答过。");

    // A branch's entry under the answer it left from (R3): the recap's key points, then its questions in one line.
    public static string RecapPoint(string point) => "· " + point;
    public static string BranchOpenQuestions(IEnumerable<string> questions, bool mayBeAnswered = false) => mayBeAnswered
        ? T("Left open (may have been answered since): " + string.Join("; ", questions), "未解决（之后可能已经回答过）：" + string.Join("；", questions))
        : T("Left open: " + string.Join("; ", questions), "未解决：" + string.Join("；", questions));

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
