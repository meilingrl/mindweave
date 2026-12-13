using System.Collections.Concurrent;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Summaries;

/// <summary>
/// The summaries the user already has on what a question is about (requirements §10.9, docs/design/reply-quality.md Q4): one
/// local keyword search of a workspace's summaries before an answer, whose titles go with the question so the model builds on
/// them. No model request. Words and CJK pairs are matched as the summary search tool matches them (<see cref="SearchTerms"/>);
/// words that carry no topic are left out.
/// <para>A summary matches when one of these holds:</para>
/// <list type="number">
/// <item>every word of its title is in the query;</item>
/// <item>a word of its title and at least <see cref="MinTerms"/> words in all are in the query;</item>
/// <item>at least <see cref="MinBodyTerms"/> words of the query are in its body.</item>
/// </list>
/// <para>In a workspace of at least three summaries, a word found in all of them says nothing and does not count. The
/// matches are ranked as the summary search tool ranks them (rare words weigh more, the title triple) and the first
/// <see cref="MaxTitles"/> are kept.</para>
/// <para>The search also covers the key points of the workspace's recaps (requirements §10.10.7, docs/design/return-and-review.md
/// R6), under the same limit: a recap is searched as its conversation's title with its key points as the body, and a match
/// gives both. A conversation that has a summary is searched by its summary only.</para>
/// </summary>
public sealed class MatchingSummaries(ISummaryStore summaries, IRecapStore recaps)
{
    /// <summary>
    /// The searched words of each summary body, by its version: a version's text never changes, so a body is read and split
    /// once, not before every answer. Per workspace, only the current versions of its last search are kept.
    /// </summary>
    private readonly ConcurrentDictionary<WorkspaceId, IReadOnlyDictionary<SummaryVersionId, HashSet<string>>> _bodyTerms = new();

    /// <summary>
    /// Per workspace, one string for each word of the bodies split since the start, which the kept sets share (the same words
    /// and pairs recur across bodies). It goes with the workspace's kept words; a word that only replaced versions had stays
    /// in it until then. Locked while used.
    /// </summary>
    private readonly ConcurrentDictionary<WorkspaceId, HashSet<string>> _words = new();

    /// <summary>At most this many matches, summaries and recaps together, go with a question.</summary>
    public const int MaxTitles = 3;

    /// <summary>A title match needs this many query words in the summary in all, unless the title is matched whole.</summary>
    public const int MinTerms = 2;

    /// <summary>Without a title match, the body must hold this many words of the query.</summary>
    public const int MinBodyTerms = 3;

    /// <summary>Characters of a body that are searched (a summary is usually far shorter).</summary>
    public const int MaxBody = 8_000;

    /// <summary>Characters of the query that are searched; a long question is about what its start says.</summary>
    public const int MaxQuery = 2_000;

    /// <summary>
    /// The best-matching summaries and recaps of <paramref name="workspace"/> for <paramref name="query"/>, best first; none of
    /// a conversation in <paramref name="excluded"/> (the ones whose text is in the request already).
    /// </summary>
    public async Task<IReadOnlyList<KnownMatch>> MatchesAsync(WorkspaceId workspace, string query, IReadOnlyCollection<ConversationId> excluded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(excluded);
        var terms = TermsOf(query.Length > MaxQuery ? query[..MaxQuery] : query);
        if (terms.Count == 0)
        {
            return [];
        }

        var all = await summaries.ListAsync(workspace, cancellationToken).ConfigureAwait(false);
        var summarized = all.Select(e => e.Node.Conversation).ToHashSet();
        var written = (await recaps.KeyPointsAsync(workspace, cancellationToken).ConfigureAwait(false))
            .Where(r => !summarized.Contains(r.Conversation) && r.KeyPoints.Count > 0)
            .ToList();
        var entries = all.Where(e => !excluded.Contains(e.Node.Conversation)).ToList();
        var recapEntries = written.Where(r => !excluded.Contains(r.Conversation)).ToList();

        // Before the return below, so what is kept follows the summaries even when there is nothing to rank (no body is read then).
        var bodyTerms = await BodyTermsAsync(workspace, all, entries, cancellationToken).ConfigureAwait(false);
        if (entries.Count == 0 && recapEntries.Count == 0)
        {
            return [];
        }

        var documents = entries.Select(e => new Document(
            e.Node.DisplayName,
            TermsOf(e.Node.DisplayName),
            bodyTerms.GetValueOrDefault(e.Current.Id) ?? [],
            e.Node.UpdatedAt)).ToList();
        documents.AddRange(recapEntries.Select(r => new Document(
            r.ConversationTitle ?? string.Empty,
            TermsOf(r.ConversationTitle ?? string.Empty),
            TermsOf(string.Join('\n', r.KeyPoints)),
            r.GeneratedAt)
        {
            KeyPoints = r.KeyPoints,
        }));
        return [.. Rank(terms, documents, all.Count + written.Count).Select(d => new KnownMatch(d.Name, d.KeyPoints ?? []))];
    }

    /// <summary>How many summary bodies of <paramref name="workspace"/> have their words kept in memory.</summary>
    public int KeptBodies(WorkspaceId workspace) => _bodyTerms.TryGetValue(workspace, out var kept) ? kept.Count : 0;

    /// <summary>
    /// The words kept of <paramref name="workspace"/>'s summary bodies go: it was deleted, so no later search of it would replace
    /// them, or a search found it has no summaries.
    /// </summary>
    public void Forget(WorkspaceId workspace)
    {
        _bodyTerms.TryRemove(workspace, out _);
        _words.TryRemove(workspace, out _);
    }

    /// <summary>
    /// The searched words of the bodies of <paramref name="entries"/>: those already split are taken from memory, the rest are
    /// read and split. What is kept for <paramref name="workspace"/> becomes the current versions of <paramref name="all"/>, so
    /// a replaced or deleted version is let go.
    /// </summary>
    private async Task<IReadOnlyDictionary<SummaryVersionId, HashSet<string>>> BodyTermsAsync(
        WorkspaceId workspace, IReadOnlyList<SummaryEntry> all, IReadOnlyList<SummaryEntry> entries, CancellationToken cancellationToken)
    {
        var known = _bodyTerms.GetValueOrDefault(workspace) ?? new Dictionary<SummaryVersionId, HashSet<string>>();
        var missing = entries.Select(e => e.Current.Id).Where(id => !known.ContainsKey(id)).ToList();
        var bodies = missing.Count == 0
            ? new Dictionary<SummaryVersionId, string>()
            : await summaries.ExcerptsAsync(missing, MaxBody, cancellationToken).ConfigureAwait(false);
        var words = bodies.Count == 0 ? null : _words.GetOrAdd(workspace, _ => new HashSet<string>(StringComparer.Ordinal));
        var kept = new Dictionary<SummaryVersionId, HashSet<string>>();
        foreach (var id in all.Select(e => e.Current.Id))
        {
            if (known.TryGetValue(id, out var terms))
            {
                kept[id] = terms;
            }
            else if (bodies.TryGetValue(id, out var body))
            {
                kept[id] = KeptTermsOf(body, words!);
            }
        }

        if (kept.Count == 0)
        {
            Forget(workspace);
        }
        else
        {
            _bodyTerms[workspace] = kept;
        }

        return kept;
    }

    /// <summary>
    /// <see cref="TermsOf"/> of a body that is kept: each word is the workspace's one string for it, from <paramref name="words"/>,
    /// in a set sized to what it holds.
    /// </summary>
    private static HashSet<string> KeptTermsOf(string body, HashSet<string> words)
    {
        var terms = TermsOf(body);
        var kept = new HashSet<string>(terms.Count, StringComparer.Ordinal);
        lock (words)
        {
            foreach (var term in terms)
            {
                if (!words.TryGetValue(term, out var shared))
                {
                    shared = term;
                    words.Add(shared);
                }

                kept.Add(shared);
            }
        }

        return kept;
    }

    /// <summary>
    /// The ranking itself, apart from storage: <paramref name="workspaceSize"/> counts the excluded summaries and recaps too.
    /// </summary>
    public static IReadOnlyList<Document> Rank(IReadOnlySet<string> terms, IReadOnlyList<Document> documents, int workspaceSize)
    {
        var frequency = terms.ToDictionary(t => t, t => documents.Count(d => d.Title.Contains(t) || d.Body.Contains(t)), StringComparer.Ordinal);

        // A word in every summary says nothing about which one; with fewer than three summaries every word still counts.
        bool Counts(string term) => workspaceSize < 3 || frequency[term] < documents.Count;
        double Weight(string term) => Math.Log(1 + ((double)documents.Count / Math.Max(1, frequency[term])));

        return [.. documents
            .Select(d =>
            {
                var inTitle = d.Title.Where(t => terms.Contains(t) && Counts(t)).ToList();
                var inBody = terms.Where(t => d.Body.Contains(t) && Counts(t)).ToList();
                var matched = inTitle.Union(inBody).Count();
                var matches = (d.Title.Count > 0 && d.Title.All(terms.Contains) && inTitle.Count > 0)
                    || (inTitle.Count > 0 && matched >= MinTerms)
                    || inBody.Count >= MinBodyTerms;
                var score = inTitle.Sum(t => 3 * Weight(t)) + inBody.Sum(Weight);
                return (Document: d, matches, score);
            })
            .Where(d => d.matches)
            .OrderByDescending(d => d.score)
            .ThenByDescending(d => d.Document.UpdatedAt)
            .Take(MaxTitles)
            .Select(d => d.Document)];
    }

    /// <summary>The searched words of a text: <see cref="SearchTerms"/>' words and CJK pairs, without those that carry no topic.</summary>
    public static HashSet<string> TermsOf(string text) =>
        [.. SearchTerms.Of(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(Carries)];

    /// <summary>
    /// A word that can say what a text is about: a word of at least three letters or two digits, or a CJK pair without a
    /// particle or pronoun in it (a pair across two words, such as "道的", is in almost any Chinese text); and not one of the
    /// common words of a question.
    /// </summary>
    private static bool Carries(string term)
    {
        if (term.Length < 2 || Common.Contains(term))
        {
            return false;
        }

        if (term.Length == 2 && term.All(c => c is >= 'a' and <= 'z'))
        {
            return false;
        }

        return !(term.Length == 2 && char.GetUnicodeCategory(term[0]) == System.Globalization.UnicodeCategory.OtherLetter
            && term.Any(c => SearchTerms.Particles.Contains(c)));
    }

    /// <summary>Words of a question that name no topic: question words, auxiliaries and the like, in English and Chinese pairs.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "the", "and", "are", "was", "were", "has", "have", "had", "does", "did", "can", "could", "would", "should", "will", "may",
        "might", "what", "why", "how", "when", "where", "which", "who", "whom", "whose", "that", "this", "these", "those", "there",
        "their", "they", "them", "then", "than", "with", "from", "into", "about", "for", "not", "but", "you", "your", "yours",
        "please", "explain", "tell", "give", "more", "some", "any", "all", "its", "it's", "also", "just", "only", "very", "much",
        "many", "one", "ones", "other", "same", "such", "like", "want", "know", "mean", "means", "use", "used", "get", "make",
        "between", "difference", "work", "works", "simpler", "again", "example", "examples", "say", "said", "thing", "things",
        "什么", "怎么", "为什", "为何", "如何", "哪些", "哪个", "是什", "么是", "是不", "不是", "有什", "么区", "区别", "一下", "可以",
        "能不", "不能", "这个", "那个", "这些", "那些", "这样", "那样", "一个", "我们", "你们", "他们", "我想", "想知", "知道", "请问",
        "解释", "说明", "讲讲", "介绍", "简单", "一点", "还有", "就是", "因为", "所以", "然后", "如果", "的是", "是怎", "么样", "怎样",
    };

    /// <summary>One summary or recap as the ranking sees it.</summary>
    public sealed record Document(string Name, HashSet<string> Title, HashSet<string> Body, DateTimeOffset UpdatedAt)
    {
        /// <summary>A recap's key points; null for a summary.</summary>
        public IReadOnlyList<string>? KeyPoints { get; init; }
    }
}

/// <summary>
/// What the user already has on a question (requirements §10.9, §10.10.7): a summary's display name, or a recap's conversation
/// title (empty while untitled) with its key points.
/// </summary>
public sealed record KnownMatch(string Title, IReadOnlyList<string> KeyPoints)
{
    /// <summary>A match on a recap, which carries its key points; a summary carries its title only.</summary>
    public bool IsRecap => KeyPoints.Count > 0;

    /// <summary>A summary's display name.</summary>
    public static KnownMatch Summary(string title) => new(title, []);
}
