using System.Globalization;
using System.Text;
using System.Text.Json;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Tools;

/// <summary>
/// 检索会话 (requirements §10.11.3, item 7; design ask-anywhere.md §7, first increment step 3): the questions and answers of
/// the workspace's other conversations, by keyword and, with a model for search by meaning, by meaning too, merged by rank.
/// What the model already has is left out: this conversation's own messages and the parts of its ancestors it was branched
/// with. Each passage is numbered like any local source; its 出处 is the material found, with the message's place as
/// <see cref="CitationBlock.Target"/>, so it opens the conversation there.
/// </summary>
public sealed class SearchConversationsTool(IPassageStore passages, IConversationStore conversations, IBranchStore branches, MeaningSearchService meaning) : ITool
{
    public const string ToolName = "search_conversations";

    public const int MaxHits = 6;

    /// <summary>Characters of each passage the model reads.</summary>
    public const int ExcerptLength = 200;

    /// <summary>How many hits of each list take part in the merge.</summary>
    private const int Candidates = 24;

    public string Name => ToolName;

    public string DisplayName => T("Search conversations", "检索会话");

    public string Description => T(
        "Searches the questions and answers of the user's other conversations in this workspace (what was discussed before), and returns each passage's number, " +
        "its conversation's title, whether it is a question or an answer, and an excerpt. When the answer relies on a passage, write its number after that sentence, for example [1].",
        "在本工作区用户的其他会话（以前讨论过的内容）的提问与回答中检索，返回每个片段的编号、所在会话的标题、是提问还是回答，以及片段内容。" +
        "回答中依据某个片段时，在那句话后写它的编号，例如 [1]。");

    public string ParametersSchema => T(
        """
        {"type":"object","properties":{
          "query":{"type":"string","description":"Search terms; a few keywords are fine"}
        },"required":["query"],"additionalProperties":false}
        """,
        """
        {"type":"object","properties":{
          "query":{"type":"string","description":"检索词，可以是几个关键词"}
        },"required":["query"],"additionalProperties":false}
        """);

    public ToolRisk Risk => ToolRisk.LocalRead;

    public TimeSpan Timeout => TimeSpan.FromSeconds(10);

    /// <summary>Offered when the workspace has a conversation besides this one.</summary>
    public async Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return (await conversations.ListAsync(scope.Workspace, cancellationToken).ConfigureAwait(false)).Any(c => c.Conversation.Id != scope.Conversation);
    }

    public string Describe(JsonElement arguments)
    {
        try
        {
            return ToolArguments.Text(arguments, "query") ?? string.Empty;
        }
        catch (ToolInputException)
        {
            return string.Empty;
        }
    }

    public async Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var query = ToolArguments.Text(arguments, "query") ?? throw new ToolInputException(T("Give search terms in query.", "请给出检索词 query。"));
        var terms = SearchTerms.SubstringTerms(query);
        var known = await InContextAsync(scope.Conversation, cancellationToken).ConfigureAwait(false);
        var knownIds = known.Select(m => m.ToString()).ToHashSet(StringComparer.Ordinal);

        var byMeaning = meaning.MessagesAsync(scope.Workspace, query, Candidates * 2, knownIds, cancellationToken);
        var byKeyword = await passages.FindMessagesAsync(scope.Workspace, terms, known, Candidates, cancellationToken).ConfigureAwait(false);
        var found = await byMeaning.ConfigureAwait(false);

        // By meaning: the closest part of each message, in the order of its closest part.
        var parts = new Dictionary<string, MeaningHit>(StringComparer.Ordinal);
        foreach (var hit in found.Hits)
        {
            parts.TryAdd(hit.Owner, hit);
        }

        var keywordIds = byKeyword.Select(m => m.ToString()).ToList();
        var merged = RankFusion.Lead(
                RankFusion.Merge(keywordIds, [.. parts.Keys]), [.. found.Hits.Select(h => (h.Owner, h.Score))], id => found.WasCompared(EmbeddedKind.Message, id))
            .Take(MaxHits * 2)
            .ToList();
        var texts = await passages.MessagesAsync([.. merged.Select(MessageId.Parse)], cancellationToken).ConfigureAwait(false);
        var keywordHits = keywordIds.ToHashSet(StringComparer.Ordinal);
        var shown = merged
            .Select(id => texts.GetValueOrDefault(MessageId.Parse(id)) is { } m
                ? (Source: m, Passage: PassageSearch.Cut(
                    m.Role == MessageRole.User ? PassageKind.Question : PassageKind.Answer,
                    m.ConversationTitle,
                    m.Text,
                    0,
                    terms,
                    keywordHits.Contains(id) ? null : parts.GetValueOrDefault(id),
                    ExcerptLength))
                : default)
            .Where(p => p.Source is not null)
            .Take(MaxHits)
            .ToList();
        if (shown.Count == 0)
        {
            return new ToolOutput(
                T($"Searching for \"{query}\" found nothing in other conversations.", $"检索“{query}”没有在其他会话中找到相关内容。"),
                T("Nothing found", "没有找到") + SearchSummariesTool.MeaningNote(found.Outcome),
                ResourceProvenance.Workspace,
                []);
        }

        var text = new StringBuilder().Append(T(
            $"Searching for \"{query}\" found {Plural(shown.Count, "passage", "passages")} in other conversations (when relying on one, write its number):\n",
            string.Create(CultureInfo.InvariantCulture, $"检索“{query}”在其他会话中找到 {shown.Count} 个片段（依据某个片段时写它的编号）：\n")));
        var sources = new List<RunSource>();
        var findings = new List<ToolFinding>();
        foreach (var (source, passage) in shown)
        {
            var number = scope.Sources.NumberFor(MessageKey(source.Message));
            var title = source.ConversationTitle.Length > 0 ? source.ConversationTitle : T("Untitled conversation", "未命名会话");
            var role = source.Role == MessageRole.User ? T("question", "提问") : T("answer", "回答");
            text.Append('\n');
            var start = text.Length;
            text.Append(T($"[{number}] {title} · {role} (conversation {source.Conversation})\n", $"[{number}] {title} · {role}（会话 {source.Conversation}）\n"))
                .Append(passage.Excerpt)
                .Append('\n');

            // The 出处 is the passage as found; its target opens the conversation at the message (MessagePlace). The step
            // links to it the same way: a resource part whose ID is the place, so a version that does not read it shows no link.
            var place = new MessagePlace(source.Conversation, source.Message, passage.Start, passage.End).ToString();
            sources.Add(new RunSource(number, null, title, default, start, text.Length, source.CreatedAt, IsPage: false)
            {
                Kind = CitationKind.Material,
                Target = place,
            });
            findings.Add(new ToolFinding(ToolFindingKind.ResourcePart, place, title, number));
        }

        var result = text.ToString().TrimEnd();
        return new ToolOutput(
            result,
            T("Found " + Plural(shown.Count, "passage", "passages"), $"找到 {shown.Count} 个片段") + SearchSummariesTool.MeaningNote(found.Outcome),
            ResourceProvenance.Workspace,
            findings)
        {
            Numbers = [.. sources.Select(s => s.Number)],
            Stored = id => scope.Sources.Register(id, result, sources.Select(s => s with { Resource = id, End = Math.Min(s.End, result.Length) })),
        };
    }

    /// <summary>The key a question or answer is numbered by in a run.</summary>
    public static string MessageKey(MessageId message) => "message:" + message;

    /// <summary>The messages the model already has: this conversation's, and the parts of its ancestors it was branched with.</summary>
    private async Task<IReadOnlyCollection<MessageId>> InContextAsync(ConversationId conversation, CancellationToken cancellationToken)
    {
        var own = await conversations.GetMessagesAsync(conversation, cancellationToken).ConfigureAwait(false);
        var ancestors = await branches.GetAncestorContextAsync(conversation, cancellationToken).ConfigureAwait(false);
        return [.. own.Select(m => m.Id).Concat(ancestors.SelectMany(a => a.Messages).Select(m => m.Id)).Distinct()];
    }
}
