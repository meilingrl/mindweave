using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mindweave.Application.Ai;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Text;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Recommendations;

/// <summary>What one request asks for: <paramref name="Count"/> questions, or nodes (each extending a summary).</summary>
public sealed record RecommendationAsk(RecommendationKind Kind, int Count);

/// <summary>A summary as sent: its label in the prompt ("S1"), the node it stands for, and what is sent of it.</summary>
public sealed record RecommendationSource(string Label, SummaryNodeId Node, string Name, string Title, string Excerpt);

/// <summary>
/// What is sent (requirements §10.3 共同规则: titles and short excerpts only): conversation titles, archived ones included;
/// summaries with their current version's title and a short excerpt; and questions not to offer again. The counts say
/// how many the workspace has, so the model knows the lists are cut.
/// </summary>
public sealed record RecommendationInput(
    IReadOnlyList<string> Conversations,
    int ConversationCount,
    IReadOnlyList<RecommendationSource> Summaries,
    int SummaryCount,
    IReadOnlyList<string> Avoid)
{
    /// <summary>Nothing to draw on: no titled conversation and no summary. Then nothing is recommended or sent.</summary>
    public bool IsEmpty => Conversations.Count == 0 && Summaries.Count == 0;
}

/// <summary>
/// The recommendation prompt, its bounded input and the cleaning of what comes back (pure; tested directly). Shared by
/// recommended questions (§10.3.1) and recommended nodes (§10.3.2): the input and output format are the same; a node
/// must name the summary it extends.
/// </summary>
public static partial class RecommendationPrompt
{
    /// <summary>At most this many titled conversations are sent, together at most <see cref="ConversationChars"/> characters.</summary>
    public const int MaxConversations = 30;

    public const int ConversationChars = 900;

    /// <summary>Each conversation title is cut to this many characters.</summary>
    public const int TitleLength = 30;

    /// <summary>At most this many summaries are sent, the most recently updated (decided 2026-11-12, design note).</summary>
    public const int MaxSummaries = 12;

    /// <summary>Each summary's excerpt: the start of its current version's body, at most this many characters.</summary>
    public const int ExcerptLength = 80;

    /// <summary>How much of a body storage reads to make an excerpt from (Markdown marks are removed before cutting).</summary>
    public const int BodyChars = 300;

    /// <summary>At most this many used, ignored or shown questions are listed as not to be offered again, newest first.</summary>
    public const int MaxAvoid = 30;

    /// <summary>A question longer than this (in characters) is an explanation, not a question, and is dropped.</summary>
    public const int MaxQuestionLength = 60;

    /// <summary>A question shorter than this is dropped.</summary>
    public const int MinQuestionLength = 4;

    /// <summary>A longer reason is dropped (the question stays).</summary>
    public const int MaxReasonLength = 40;

    /// <summary>
    /// A question's limit: <see cref="MaxQuestionLength"/> characters for CJK text, 30 words for other text (the English
    /// prompt asks for at most 15; review finding 2026-11-22).
    /// </summary>
    public static readonly TextLimit QuestionLimit = new(MaxQuestionLength, 30);

    /// <summary>A reason's limit: <see cref="MaxReasonLength"/> characters for CJK text, 20 words for other text (the English prompt asks for at most 10).</summary>
    public static readonly TextLimit ReasonLimit = new(MaxReasonLength, 20);

    /// <summary>Output cap: reasoning models count their hidden reasoning against it (see ConversationTitler).</summary>
    public const int OutputTokens = 1536;

    public static RecommendationInput SelectInput(
        IReadOnlyList<ConversationSummary> conversations,
        IReadOnlyList<RecommendationBasis> summaries,
        int summaryCount,
        IEnumerable<string> avoid)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(avoid);

        // Titles only (an untitled conversation's first question is content, not a title): visible roots first, then
        // branches, then archived ones; the store lists the most recently active first, which the stable sort keeps.
        var titled = conversations.Where(c => c.Conversation.Title is not null).ToList();
        var titles = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var used = 0;
        foreach (var title in titled.OrderBy(c => c.IsHidden).ThenBy(c => c.Parent is not null).Select(c => c.Conversation.Title!))
        {
            var item = ConversationRules.Shorten(title, TitleLength);
            if (!seen.Add(RecommendationText.Normalize(item)))
            {
                continue;
            }

            if (titles.Count == MaxConversations || used + item.Length > ConversationChars)
            {
                break;
            }

            titles.Add(item);
            used += item.Length;
        }

        var sources = summaries.Take(MaxSummaries)
            .Select((s, i) => new RecommendationSource($"S{i + 1}", s.Node, ConversationRules.Shorten(s.DisplayName, TitleLength), ConversationRules.Shorten(s.Title, TitleLength), Excerpt(s.BodyStart, s.Title)))
            .ToList();
        var avoided = avoid.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => ConversationRules.Shorten(a, QuestionLimit))
            .Distinct(StringComparer.Ordinal).Take(MaxAvoid).ToList();
        return new RecommendationInput(titles, titled.Count, sources, Math.Max(summaryCount, sources.Count), avoided);
    }

    /// <summary>
    /// The start of a body as plain text: headings, emphasis, list and quote marks, links and line breaks removed; a first
    /// line that only repeats the title is skipped; at most <see cref="ExcerptLength"/> characters.
    /// </summary>
    public static string Excerpt(string body, string title)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(title);
        var lines = new List<string>();
        foreach (var raw in body.Split('\n'))
        {
            var line = MarkdownLead().Replace(raw.Trim(), string.Empty);
            line = Link().Replace(line, "$1");
            line = line.Replace("**", string.Empty, StringComparison.Ordinal).Replace("__", string.Empty, StringComparison.Ordinal)
                .Replace("`", string.Empty, StringComparison.Ordinal).Replace("$", string.Empty, StringComparison.Ordinal).Trim();
            if (line.Length == 0 || (lines.Count == 0 && RecommendationText.Normalize(line) == RecommendationText.Normalize(title)))
            {
                continue;
            }

            lines.Add(line);
        }

        return ConversationRules.Shorten(string.Join(' ', lines), ExcerptLength);
    }

    public static string SystemPrompt(RecommendationAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var basis = ask.Kind == RecommendationKind.Node
            ? T("Each question must extend one of the summaries listed above: give its label in basis (such as S2); it must not be empty. ",
                "每个问题必须延伸自上面列出的某一个总结，basis 写出它的编号（如 S2），不能留空。")
            : T("If a question mainly extends one summary, give its label in basis (such as S2); otherwise leave it empty. ",
                "若问题主要延伸自某个总结，basis 写出它的编号（如 S2），否则留空。");
        return PromptLibrary.Get("recommendations", ("count", ask.Count.ToString(CultureInfo.InvariantCulture)), ("basis", basis));
    }

    public static ChatRequest Request(Core.Models.ModelSnapshot model, RecommendationInput input, RecommendationAsk ask)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(input);
        return new ChatRequest(model with { MaxOutputTokens = OutputTokens },
        [
            new ChatTurn(ChatRole.System, SystemPrompt(ask)),
            new ChatTurn(ChatRole.User, UserText(input)),
        ])
        {
            ForBackgroundWork = true,
        };
    }

    public static string UserText(RecommendationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        if (input.Conversations.Count > 0)
        {
            text.Append(T(
                $"Conversation titles ({input.ConversationCount} in all, {input.Conversations.Count} listed):\n",
                $"会话标题（共 {input.ConversationCount} 个，列出 {input.Conversations.Count} 个）：\n"));
            foreach (var title in input.Conversations)
            {
                text.Append("- ").Append(title).Append('\n');
            }
        }

        if (input.Summaries.Count > 0)
        {
            text.Append(T(
                $"\nSummaries ({input.SummaryCount} in all, {input.Summaries.Count} listed):\n",
                $"\n总结（共 {input.SummaryCount} 个，列出 {input.Summaries.Count} 个）：\n"));
            foreach (var s in input.Summaries)
            {
                text.Append(c, $"[{s.Label}] {s.Name}");
                if (RecommendationText.Normalize(s.Title) != RecommendationText.Normalize(s.Name))
                {
                    text.Append(T(": ", "：")).Append(s.Title);
                }

                text.Append('\n');
                if (s.Excerpt.Length > 0)
                {
                    text.Append(T("Excerpt: ", "摘录：")).Append(s.Excerpt).Append('\n');
                }
            }
        }

        if (input.Avoid.Count > 0)
        {
            text.Append(T("\nDo not recommend again:\n", "\n不再推荐：\n"));
            foreach (var question in input.Avoid)
            {
                text.Append("- ").Append(question).Append('\n');
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// The usable items in the output, in its order, at most <paramref name="ask"/>'s count: a JSON array (possibly in a
    /// code fence or after a lead-in), or else one item per line ("问题 | 理由 | S2"). A question is one line of a sensible
    /// length; a reason too long is dropped; a basis label not in <paramref name="input"/> is none, and for a node an item
    /// without a basis is dropped. Repeats of <paramref name="avoid"/> (normalized) and of each other are dropped. A label
    /// in a question or a reason is then replaced by its summary's name (<see cref="NameLabels"/>): the limits are judged
    /// on the text as the model wrote it, so a name, long or in the other script, never drops or cuts it.
    /// </summary>
    public static IReadOnlyList<NewRecommendation> Parse(string output, RecommendationInput input, RecommendationAsk ask, IReadOnlySet<string> avoid)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(avoid);
        var labels = input.Summaries.ToDictionary(s => s.Label, s => s.Node, StringComparer.OrdinalIgnoreCase);
        var names = LabelNames(input.Summaries, input.Conversations);
        var seen = new HashSet<string>(avoid, StringComparer.Ordinal);
        var items = new List<NewRecommendation>();
        foreach (var (rawQuestion, rawReason, rawBasis) in FromJson(output) ?? FromJsonFields(output) ?? FromLines(output))
        {
            var question = CleanQuestion(rawQuestion) is { } written ? NameLabels(written, names) : null;
            if (question is null || !seen.Add(RecommendationText.Normalize(question)))
            {
                continue;
            }

            SummaryNodeId? basis = rawBasis is { } b && BasisLabel().Match(b) is { Success: true } m && labels.TryGetValue("S" + m.Groups[1].Value, out var node) ? node : null;
            if (ask.Kind == RecommendationKind.Node && basis is null)
            {
                continue;
            }

            var reason = rawReason is null ? null : EnclosingMarks.Strip(ConversationRules.Shorten(ReasonLead().Replace(rawReason.Trim(), string.Empty), ReasonLimit.Plus(1)));
            if (reason is { Length: 0 } || (reason is not null && !ReasonLimit.Fits(reason)))
            {
                reason = null;
            }

            items.Add(new NewRecommendation(question, reason is null ? null : NameLabels(reason, names), basis));
            if (items.Count == ask.Count)
            {
                break;
            }
        }

        return items;
    }

    /// <summary>
    /// Each listed summary's name by its label ("S3"), for <see cref="NameLabels"/>. A label that the text sent as content
    /// also uses (a summary's name, title or excerpt, or <paramref name="alsoSent"/>: "AWS S3", "Galaxy S4") is left out,
    /// since in the answer it may be that content rather than the label (review of U24).
    /// </summary>
    public static IReadOnlyDictionary<string, string> LabelNames(IReadOnlyList<RecommendationSource> summaries, IEnumerable<string> alsoSent)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(alsoSent);
        var names = summaries.ToDictionary(s => s.Label, s => s.Name, StringComparer.OrdinalIgnoreCase);
        if (names.Count > 0)
        {
            foreach (var text in summaries.SelectMany(s => new[] { s.Name, s.Title, s.Excerpt }).Concat(alsoSent))
            {
                foreach (Match m in LabelInText().Matches(text))
                {
                    names.Remove(LabelOf(m));
                }
            }
        }

        return names;
    }

    /// <summary>
    /// <paramref name="text"/> with each label in <paramref name="names"/> replaced by that summary's name: a bare label
    /// ("S3", "s3"), or one in marks of its own ("[S3]", "《S3》", "“S3”", "「S3」", "【S3】") together with them. The name
    /// goes in 《》 when the text as written has CJK characters and in “” otherwise, with its own marks of that kind made
    /// the inner ones (〈〉, ‘’); inside an open mark of that kind it goes in the inner ones. The labels are the prompt's,
    /// not the user's (real-service check F1, 2026-12-08), and a model sometimes writes them into what is shown. Any other
    /// label stays.
    /// </summary>
    public static string NameLabels(string text, IReadOnlyDictionary<string, string> names)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count == 0)
        {
            return text;
        }

        var marks = Marks(TextLimit.HasCjk(text));
        return LabelInText().Replace(text, m =>
        {
            if (!names.TryGetValue(LabelOf(m), out var name))
            {
                return m.Value;
            }

            // Inside an open mark of the kind the name would take ("“S1 and S2 differ”"), it takes the inner kind.
            var before = text.AsSpan(0, m.Index);
            if (before.Count(marks.Open) > before.Count(marks.Close))
            {
                return $"{marks.InnerOpen}{name}{marks.InnerClose}";
            }

            var bare = EnclosingMarks.Encloses(name, marks.Open.ToString(), marks.Close.ToString()) ? name[1..^1] : name;
            return $"{marks.Open}{bare.Replace(marks.Open, marks.InnerOpen).Replace(marks.Close, marks.InnerClose)}{marks.Close}";
        });
    }

    /// <summary>The marks a name takes in text with CJK characters (《》, inner 〈〉) or in other text (“”, inner ‘’).</summary>
    private static (char Open, char Close, char InnerOpen, char InnerClose) Marks(bool cjk) =>
        cjk ? ('《', '》', '〈', '〉') : ('“', '”', '‘', '’');

    private static string LabelOf(Match label) => "S" + label.Groups["n"].Value;

    private static string? CleanQuestion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\n', StringComparison.Ordinal))
        {
            return null;
        }

        var question = EnclosingMarks.Strip(ListMarker().Replace(raw.Trim(), string.Empty)).Trim();
        return new StringInfo(question).LengthInTextElements < MinQuestionLength || !QuestionLimit.Fits(question) ? null : question;
    }

    /// <summary>A field name the answer is asked for (or a near variant) as the item field it fills; null for any other.</summary>
    private static string? Canonical(string name) => name.ToUpperInvariant() switch
    {
        "QUESTION" or "Q" or "问题" => "question",
        "REASON" or "理由" => "reason",
        "BASIS" or "依据" or "SOURCE" => "basis",
        _ => null,
    };

    private static List<(string? Question, string? Reason, string? Basis)>? FromJson(string output) =>
        LooseJson.FromArray(output, Canonical)?.Select(Item).ToList();

    /// <summary>
    /// JSON that does not parse (review 2026-11-13: most often ASCII quotes left unescaped inside a Chinese question) is
    /// read by its fields (<see cref="LooseJson.FromFields"/>); an object without a question is left out.
    /// </summary>
    private static List<(string? Question, string? Reason, string? Basis)>? FromJsonFields(string output) =>
        LooseJson.FromFields(output, JsonKey(), Canonical)?.Where(f => f.ContainsKey("question")).Select(Item).ToList();

    /// <summary>One object's fields: a bare string is a question; a basis given as a number is that label ("2" is S2).</summary>
    private static (string? Question, string? Reason, string? Basis) Item(Dictionary<string, string?> fields)
    {
        var basis = fields.GetValueOrDefault("basis");
        return (fields.GetValueOrDefault("question") ?? fields.GetValueOrDefault(LooseJson.BareString), fields.GetValueOrDefault("reason"),
            basis is { Length: > 0 } && basis.All(char.IsAsciiDigit) ? "S" + basis : basis);
    }

    private static IEnumerable<(string? Question, string? Reason, string? Basis)> FromLines(string output)
    {
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("```", StringComparison.Ordinal) || line.EndsWith(':') || line.EndsWith('：') || Preamble().IsMatch(line)
                || line[0] is '{' or '}' or '[' or ']' || JsonKey().IsMatch(line))
            {
                continue;
            }

            var parts = line.Split(['|', '｜'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }

            string? reason = null;
            string? basis = null;
            foreach (var part in parts.Skip(1))
            {
                if (BasisLabel().IsMatch(part))
                {
                    basis = part;
                }
                else
                {
                    reason ??= part;
                }
            }

            yield return (parts[0], reason, basis);
        }
    }

    /// <summary>A JSON field name the answer is asked for (or a near variant), quoted, with its colon.</summary>
    [GeneratedRegex("\"(question|q|问题|reason|理由|basis|依据|source)\"\\s*:\\s*", RegexOptions.IgnoreCase)]
    private static partial Regex JsonKey();

    /// <summary>"S2", "延伸自：S2", "Basis: S2", "extends S2", "[S2]" as a basis label.</summary>
    [GeneratedRegex(@"^\s*(?:延伸自|依据|basis|extends(?:\s+from)?)?\s*[:：]?\s*\[?\s*[Ss]\s*(\d{1,2})\s*\]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BasisLabel();

    /// <summary>
    /// A summary's label inside text, in either case: in a pair of marks of its own ("[S3]", "《S3》", "“S3”", "「S3」",
    /// "【S3】"), or bare and not part of a longer word or number ("S3"). A mark that opens or closes more text is not its own.
    /// </summary>
    [GeneratedRegex(@"\[[Ss](?<n>\d{1,3})\]|《[Ss](?<n>\d{1,3})》|“[Ss](?<n>\d{1,3})”|「[Ss](?<n>\d{1,3})」|【[Ss](?<n>\d{1,3})】|(?<![A-Za-z0-9])[Ss](?<n>\d{1,3})(?![A-Za-z0-9])")]
    private static partial Regex LabelInText();

    /// <summary>"理由：" before a reason.</summary>
    [GeneratedRegex(@"^(?:推荐理由|理由|reason)\s*[:：]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ReasonLead();

    /// <summary>"1. ", "2、", "(3)", "- ", "• " before a question.</summary>
    [GeneratedRegex(@"^(?:[-*+]\s+|[•·]\s*|\d{1,2}\s*[.、)）:：]\s*|[（(]\d{1,2}[)）]\s*)")]
    private static partial Regex ListMarker();

    /// <summary>A chatty model's lead-in ("以下是推荐的问题", "Here are three questions").</summary>
    [GeneratedRegex(@"^(?:以下|下面|这里|好的|当然|推荐问题|Here\b|Sure\b|Questions?\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Preamble();

    /// <summary>Heading, quote and list marks at the start of a Markdown line.</summary>
    [GeneratedRegex(@"^(?:#{1,6}\s*|>\s*|[-*+]\s+|\d{1,3}[.)]\s+)+")]
    private static partial Regex MarkdownLead();

    /// <summary>A Markdown link, its text kept.</summary>
    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();
}
