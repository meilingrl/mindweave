using System.Text;
using Mindweave.Application.Languages;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Summaries;

/// <summary>What “总结” covers (requirements §10.10.6): the conversation alone, or with all its branches at any depth.</summary>
public enum SummaryScope
{
    Conversation,
    WithBranches,
}

/// <summary>
/// One branch as a summary with branches reads it (requirements §10.10.6): its messages up to the range fixed now, and the
/// short text that can stand for it when the whole does not fit, its own summary or else its recap, with the messages after
/// what that text covers.
/// </summary>
/// <param name="Number">Its place in the list, from 1, which the request names it by.</param>
/// <param name="ParentNumber">The branch it hangs under, or null when it hangs under the summarized conversation.</param>
/// <param name="Messages">Its questions and complete answers up to <paramref name="ToSeq"/>, in order.</param>
/// <param name="ShortText">Its summary or recap, or null when it has neither.</param>
/// <param name="ShortCovers">
/// The last message the short text covers; later ones go with it in full, and so does a question it ends at
/// (<see cref="ConversationRules.SurelyRead"/>).
/// </param>
public sealed record BranchMaterial(
    DescendantBranch Branch, int Number, int? ParentNumber, IReadOnlyList<Message> Messages, int? ToSeq, string? ShortText, int ShortCovers);

/// <summary>The text that carries the branches in a summary request, and the pure rules of fitting it (tested directly).</summary>
public static class BranchedSummary
{
    /// <summary>Characters of a branch's name kept in the request.</summary>
    private const int NameLength = 40;

    /// <summary>Characters of the passage a branch left from kept in the request.</summary>
    private const int QuoteLength = 200;

    /// <summary>
    /// The branch's material: what is finished in it up to now, every question and the complete answers with text (a failed or
    /// stopped answer adds nothing a summary keeps), without a question taken back (D-061). A question made only of quotes or
    /// attachments is a question like any other.
    /// </summary>
    public static IReadOnlyList<Message> Covered(IReadOnlyList<Message> messages, int? toSeq) =>
        toSeq is not { } to
            ? []
            : [.. ConversationRules.Standing(messages).Where(m => m.Seq <= to
                && (m.Role == MessageRole.User || (m.State == MessageState.Complete && !string.IsNullOrWhiteSpace(m.Text))))];

    /// <summary>The last “question” of a summary with branches: the branches, then the instruction. Never stored.</summary>
    public static string Request(IReadOnlyList<BranchMaterial> branches, IReadOnlySet<ConversationId> shortened)
    {
        ArgumentNullException.ThrowIfNull(branches);
        ArgumentNullException.ThrowIfNull(shortened);
        var text = new StringBuilder();
        foreach (var branch in branches)
        {
            text.Append(Render(branch, shortened.Contains(branch.Branch.Id))).Append("\n\n");
        }

        return PromptLibrary.Get(
            shortened.Count == 0 ? "summary-with-branches" : "summary-with-branches-shortened",
            ("count", branches.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("branches", text.ToString().TrimEnd()));
    }

    /// <summary>
    /// The branches that can go as their short text, the one that saves most first, so as few as possible are shortened. One
    /// whose short text is no shorter than its messages is never shortened.
    /// </summary>
    public static IReadOnlyList<ConversationId> ShorteningOrder(IReadOnlyList<BranchMaterial> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);
        return [.. branches
            .Where(b => b.ShortText is not null)
            .Select(b => (b.Branch.Id, Saved: TokenEstimator.Message(Render(b, false)) - TokenEstimator.Message(Render(b, true))))
            .Where(b => b.Saved > 0)
            .OrderByDescending(b => b.Saved)
            .Select(b => b.Id)];
    }

    /// <summary>The coverage a version records for <paramref name="branches"/> (requirements §10.10.6).</summary>
    public static IReadOnlyList<SummaryCoveredBranch> Coverage(IReadOnlyList<BranchMaterial> branches, IReadOnlySet<ConversationId> shortened)
    {
        ArgumentNullException.ThrowIfNull(branches);
        ArgumentNullException.ThrowIfNull(shortened);
        return [.. branches.Select(b => new SummaryCoveredBranch(b.Branch.Id, b.ToSeq, shortened.Contains(b.Branch.Id)))];
    }

    private static string Render(BranchMaterial branch, bool shortened)
    {
        var name = ConversationRules.Shorten(string.IsNullOrWhiteSpace(branch.Branch.Title) ? T("Untitled", "未命名") : branch.Branch.Title, NameLength);
        var number = branch.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var under = branch.ParentNumber is { } parent
            ? T($"under branch {parent}", $"从分支 {parent} 分出")
            : T("under the conversation", "从本会话分出");
        var head = new StringBuilder(T($"[Branch {number}: {name}] ({under}", $"【分支 {number}：{name}】（{under}"));
        if (branch.Branch.Quote is { Length: > 0 } quote)
        {
            var cut = ConversationRules.Shorten(quote.ReplaceLineEndings(" "), QuoteLength);
            head.Append(T($", from the passage “{cut}”", $"，引用的段落：“{cut}”"));
        }

        head.Append(T(")", "）"));
        var text = new StringBuilder(head.ToString()).Append('\n');
        var messages = branch.Messages;
        if (shortened && branch.ShortText is { } shortText)
        {
            text.Append(T("Given as its own summary or recap, not its messages:", "以下是这个分支已有的总结或回顾，不是原文：")).Append('\n').Append(shortText.Trim()).Append('\n');
            var read = ConversationRules.SurelyRead(messages, branch.ShortCovers);
            messages = [.. messages.Where(m => m.Seq > read)];
            if (messages.Count > 0)
            {
                text.Append(T("Its messages after that:", "其后的消息：")).Append('\n');
            }
        }
        else if (messages.Count == 0)
        {
            text.Append(T("(No answer yet.)", "（还没有回答。）")).Append('\n');
        }

        // Each message as the conversation's own messages are written (BranchContext): a question's quotes with their notes,
        // its attachments (already their digest or opening), and an answer's sources list.
        var phrases = ModelPhrases.Current;
        foreach (var message in messages)
        {
            text.Append(message.Role == MessageRole.User ? T("Q: ", "问：") : T("A: ", "答："))
                .Append(ContentBlocks.ContextTextOf(message.Blocks, phrases).Trim()).Append('\n');
        }

        return text.ToString().TrimEnd();
    }
}
