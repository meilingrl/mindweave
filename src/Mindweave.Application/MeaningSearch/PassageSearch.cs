using System.Text;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.MeaningSearch;

/// <summary>What a passage of the user's search is part of.</summary>
public enum PassageKind
{
    Question,
    Answer,
    Summary,
    Attachment,
}

/// <summary>
/// One passage the user's search found (requirements §10.11.3, item 6): what it is part of and where that is, a short
/// <see cref="Excerpt"/> with the words searched for at <see cref="Marks"/>, and the range <see cref="Start"/>–<see cref="End"/>
/// of the owner's text it was taken from, for the jump: a message's text, a summary version's body, or an attachment's text.
/// </summary>
public sealed record Passage(PassageKind Kind, string Place, string Excerpt, IReadOnlyList<(int Start, int Length)> Marks, int Start, int End)
{
    /// <summary>The conversation of a question or answer.</summary>
    public ConversationId? Conversation { get; init; }

    public MessageId? Message { get; init; }

    public SummaryNodeId? Summary { get; init; }

    public ResourceId? Resource { get; init; }
}

/// <summary>The passages found, best first, and how search by meaning went.</summary>
public sealed record PassageResult(IReadOnlyList<Passage> Passages, MeaningOutcome Outcome)
{
    public static PassageResult Empty { get; } = new([], MeaningOutcome.NotUsed);
}

/// <summary>The user's search for passages (requirements §10.11.3, item 6), as pages use it.</summary>
public interface IPassageSearch
{
    /// <summary>
    /// The passages of the workspace for <paramref name="query"/>, best first, at most <see cref="PassageSearch.MaxPassages"/>:
    /// by keyword and, unless <paramref name="byMeaning"/> is false, by meaning (which may wait for the embedding service).
    /// </summary>
    Task<PassageResult> SearchAsync(WorkspaceId workspace, string query, bool byMeaning, CancellationToken cancellationToken);
}

/// <summary>
/// The user's search for passages inside one workspace (requirements §10.11.3, items 5 and 6; architecture §18.4): questions
/// and answers, current summaries and attachments, by keyword and by meaning, merged by rank. Keyword search alone when there
/// is no model for search by meaning, nothing indexed yet, or its request failed (<see cref="PassageResult.Outcome"/> says
/// which). The titles are the page's own and come first, at once; this is what comes below them.
/// </summary>
public sealed class PassageSearch(IPassageStore passages, ISummaryStore summaries, MeaningSearchService meaning) : IPassageSearch
{
    /// <summary>At most this many passages are shown.</summary>
    public const int MaxPassages = 8;

    /// <summary>Characters of an excerpt: about three lines of the details panel.</summary>
    public const int ExcerptLength = 120;

    /// <summary>Characters before the first word searched for, so it is read in its sentence.</summary>
    private const int Lead = 24;

    /// <summary>How many hits of each list take part in the merge.</summary>
    private const int Candidates = 24;

    /// <summary>Characters of a summary's body scored by keyword (a summary is far shorter).</summary>
    private const int MaxBody = 20_000;

    public Task<PassageResult> SearchAsync(WorkspaceId workspace, string query, CancellationToken cancellationToken) =>
        SearchAsync(workspace, query, byMeaning: true, cancellationToken);

    public async Task<PassageResult> SearchAsync(WorkspaceId workspace, string query, bool byMeaning, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        query = query.Trim();
        if (query.Length == 0)
        {
            return PassageResult.Empty;
        }

        var terms = SearchTerms.QueryTerms(query);
        var closeInMeaning = byMeaning ? meaning.PassagesAsync(workspace, query, Candidates * 2, cancellationToken) : Task.FromResult(MeaningResult.NotUsed);

        // By keyword: each kind ranked on its own, so none crowds the others out of the merge.
        var messages = await passages.FindMessagesAsync(workspace, terms, [], Candidates, cancellationToken).ConfigureAwait(false);
        var chunks = SearchTerms.Query(query) is { } fts ? await passages.FindChunksAsync(workspace, fts, Candidates, cancellationToken).ConfigureAwait(false) : [];
        var entries = await summaries.ListAsync(workspace, cancellationToken).ConfigureAwait(false);
        var bodies = terms.Count == 0
            ? new Dictionary<SummaryVersionId, string>()
            : await summaries.ExcerptsAsync([.. entries.Select(e => e.Current.Id)], MaxBody, cancellationToken).ConfigureAwait(false);
        var summaryHits = entries
            .Select(e => (Entry: e, Score: terms.Count(t => Has(e.Current.Title, t) || Has(bodies.GetValueOrDefault(e.Current.Id) ?? string.Empty, t))))
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.Entry.Node.UpdatedAt)
            .Take(Candidates)
            .Select(s => SummaryKey(s.Entry.Current.Id.ToString()))
            .ToList();

        var found = await closeInMeaning.ConfigureAwait(false);
        var closest = new Dictionary<string, MeaningHit>(StringComparer.Ordinal);
        foreach (var hit in found.Hits)
        {
            closest.TryAdd(KeyOf(hit), hit);
        }

        var keywordKeys = new HashSet<string>(StringComparer.Ordinal);
        List<string> messageKeys = [.. messages.Select(m => MessageKey(m.ToString()))];
        List<string> chunkKeys = [.. chunks.Select(c => ChunkKey(c.Resource.ToString(), c.Ordinal))];
        keywordKeys.UnionWith(messageKeys);
        keywordKeys.UnionWith(chunkKeys);
        keywordKeys.UnionWith(summaryHits);
        var merged = RankFusion.Lead(
            RankFusion.Merge(messageKeys, summaryHits, chunkKeys, [.. closest.Keys]), [.. found.Hits.Select(h => (KeyOf(h), h.Score))]);

        // Read what the best of them say. Both halves hold only what can be read here (attachments, not tool results), so a
        // key is skipped only when its content was deleted meanwhile; nothing past these is read.
        var wanted = merged.Take(MaxPassages * 2).ToList();
        var messageTexts = await passages.MessagesAsync(
                [.. wanted.Where(k => k.StartsWith('m')).Select(k => MessageId.Parse(k[2..]))], cancellationToken)
            .ConfigureAwait(false);
        var chunkTexts = (await passages.ChunksAsync(
                [.. wanted.Where(k => k.StartsWith('c')).Select(ParseChunk)], cancellationToken)
            .ConfigureAwait(false)).ToDictionary(c => ChunkKey(c.Resource.ToString(), c.Ordinal), StringComparer.Ordinal);
        var entriesByVersion = entries.ToDictionary(e => SummaryKey(e.Current.Id.ToString()), StringComparer.Ordinal);

        var result = new List<Passage>();
        foreach (var key in wanted)
        {
            if (result.Count == MaxPassages)
            {
                break;
            }

            // A passage found by keyword shows its words; one found by meaning alone shows its closest part.
            var part = keywordKeys.Contains(key) ? null : closest.GetValueOrDefault(key);
            Passage? passage = key[0] switch
            {
                'm' when messageTexts.GetValueOrDefault(MessageId.Parse(key[2..])) is { } m =>
                    Cut(m.Role == MessageRole.User ? PassageKind.Question : PassageKind.Answer, m.ConversationTitle, m.Text, 0, terms, part) with
                    {
                        Conversation = m.Conversation,
                        Message = m.Message,
                    },
                's' when entriesByVersion.GetValueOrDefault(key) is { } e && await summaries.GetAsync(e.Node.Id, cancellationToken).ConfigureAwait(false) is { } detail =>
                    Cut(PassageKind.Summary, e.Node.DisplayName, detail.Current.Body, 0, terms, part) with { Summary = e.Node.Id },
                'c' when chunkTexts.GetValueOrDefault(key) is { } c =>
                    Cut(PassageKind.Attachment, c.Name, c.Text, c.Start, terms, part) with { Resource = c.Resource },
                _ => null,
            };
            if (passage is not null)
            {
                result.Add(passage);
            }
        }

        return new PassageResult(result, found.Outcome);
    }

    private static string MessageKey(string id) => "m:" + id;

    private static string SummaryKey(string version) => "s:" + version;

    private static string ChunkKey(string resource, int ordinal) => $"c:{resource}:{ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    private static (ResourceId, int) ParseChunk(string key)
    {
        var last = key.LastIndexOf(':');
        return (ResourceId.Parse(key[2..last]), int.Parse(key[(last + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string KeyOf(MeaningHit hit) => hit.Kind switch
    {
        EmbeddedKind.Message => MessageKey(hit.Owner),
        EmbeddedKind.Summary => SummaryKey(hit.Owner),
        _ => ChunkKey(hit.Owner, hit.Part),
    };

    private static bool Has(string text, string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The excerpt of <paramref name="text"/> (which starts at <paramref name="offset"/> of its owner's text): from a little
    /// before the first word searched for, or from the start of the part found by meaning, or from the start. Markdown marks
    /// and line breaks are taken out of what is shown; the range for the jump is in the owner's text as it is. At most
    /// <paramref name="length"/> characters are shown.
    /// </summary>
    public static Passage Cut(PassageKind kind, string place, string text, int offset, IReadOnlyList<string> terms, MeaningHit? part, int length = ExcerptLength)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(terms);
        int from;
        if (part is { } hit && hit.Start - offset >= 0 && hit.Start - offset < text.Length)
        {
            from = hit.Start - offset;
        }
        else
        {
            var first = terms.Select(t => text.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
            from = Math.Max(0, first - Lead);

            // Start at a sentence or line if one begins in the lead, never inside a surrogate pair.
            var stop = text.LastIndexOfAny(['\n', '。', '！', '？', '.', '!', '?'], Math.Max(0, first - 1), Math.Max(0, first - from));
            if (stop >= from && first > 0)
            {
                from = stop + 1;
            }
        }

        if (from > 0 && char.IsLowSurrogate(text[from]))
        {
            from--;
        }

        var to = Math.Min(text.Length, from + (length * 2));
        if (to < text.Length && char.IsHighSurrogate(text[to - 1]))
        {
            to--;
        }

        var shown = Plain(text[from..to]).Trim();
        var cut = to < text.Length || shown.Length > length;
        if (shown.Length > length)
        {
            shown = shown[..(char.IsHighSurrogate(shown[length - 1]) ? length - 1 : length)];
        }

        var excerpt = (from > 0 ? "…" : string.Empty) + shown + (cut ? "…" : string.Empty);
        var end = part is { } p && p.End - offset > from ? Math.Min(text.Length, p.End - offset) : to;
        return new Passage(kind, place, excerpt, MarksIn(excerpt, terms), offset + from, offset + end);
    }

    /// <summary>Text without Markdown's marks and with one space for each run of white space.</summary>
    private static string Plain(string markdown)
    {
        var plain = new StringBuilder(markdown.Length);
        foreach (var c in markdown)
        {
            if (c is '*' or '#' or '`' or '>' or '_' or '|')
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (plain.Length > 0 && plain[^1] != ' ')
                {
                    plain.Append(' ');
                }

                continue;
            }

            plain.Append(c);
        }

        return plain.ToString();
    }

    /// <summary>Where the words searched for are in <paramref name="excerpt"/>, overlapping ones joined.</summary>
    private static List<(int Start, int Length)> MarksIn(string excerpt, IReadOnlyList<string> terms)
    {
        var covered = new bool[excerpt.Length];
        foreach (var term in terms)
        {
            for (var at = excerpt.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = excerpt.IndexOf(term, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                Array.Fill(covered, true, at, term.Length);
            }
        }

        var marks = new List<(int, int)>();
        for (var i = 0; i < covered.Length; i++)
        {
            if (covered[i] && (i == 0 || !covered[i - 1]))
            {
                var length = 1;
                while (i + length < covered.Length && covered[i + length])
                {
                    length++;
                }

                marks.Add((i, length));
            }
        }

        return marks;
    }
}
