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
    /// <summary>
    /// What keeping cuts, said in the box before Return: the selection or a picture's recognized text over a quote's limit,
    /// the note over a note's; null when nothing is cut. What is kept ends with a line saying it was cut
    /// (<see cref="Application.Quotes.PendingQuotes.CutLine"/>), within the limit.
    /// </summary>
    public static string? QuoteCut(bool textCut, bool picture, bool noteCut)
    {
        var text = Limit(Core.Conversations.QuoteBlock.MaxText);
        var note = Limit(Core.Conversations.QuoteBlock.MaxNote);
        var textLine = !textCut ? null
            : picture ? T($"The recognized text is over {text} characters: only its first part is kept, ending with a line that says it was cut.", $"识别出的文字超过 {text} 字：只保留前一部分，末尾注明已截断。")
            : T($"The selection is over {text} characters: only its first part is kept, ending with a line that says it was cut.", $"选中的文字超过 {text} 字：只保留前一部分，末尾注明已截断。");
        var noteLine = noteCut ? T($"The note is over {note} characters: only its first part is kept, ending with a line that says it was cut.", $"批注超过 {note} 字：只保留前一部分，末尾注明已截断。") : null;
        return textLine is null ? noteLine : noteLine is null ? textLine : textLine + T(" ", "") + noteLine;

        static string Limit(int count) => count.ToString("N0", CultureInfo.InvariantCulture);
    }

    public static string NothingSelected(string application) => T(
        $"No selected text could be read from {application}. Select some text and press the shortcut again.",
        $"没能从 {application} 读到选中的文字。请选中文字后再按快捷键。");
    public static string NothingSelectedAnywhere => T(
        "No selected text could be read. Select some text and press the shortcut again.",
        "没能读到选中的文字。请选中文字后再按快捷键。");

    // A picture of the screen (when no selected text could be read)
    public static string PictureRecognizing => T("Recognizing text…", "正在识别文字…");
    public static string PictureNoText => T("No text was recognized in the picture.", "图片中没有识别出文字。");
    /// <summary>
    /// Where a picture came from: the application and window that were in front, unless it names none (the screen, or the
    /// clipboard for a pasted one; <see cref="QuoteSources"/>), in the language of the moment whatever it was kept in.
    /// </summary>
    public static string PictureSourceLine(Core.Conversations.QuoteSource from) => QuoteSources.IsScreen(from) ? T("Screen picture", "屏幕图片")
        : QuoteSources.IsClipboard(from) ? T("Screen picture from the clipboard", "屏幕图片，来自 剪贴板")
        : from.Window is { } window ? T($"Screen picture from {from.Application}, “{window}”", $"屏幕图片，来自 {from.Application}，“{window}”")
        : T($"Screen picture from {from.Application}", $"屏幕图片，来自 {from.Application}");
    public static string PictureChipName(int number) => T($"Screen picture [{number}]", $"屏幕图片 [{number}]");
    public static string ClearPictureSource => T("Clear app and window", "清除应用和窗口");
    public static string ClearPictureSourceHint => T(
        "The rectangle may not be over the window named above. Cleared, the picture is kept as a screen picture.",
        "截取的区域不一定在上面所列的窗口上。清除后，图片作为屏幕图片保留。");
    public static string PictureNotSaved => T(
        "This picture couldn’t be saved, so it isn’t kept.",
        "这张图片无法保存，没有保留。");
    public static string PictureBlank => OperatingSystem.IsWindows()
        ? T(
            "The picture came out as one colour, so it isn’t kept. The app may protect what it shows (a video, a password field).",
            "截到的图片是一片纯色，没有保留。该应用可能保护了它显示的内容（视频、密码框）。")
        : T(
            "The picture came out as one colour, so it isn’t kept. The app may protect what it shows (a video, a password field), or the screen recording permission is not in force yet.",
            "截到的图片是一片纯色，没有保留。该应用可能保护了它显示的内容（视频、密码框），或者屏幕录制权限尚未生效。");
    public static string PictureFailed => T(
        "Couldn’t take a picture of the screen.",
        "无法截取屏幕图片。");
    public static string TakeRectangle => T("Take a rectangle instead", "改为截取区域");

    // The rectangle on Windows: Mindweave's own overlay over each screen
    public static string RectangleOverlayName => T("Take a rectangle of the screen", "截取屏幕区域");
    public static string RectangleOverlayHint => T("Drag a rectangle to quote it · Esc cancels", "拖出要引用的区域 · Esc 取消");

    // The permission (macOS screen recording), explained before the system asks
    public static string ScreenAccessTitle => T("Allow Mindweave to take pictures of the screen", "允许 Mindweave 截取屏幕");
    public static string ScreenAccessBody => T(
        "When no selected text can be read, the shortcut lets you drag a rectangle on the screen and quotes its picture. macOS needs you to allow Mindweave in System Settings, under Privacy & Security (Screen & System Audio Recording). Mindweave takes a picture only of the rectangle you drag, and nothing leaves your Mac until you send a question. Without it, text quotes still work, and you can paste a screenshot into the quote panel.",
        "读不到选中的文字时，快捷键让你在屏幕上拖出一个区域，并引用它的图片。macOS 需要你在系统设置的“隐私与安全性”中允许 Mindweave（“录屏与系统录音”）。Mindweave 只截取你拖出的区域，发送提问之前，任何内容都不会离开这台 Mac。不允许时，文字引用照常可用，也可以把截图粘贴到引用面板中。");
    public static string ScreenAccessWaiting => T(
        "Turn on Mindweave in the list. macOS applies it after Mindweave restarts: quit Mindweave from the menu bar and open it again, then press the shortcut.",
        "在列表中打开 Mindweave。macOS 在 Mindweave 重新启动后才会生效：从菜单栏退出 Mindweave 再重新打开，然后按快捷键。");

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

    /// <summary>The tray item's tooltip on Windows, which has no room beside the icon for the count.</summary>
    public static string TrayToolTip(int waiting) => waiting == 0 ? MenuBarName : $"{MenuBarName} · {MenuQuotesWaiting(waiting)}";
    public static string MenuQuotesWaiting(int count) => count == 0
        ? T("No quotes waiting", "没有等待中的引用")
        : T(count == 1 ? "1 quote waiting" : $"{count} quotes waiting", $"{count} 条引用等待提问");
    public static string MenuAsk => T("Ask about the quotes…", "就引用提问…");
    public static string MenuOpen => T("Open Mindweave", "打开 Mindweave");
    public static string MenuQuit => T("Quit", "退出");
    public static string MenuShortcut(Shortcut shortcut) => T($"Quote selected text or the screen: {ShortcutText(shortcut)}", $"引用选中的文字或屏幕区域：{ShortcutText(shortcut)}");
    public static string MenuShortcutTaken(Shortcut shortcut) => T(
        $"{ShortcutText(shortcut)} is used by another app",
        $"{ShortcutText(shortcut)} 已被其他应用占用");

    // The panel
    public static string QuotePanelTitle => T("Ask about quotes", "就引用提问");
    public static string QuotePanelEmpty(Shortcut shortcut) => T(
        $"No quotes are waiting. Select text in any app and press {ShortcutText(shortcut)}, or paste a screenshot here.",
        $"没有等待中的引用。在任意应用中选中文字后按 {ShortcutText(shortcut)}，或在这里粘贴截图。");
    public static string QuoteTargetLabel => T("Ask in", "提问到");
    public static string QuoteTargetNew(string workspace) => T($"A new exploration in {workspace}", $"“{workspace}”中的新探索");
    public static string QuoteTargetOpen(string conversation) => T($"The open conversation: {conversation}", $"当前打开的会话：{conversation}");
    public static string QuoteTargetGone => T(
        "That conversation is no longer there, so the question goes to a new exploration.",
        "该会话已不在，提问将进入新探索。");
    public static string QuoteSendFailed => T("Couldn’t send.", "无法发送。");
    public static string QuotePanelQuestionName => T("Question about the quotes", "关于引用的问题");
    // Under a note in the panel that is as long as a note may be: its field takes no more, so a longer paste lost its end.
    public static string QuoteNoteFull => T(
        $"The note is at its limit of {Core.Conversations.QuoteBlock.MaxNote.ToString("N0", CultureInfo.InvariantCulture)} characters; any more is not kept.",
        $"批注已到 {Core.Conversations.QuoteBlock.MaxNote.ToString("N0", CultureInfo.InvariantCulture)} 字上限，多出的文字不会保留。");

    // The composer
    public static string AddWaitingQuotes(int count) => T(
        count == 1 ? "Add 1 quote from outside" : $"Add {count} quotes from outside",
        $"加入 {count} 条外部引用");
    public static string AddWaitingQuotesTip => OperatingSystem.IsWindows()
        ? T(
            "Quotes taken from other apps wait in the notification area of the taskbar; add them to this question.",
            "从其他应用摘取的引用在任务栏的通知区域中等待，可加入这次提问。")
        : T(
            "Quotes taken from other apps wait in the menu bar; add them to this question.",
            "从其他应用摘取的引用在菜单栏中等待，可加入这次提问。");

    // Settings › Quoting
    public static string QuotingSection => T("Quoting", "引用");
    public static string ShortcutLabel => T("Shortcut", "快捷键");
    public static string ShortcutInfo => T(
        "Press it in any app to quote the selected text, or a rectangle of the screen when nothing is selected. Click the shortcut, then press the new one.",
        "在任意应用中按下它，引用选中的文字；没有选中文字时，截取屏幕区域。点击快捷键，再按下新的快捷键即可更改。");
    public static string ShortcutName => T("Shortcut for quoting", "引用的快捷键");
    public static string ShortcutRecording => T("Press the new shortcut…", "按下新的快捷键…");
    public static string ShortcutReset(Shortcut shortcut) => T($"Use {ShortcutText(shortcut)}", $"恢复为 {ShortcutText(shortcut)}");
    public static string ShortcutNeedsModifier => OperatingSystem.IsWindows()
        ? T(
            "Hold Ctrl, Alt or the Windows key with the key; F1–F12 may be used alone. Esc keeps the shortcut in use.",
            "需要同时按住 Ctrl、Alt 或 Windows 键；F1–F12 可以单独使用。按 Esc 保留当前快捷键。")
        : T(
            "Hold ⌃, ⌥ or ⌘ with the key; F1–F12 may be used alone. Esc keeps the shortcut in use.",
            "需要同时按住 ⌃、⌥ 或 ⌘；F1–F12 可以单独使用。按 Esc 保留当前快捷键。");
    public static string ShortcutKeyNotUsable => T(
        "Use a letter, a digit, F1–F12 or Space. Esc keeps the shortcut in use.",
        "请使用字母、数字、F1–F12 或空格。按 Esc 保留当前快捷键。");
    public static string ShortcutTaken(Shortcut shortcut) => T(
        $"{ShortcutText(shortcut)} is used by another app, so it doesn’t work now. Choose another.",
        $"{ShortcutText(shortcut)} 已被其他应用占用，现在不起作用，请换一个。");
    public static string ShortcutRefused(Shortcut next, Shortcut current) => T(
        $"{ShortcutText(next)} is used by another app; {ShortcutText(current)} stays in use.",
        $"{ShortcutText(next)} 已被其他应用占用，仍在使用 {ShortcutText(current)}。");
    public static string ShortcutNotAccepted(Shortcut next, Shortcut current) => T(
        $"{SystemName} didn’t accept {ShortcutText(next)}; {ShortcutText(current)} stays in use.",
        $"{SystemName} 没有接受 {ShortcutText(next)}，仍在使用 {ShortcutText(current)}。");
    public static string ShortcutNotSaved => T(
        "In use now, but it couldn’t be saved: the next start uses the earlier shortcut.",
        "已在使用，但没能保存：下次启动时仍用之前的快捷键。");
    public static string StartAtLogin => OperatingSystem.IsWindows()
        ? T("Start Mindweave at sign-in", "登录时启动 Mindweave")
        : T("Start Mindweave at login", "登录时启动 Mindweave");
    public static string StartAtLoginInfo => OperatingSystem.IsWindows()
        ? T(
            "Mindweave starts when you sign in to Windows, so the shortcut works without opening it first.",
            "登录 Windows 时自动启动 Mindweave，不必先打开它，快捷键即可使用。")
        : T(
            "Mindweave starts when you log in, so the shortcut works without opening it first.",
            "登录时自动启动 Mindweave，不必先打开它，快捷键即可使用。");
    public static string StartAtLoginUnavailable => T(
        "Only an installed Mindweave can start at login.",
        "只有安装好的 Mindweave 能在登录时启动。");
    public static string StartAtLoginNeedsApproval => OperatingSystem.IsWindows()
        ? T(
            "It is turned off in Windows Settings › Apps › Startup. Turn it on there.",
            "它在 Windows 设置 › 应用 › 启动中被关闭了，请在那里打开。")
        : T(
            "macOS waits for you to allow it in System Settings › General › Login Items.",
            "需要在系统设置 › 通用 › 登录项中允许。");

    /// <summary>The button beside starting at login while the system waits: Windows calls its app Settings.</summary>
    public static string OpenLoginItems => OperatingSystem.IsWindows() ? T("Open Settings", "打开设置") : AccessOpenSettings;
    public static string PermissionReading => T("Read selected text", "读取选中的文字");
    public static string PermissionScreen => T("Take pictures of the screen", "截取屏幕区域");
    // The two permission rows show only where the system asks for the permission (macOS).
    public static string PermissionReadingInfo => T(
        "Mindweave reads the selection only when you press the shortcut, and nothing leaves your Mac until you send a question.",
        "Mindweave 只在你按下快捷键时读取选中的文字，发送提问之前，任何内容都不会离开这台 Mac。");
    public static string PermissionScreenInfo => T(
        "Mindweave takes only the rectangle you drag, and nothing leaves your Mac until you send a question.",
        "Mindweave 只截取你拖出的区域，发送提问之前，任何内容都不会离开这台 Mac。");
    public static string PermissionAllowed => T("Allowed", "已允许");
    public static string PermissionNotAllowed => T("Not allowed", "未允许");
    public static string ReadingNotAllowedCaption => T(
        "Allow it under Accessibility. Until then, the shortcut takes a rectangle of the screen instead.",
        "在“辅助功能”中允许。在此之前，快捷键改为截取屏幕区域。");
    public static string ScreenNotAllowedCaption => T(
        "Allow it under Screen & System Audio Recording, then open Mindweave again. Until then, you can still quote text or paste a screenshot.",
        "在“录屏与系统录音”中允许，然后重新打开 Mindweave。在此之前，仍可引用文字或粘贴截图。");

    /// <summary>The system's own name, where a sentence says what it did.</summary>
    private static string SystemName => OperatingSystem.IsWindows() ? "Windows" : "macOS";

    /// <summary>
    /// A shortcut as the system writes it: on macOS ⌃⌥⇧⌘ then the key; on Windows the names joined by "+" (Ctrl+Alt+Q), with
    /// Option as Alt and Command as the Windows key.
    /// </summary>
    public static string ShortcutText(Shortcut shortcut) => OperatingSystem.IsWindows() ? WindowsShortcutText(shortcut) : MacShortcutText(shortcut);

    internal static string WindowsShortcutText(Shortcut shortcut) =>
        string.Join('+', new[]
        {
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Control) ? "Ctrl" : null,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Option) ? "Alt" : null,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Shift) ? "Shift" : null,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Command) ? "Win" : null,
            shortcut.Key == "Space" ? T("Space", "空格") : shortcut.Key,
        }.OfType<string>());

    internal static string MacShortcutText(Shortcut shortcut) =>
        string.Concat(
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Control) ? "⌃" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Option) ? "⌥" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Shift) ? "⇧" : string.Empty,
            shortcut.Modifiers.HasFlag(ShortcutModifiers.Command) ? "⌘" : string.Empty,
            shortcut.Key == "Space" ? T("Space", "空格") : shortcut.Key.ToString(CultureInfo.InvariantCulture));
}
