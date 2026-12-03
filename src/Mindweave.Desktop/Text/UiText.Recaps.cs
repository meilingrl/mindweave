using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Recaps (requirements v0.33 §10.10): the Settings switch, a dot's recap in the network details, the dashed ring.
public static partial class UiText
{
    // Settings (设置 › 提示, beside 自动准备推荐): requirements v0.33 §10.10 common rules and §9.4.
    public static string WriteRecaps => T("Write recaps automatically", "自动写回顾");
    public static string RecapsCost => T("Sends a conversation’s own messages and its earlier recap; may cost a little.", "会把会话自己的消息和之前的回顾发给模型，可能产生少量费用。");
    public static string RecapsHint => T(
        "When a conversation has rested for a day and a half and holds more questions than most, the model writes a short recap of it: one or two key points and up to two questions left open. It shows in the details of the conversation’s dot. Only that conversation’s own messages and its earlier recap are sent. With it off, no new recap is written; those already written stay.",
        "会话放置一天半以上、且问的问题比多数会话多时，模型会为它写一份简短回顾：一两条要点和最多两个未解决的问题，显示在这个会话圆点的详情里。只发送这个会话自己的消息和之前的回顾。关闭后不再写新回顾，已写的保留。");
    public static string RecapsSaveFailed => T(
        "Couldn’t save the recap setting. It still applies until you quit.",
        "回顾设置未能保存，本次运行中仍然有效。");

    // The details of a selected dot (requirements v0.33 §10.10.4) and the legend.
    public static string RecapHeading => T("Recap", "回顾");
    public static string RecapCaption => T("Written by AI from this conversation: a hint, not a summary.", "AI 根据这段会话写的提示，不是总结。");
    public static string RecapOlder => T("Written before the latest answers.", "写于最近的回答之前。");
    public static string RecapOpenQuestions(int count) => T($"Questions left open ({count})", $"未解决的问题（{count}）");
    public static string LegendOpenRing => T("Small open circle: questions left open", "小空心点：有未解决的问题");
}
