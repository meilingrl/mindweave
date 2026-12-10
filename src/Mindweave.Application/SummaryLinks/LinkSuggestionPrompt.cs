using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mindweave.Application.Ai;
using Mindweave.Application.Prompts;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Text;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.SummaryLinks;

/// <summary>
/// What a 建议关联 request sends (requirements §10.3 共同规则 and §10.3.4: summary titles and short excerpts of their current
/// versions only, archived conversations' summaries included): the listed summaries, each with a label ("S1") the answer
/// refers to them by, how many the workspace has, and the listed pairs not to suggest (linked, ignored, or whose link the
/// user deleted).
/// </summary>
/// <remarks>
/// <paramref name="Lineage"/> places each listed summary in its exploration (design session-network §8): its conversation,
/// the exploration's root conversation and every conversation above it. Empty when unknown; then nothing is said about
/// explorations and no pair is dropped for being on one line of descent.
/// </remarks>
public sealed record LinkSuggestionInput(IReadOnlyList<RecommendationSource> Summaries, int SummaryCount, IReadOnlyList<(string A, string B)> Avoid)
{
    public IReadOnlyDictionary<SummaryNodeId, SummaryLineage> Lineage { get; init; } = new Dictionary<SummaryNodeId, SummaryLineage>();

    /// <summary>
    /// Whether one of the two summaries' conversations branched, directly or further down, from the other's: a branch line
    /// already joins them, so a link between them says nothing new.
    /// </summary>
    public bool OnOneLine(SummaryNodeId a, SummaryNodeId b) =>
        Lineage.TryGetValue(a, out var la) && Lineage.TryGetValue(b, out var lb)
        && (la.Ancestors.Contains(lb.Conversation) || lb.Ancestors.Contains(la.Conversation));
}

/// <summary>Where a summary's conversation sits: the conversation, its exploration's root, and every conversation above it, root first.</summary>
public sealed record SummaryLineage(ConversationId Conversation, ConversationId Root, IReadOnlyList<ConversationId> Ancestors);

/// <summary>
/// The link-suggestion prompt, its bounded input and the strict reading of what comes back (pure; tested directly). The
/// summaries and their excerpts are made the same way as for recommendations (<see cref="RecommendationPrompt"/>), and the
/// answer is read with the same forgiving JSON reading (<see cref="LooseJson"/>), then every pair is checked.
/// </summary>
public static partial class LinkSuggestionPrompt
{
    /// <summary>A request needs at least this many summaries (requirements §10.3.4).</summary>
    public const int MinSummaries = 3;

    /// <summary>At most this many pairs are suggested by one request.</summary>
    public const int MaxPairs = 5;

    /// <summary>
    /// At most this many summaries are sent, the most recently updated (a pair needs both ends in view, so more than the 12
    /// a recommendation draws on; 30 short entries stay a small request, design note 2026-11-16).
    /// </summary>
    public const int MaxSummaries = 30;

    /// <summary>At most this many pairs not to suggest are listed (only pairs of listed summaries mean anything to the model).</summary>
    public const int MaxAvoid = 40;

    /// <summary>A longer reason is shortened (with "…"): the reason is what the user judges a suggestion by, so it is kept.</summary>
    public const int MaxReasonLength = 60;

    /// <summary>A reason's limit: <see cref="MaxReasonLength"/> characters for CJK text, 30 words for other text (the English prompt asks for at most 20).</summary>
    public static readonly TextLimit ReasonLimit = new(MaxReasonLength, 30);

    /// <summary>Output cap: reasoning models count their hidden reasoning against it (see ConversationTitler).</summary>
    public const int OutputTokens = 2048;

    public static LinkSuggestionInput SelectInput(
        IReadOnlyList<RecommendationBasis> summaries,
        int summaryCount,
        IEnumerable<(SummaryNodeId A, SummaryNodeId B)> avoid,
        IReadOnlyDictionary<SummaryNodeId, SummaryLineage>? lineage = null)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(avoid);
        var sources = summaries.Take(MaxSummaries)
            .Select((s, i) => new RecommendationSource(
                $"S{i + 1}",
                s.Node,
                ConversationRules.Shorten(s.DisplayName, RecommendationPrompt.TitleLength),
                ConversationRules.Shorten(s.Title, RecommendationPrompt.TitleLength),
                RecommendationPrompt.Excerpt(s.BodyStart, s.Title)))
            .ToList();
        var labels = sources.ToDictionary(s => s.Node, s => s.Label);
        var avoided = avoid
            .Where(p => labels.ContainsKey(p.A) && labels.ContainsKey(p.B))
            .Select(p => (labels[p.A], labels[p.B]))
            .Distinct()
            .Take(MaxAvoid)
            .ToList();
        var known = lineage is null
            ? new Dictionary<SummaryNodeId, SummaryLineage>()
            : sources.Where(src => lineage.ContainsKey(src.Node)).ToDictionary(src => src.Node, src => lineage[src.Node]);
        return new LinkSuggestionInput(sources, Math.Max(summaryCount, sources.Count), avoided) { Lineage = known };
    }

    /// <summary>
    /// Each listed summary's exploration ("E1", numbered in list order) and the nearest listed summary it branched from,
    /// if any: what the model is told so it can leave lines of descent alone.
    /// </summary>
    private static Dictionary<string, (string Exploration, string? BranchOf)> Places(LinkSuggestionInput input)
    {
        var explorations = new Dictionary<ConversationId, string>();
        var byConversation = input.Summaries.Where(src => input.Lineage.ContainsKey(src.Node))
            .GroupBy(src => input.Lineage[src.Node].Conversation).ToDictionary(g => g.Key, g => g.First().Label);
        var places = new Dictionary<string, (string, string?)>();
        foreach (var src in input.Summaries)
        {
            if (!input.Lineage.TryGetValue(src.Node, out var line))
            {
                continue;
            }

            if (!explorations.TryGetValue(line.Root, out var exploration))
            {
                exploration = "E" + (explorations.Count + 1).ToString(CultureInfo.InvariantCulture);
                explorations[line.Root] = exploration;
            }

            var branchOf = line.Ancestors.Reverse().Select(a => byConversation.GetValueOrDefault(a)).FirstOrDefault(label => label is not null);
            places[src.Label] = (exploration, branchOf);
        }

        return places;
    }

    public static string SystemPrompt()
    {
        var c = CultureInfo.InvariantCulture;
        return PromptLibrary.Get("link-suggestions", ("pairs", MaxPairs.ToString(c)), ("note-length", SummaryLinkNote.MaxLength.ToString(c)));
    }

    public static ChatRequest Request(Core.Models.ModelSnapshot model, LinkSuggestionInput input)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(input);
        return new ChatRequest(model with { MaxOutputTokens = OutputTokens },
        [
            new ChatTurn(ChatRole.System, SystemPrompt()),
            new ChatTurn(ChatRole.User, UserText(input)),
        ])
        {
            ForBackgroundWork = true,
        };
    }

    public static string UserText(LinkSuggestionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(T($"Summaries ({input.SummaryCount} in all, {input.Summaries.Count} listed):\n", $"总结（共 {input.SummaryCount} 个，列出 {input.Summaries.Count} 个）：\n"));
        var places = Places(input);
        foreach (var s in input.Summaries)
        {
            text.Append(c, $"[{s.Label}] {s.Name}");
            if (RecommendationText.Normalize(s.Title) != RecommendationText.Normalize(s.Name))
            {
                text.Append(T(": ", "：")).Append(s.Title);
            }

            if (places.TryGetValue(s.Label, out var place))
            {
                text.Append(place.BranchOf is { } parent
                    ? T($" (exploration {place.Exploration}, branched from {parent})", $"（探索 {place.Exploration}，分支自 {parent}）")
                    : T($" (exploration {place.Exploration})", $"（探索 {place.Exploration}）"));
            }

            text.Append('\n');
            if (s.Excerpt.Length > 0)
            {
                text.Append(T("Excerpt: ", "摘录：")).Append(s.Excerpt).Append('\n');
            }
        }

        if (input.Avoid.Count > 0)
        {
            text.Append(T("\nDo not suggest again (already linked, or ignored by the user):\n", "\n不要再建议（已经关联，或用户忽略过）：\n"));
            foreach (var (a, b) in input.Avoid)
            {
                text.Append("- ").Append(a).Append(T(" and ", " 与 ")).Append(b).Append('\n');
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// The valid pairs in the output, in its order, at most <see cref="MaxPairs"/>: a JSON array (possibly in a code fence or
    /// after a lead-in), JSON read by its fields when it does not parse, or else one pair per line ("S1 | S3 | 对比 | 理由").
    /// A pair is kept only when both labels name listed summaries, they differ, neither branched from the other (directly
    /// or further down), the pair (in either order) is not in <paramref name="avoid"/> and not repeated. A label in a note
    /// or a reason is replaced by its summary's name (<see cref="RecommendationPrompt.NameLabels"/>). A note is trimmed and
    /// dropped (the pair kept) when longer than 16 characters with the names in, the limit of the note it may become. A
    /// reason is trimmed and shortened to <see cref="ReasonLimit"/> as the model wrote it, and then named, so a name, long
    /// or in the other script, never cuts it.
    /// </summary>
    public static IReadOnlyList<NewLinkSuggestion> Parse(string output, LinkSuggestionInput input, IEnumerable<(SummaryNodeId A, SummaryNodeId B)> avoid)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(avoid);
        var labels = input.Summaries.ToDictionary(s => s.Label, s => s.Node, StringComparer.OrdinalIgnoreCase);
        var names = RecommendationPrompt.LabelNames(input.Summaries, []);
        var seen = avoid.Select(p => SummaryLinkPair.Normalize(p.A, p.B)).ToHashSet();
        var items = new List<NewLinkSuggestion>();
        foreach (var (rawA, rawB, rawNote, rawReason) in FromJson(output) ?? FromJsonFields(output) ?? FromLines(output))
        {
            if (NodeOf(rawA, labels) is not { } first || NodeOf(rawB, labels) is not { } second || first == second)
            {
                continue;
            }

            // A summary and one on its own line of descent are already joined by branch lines (design session-network §8).
            if (input.OnOneLine(first, second))
            {
                continue;
            }

            var pair = SummaryLinkPair.Normalize(first, second);
            if (!seen.Add(pair))
            {
                continue;
            }

            items.Add(new NewLinkSuggestion(pair.A, pair.B, CleanNote(Named(rawNote, names)), Named(CleanReason(rawReason), names)));
            if (items.Count == MaxPairs)
            {
                break;
            }
        }

        return items;
    }

    /// <summary>The note as stored: one line, trimmed, without enclosing quotes; null when empty or longer than 16 characters.</summary>
    public static string? CleanNote(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var note = SummaryLinkNote.Normalize(EnclosingMarks.Strip(ConversationRules.Shorten(raw, 200)).Trim());
        return note is null || SummaryLinkNote.IsTooLong(note) ? null : note;
    }

    /// <summary>A note or reason with each summary's label replaced by its name (<see cref="RecommendationPrompt.NameLabels"/>).</summary>
    private static string? Named(string? text, IReadOnlyDictionary<string, string> names) =>
        text is null ? null : RecommendationPrompt.NameLabels(text, names);

    private static string? CleanReason(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var reason = EnclosingMarks.Strip(ReasonLead().Replace(ConversationRules.Shorten(raw, 1000), string.Empty)).Trim();
        return reason.Length == 0 ? null : ConversationRules.Shorten(reason, ReasonLimit);
    }

    private static SummaryNodeId? NodeOf(string? raw, Dictionary<string, SummaryNodeId> labels) =>
        raw is not null && Label().Match(raw) is { Success: true } m && labels.TryGetValue("S" + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture), out var node)
            ? node
            : null;

    /// <summary>A field name the answer is asked for (or a near variant) as the field it fills; null for any other.</summary>
    private static string? Canonical(string name) => name.ToUpperInvariant() switch
    {
        "A" or "FROM" or "FIRST" or "SOURCE" => "a",
        "B" or "TO" or "SECOND" or "TARGET" => "b",
        "NOTE" or "LABEL" or "说明" => "note",
        "REASON" or "WHY" or "理由" => "reason",
        _ => null,
    };

    private static List<(string? A, string? B, string? Note, string? Reason)>? FromJson(string output) =>
        LooseJson.FromArray(output, Canonical)?.Select(Item).ToList();

    private static List<(string? A, string? B, string? Note, string? Reason)>? FromJsonFields(string output) =>
        LooseJson.FromFields(output, JsonKey(), Canonical)?.Select(Item).ToList();

    private static (string? A, string? B, string? Note, string? Reason) Item(Dictionary<string, string?> fields) =>
        (fields.GetValueOrDefault("a"), fields.GetValueOrDefault("b"), fields.GetValueOrDefault("note"), fields.GetValueOrDefault("reason"));

    private static IEnumerable<(string? A, string? B, string? Note, string? Reason)> FromLines(string output)
    {
        foreach (var raw in output.Split('\n'))
        {
            if (LinePair().Match(raw.Trim()) is not { Success: true } m)
            {
                continue;
            }

            var rest = m.Groups[3].Value.Split(['|', '｜'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            yield return ("S" + m.Groups[1].Value, "S" + m.Groups[2].Value, rest.ElementAtOrDefault(0), rest.ElementAtOrDefault(1));
        }
    }

    /// <summary>"S2", "s2", "[S2]" or "2" as a summary's label.</summary>
    [GeneratedRegex(@"^\s*\[?\s*[Ss]?\s*(\d{1,3})\s*\]?\s*$")]
    private static partial Regex Label();

    /// <summary>A JSON field name the answer is asked for (or a near variant), quoted, with its colon.</summary>
    [GeneratedRegex("\"(a|b|from|to|first|second|source|target|note|label|说明|reason|why|理由)\"\\s*:\\s*", RegexOptions.IgnoreCase)]
    private static partial Regex JsonKey();

    /// <summary>A line naming a pair first: "1. S1 | S3 | 对比 | 理由", "S1 与 S3：…", "S1 and S3: …", "[S2]-[S5] …".</summary>
    [GeneratedRegex(@"^(?:[-*+•·]\s*|\d{1,2}\s*[.、)）]\s*)?\[?[Ss](\d{1,3})\]?\s*(?:[|｜/、,，~–—-]|与|和|and|&|↔|\s)+\s*\[?[Ss](\d{1,3})\]?\s*[|｜:：]?\s*(.*)$")]
    private static partial Regex LinePair();

    /// <summary>"理由：" before a reason.</summary>
    [GeneratedRegex(@"^(?:关联理由|理由|reason)\s*[:：]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ReasonLead();
}
