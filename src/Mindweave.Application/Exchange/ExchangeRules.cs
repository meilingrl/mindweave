using Mindweave.Core.Conversations;

namespace Mindweave.Application.Exchange;

/// <summary>
/// The rules a share and a manual backup have in common when they are brought in (health check C4-3): the order in which a
/// document's conversations are taken, what may arrive among the numbers a conversation already has, and where a branch
/// may leave from. <see cref="Import.ImportRules"/> and <see cref="ManualBackup.ManualBackupImportRules"/> keep only how each
/// kind compares with the store.
/// </summary>
public static class ExchangeRules
{
    /// <summary>The document's conversations, each after its parent, otherwise in the document's order.</summary>
    public static IEnumerable<ExchangeConversation> ParentsFirst(ExchangeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var byId = document.Conversations.ToDictionary(c => c.Id);
        var given = new HashSet<ConversationId>(byId.Count);
        var path = new Stack<ExchangeConversation>();
        foreach (var conversation in document.Conversations)
        {
            for (ExchangeConversation? at = conversation; at is not null && given.Add(at.Id); at = at.Parent is { } up ? byId.GetValueOrDefault(up) : null)
            {
                path.Push(at);
            }

            while (path.TryPop(out var next))
            {
                yield return next;
            }
        }
    }

    /// <summary>
    /// Whether messages arriving in a conversation that is here keep their own numbers (docs/design/sharing-import.md §2):
    /// none takes a number that is here, and what arrives below the last number here can only be an attempt that another
    /// answer replaced, which no context uses. Anything else would change what the user's own continuations are asked about.
    /// </summary>
    public static bool FitAtOwnNumbers(IEnumerable<(int Seq, MessageRole Role)> held, IEnumerable<(int Seq, MessageRole Role)> arriving)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(arriving);
        var here = held.ToList();
        var numbers = here.Select(m => m.Seq).ToHashSet();
        var coming = arriving.ToList();
        if (coming.Any(m => numbers.Contains(m.Seq)))
        {
            return false;
        }

        var last = here.Count > 0 ? here.Max(m => m.Seq) : int.MinValue;
        var merged = here.Select(m => (m.Seq, m.Role, IsNew: false)).Concat(coming.Select(m => (m.Seq, m.Role, IsNew: true))).OrderBy(m => m.Seq).ToList();
        return merged.Zip(merged.Skip(1)).All(p => !p.First.IsNew || p.First.Seq > last || (p.First.Role == MessageRole.Assistant && p.Second.Role == MessageRole.Assistant));
    }

    /// <summary>
    /// A branch leaves from any message, but a quoted sentence is always an answer's. <paramref name="role"/> is null when
    /// the message is not known, which only a branch without a quote can leave from.
    /// </summary>
    public static bool CanLeaveFrom(ExchangeBranchSource source, MessageRole? role)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Quote is null || role == MessageRole.Assistant;
    }
}
