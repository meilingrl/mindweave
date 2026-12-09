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
/// the first list, then of the next. The one use of a score is <see cref="Lead"/>: a clear winner by meaning comes first.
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
    /// How much closer in meaning (cosine) the closest item must be than each item the merge put above it to come first. On
    /// the real-service check of 2026-12-08 the right part scored 0.528 or more and parts about something else at most 0.384,
    /// on both services; a clear lead is well inside that gap.
    /// </summary>
    public const double ClearLead = 0.15;

    /// <summary>
    /// <paramref name="merged"/>, with the closest item by meaning first when it leads clearly (<see cref="ClearLead"/>) over every
    /// item the merge put above it. Rank alone cannot see such a lead: an item that any keyword list holds, even for one very
    /// common word, gets two shares and comes above an item found by meaning alone. <paramref name="byMeaning"/> is best first;
    /// an item without a score of its own was beyond its reach and counts as close as its last.
    /// </summary>
    public static IReadOnlyList<T> Lead<T>(IReadOnlyList<T> merged, IReadOnlyList<(T Item, double Score)> byMeaning)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(merged);
        ArgumentNullException.ThrowIfNull(byMeaning);
        if (byMeaning.Count == 0)
        {
            return merged;
        }

        var (best, top) = byMeaning[0];
        var scores = new Dictionary<T, double>();
        foreach (var (item, score) in byMeaning)
        {
            scores.TryAdd(item, score);
        }

        var floor = byMeaning[^1].Score;
        var comparer = EqualityComparer<T>.Default;
        for (var i = 0; i < merged.Count; i++)
        {
            if (comparer.Equals(merged[i], best))
            {
                return i == 0 ? merged : [best, .. merged.Where(m => !comparer.Equals(m, best))];
            }

            if (top - scores.GetValueOrDefault(merged[i], floor) < ClearLead)
            {
                return merged;
            }
        }

        return merged;
    }
}
