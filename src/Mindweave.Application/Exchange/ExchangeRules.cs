using Mindweave.Core.Conversations;

namespace Mindweave.Application.Exchange;

/// <summary>
/// The rules a share and a manual backup have in common when they are brought in (health check C4-3): the order in which a
/// document's conversations are taken, what may arrive among the numbers a conversation already has, how far a summary
/// covers, and where a branch may leave from. <see cref="Import.ImportRules"/> and <see cref="ManualBackup.ManualBackupImportRules"/> keep only how each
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
    /// How far a summary that arrives covers its conversation (review of 2026-12-08, import-0.6.18-7): at most up to the last of
    /// the <paramref name="known"/> numbers, the messages known to be what it read. Null when none is known: a covered branch
    /// then had no finished message, and a version covers the first number, the store's floor. A file leaves out a question
    /// taken back and an attempt without text (D-061) that a summary may have read, so an honest number can be past its last
    /// message; a number past every message known would hide the later content another file adds.
    /// </summary>
    public static int? CoveredWithin(int toSeq, IEnumerable<int> known)
    {
        ArgumentNullException.ThrowIfNull(known);
        int? last = null;
        foreach (var seq in known)
        {
            last = Math.Max(last ?? seq, seq);
        }

        return last is { } end ? Math.Min(toSeq, end) : null;
    }

    /// <summary>
    /// A manual backup's document with every summary's coverage within the messages it holds (<see cref="CoveredWithin"/>): each
    /// version, the current one too, and each branch it covers that the document holds. The package holds every finished
    /// message of its side, so an honest number is never cut. The reader keeps it so, before a join renumbers anything. A
    /// branch the document does not hold keeps its number: nothing in the document bounds it. A share is bounded when it is
    /// planned, with what the store holds (<see cref="Import.ImportRules.Plan"/>).
    /// </summary>
    public static ExchangeDocument CoverageWithinMessages(ExchangeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var held = new Dictionary<ConversationId, IEnumerable<int>>();
        foreach (var conversation in document.Conversations)
        {
            if (conversation.Content is { } content)
            {
                held.TryAdd(conversation.Id, content.Messages.Select(m => m.Seq));
            }
        }

        return document with
        {
            Conversations = [.. document.Conversations.Select(c => c.Content is not { } content || (content.Summary is null && content.History is null) ? c : c with
            {
                Content = content with
                {
                    Summary = content.Summary is { } summary ? summary with { ToSeq = CoveredWithin(summary.ToSeq, held[c.Id]) ?? 0 } : null,
                    History = content.History is { } history ? history with
                    {
                        Versions = [.. history.Versions.Select(v => v with
                        {
                            ToSeq = CoveredWithin(v.ToSeq, held[c.Id]) ?? 0,
                            Branches = [.. v.Branches.Select(b => b.ToSeq is { } to && held.TryGetValue(b.Conversation, out var messages) ? b with { ToSeq = CoveredWithin(to, messages) } : b)],
                        })],
                    } : null,
                },
            })],
        };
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
