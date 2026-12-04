using System.Globalization;
using Mindweave.Application.Quotes;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Quoting from outside (requirements §10.11.1): the box near the pointer, the menu-bar item and its panel, the permission it
// needs, and adding waiting quotes to a composer.
public static partial class UiText
{
    // The box near the pointer
    public static string QuoteBoxHint => T("Return keeps it · Esc discards it", "回车保留 · Esc 放弃");
    public static string QuoteBoxName => T("Quote from another app", "来自其他应用的引用");
    public static string QuoteNotSaved => T(
        "This quote couldn’t be saved, so it isn’t kept. The selection is still in the other app.",
        "这条引用无法保存，没有保留。选中的文字仍在原来的应用中。");
    public static string QuoteListFull => T(
        "20 quotes are already waiting. Send or remove some first.",
        "已有 20 条引用在等待，请先发送或移除一些。");
    public static string NothingSelected(string application) => T(
        $"No selected text could be read from {application}. Select some text and press the shortcut again.",
        $"没能从 {application} 读到选中的文字。请选中文字后再按快捷键。");
    public static string NothingSelectedAnywhere => T(
        "No selected text could be read. Select some text and press the shortcut again.",
        "没能读到选中的文字。请选中文字后再按快捷键。");

    // The permission (macOS accessibility), explained before the system asks
    public static string AccessTitle => T("Allow Mindweave to read selected text", "允许 Mindweave 读取选中的文字");
    public static string AccessBody => T(
        "To quote what you select in another app, macOS needs you to allow Mindweave in System Settings, under Privacy & Security (Accessibility; on newer macOS, Device Control and Data Access). Mindweave reads the selection only when you press the shortcut, and nothing leaves your Mac until you send a question.",
        "要引用你在其他应用中选中的文字，macOS 需要你在系统设置的“隐私与安全性”中允许 Mindweave（“辅助功能”；较新的 macOS 中为“设备控制与数据访问”）。Mindweave 只在你按下快捷键时读取选中的内容，发送提问之前，任何内容都不会离开这台 Mac。");
    public static string AccessAllow => T("Continue…", "继续…");
    public static string AccessOpenSettings => T("Open System Settings", "打开系统设置");
    public static string AccessWaiting => T(
        "Turn on Mindweave in the list, then press the shortcut again. If it is already on and this still appears, Mindweave has changed since it was allowed: remove it from the list with −, then press the shortcut and allow it again.",
        "在列表中打开 Mindweave，然后再按一次快捷键。如果已经打开仍看到这里，说明 Mindweave 在获得允许后有了变化：请用 − 把它从列表中移除，再按快捷键并重新允许。");

    // The menu-bar item
    public static string MenuBarName => "Mindweave";
    public static string MenuQuotesWaiting(int count) => count == 0
        ? T("No quotes waiting", "没有等待中的引用")
        : T(count == 1 ? "1 quote waiting" : $"{count} quotes waiting", $"{count} 条引用等待提问");
    public static string MenuAsk => T("Ask about the quotes…", "就引用提问…");
    public static string MenuOpen => T("Open Mindweave", "打开 Mindweave");
    public static string MenuQuit => T("Quit", "退出");
    public static string MenuShortcut(Shortcut shortcut) => T($"Quote selected text: {ShortcutText(shortcut)}", $"引用选中的文字：{ShortcutText(shortcut)}");
    public static string MenuShortcutTaken(Shortcut shortcut) => T(
        $"{ShortcutText(shortcut)} is used by another app",
        $"{ShortcutText(shortcut)} 已被其他应用占用");

    // The panel
    public static string QuotePanelTitle => T("Ask about quotes", "就引用提问");
    public static string QuotePanelEmpty(Shortcut shortcut) => T(
        $"No quotes are waiting. Select text in any app and press {ShortcutText(shortcut)}.",
        $"没有等待中的引用。在任意应用中选中文字后按 {ShortcutText(shortcut)}。");
    public static string QuoteTargetLabel => T("Ask in", "提问到");
    public static string QuoteTargetNew(string workspace) => T($"A new exploration in {workspace}", $"“{workspace}”中的新探索");
    public static string QuoteTargetOpen(string conversation) => T($"The open conversation: {conversation}", $"当前打开的会话：{conversation}");
    public static string QuoteTargetGone => T(
        "That conversation is no longer there, so the question goes to a new exploration.",
        "该会话已不在，提问将进入新探索。");
    public static string QuoteSendFailed => T("Couldn’t send.", "无法发送。");
    public static string QuotePanelQuestionName => T("Question about the quotes", "关于引用的问题");

    // The composer
    public static string AddWaitingQuotes(int count) => T(
        count == 1 ? "Add 1 quote from outside" : $"Add {count} quotes from outside",
        $"加入 {count} 条外部引用");
    public static string AddWaitingQuotesTip => T(
        "Quotes taken from other apps wait in the menu bar; add them to this question.",
        "从其他应用摘取的引用在菜单栏中等待，可加入这次提问。");

    /// <summary>A shortcut as macOS writes it: ⌃⌥⇧⌘ then the key.</summary>
    public static string ShortcutText(Shortcut shortcut) =>
        string.Concat(
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Control) ? "⌃" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Option) ? "⌥" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Shift) ? "⇧" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Command) ? "⌘" : string.Empty,
            shortcut.Key == "Space" ? T("Space", "空格") : shortcut.Key.ToString(CultureInfo.InvariantCulture));
}
