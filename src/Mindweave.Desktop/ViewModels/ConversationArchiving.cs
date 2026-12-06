using Mindweave.Application.Conversations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Desktop.ViewModels;

/// <summary>Archiving several conversations in one go, as the sidebar's bar and the delete dialog's "改为归档" do.</summary>
internal static class ConversationArchiving
{
    /// <summary>
    /// Archives each of <paramref name="roots"/> (each with its whole subtree, as a single archive does). Returns the
    /// ones refused because an answer or summary in them runs, whether storage refused, and how many were archived before
    /// it did (each archive is its own transaction); it goes on past refusals, and stops at the first storage refusal.
    /// </summary>
    public static async Task<(List<ConversationId> Busy, bool StorageFailed, int Archived)> ArchiveAllAsync(IConversations conversations, IEnumerable<ConversationId> roots)
    {
        var busy = new List<ConversationId>();
        var archived = 0;
        foreach (var root in roots)
        {
            try
            {
                var outcome = await conversations.ArchiveAsync(root, CancellationToken.None);
                busy.AddRange(outcome.Busy);
                if (outcome is { Busy.Count: 0, Missing: false })
                {
                    archived++;
                }
            }
            catch (StorageWriteException)
            {
                return (busy, true, archived);
            }
        }

        return (busy, false, archived);
    }

    /// <summary>What to say when storage refused: nothing changed, or how many were archived before it did.</summary>
    public static string StorageRefusal(int archived) => archived > 0 ? UiText.ArchivePartlyStored(archived) : UiText.StorageRefused;

    public static async Task<Dictionary<ConversationId, string>> TitlesAsync(IConversations conversations, WorkspaceId workspace) =>
        (await conversations.ListAsync(workspace, CancellationToken.None))
            .ToDictionary(r => r.Conversation.Id, r => UiText.ConversationTitle(r.Conversation, r.FirstQuestion, r.Quote));

    /// <summary>The titles of <paramref name="ids"/>, in order; one not listed in the workspace reads as a new conversation.</summary>
    public static async Task<IReadOnlyList<string>> TitlesAsync(IConversations conversations, WorkspaceId workspace, IEnumerable<ConversationId> ids)
    {
        var titles = await TitlesAsync(conversations, workspace);
        return [.. ids.Select(id => titles.GetValueOrDefault(id, UiText.NewConversation))];
    }
}
