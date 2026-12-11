using System.Globalization;
using System.Text;
using Mindweave.Core.Conversations;
using Mindweave.Core.Text;

namespace Mindweave.Core.Summaries;

/// <summary>Pure rules for summaries: parsing generated output, naming, markers and version deletion.</summary>
public static class SummaryRules
{
    /// <summary>Progress past which a version counts as read (U2, MW-C30).</summary>
    public const double ReadThreshold = 0.9;

    /// <summary>Visible time a version needs in one opening before progress can mark it read, so a short body is not read on opening.</summary>
    public static readonly TimeSpan MinimumReadTime = TimeSpan.FromSeconds(8);

    private const int MaxTitleLength = 40;

    /// <summary>Longest network label kept from generated output, and the cut for falling back to the title.</summary>
    public const int MaxShortTitleLength = 8;

    /// <summary>A generated title's limit: 40 characters for CJK text, 16 words for other text (the prompts ask for half).</summary>
    public static readonly TextLimit TitleLimit = new(MaxTitleLength, 16);

    /// <summary>
    /// The network label's limit: <see cref="MaxShortTitleLength"/> characters for CJK text, 4 words for other text (the
    /// English prompt asks for 1 to 3; review finding 2026-11-22: an English label cut at 8 characters read "Steam en").
    /// </summary>
    public static readonly TextLimit ShortTitleLimit = new(MaxShortTitleLength, 4);

    /// <summary>
    /// Splits generated output into title, optional short title and body: the first non-empty line, without the label,
    /// heading marks and wrappers a model writes around it (<see cref="ConversationRules.BareTitle"/>, shared with
    /// conversation titles), is the title; a following "短名：" or "Short name:" line,
    /// if any, is the network label; the rest is the body. Null when title or body is empty. English markers are matched
    /// in any case (docs/design/bilingual-ui.md §5: the output is read whichever language the prompt was in).
    /// </summary>
    public static GeneratedSummary? ParseGenerated(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var first = Array.FindIndex(lines, l => l.Trim().Length > 0);
        if (first < 0)
        {
            return null;
        }

        var title = ConversationRules.BareTitle(lines[first]);
        var rest = first + 1;
        string? shortTitle = null;
        var next = Array.FindIndex(lines, rest, l => l.Trim().Length > 0);
        if (next >= 0 && StripPrefix(lines[next].Trim(), "短名：", "短名:", "Short name:", "Short name：", "Short:") is var candidate && candidate != lines[next].Trim())
        {
            shortTitle = Clean(candidate) is { Length: > 0 } s ? ShortTitleLimit.Cut(s) : null;
            rest = next + 1;
        }

        var body = string.Join('\n', lines[rest..]).Trim();
        if (title.Length == 0 || body.Length == 0)
        {
            return null;
        }

        return new GeneratedSummary(TitleLimit.Cut(title), shortTitle, body);

        static string StripPrefix(string line, params string[] prefixes)
        {
            foreach (var prefix in prefixes)
            {
                if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return line[prefix.Length..].Trim();
                }
            }

            return line;
        }

        // Only pairs around the whole name; marks inside it stay (2026-11-10).
        static string Clean(string text) => Text.EnclosingMarks.Strip(text);
    }

    /// <summary>
    /// The label a network node shows (S4 trial feedback): the current version's short title, or the start of its
    /// title when the version has none (older versions, or output without a "短名" line).
    /// </summary>
    public static string ShortTitleOf(SummaryVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return ShortTitleOf(version.Title, version.ShortTitle);
    }

    /// <summary>See <see cref="ShortTitleOf(SummaryVersion)"/>; from the two fields it uses, so a body is never needed.</summary>
    public static string ShortTitleOf(string title, string? shortTitle)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (shortTitle is { Length: > 0 })
        {
            return shortTitle;
        }

        var cut = ShortTitleLimit.Cut(title);
        return cut.Length == title.Length ? title : cut + "…";
    }

    /// <summary>
    /// Name comparison key (§10.1, implementer's choice): NFKC (full/half width), surrounding whitespace and
    /// punctuation removed, inner whitespace collapsed, case-insensitive. Synonyms are not merged.
    /// </summary>
    public static string NormalizeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = name.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(Rune.ToLowerInvariant(rune));
        }

        var result = builder.ToString();
        var start = 0;
        var end = result.Length;
        while (start < end && (char.IsPunctuation(result[start]) || char.IsSymbol(result[start])))
        {
            start++;
        }

        while (end > start && (char.IsPunctuation(result[end - 1]) || char.IsSymbol(result[end - 1])))
        {
            end--;
        }

        return result[start..end].Trim();
    }

    /// <summary>
    /// The display name for a base title and an optional distinguishing term: "蒸汽机－原理" with a full-width dash when
    /// either is written in CJK, "Steam engine – principle" otherwise (bilingual-ui §13).
    /// </summary>
    public static string DisplayName(string baseTitle, string? term)
    {
        ArgumentNullException.ThrowIfNull(baseTitle);
        if (string.IsNullOrWhiteSpace(term))
        {
            return baseTitle;
        }

        var trimmed = term.Trim();
        return HasCjk(baseTitle) || HasCjk(trimmed) ? $"{baseTitle}－{trimmed}" : $"{baseTitle} – {trimmed}";
    }

    /// <summary>Any CJK ideograph, kana, hangul or full-width form.</summary>
    private static bool HasCjk(string text) =>
        text.Any(c => c is (>= '　' and <= '鿿') or (>= '가' and <= '힯') or (>= '豈' and <= '﫿') or (>= '＀' and <= '￯'));

    /// <summary>
    /// Which version becomes current after deleting <paramref name="deleted"/> from the saved versions (MW-C17): the
    /// nearest remaining version created before the current one, otherwise the newest remaining one. Null when none
    /// remain, which deletes the node. Only matters when the current version is among those deleted.
    /// </summary>
    public static SummaryVersionId? NextCurrent(IReadOnlyList<SummaryVersion> saved, SummaryVersionId current, IReadOnlySet<SummaryVersionId> deleted)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(deleted);
        if (!deleted.Contains(current))
        {
            return current;
        }

        var currentSeq = saved.Single(v => v.Id == current).Seq;
        var remaining = saved.Where(v => !deleted.Contains(v.Id)).ToList();
        var earlier = remaining.Where(v => v.Seq < currentSeq).OrderByDescending(v => v.Seq).FirstOrDefault();
        return (earlier ?? remaining.OrderByDescending(v => v.Seq).FirstOrDefault())?.Id;
    }

    /// <summary>
    /// Markers for a node (MW-C07): unread by the current version's own record, candidate, later finished messages in the
    /// conversation or, for a version with branches, <paramref name="laterInBranches"/> (§10.10.6).
    /// </summary>
    public static SummaryMarkers Markers(SummaryNode node, SummaryVersion current, SummaryReadState? currentRead, int? lastFinishedSeq, bool laterInBranches = false)
    {
        ArgumentNullException.ThrowIfNull(current);
        return Markers(node, current.ToSeq, currentRead, lastFinishedSeq, laterInBranches);
    }

    /// <summary>See the overload taking the version; from the current version's coverage end alone.</summary>
    public static SummaryMarkers Markers(SummaryNode node, int currentToSeq, SummaryReadState? currentRead, int? lastFinishedSeq, bool laterInBranches = false)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new(currentRead is not { IsRead: true }, node.Pending is not null, HasLaterContent(currentToSeq, lastFinishedSeq, laterInBranches));
    }

    /// <summary>
    /// Whether a version ending at <paramref name="toSeq"/> misses later content: a finished message of the conversation that
    /// stands (§6.2: not a question taken back nor an attempt at one) after it or, for a version with branches,
    /// <paramref name="laterInBranches"/> (§10.10.6). The node's mark asks this of the current version (requirements §7.1);
    /// the summary page's note asks it of the version on screen.
    /// </summary>
    public static bool HasLaterContent(int toSeq, int? lastFinishedSeq, bool laterInBranches) =>
        laterInBranches || (lastFinishedSeq is { } last && last > toSeq);

    /// <summary>
    /// Whether a version with branches has later content in them (requirements §10.10.6): a covered branch that still exists
    /// has a finished message that stands after its fixed range, or a conversation that is not covered now hangs under the summarized
    /// conversation or a covered branch. <paramref name="lastFinished"/> gives each existing covered branch's last finished
    /// message that stands (absent when it has none); <paramref name="uncoveredChildren"/> counts the visible branches of the covered
    /// conversations that the version does not cover. False for a version of the conversation alone.
    /// </summary>
    public static bool LaterInBranches(IReadOnlyList<SummaryCoveredBranch> covered, IReadOnlyDictionary<ConversationId, int> lastFinished, int uncoveredChildren)
    {
        ArgumentNullException.ThrowIfNull(covered);
        ArgumentNullException.ThrowIfNull(lastFinished);
        if (covered.Count == 0)
        {
            return false;
        }

        return uncoveredChildren > 0
            || covered.Any(b => !b.Deleted && lastFinished.TryGetValue(b.Conversation, out var last) && (b.ToSeq is not { } to || last > to));
    }
}
