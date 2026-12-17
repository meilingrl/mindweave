using System.Globalization;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>Changes in the two stored texts. Equal lines anchor the comparison, even when a paragraph has moved.</summary>
internal static class SummaryComparison
{
    // Keep the table under a megabyte. A very long rewrite is still shown in full as a pair of passages.
    private const int CellLimit = 240_000;

    internal static IReadOnlyList<SummaryChange> Between(string currentTitle, string candidateTitle, string current, string candidate)
    {
        var changes = new List<SummaryChange>();
        if (currentTitle != candidateTitle)
        {
            changes.Add(SummaryChange.Create(currentTitle, candidateTitle, isTitle: true));
        }

        if (current == candidate)
        {
            return changes;
        }

        var before = current.ReplaceLineEndings("\n").Split('\n');
        var after = candidate.ReplaceLineEndings("\n").Split('\n');
        var first = 0;
        var end = before.Length;
        var otherEnd = after.Length;
        while (first < end && first < otherEnd && before[first] == after[first])
        {
            first++;
        }

        while (first < end && first < otherEnd && before[end - 1] == after[otherEnd - 1])
        {
            end--;
            otherEnd--;
        }

        var left = first;
        var right = first;
        if ((long)(end - first + 1) * (otherEnd - first + 1) <= CellLimit)
        {
            // Longest common subsequence. Line breaks are significant in Markdown, including empty lines.
            var same = new int[end - first + 1, otherEnd - first + 1];
            for (var a = end - 1; a >= first; a--)
            {
                for (var b = otherEnd - 1; b >= first; b--)
                {
                    var i = a - first;
                    var j = b - first;
                    same[i, j] = before[a] == after[b] ? 1 + same[i + 1, j + 1] : Math.Max(same[i + 1, j], same[i, j + 1]);
                }
            }

            var x = first;
            var y = first;
            while (x < end && y < otherEnd)
            {
                if (before[x] == after[y])
                {
                    AddChange(x, y);
                    left = ++x;
                    right = ++y;
                }
                else if (same[x - first + 1, y - first] >= same[x - first, y - first + 1])
                {
                    x++;
                }
                else
                {
                    y++;
                }
            }
        }

        AddChange(end, otherEnd);
        return changes;

        void AddChange(int x, int y)
        {
            if (left != x || right != y)
            {
                var oldText = string.Join("\n", before, left, x - left);
                var newText = string.Join("\n", after, right, y - right);
                changes.Add(SummaryChange.Create(oldText, newText, isTitle: false));
            }
        }
    }
}

/// <summary>A changed passage, with any shared opening and ending left in ordinary ink.</summary>
public sealed record SummaryChange(bool IsTitle, PassageText Before, PassageText After)
{
    public bool IsSpacingChange => !Before.HasText && !After.HasText;

    public bool HasBefore => Before.HasText;

    public bool HasAfter => After.HasText;

    public string CurrentLabel => IsTitle ? UiText.CurrentTitle : HasAfter ? UiText.CurrentPassage : UiText.CurrentOnly;

    public string CandidateLabel => IsTitle ? UiText.CandidateTitle : HasBefore ? UiText.CandidatePassage : UiText.CandidateOnly;

    internal static SummaryChange Create(string before, string after, bool isTitle)
    {
        // A combining mark or a surrogate can differ on its own. Split on text elements, never inside one.
        var a = StringInfo.ParseCombiningCharacters(before);
        var b = StringInfo.ParseCombiningCharacters(after);
        var start = 0;
        var count = Math.Min(a.Length, b.Length);
        while (start < count && EqualElement(start, start))
        {
            start++;
        }

        var tail = 0;
        while (start + tail < count && EqualElement(a.Length - 1 - tail, b.Length - 1 - tail))
        {
            tail++;
        }

        return new SummaryChange(isTitle, Split(before, a), Split(after, b));

        bool EqualElement(int i, int j) =>
            before.AsSpan(a[i], End(before, a, i + 1) - a[i]).SequenceEqual(after.AsSpan(b[j], End(after, b, j + 1) - b[j]));

        PassageText Split(string text, int[] indices)
        {
            var head = End(text, indices, start);
            var last = End(text, indices, indices.Length - tail);
            return new PassageText(text[..head], text[head..last], text[last..]);
        }

        static int End(string text, int[] indices, int index) => index == indices.Length ? text.Length : indices[index];
    }
}

public sealed record PassageText(string Prefix, string Changed, string Suffix)
{
    public bool HasText => !string.IsNullOrWhiteSpace(Prefix) || !string.IsNullOrWhiteSpace(Changed) || !string.IsNullOrWhiteSpace(Suffix);
}
