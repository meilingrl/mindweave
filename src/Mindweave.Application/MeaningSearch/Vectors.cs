using System.Buffers.Binary;

namespace Mindweave.Application.MeaningSearch;

/// <summary>Vectors as the index keeps them (architecture §18.4): float32, normalized to length 1, compared by dot product.</summary>
public static class Vectors
{
    /// <summary>The vector scaled to length 1; null for an empty, all-zero or non-finite one, which cannot be compared.</summary>
    public static float[]? Normalized(float[] vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        double sum = 0;
        foreach (var x in vector)
        {
            if (!float.IsFinite(x))
            {
                return null;
            }

            sum += (double)x * x;
        }

        if (vector.Length == 0 || sum <= 0)
        {
            return null;
        }

        var scale = 1 / Math.Sqrt(sum);
        var result = new float[vector.Length];
        for (var i = 0; i < vector.Length; i++)
        {
            result[i] = (float)(vector[i] * scale);
        }

        return result;
    }

    /// <summary>
    /// A stored vector read back for comparison with one of <paramref name="dimensions"/>; null when it does not fit (another
    /// length, a cut blob) or is damaged (non-finite values), so that its piece is indexed again.
    /// </summary>
    public static float[]? Decode(byte[] bytes, int dimensions)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length != dimensions * sizeof(float))
        {
            return null;
        }

        var vector = new float[dimensions];
        for (var i = 0; i < dimensions; i++)
        {
            var x = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * sizeof(float)));
            if (!float.IsFinite(x))
            {
                return null;
            }

            vector[i] = x;
        }

        return vector;
    }

    /// <summary>The cosine of two normalized vectors of one length.</summary>
    public static double Dot(float[] a, float[] b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        double sum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            sum += (double)a[i] * b[i];
        }

        return sum;
    }
}

/// <summary>
/// Merges rankings by rank, not by score (architecture §18.4): each list adds 1 / (<see cref="K"/> + rank) for every item it
/// holds (reciprocal rank fusion), so a keyword score and a cosine never have to be put on one scale. Ties keep the order of
/// the first list, then of the next. The one use of a score is <see cref="Lead"/>: an item clearly closer in meaning comes first.
/// </summary>
public static class RankFusion
{
    /// <summary>The usual constant: the top of a list counts more than the rest, but not overwhelmingly.</summary>
    public const int K = 60;

    public static IReadOnlyList<T> Merge<T>(params IReadOnlyList<T>[] rankings)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(rankings);
        var scores = new Dictionary<T, double>();
        var first = new Dictionary<T, int>();
        var order = 0;
        foreach (var ranking in rankings)
        {
            for (var rank = 0; rank < ranking.Count; rank++)
            {
                var item = ranking[rank];
                scores[item] = scores.GetValueOrDefault(item) + (1.0 / (K + rank + 1));
                first.TryAdd(item, order++);
            }
        }

        return [.. scores.OrderByDescending(s => s.Value).ThenBy(s => first[s.Key]).Select(s => s.Key)];
    }

    /// <summary>
    /// How much closer in meaning (cosine) an item must be than one the merge put above it to come before it. Checked on two
    /// services only (2026-12-08; 40 summary parts, 15 questions): on embedding-3 the right part scored 0.528 or more, and the
    /// best part for a question about nothing in the set at most 0.353; on text-embedding-v4, 0.579 or more against 0.384.
    /// The margin is inside each service's gap (0.175 and 0.195), not by much. A model whose cosines lie closer together may
    /// never show such a lead; the merge then stays by rank. A share of the spread below the top hit would follow such a
    /// model, but from the first hit to the eighth that spread was 0.02 to 0.10 for a question about nothing in the set, so a
    /// part about something else would pass a keyword match there.
    /// </summary>
    public const double ClearLead = 0.15;

    /// <summary>
    /// <paramref name="merged"/>, with each item found by meaning before the items right above it that it leads clearly in
    /// meaning (<see cref="ClearLead"/>). Rank alone cannot see such a lead: an item that any keyword list holds, even for one
    /// very common word, gets two shares and comes above an item found by meaning alone. <paramref name="byMeaning"/> is best
    /// first. An item missing from it that was <paramref name="compared"/> was beyond its reach and counts as close as its
    /// last; one that was not (not indexed yet) has no known closeness, and nothing passes it.
    /// </summary>
    public static IReadOnlyList<T> Lead<T>(IReadOnlyList<T> merged, IReadOnlyList<(T Item, double Score)> byMeaning, Func<T, bool> compared)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(merged);
        ArgumentNullException.ThrowIfNull(byMeaning);
        ArgumentNullException.ThrowIfNull(compared);
        if (byMeaning.Count == 0)
        {
            return merged;
        }

        var scores = new Dictionary<T, double>();
        foreach (var (item, score) in byMeaning)
        {
            scores.TryAdd(item, score);
        }

        var floor = byMeaning[^1].Score;
        double? Closeness(T item) => scores.TryGetValue(item, out var score) ? score : compared(item) ? floor : null;

        // Each item in turn, as in an insertion sort: one with a score of its own passes the items right above it while it
        // leads each clearly. The rest keep the merge's order.
        var order = new List<T>(merged.Count);
        foreach (var item in merged)
        {
            var at = order.Count;
            if (scores.TryGetValue(item, out var score))
            {
                while (at > 0 && Closeness(order[at - 1]) is { } above && score - above >= ClearLead)
                {
                    at--;
                }
            }

            order.Insert(at, item);
        }

        return order;
    }
}
