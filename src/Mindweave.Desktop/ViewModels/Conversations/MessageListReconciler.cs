using System.Collections.ObjectModel;
using Mindweave.Application.Conversations;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// Brings a conversation page's message list in line with what storage holds, in place: a message view that is
/// still valid keeps its control, so a selection, a highlighted source or the layout being read survives a reload
/// (a title arriving, a branch being made). Only new messages are added, and an answer that was live and is now
/// stored as finished is replaced, so its view switches from the live builder to the stored text that anchors are
/// captured against.
/// </summary>
internal static class MessageListReconciler
{
    /// <param name="items">The page's list, updated in place; removed and replaced items are disposed.</param>
    /// <param name="content">The conversation as stored.</param>
    /// <param name="branches">Branches made from this conversation's answers.</param>
    /// <param name="archivedBranches">Which of <paramref name="branches"/> are archived.</param>
    /// <param name="isArchived">Whether the page itself is archived (read-only).</param>
    /// <param name="create">Makes the view for a message not shown yet.</param>
    /// <param name="continuations">The titles of the branches that left from no sentence (decision I4).</param>
    /// <param name="isReceived">Whether the page itself arrived by import, so nothing in it is tried again.</param>
    /// <param name="recaps">The recaps of those of <paramref name="branches"/> that have one, shown on their entries (R3).</param>
    public static void Reconcile(
        ObservableCollection<MessageItemViewModel> items,
        ConversationContent content,
        IReadOnlyList<BranchSource> branches,
        IReadOnlySet<ConversationId> archivedBranches,
        bool isArchived,
        Func<Message, MessageItemViewModel> create,
        IReadOnlyDictionary<ConversationId, string>? continuations = null,
        bool isReceived = false,
        IReadOnlyDictionary<ConversationId, Application.Recaps.ConversationRecap>? recaps = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(branches);
        ArgumentNullException.ThrowIfNull(archivedBranches);
        ArgumentNullException.ThrowIfNull(create);

        var last = ConversationRules.LastAnswer(content.Messages);
        var places = branches.ToLookup(b => PlaceOf(content.Messages, b));
        var superseded = content.Messages.Where(m => m.Supersedes is not null).Select(m => m.Supersedes!.Value).ToHashSet();
        var stored = content.Messages.Select(m => m.Id).ToHashSet();
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (!stored.Contains(items[i].Id))
            {
                items[i].Dispose();
                items.RemoveAt(i);
            }
        }

        (MessageId Question, IReadOnlySet<int> Numbers)? quoted = null;
        for (var i = 0; i < content.Messages.Count; i++)
        {
            var message = content.Messages[i];
            if (message.Role == MessageRole.User)
            {
                var numbers = ContentBlocks.QuotesOf(message.Blocks).Select(q => q.Number).ToHashSet();
                quoted = numbers.Count == 0 ? null : (message.Id, numbers);
            }

            var item = i < items.Count && items[i].Id == message.Id ? items[i] : null;
            if (item is not null && item.IsLive && message.IsFinished)
            {
                item.Dispose();
                item = null;
                items.RemoveAt(i);
            }

            if (item is null)
            {
                item = create(message);
                items.Insert(i, item);
            }

            item.IsSuperseded = superseded.Contains(message.Id);
            item.WasCompressed = content.CompressedAnswers?.Contains(message.Id) == true;
            item.AttachmentInputs = content.ReducedAttachments?.GetValueOrDefault(message.Id);
            item.Run = content.Runs?.GetValueOrDefault(message.Id);
            if (message.Role == MessageRole.Assistant && !Equals(item.QuestionQuotes?.Question, quoted?.Question))
            {
                item.QuestionQuotes = quoted;
            }

            item.IsArchived = isArchived;
            item.CanRetry = !isArchived && !isReceived && last?.Id == message.Id && message.IsFinished;
            var entries = places[message.Id]
                .Select(b => new BranchEntry(
                    b.Child,
                    b.Quote ?? continuations?.GetValueOrDefault(b.Child) ?? UiText.NewConversation,
                    archivedBranches.Contains(b.Child),
                    b.IsContinuation,
                    BranchRecap.Of(recaps?.GetValueOrDefault(b.Child))))
                .ToList();
            if (!entries.SequenceEqual(item.Branches))
            {
                item.Branches.Clear();
                foreach (var entry in entries)
                {
                    item.Branches.Add(entry);
                }
            }
        }
    }

    /// <summary>The answer a branch is listed under: the one it left from; for a continuation of a question without one, the answer before it.</summary>
    private static MessageId? PlaceOf(IReadOnlyList<Message> messages, BranchSource branch) =>
        branch.SourceMessage is not { } source ? null
        : messages.FirstOrDefault(m => m.Id == source) is not { Role: MessageRole.User } question ? source
        : messages.LastOrDefault(m => m.Role == MessageRole.Assistant && m.Seq < question.Seq)?.Id;
}
