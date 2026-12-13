using Mindweave.Application.Storage;
using Mindweave.Core.Summaries;

namespace Mindweave.Application.MeaningSearch;

/// <summary>
/// The keyword ranking of a workspace's summaries that 检索总结 and the user's search share (requirements §10.4.4 and
/// §10.11.3, item 7; architecture §15.6): titles weigh more than bodies. Scored in memory (decision R3: a workspace holds tens
/// to hundreds of summaries).
/// </summary>
public static class SummaryRanking
{
    /// <summary>
    /// The summaries of <paramref name="entries"/> that hold any of <paramref name="terms"/> (from
    /// <see cref="Core.Resources.SearchTerms.SubstringTerms"/>), best first; <paramref name="bodies"/> holds each current version's
    /// body. Each term counts once per place it appears, weighted by how rare it is across the summaries: a title match triple,
    /// a body match once for each time it appears, up to three. Ties go to the summary updated last.
    /// </summary>
    public static IReadOnlyList<SummaryEntry> ByKeyword(
        IReadOnlyList<string> terms, IReadOnlyList<SummaryEntry> entries, IReadOnlyDictionary<SummaryVersionId, string> bodies)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(bodies);
        var documents = entries.Select(e => (Entry: e, Title: e.Current.Title, Body: bodies.GetValueOrDefault(e.Current.Id) ?? string.Empty)).ToList();
        var frequency = terms.Distinct(StringComparer.Ordinal)
            .ToDictionary(t => t, t => documents.Count(d => Has(d.Title, t) || Has(d.Body, t)), StringComparer.Ordinal);
        return [.. documents
            .Select(d => (d.Entry, Score: frequency.Keys.Sum(t =>
            {
                var weight = Math.Log(1 + ((double)documents.Count / Math.Max(1, frequency[t])));
                return weight * ((Has(d.Title, t) ? 3 : 0) + Math.Min(3, Count(d.Body, t)));
            })))
            .Where(d => d.Score > 0)
            .OrderByDescending(d => d.Score)
            .ThenByDescending(d => d.Entry.Node.UpdatedAt)
            .Select(d => d.Entry)];
    }

    private static bool Has(string text, string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static int Count(string text, string term)
    {
        var count = 0;
        for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, at + term.Length, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        return count;
    }
}
