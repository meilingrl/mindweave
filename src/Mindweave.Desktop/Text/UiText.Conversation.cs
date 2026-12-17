using System.Globalization;
using Mindweave.Application.Conversations;
using Mindweave.Application.Quotes;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// The conversation page: asking, answers and their states, branches and the context line.
public static partial class UiText
{
    public static string NewConversation => ConversationNames.NewConversation;

    /// <summary>The action and the page that start a root conversation (glossary: new exploration); an untitled conversation is still <see cref="NewConversation"/>.</summary>
    public static string NewExploration => T("New exploration", "新探索");
    public static string ConversationMissing => T("Conversation not found", "会话不存在");
    public static string FocusedReading => T("Focus on reading", "专注阅读");
    public static string FocusedReadingTip => OperatingSystem.IsMacOS()
        ? T("Focus on reading (⌘⇧R)", "专注阅读（⌘⇧R）")
        : T("Focus on reading (Ctrl+Shift+R)", "专注阅读（Ctrl+Shift+R）");
    public static string ExitFocusedReading => T("Exit focus", "退出专注");
    public static string ExitFocusedReadingTip => T("Exit focus (Esc)", "退出专注（Esc）");
    public static string ReadingReply => T("Ask a follow-up", "继续提问");
    public static string FoldReadingReply => T("Hide the editor and keep the draft", "收起输入框并保留草稿");
    public static string ReadingDraft => T("Edit draft", "编辑草稿");
    public static string AskPlaceholder => T("Ask a question…", "提问…");
    public static string Send => T("Send", "发送");
    public static string Stop => T("Stop", "停止");
    public static string Copy => T("Copy", "复制");
    public static string Copied => T("Copied", "已复制");
    public static string Regenerate => T("Regenerate", "重新生成");
    public static string Rename => T("Rename", "改名");
    public static string Save => T("Save", "保存");
    public static string OpenSettingsLink => T("Go to Settings", "前往设置");
    public static string EarlierAttempt => T("Earlier attempt", "较早的尝试");
    public static string MarkerGenerating => T("Answering", "正在回答");
    public static string MarkerSummarizing => T("Summarizing", "正在总结");
    public static string MarkerNeedsAttention => T("Answer incomplete; you can retry", "回答未完成，可重试");
    public static string MarkerNewAnswer => T("New answer", "有新回答");
    public static string CreateBranch => T("Create branch", "创建分支");

    /// <summary>The selection's card while the branch is being written.</summary>
    public static string CreatingBranch => T("Creating branch…", "正在创建分支…");

    /// <summary>The selection could not be read as a passage of the answer, so no branch was made from it.</summary>
    public static string SelectionCannotBranch => T(
        "This selection can’t be used for a branch. Select the text again.",
        "这段选区无法用来创建分支，请重新选择。");

    /// <summary>The second action beside a selection in an answer (requirements §10.11.1).</summary>
    public static string Quote => T("Quote", "引用");

    public static string QuoteTip => T("Add the selected passage to the question as a numbered quote", "把选中的段落作为编号引用加入提问");

    public static string QuoteNotePlaceholder => T("Add a note", "添加批注");

    public static string QuoteListName => T("Quotes in this question", "这条提问的引用");

    public static string RemoveQuote(int number) => T($"Remove quote [{number}]", $"移除引用 [{number}]");

    /// <summary>A quote shown in a sent question: its number and, for a passage of an answer, where it leads.</summary>
    public static string QuoteNoteLine(string note) => T($"Note: {note}", $"批注：{note}");

    /// <summary>
    /// Where a quote from outside came from (requirements §10.11.1): the application, and its window when it has a title. A
    /// source that names no application is a screen picture's, also when a share carried the picture as its text alone.
    /// </summary>
    public static string QuoteSourceLine(QuoteSource from) => QuoteSources.NamesNoApplication(from) ? PictureSourceLine(from)
        : from.Window is { } window ? T($"From {from.Application}, “{window}”", $"来自 {from.Application}，“{window}”")
        : T($"From {from.Application}", $"来自 {from.Application}");

    public static string GoToQuotedPassage => T("Go to the quoted passage", "转到引用的段落");

    public static string QuotedPassageMissing => T("The quoted passage is no longer here.", "引用的段落已不在。");

    public static string QuestionWithQuotesTooLarge => T(
        "The question, with its quotes and attachments, is too large for the model’s context window. Remove or shorten some quotes, remove attachments, or switch to a model with a larger context window in Settings.",
        "问题连同引用和附件超出了模型的上下文容量。请移除或缩短一些引用、减少附件，或在设置中换用容量更大的模型。");

    /// <summary>Above a message whose formulas or formatting could not be drawn (D2 §2.5).</summary>
    public static string MessageShownAsPlainText => T(
        "This message’s formatting couldn’t be drawn, so it is shown as plain text.",
        "这条消息的格式无法显示，下面按纯文本显示。");

    /// <summary>Creating a branch from the selection by keyboard (2026-11-13; ⌘/Ctrl+B stays the sidebar's).</summary>
    public static string BranchShortcut => OperatingSystem.IsMacOS() ? "⌘⇧B" : "Ctrl+Shift+B";

    /// <summary>A branch without a selected passage: it continues from the conversation's end, with all of it as context.</summary>
    public static string ContinueInBranch => T("New branch", "新建分支");

    public static string ContinueInBranchTip => T(
        "Continue this conversation in a new branch, with everything so far as its context",
        "在新的分支里接着这个会话往下问，此前的全部内容都作为上下文");

    public static string CreateBranchTip => T(CreateBranch + " (" + BranchShortcut + ")", CreateBranch + "（" + BranchShortcut + "）");
    public static string ReturnToSource => T("Back to source answer", "返回来源");
    public static string ReturnToSourceHint => T("Go back to the source answer and highlight this passage", "回到来源回答，并标出这段原文");
    public static string CloseSourcePreview => T("Close preview", "关闭预览");
    public static string PreviewSource => T("See in context", "看上下文");
    public static string SourceAnswer => T("Source answer", "来源回答");
    public static string ReadingSource => T("Opening the source…", "正在读取原文…");
    public static string SourcePreviewUnavailable => T(
        "This passage could not be matched. Open the source answer to read it in full.",
        "没有找到完全匹配的原句。可通过「返回来源」阅读完整回答。");
    public static string BranchFrom => T("From", "来自");
    public static string BranchesHeading => T("Branches from here", "从这里分出的探索");

    /// <summary>A mark in the conversation's margin for an answer with branches: "2 个分支 · 「蒸汽机车」".</summary>
    /// <param name="count">How many.</param>
    /// <param name="first">The first one as its entry names it: the sentence it left from, quoted, or a continuation's title.</param>
    public static string BranchMark(int count, string first) => T(
        string.Format(CultureInfo.InvariantCulture, "{0} · {1}", Plural(count, "branch", "branches"), first),
        string.Format(CultureInfo.InvariantCulture, "{0} 个分支 · {1}", count, first));

    // The status line of a running answer, one sentence per stage (docs/design/reasoning-and-status.md §2): "正在 + verb
    // + object…", the object after a colon, plain enough to translate sentence by sentence.
    public static string WaitingForAnswer => T("Waiting for the answer…", "正在等待回答…");
    public static string AnswerWriting => T("Writing the answer…", "正在写回答…");
    public static string CompressingContext => T("Compressing earlier conversation…", "正在压缩较早的对话…");
    public static string ModelThinking => T("Thinking…", "正在思考…");
    public static string AnswerRetrying => T("Request failed, retrying…", "请求出错，正在重试…");
    public static string AnswerFinishing => T("Answering from the results so far…", "正在根据已有结果作答…");

    // The reasoning fold at the top of a running answer (requirements §10.4.4 v0.21).
    public static string ReasoningTitle => T("Thinking", "思考过程");
    public static string ReasoningExpand => T("Show thinking", "展开思考过程");
    public static string ReasoningCollapse => T("Hide thinking", "收起思考过程");

    /// <summary>
    /// The name shown for a conversation (<see cref="ConversationNames.Of"/>): its title, else (for a branch) the quoted
    /// passage it explores, else its first question. Sidebar, page header, ancestor path and the summary network all use
    /// this rule, so a conversation is named the same everywhere.
    /// </summary>
    public static string ConversationTitle(Conversation conversation, string? firstQuestion, string? quote)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return ConversationNames.Of(conversation.Title, quote, firstQuestion);
    }

    /// <summary>The context line above the input: how much of the model's budget the conversation takes and what happens next.</summary>
    public static string ContextUsage(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var c = CultureInfo.CurrentCulture;
        var en = Culture;
        if (usage.TooLong)
        {
            return T(
                string.Format(en, "Context is about {0:N0} tokens, more than the {1:N0} available, and doesn’t fit even with earlier parts compressed. You can create a branch from the answer you need and continue there, or switch to a model with a larger context window in Settings.", usage.FullTokens, usage.Budget),
                string.Format(c, "上下文约 {0:N0} token，超出可用的 {1:N0}：压缩较早内容后也放不下。可以从需要的回答处创建分支继续，或在设置中换用容量更大的模型。", usage.FullTokens, usage.Budget));
        }

        var line = T(
            string.Format(en, "Context: about {0:N0} / {1:N0} tokens ({2:P0})", usage.Tokens, usage.Budget, usage.Fraction),
            string.Format(c, "上下文约 {0:N0} / {1:N0} token（{2:P0}）", usage.Tokens, usage.Budget, usage.Fraction));
        if (usage.Compressed)
        {
            return line + T(
                string.Format(en, " · earlier conversation sent as a context summary (about {0:N0} in full)", usage.FullTokens),
                string.Format(c, " · 较早的对话以摘要发送（完整约 {0:N0}）", usage.FullTokens));
        }

        return usage.Fraction >= 0.8
            ? line + T(" · near the limit; next, earlier conversation will be compressed into a context summary", " · 接近上限，之后较早的对话会先压缩成摘要")
            : line;
    }

    /// <summary>The ring's tooltip: the share and the figures, nothing else (the details are one press away).</summary>
    public static string ContextUsageShort(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return T("Context used ", "上下文已用 ") + ContextPercent(usage) + " · " + ContextTotal(usage);
    }

    public static string ContextUsageTitle => T("Context used", "上下文已用");

    /// <summary>"1%", "&lt;1%" for a little, "&gt;100%" when it no longer fits.</summary>
    public static string ContextPercent(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return usage.TooLong ? ">100%"
            : usage.Tokens > 0 && usage.Fraction < 0.005 ? "<1%"
            : usage.Fraction.ToString("0%", CultureInfo.InvariantCulture);
    }

    /// <summary>"~14.5K / 61K": what is used, an estimate, of what there is room for.</summary>
    public static string ContextTotal(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return "~" + CompactTokens(usage.Tokens) + " / " + CompactTokens(usage.Budget);
    }

    public static string CompactTokens(int tokens) => tokens switch
    {
        >= 999_950 => (tokens / 1_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (tokens / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K",
        _ => tokens.ToString(CultureInfo.InvariantCulture),
    };

    public static string ContextPart(ContextUsageKind kind) => kind switch
    {
        ContextUsageKind.Ancestors => T("Source conversations", "来源会话"),
        ContextUsageKind.ContextSummaries => T("Context summaries", "上下文摘要"),
        ContextUsageKind.Attachments => T("Attachments", "附件"),
        ContextUsageKind.Instructions => T("System prompt", "系统提示词"),
        ContextUsageKind.Tools => T("Tool definitions", "工具定义"),
        _ => T("This conversation", "本会话"),
    };

    /// <summary>What the state means for the next question; null while there is plenty of room.</summary>
    public static string? ContextUsageNote(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return usage.TooLong
            ? T("It no longer fits. Branch from the answer you need, or use a model with a larger context window.", "已放不下。可以从需要的回答处创建分支，或换用容量更大的模型。")
            : usage.Compressed
                ? null // The context summaries' row says it (ContextSummariesDetail).
                : usage.Fraction >= 0.8
                    ? T("Near the limit: earlier conversation will be compressed into a context summary.", "接近上限，之后较早的对话会先压缩成摘要。")
                    : null;
    }

    /// <summary>After the context summaries' row: they stand in for earlier conversation of this size (requirements §9.6).</summary>
    public static string ContextSummariesDetail(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return T($"{CompactTokens(usage.FullTokens)} in full", $"完整约 {CompactTokens(usage.FullTokens)}");
    }

    /// <summary>The context summaries' row's tooltip: the whole of what its detail says.</summary>
    public static string ContextSummariesTip(ContextUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return T(
            $"Earlier conversation is sent as context summaries; in full it would be about {CompactTokens(usage.FullTokens)} tokens.",
            $"较早的对话以摘要发送，完整发送约 {CompactTokens(usage.FullTokens)} tokens。");
    }

    /// <summary>After the attachments' row: how many do not go as they are; the row's tooltip says how each goes (§10.4.3).</summary>
    public static string ContextAttachmentsDetail(int count) =>
        T($"{count} not sent in full", $"{count} 个未发原件");

    /// <summary>On the last question whose answer did not complete (requirements v0.50 §6.2).</summary>
    public static string TakeBack => T("Take back and edit", "撤回并编辑");

    public static string TakeBackTip => T(
        "Take back and edit: puts this question back in the input box to edit and send again; it stays here, folded, and is no longer sent as history",
        "撤回并编辑：把这条提问放回输入框，修改后重新发送；原提问折叠保留，不再作为历史发送");

    public static string TakeBackReplaceConfirm => T(
        "The input box already has a draft. Replace it with the question taken back?",
        "输入框里已有草稿。要用撤回的提问替换它吗？");

    /// <summary>The folded line of a question taken back and its attempts (requirements v0.50 §6.2).</summary>
    public static string TakenBackQuestion => T("Question taken back", "已撤回的提问");

    public static string TakenBackShow => T("Show the question taken back", "展开已撤回的提问");

    public static string TakenBackHide => T("Hide the question taken back", "收起已撤回的提问");

    public static string ContextUsageEstimate => T("Estimated for the next question", "按下一次提问估算");

    /// <summary>The context ring's name for a screen reader when there is no figure yet.</summary>
    public static string ContextRingName => T("Context usage", "上下文用量");

    public static string Quoted(string quote) => ConversationNames.Quoted(quote);

    /// <summary>The whole saved passage, so the reader can find it by eye (gap-branch-anchor-3); the notice cuts it at a few lines.</summary>
    public static string SourceNotLocated(string quote) => T(
        $"Couldn’t find the exact passage (the answer’s layout or content differs from when the branch was created), so you’re back at the source answer. Passage: “{quote.Trim()}”",
        $"无法精确定位原句（回答的排版或内容与创建分支时不同），已回到来源回答。原句：「{quote.Trim()}」");

    /// <summary>The close button of a notice on the conversation page.</summary>
    public static string CloseNotice => T("Dismiss", "关闭提示");

    public static string BranchRejected(BranchRejection rejection) => rejection switch
    {
        BranchRejection.AnswerNotFinished => T("You can create a branch only after the answer finishes or is stopped.", "回答完成或停止后才能从中创建分支。"),
        BranchRejection.EmptyAnswer or BranchRejection.NotAnAnswer => T("Branches can only be created from an AI answer with content.", "只能从有内容的 AI 回答中创建分支。"),
        BranchRejection.EmptyQuote => T("Select some text in the answer first.", "请先选中回答中的文字。"),
        BranchRejection.QuoteTooLong => T($"The selected text is too long (at most {BranchRules.MaxQuoteLength} characters). Select less.", $"选中的文字太长（最多 {BranchRules.MaxQuoteLength} 字），请缩小范围。"),
        BranchRejection.AnchorTooLarge => T("The selection spans too much content. Select less.", "选区跨越的内容太多，请缩小范围。"),
        BranchRejection.StorageUnavailable => T("Data can’t be saved right now, so the branch was not created.", "数据暂时无法保存，分支没有创建。"),
        BranchRejection.SourceNotFound => T("The source answer no longer exists.", "来源回答已不存在。"),
        BranchRejection.ConversationArchived => T("This conversation is archived. Restore it to create branches.", "这个会话已归档，恢复后才能创建分支。"),
        _ => T("Couldn’t create the branch.", "无法创建分支。"),
    };

    public static string ErrorKind(GenerationErrorKind kind) => kind switch
    {
        GenerationErrorKind.Unauthorized => T("invalid key or no access", "密钥无效或无权访问"),
        GenerationErrorKind.QuotaOrRateLimited => T("quota used up or too many requests", "额度不足或请求过于频繁"),
        GenerationErrorKind.ContextTooLong => T("the content exceeds the model’s context length", "内容超出模型上下文长度"),
        GenerationErrorKind.ServerError => T("server error", "服务端出错"),
        GenerationErrorKind.Network => T("network connection failed", "网络连接失败"),
        GenerationErrorKind.Timeout => T("timed out", "等待超时"),
        GenerationErrorKind.InvalidResponse => T("the service returned content that couldn’t be read", "服务返回了无法识别的内容"),
        GenerationErrorKind.CredentialUnavailable => T("the system credential service is unavailable (it may be locked); unlock it and try again", "系统凭据服务不可用（可能已锁定），请解锁后重试"),
        GenerationErrorKind.NotConfigured => T("no model or key is set up yet", "尚未配置模型或密钥"),
        GenerationErrorKind.StorageUnavailable => T("couldn’t save to local data", "无法保存到本地数据"),
        GenerationErrorKind.CompressionFailed => T("compressing earlier conversation failed; your question was kept", "压缩较早的对话失败，提问已保留"),
        GenerationErrorKind.OutputLimit => T("the model’s output length limit was reached, so the answer is incomplete", "达到模型的输出长度上限，回答不完整"),
        GenerationErrorKind.ContentFiltered => T("the service’s content moderation stopped the answer", "服务的内容审核中止了回答"),
        GenerationErrorKind.ModelNotFound => T("model or address not found", "找不到模型或服务地址"),
        _ => T("unknown error", "未知错误"),
    };

    public static string? AnswerState(MessageState state, GenerationErrorKind? error) => state switch
    {
        MessageState.Pending => T("Waiting…", "等待中…"),
        MessageState.Streaming => null,
        MessageState.Stopped => error is { } cut ? T("Incomplete: " + ErrorKind(cut), "未完成：" + ErrorKind(cut)) : T("Stopped", "已停止"),
        MessageState.Failed => T("Failed: " + (error is { } fe ? ErrorKind(fe) : "unknown error"), "失败：" + (error is { } e ? ErrorKind(e) : "未知错误")),
        MessageState.Interrupted => T("Interrupted (unfinished when the app last quit; not resent automatically)", "已中断（上次退出时未完成，未自动重发）"),
        MessageState.Cancelled => T("Canceled", "已取消"),
        _ => null,
    };

    public static string SendRejected(SendRejection rejection) => rejection switch
    {
        SendRejection.EmptyQuestion => T("Enter a question.", "请输入问题。"),
        SendRejection.QuestionTooLong => T("The question is too long.", "问题过长。"),
        SendRejection.NotConfigured => T("No model connection is set up yet.", "还没有配置模型连接。"),
        SendRejection.AnswerInProgress => T("The current answer hasn’t finished. Wait, or stop it first.", "当前回答尚未结束，请等待或先停止。"),
        SendRejection.StorageUnavailable => T("Local data can’t be saved right now, so new questions are paused; you can still read and copy what’s here.", "本地数据暂时无法保存，已暂停新的提问；已有内容仍可阅读和复制。"),
        SendRejection.NotRetryable => T("Only the last answer in a conversation can be retried.", "只能重试会话中最后一条回答。"),
        SendRejection.QuestionTooLargeForModel => T(
            "The question, with its attachments and the branch source content it needs, is too large for the model’s context window, even when only the attachments’ digests and relevant parts are sent. Shorten the question, remove attachments or narrow the branch selection, or switch to a model with a larger context window in Settings and fill in its context window.",
            "问题连同附件与必需的来源内容，即使只发送附件的摘要和相关部分，也超出了模型的上下文容量。请缩短问题、减少附件或缩小分支选区，或在设置中换用容量更大的模型并填写上下文容量。"),
        SendRejection.HistoryTooLongForModel => T(
            "This conversation doesn’t fit in the model’s context window, even with earlier parts compressed. You can create a branch from the answer you need and continue there, or switch to a model with a larger context window in Settings.",
            "这段对话即使压缩较早内容也放不进模型的上下文容量。可以从需要的回答处创建分支继续，或在设置中换用容量更大的模型。"),
        SendRejection.ConversationArchived => T("This conversation is archived. Restore it first.", "这个会话已归档，请先恢复。"),
        SendRejection.ConversationMissing => ConversationDeleted,
        SendRejection.TooManyAttachments => T("A question can have at most 10 attachments.", "一条提问最多带 10 个附件。"),
        SendRejection.ImagesNotSupported => T("The current model can’t view images. Remove the image attachments and the screen pictures with no recognized text, or declare image support in Settings › Model connection › Advanced settings.", "当前模型不能查看图片，请移除图片附件和没有识别出文字的屏幕图片，或在设置 › 模型连接 › 高级设置中声明。"),
        SendRejection.AttachmentMissing => T("An attachment or a quoted screen picture is no longer there. Remove it, or attach it again.", "有附件或引用的屏幕图片已不在，请移除，或重新附加。"),
        SendRejection.TooManyQuotes => T(
            "A question can have at most 20 quotes, each up to 20,000 characters with a note up to 2,000. Remove or shorten some.",
            "一条提问最多带 20 条引用，每条不超过 20,000 字，批注不超过 2,000 字。请移除或缩短一些。"),
        _ => T("Couldn’t send.", "无法发送。"),
    };

    /// <summary>The input box's name for screen readers.</summary>
    public static string AskAccessibleName => T("Ask a question", "提问");

    /// <summary>Two sentences read one after the other, with the language's own full stop between them.</summary>
    public static string Sentences(string first, string second) => T(first + ". " + second, first + "。" + second);

    /// <summary>Names in a run, separated the language's way: "a, b" / "a、b".</summary>
    public static string List(IEnumerable<string> names)
    {
        var all = names.ToList();
        return T(string.Join(", ", all), string.Join("、", all));
    }
}
