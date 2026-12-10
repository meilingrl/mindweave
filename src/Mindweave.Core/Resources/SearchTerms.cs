using System.Globalization;
using System.Text;

namespace Mindweave.Core.Resources;

/// <summary>
/// Terms for local keyword retrieval over chunks (architecture §15.4): words of letters and digits, lower-cased, and runs of
/// CJK characters as overlapping character pairs ("机器学习" → "机器 器学 学习"), since CJK text has no spaces. The index stores
/// <see cref="Of"/> of each chunk; a question becomes <see cref="Query"/> of the same terms, any of which may match.
/// </summary>
public static class SearchTerms
{
    /// <summary>At most this many distinct terms of a question are searched for.</summary>
    public const int MaxQueryTerms = 64;

    /// <summary>Chinese particles and pronouns: alone, or in a pair, they say nothing of what a text is about.</summary>
    public const string Particles = "的了吗呢吧么着我你他她它们是也都就这那";

    /// <summary>English function words: as <see cref="Particles"/> in Chinese, they are in nearly every text and say nothing of it.</summary>
    private static readonly HashSet<string> FunctionWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "of", "to", "in", "on", "at", "by", "for", "with", "from", "into", "and", "or", "but", "is", "are", "was",
        "were", "be", "been", "as", "this", "that", "i", "you", "he", "she", "we", "they",
    };

    public static string Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Join(' ', Terms(text));
    }

    /// <summary>An FTS5 query matching chunks with any term of <paramref name="question"/>, or null when it has none.</summary>
    public static string? Query(string question)
    {
        var terms = QueryTerms(question);
        return terms.Count == 0 ? null : string.Join(" OR ", terms.Select(t => "\"" + t.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
    }

    /// <summary>
    /// The distinct terms of <paramref name="question"/> that are searched for as words of the text (<see cref="Of"/>), at most
    /// <see cref="MaxQueryTerms"/>. A word that is in nearly every text is left out: a lone Chinese particle or pronoun (的 of
    /// "学习 的 方法"), or an English function word (a and of of "a history of rome"). Any other lone CJK character (a run of
    /// one) is a word of its own and is kept: 猫 of "猫 疾病", 股 of "A股".
    /// </summary>
    public static IReadOnlyList<string> QueryTerms(string question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Terms(question).Where(Tells).Distinct(StringComparer.Ordinal).Take(MaxQueryTerms).ToList();
    }

    /// <summary>
    /// The terms of <paramref name="question"/> for a search that finds them anywhere in a text, inside words too (summaries
    /// scored in memory, messages found by <c>instr</c>, and the excerpts cut around what was found): <see cref="QueryTerms"/>
    /// without a term of one letter or digit. Inside words, the x of "x ray" is in many texts; as a word of the text it can tell
    /// texts apart (the 7 of "青鸾-7").
    /// </summary>
    public static IReadOnlyList<string> SubstringTerms(string question) =>
        [.. QueryTerms(question).Where(t => !IsOne(t, out var c) || IsCjk(c))];

    /// <summary>A term that can tell texts apart: neither an English function word nor a lone Chinese particle or pronoun.</summary>
    private static bool Tells(string term) =>
        !FunctionWords.Contains(term) && !(IsOne(term, out var c) && IsCjk(c) && Particles.Contains(term, StringComparison.Ordinal));

    /// <summary>A term of one character: a letter or digit, or a lone CJK character.</summary>
    private static bool IsOne(string term, out Rune rune)
    {
        rune = Rune.GetRuneAt(term, 0);
        return rune.Utf16SequenceLength == term.Length;
    }

    private static IEnumerable<string> Terms(string text)
    {
        var word = new StringBuilder();
        var cjk = new List<string>();
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsCjk(rune))
            {
                foreach (var t in Flush(word))
                {
                    yield return t;
                }

                cjk.Add(rune.ToString());
                continue;
            }

            foreach (var t in Pairs(cjk))
            {
                yield return t;
            }

            if (Rune.IsLetterOrDigit(rune))
            {
                word.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else
            {
                foreach (var t in Flush(word))
                {
                    yield return t;
                }
            }
        }

        foreach (var t in Flush(word))
        {
            yield return t;
        }

        foreach (var t in Pairs(cjk))
        {
            yield return t;
        }
    }

    private static List<string> Flush(StringBuilder word)
    {
        if (word.Length == 0)
        {
            return [];
        }

        var term = word.ToString();
        word.Clear();
        return [term];
    }

    private static List<string> Pairs(List<string> run)
    {
        var pairs = run.Count switch
        {
            0 => [],
            1 => [run[0]],
            _ => Enumerable.Range(0, run.Count - 1).Select(i => run[i] + run[i + 1]).ToList(),
        };
        run.Clear();
        return pairs;
    }

    private static bool IsCjk(Rune rune)
    {
        var category = Rune.GetUnicodeCategory(rune);
        if (category != UnicodeCategory.OtherLetter)
        {
            return false;
        }

        var v = rune.Value;
        return v is (>= 0x3040 and <= 0x30FF) or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7AF)
            or (>= 0xF900 and <= 0xFAFF) or (>= 0x20000 and <= 0x2FA1F);
    }
}
