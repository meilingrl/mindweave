using System.Security.Cryptography;
using System.Text;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;

namespace Mindweave.Core.Context;

/// <summary>
/// Identity of a context summary: the conversation whose messages it covers (MW-C02), the covered seq range,
/// a hash of the exact messages selected in it, and the prompt version. A summary is reused only when all match,
/// so a range whose answer was later superseded never reuses a summary of the older attempt.
/// </summary>
public sealed record SummaryKey(ConversationId Conversation, int FromSeq, int ToSeq, string InputHash, int PromptVersion);

/// <summary>A run of one conversation's context items that may be sent as a summary instead.</summary>
/// <param name="Closed">Closed chunks have boundaries fixed by the conversation's start and are reusable; a tail is not.</param>
public sealed record ContextChunk(SummaryKey Key, IReadOnlyList<ContextItem> Items, bool Closed);

public abstract record ContextPart
{
    private protected ContextPart()
    {
    }
}

public sealed record RawPart(ContextItem Item) : ContextPart;

public sealed record SummaryPart(ContextChunk Chunk) : ContextPart;

/// <summary>
/// What one request sends, in order: raw messages and summaries standing in for older runs; and, planned apart from them
/// (architecture §15.4), how each attachment of those messages is sent.
/// </summary>
public sealed record ContextPlan(IReadOnlyList<ContextPart> Parts, int EstimatedTokens)
{
    public ContextPlan(IReadOnlyList<ContextPart> parts, int estimatedTokens, IReadOnlyList<ResourcePlacement> resources)
        : this(parts, estimatedTokens) => Resources = resources;

    public IEnumerable<ContextChunk> Summaries => Parts.OfType<SummaryPart>().Select(p => p.Chunk);

    public IEnumerable<ContextItem> RawItems => Parts.OfType<RawPart>().Select(p => p.Item);

    public bool IsCompressed => Parts.Any(p => p is SummaryPart);

    public IReadOnlyList<ResourcePlacement> Resources { get; init; } = [];

    /// <summary>Some attachment is not sent whole: as its summary, summary and parts, or an older image left out.</summary>
    public bool IsResourceReduced => Resources.Any(r => r.IsReduced);
}

public enum ContextRejection
{
    /// <summary>The question and the required source alone exceed the budget.</summary>
    QuestionTooLarge,

    /// <summary>Even with every older run summarized, the request does not fit.</summary>
    HistoryTooLong,
}

public sealed record PlanOutcome(ContextPlan? Plan, ContextRejection? Rejection);

/// <summary>
/// Chooses what a request sends within a token budget (architecture §6.1). Required items — the current question,
/// the branch's quoted first question, and the direct source answer with its question — are always sent as they
/// are. Everything else is cut into chunks per conversation; when the raw material does not fit, chunks are
/// replaced by summaries from the oldest on (the conversations above first, each with its reusable closed chunks before
/// its tail), until it fits.
/// </summary>
public static class ContextPlanner
{
    public const int PromptVersion = 1;
    public const int ChunkTokens = 4_000;

    /// <summary>Assumed size of a summary not generated yet.</summary>
    public const int UnknownSummaryTokens = 800;

    /// <param name="knownSummaryTokens">Size of an already stored summary for a key, or null if there is none.</param>
    /// <param name="phrases">The model-facing phrases of the language the request is built in.</param>
    public static PlanOutcome Plan(IReadOnlyList<ContextSegment> ancestors, ContextSegment own, int budget, Func<SummaryKey, int?> knownSummaryTokens, IModelPhrases phrases) =>
        Plan(ancestors, own, budget, knownSummaryTokens, [], phrases);

    /// <summary>
    /// The plan with the attachments of the planned messages as a separate layer (architecture §15.4). Everything is sent
    /// whole when it fits. Otherwise, in this order, each step taken only while the request still does not fit: older
    /// questions' attachments switch to their summaries (older images are left out); older conversation is summarized as
    /// before; the current question's attachments are sent as their summary and the chunks most relevant to the question.
    /// When the current attachments cannot go whole even with the first two steps taken in full, they are cut anyway: the
    /// first two steps then go only as far as the attachments' smallest form needs, and the attachments take the room left
    /// (health check P5-4). A run of conversation is never replaced by a summary that is not smaller than it. When even that
    /// does not fit, the question is refused (<see cref="ContextRejection.QuestionTooLarge"/>): nothing is cut silently.
    /// </summary>
    /// <param name="resources">Every attachment of the conversation chain, each naming the message that carries it.</param>
    /// <param name="phrases">The model-facing phrases of the language the request is built in.</param>
    public static PlanOutcome Plan(
        IReadOnlyList<ContextSegment> ancestors, ContextSegment own, int budget, Func<SummaryKey, int?> knownSummaryTokens, IReadOnlyList<ResourceCandidate> resources,
        IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(ancestors);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(knownSummaryTokens);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(phrases);
        (ancestors, own) = BranchContext.Carry(ancestors, own);
        var items = BranchContext.Assemble(ancestors, own, phrases);
        var cost = items.ToDictionary(i => i, i => TokenEstimator.Message(i.Text));
        var layer = new ResourceLayer(items, resources, phrases);
        var total = TokenEstimator.PerRequest + cost.Values.Sum() + layer.Tokens;
        if (total <= budget)
        {
            return new PlanOutcome(new ContextPlan([.. items.Select(i => (ContextPart)new RawPart(i))], total, layer.Placements()), null);
        }

        var required = Required(items, ancestors, own);
        if (TokenEstimator.PerRequest + required.Sum(i => cost[i]) + layer.MinimalTokens > budget)
        {
            return new PlanOutcome(null, ContextRejection.QuestionTooLarge);
        }

        var chunks = Chunks(items, required, [.. ancestors.Select(a => a.Conversation), own.Conversation], cost);
        var saving = chunks.ToDictionary(c => c, c => c.Items.Sum(i => cost[i]) - SummaryTokens(c, knownSummaryTokens, phrases));

        // The room steps 1 and 2 make for the current attachments: all of them whole when that can be reached; otherwise they
        // are cut in step 3 whatever happens, so the older material is reduced only as far as their smallest form needs.
        var current = layer.CurrentTokens;
        var rest = total - current;
        var restLeast = rest - layer.OlderSavings - saving.Values.Where(s => s > 0).Sum();
        var restBudget = budget - (restLeast + current <= budget ? current : layer.CurrentMinimalTokens);

        // 1. Older questions' attachments as summaries, oldest first.
        rest = layer.ReduceOlder(rest, restBudget);

        // 2. Older conversation as summaries, skipping a run whose summary would not be smaller. Farthest from the question
        // first: the conversations above in chain order, then this one; within each, reusable closed runs before its tail.
        // The branch's newest exchange goes last (low finding requirements-6: closed runs of the whole chain went first, so
        // a long last exchange was summarized while older background above was still sent whole).
        var summarized = new List<ContextChunk>();
        foreach (var chunk in chunks.GroupBy(c => c.Key.Conversation).SelectMany(g => g.Where(c => c.Closed).Concat(g.Where(c => !c.Closed))))
        {
            if (rest <= restBudget)
            {
                break;
            }

            if (saving[chunk] > 0)
            {
                rest -= saving[chunk];
                summarized.Add(chunk);
            }
        }

        // 2b. When the summaries of single runs are still too many, older runs are summarized together in larger runs.
        if (rest > restBudget)
        {
            rest = Coarsen(chunks, summarized, cost, rest, restBudget, knownSummaryTokens, phrases);
        }

        // 3. The current question's attachments as summary and relevant parts, in the room left.
        total = rest + current;
        if (total > budget)
        {
            total = layer.ReduceCurrent(total, budget);
        }

        if (total > budget)
        {
            return new PlanOutcome(null, layer.Count > 0 ? ContextRejection.QuestionTooLarge : ContextRejection.HistoryTooLong);
        }

        var owner = summarized.SelectMany(c => c.Items.Select(i => (Item: i, Chunk: c))).ToDictionary(x => x.Item, x => x.Chunk);
        var parts = new List<ContextPart>();
        foreach (var item in items)
        {
            if (!owner.TryGetValue(item, out var chunk))
            {
                parts.Add(new RawPart(item));
            }
            else if (chunk.Items[0] == item)
            {
                parts.Add(new SummaryPart(chunk));
            }
        }

        return new PlanOutcome(new ContextPlan(parts, total, layer.Placements()), null);
    }

    /// <summary>The text a summary is sent as, including its framing; its length is what the budget counts.</summary>
    public static string SummaryMessage(SummaryKey key, string summary, IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(phrases);
        return $"{phrases.EarlierSummarized(key.FromSeq + 1, key.ToSeq + 1)}\n\n{summary}";
    }

    /// <summary>What a stored summary costs when sent.</summary>
    public static int SummaryTokens(SummaryKey key, string summary, IModelPhrases phrases) => TokenEstimator.Message(SummaryMessage(key, summary, phrases));

    /// <summary>What a summarized run costs in a plan: its stored summary's size, or the size assumed for one not written yet.</summary>
    public static int TokensOf(ContextChunk chunk, Func<SummaryKey, int?> known, IModelPhrases phrases)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(phrases);
        return SummaryTokens(chunk, known, phrases);
    }

    private static int SummaryTokens(ContextChunk chunk, Func<SummaryKey, int?> known, IModelPhrases phrases) =>
        known(chunk.Key) ?? SummaryTokens(chunk.Key, string.Empty, phrases) + UnknownSummaryTokens;

    /// <summary>
    /// Summarizes older runs together when the summaries of single runs do not fit (the owner's hand test of P5-1,
    /// 2026-12-03: a conversation of 60,000 tokens left fifteen summaries, too many for a window of 8,000–12,000). First,
    /// within each conversation, aligned blocks of two, four, eight… closed runs whose summaries are all in place become one
    /// run, oldest first; the blocks are counted from the conversation's start, so their summaries are reused as the
    /// conversation grows. When that is still not enough, each conversation's oldest runs are joined into one, oldest
    /// conversation first. A joined run is written from the original messages like any other (in pieces when large), never
    /// from the summaries it replaces, and only when its summary is smaller than what it replaces.
    /// </summary>
    /// <param name="summarized">The runs summarized so far, in order; replaced by the result.</param>
    /// <returns>The size of the request without the current attachments.</returns>
    private static int Coarsen(
        List<ContextChunk> chunks, List<ContextChunk> summarized, Dictionary<ContextItem, int> cost, int rest, int target, Func<SummaryKey, int?> known, IModelPhrases phrases)
    {
        var isSummary = summarized.ToHashSet();
        var conversations = chunks.Select(c => c.Key.Conversation).Distinct().ToList();
        var units = conversations.ToDictionary(c => c, c => chunks.Where(k => k.Key.Conversation == c)
            .Select((k, i) => new Unit(k, isSummary.Contains(k), isSummary.Contains(k) ? SummaryTokens(k, known, phrases) : k.Items.Sum(item => cost[item]), i, 1)).ToList());

        bool Join(ConversationId conversation, int from, int count)
        {
            var list = units[conversation];
            var members = list.GetRange(from, count);
            var joined = Chunk(conversation, [.. members.SelectMany(m => m.Chunk.Items)], closed: members.All(m => m.Chunk.Closed));
            var joinedCost = SummaryTokens(joined, known, phrases);
            var replaced = members.Sum(m => m.Cost);
            if (joinedCost >= replaced)
            {
                return false;
            }

            list.RemoveRange(from, count);
            list.Insert(from, new Unit(joined, true, joinedCost, members[0].First, members.Sum(m => m.Runs)));
            rest -= replaced - joinedCost;
            return true;
        }

        // Aligned blocks of closed runs, all summarized.
        var closed = conversations.ToDictionary(c => c, c => chunks.Count(k => k.Key.Conversation == c && k.Closed));
        for (var size = 2; rest > target && size <= closed.Values.DefaultIfEmpty(0).Max(); size *= 2)
        {
            foreach (var conversation in conversations)
            {
                for (var start = 0; rest > target && start + size <= closed[conversation]; start += size)
                {
                    var list = units[conversation];
                    var from = list.FindIndex(u => u.First == start);
                    var to = list.FindIndex(u => u.First + u.Runs == start + size);
                    if (from >= 0 && to > from && list.GetRange(from, to - from + 1).All(u => u.Summary))
                    {
                        Join(conversation, from, to - from + 1);
                    }
                }
            }
        }

        // The oldest runs of each conversation joined into one, oldest conversation first.
        foreach (var conversation in conversations)
        {
            var list = units[conversation];
            while (rest > target && list.Count > 1)
            {
                var count = 2;
                while (count <= list.Count && !Join(conversation, 0, count))
                {
                    count++;
                }

                if (count > list.Count)
                {
                    break;
                }
            }
        }

        summarized.Clear();
        summarized.AddRange(conversations.SelectMany(c => units[c]).Where(u => u.Summary).Select(u => u.Chunk));
        return rest;
    }

    /// <summary>A run as it stands while runs are joined: <paramref name="Runs"/> chunks from chunk <paramref name="First"/> on.</summary>
    private sealed record Unit(ContextChunk Chunk, bool Summary, int Cost, int First, int Runs);

    private static HashSet<ContextItem> Required(IReadOnlyList<ContextItem> items, IReadOnlyList<ContextSegment> ancestors, ContextSegment own)
    {
        var required = new HashSet<ContextItem> { items[^1] };
        var ownItems = items.Where(i => i.Message.ConversationId == own.Conversation).ToList();
        if (own.Quote is not null && ownItems.FirstOrDefault(i => i.Message.Role == MessageRole.User) is { } quoted)
        {
            required.Add(quoted);
        }

        if (ancestors.Count > 0)
        {
            var parentItems = items.Where(i => i.Message.ConversationId == ancestors[^1].Conversation).ToList();
            if (parentItems.Count > 0 && parentItems[^1].Message.Role == MessageRole.Assistant)
            {
                required.Add(parentItems[^1]);
                if (parentItems.Count > 1 && parentItems[^2].Message.Role == MessageRole.User)
                {
                    required.Add(parentItems[^2]);
                }
            }
        }

        return required;
    }

    /// <summary>
    /// Chunks per conversation over its non-required items, in chain order. A chunk closes at a question once it
    /// reaches <see cref="ChunkTokens"/>, so boundaries depend only on where the conversation starts.
    /// </summary>
    private static List<ContextChunk> Chunks(IReadOnlyList<ContextItem> items, HashSet<ContextItem> required, IReadOnlyList<ConversationId> chain, Dictionary<ContextItem, int> cost)
    {
        var chunks = new List<ContextChunk>();
        foreach (var conversation in chain)
        {
            var run = items.Where(i => i.Message.ConversationId == conversation && !required.Contains(i)).ToList();
            var current = new List<ContextItem>();
            var size = 0;
            foreach (var item in run)
            {
                if (item.Message.Role == MessageRole.User && size >= ChunkTokens)
                {
                    chunks.Add(Chunk(conversation, current, closed: true));
                    current = [];
                    size = 0;
                }

                current.Add(item);
                size += cost[item];
            }

            if (current.Count > 0)
            {
                chunks.Add(Chunk(conversation, current, closed: size >= ChunkTokens));
            }
        }

        return chunks;
    }

    private static ContextChunk Chunk(ConversationId conversation, List<ContextItem> items, bool closed)
    {
        var ids = string.Join(',', items.Select(i => i.Message.Id));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ids)))[..32];
        return new ContextChunk(new SummaryKey(conversation, items[0].Message.Seq, items[^1].Message.Seq, hash, PromptVersion), items, closed);
    }
}
