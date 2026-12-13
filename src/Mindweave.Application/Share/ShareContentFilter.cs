using System.Text.Json;
using Mindweave.Application.Exchange;
using Mindweave.Application.Tools;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;

namespace Mindweave.Application.Share;

/// <summary>
/// Which of a conversation's content leaves in a share with content (docs/design/sharing.md S6, S7, §6.6, §9). The exchange
/// document is built with it, and nothing else decides.
/// </summary>
internal sealed class ShareContentFilter(ShareContents contents, IReadOnlySet<ConversationId> ticked)
{
    /// <summary>The characters a formula or a task-list box shows as in a quote.</summary>
    private const char Placeholder = '\uFFFC';

    private readonly HashSet<MessageId> _leftFrom = [.. ticked
        .Select(id => contents.Conversations.GetValueOrDefault(id)?.Source?.SourceMessage)
        .OfType<MessageId>()];

    /// <summary>
    /// The ticked conversations' summaries, by node. <c>Leaves</c>: its text leaves too. A version written with branches
    /// (requirements §10.10.6) was made from what was said in them, so it leaves only while each of them that still exists is
    /// ticked (S6, S7; health check P2-1). A branch deleted since is no one's to tick: the summary keeps its text in the app too.
    /// </summary>
    private readonly Dictionary<SummaryNodeId, (ConversationId Conversation, string Title, bool Leaves)> _summaries = contents.Conversations
        .Where(c => ticked.Contains(c.Key) && c.Value is { SummaryNode: not null, Summary: not null })
        .ToDictionary(
            c => c.Value.SummaryNode!.Value,
            c => (c.Key, c.Value.Summary!.Title, c.Value.Summary!.Branches.All(b => b.Deleted || ticked.Contains(b.Conversation))));

    /// <summary>The ticked conversations whose summary stays home, since it was written with branches that are not all ticked.</summary>
    public IEnumerable<ConversationId> SummariesLeftOut => _summaries.Values.Where(s => !s.Leaves).Select(s => s.Conversation);

    public ExchangeContent Of(ConversationId id)
    {
        var content = contents.Conversations[id];
        return new ExchangeContent(
            [.. Messages(content.Messages)],
            content.Source is { } source ? Source(LeftFromShared(source), content.SourceOffset) : null,
            content is { SummaryNode: { } node, Summary: { } summary } && _summaries.GetValueOrDefault(node).Leaves
                ? new ExchangeSummary(summary.Id, summary.Title, summary.Body, summary.CreatedAt.ToUniversalTime(), summary.ToSeq)
                : null);
    }

    /// <summary>
    /// The links between two shared conversations, with their notes. A note leaves only with both summaries: a note from an
    /// accepted link suggestion was written from them, so it could tell what a summary left out holds.
    /// </summary>
    public IEnumerable<ExchangeLink> Links() => contents.Links
        .Where(l => _summaries.ContainsKey(l.NodeA) && _summaries.ContainsKey(l.NodeB))
        .Select(l => new ExchangeLink(_summaries[l.NodeA].Conversation, _summaries[l.NodeB].Conversation)
        {
            Note = _summaries[l.NodeA].Leaves && _summaries[l.NodeB].Leaves ? l.Note : null,
        });

    /// <summary>
    /// Each question with the answer that stands: its latest attempt that ended with any text. While an answer is being
    /// generated the share goes up to the last finished one, so a question not answered yet is left out (§9). A question
    /// taken back and its attempts are left out too (D-061); a shared branch that left from one of them starts after the
    /// message before, as from an attempt replaced.
    /// </summary>
    private IEnumerable<ExchangeMessage> Messages(IReadOnlyList<Message> ordered)
    {
        ordered = ConversationRules.Standing(ordered);
        var end = ConversationRules.HasUnfinishedAnswer(ordered)
            ? ordered.LastOrDefault(m => m.Role == MessageRole.Assistant && m.IsFinished)?.Seq ?? -1
            : int.MaxValue;
        var attempts = new List<Message>();
        foreach (var message in ordered.Where(m => m.Seq <= end))
        {
            if (message.Role == MessageRole.Assistant)
            {
                attempts.Add(message);
                continue;
            }

            foreach (var answer in Answers(attempts))
            {
                yield return answer;
            }

            attempts.Clear();
            yield return Question(message);
        }

        foreach (var answer in Answers(attempts))
        {
            yield return answer;
        }
    }

    /// <summary>The answer that stands, after any earlier attempt a shared branch left from (§6.6, point 4).</summary>
    private IEnumerable<ExchangeMessage> Answers(IReadOnlyList<Message> attempts)
    {
        var withText = attempts.Where(a => a.IsFinished && !string.IsNullOrWhiteSpace(a.Text)).ToList();
        return withText.SkipLast(1).Where(a => _leftFrom.Contains(a.Id)).Select(a => Answer(a) with { ReplacedBy = withText[^1].Id })
            .Concat(withText.TakeLast(1).Select(Answer));
    }

    private static ExchangeMessage Question(Message message) =>
        new(message.Id, message.Seq, message.Role, message.CreatedAt.ToUniversalTime(), message.State, message.Text)
        {
            Attachments = [.. ContentBlocks.AttachmentNamesOf(message.Blocks).Select(name => string.IsNullOrWhiteSpace(name) ? null : name)],
            Quotes = ContentBlocks.QuotesOf(message.Blocks),
        };

    private ExchangeMessage Answer(Message message) =>
        new(message.Id, message.Seq, message.Role, (message.CompletedAt ?? message.CreatedAt).ToUniversalTime(), message.State, message.Text)
        {
            Activity = Activity([.. message.Blocks.OfType<ToolCallBlock>().Select(c => c.Tool)]) ?? Received(message.Blocks.OfType<ActivityCountBlock>().FirstOrDefault()),
            Citations = [.. ContentBlocks.CitationsOf(message.Blocks).Select(Citation)],
        };

    private static ExchangeActivity? Activity(IReadOnlyList<string> tools)
    {
        if (tools.Count == 0)
        {
            return null;
        }

        int Of(string tool) => tools.Count(t => t == tool);
        var (attachments, summaries, searches, pages) = (Of(SearchAttachmentsTool.ToolName), Of(SearchSummariesTool.ToolName), Of(WebSearchTool.ToolName), Of(FetchPageTool.ToolName));
        return new ExchangeActivity(attachments, summaries, searches, pages, tools.Count - attachments - summaries - searches - pages)
        {
            ConversationSearches = Of(SearchConversationsTool.ToolName),
        };
    }

    /// <summary>A received answer's counts, as they arrived.</summary>
    private static ExchangeActivity? Received(ActivityCountBlock? counts) =>
        counts is null ? null : new ExchangeActivity(counts.AttachmentSearches, counts.SummarySearches, counts.WebSearches, counts.PagesRead, counts.OtherCalls);

    private ExchangeCitation Citation(CitationBlock citation) => citation.Kind switch
    {
        CitationKind.Web when citation.Url is { } url && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps) =>
            new ExchangeCitation(citation.Number, citation.Kind, citation.Title, url),
        CitationKind.Summary when Guid.TryParseExact(citation.Target, "D", out var node) && _summaries.TryGetValue(new SummaryNodeId(node), out var shared) && shared.Leaves =>
            new ExchangeCitation(citation.Number, citation.Kind, shared.Title, Summary: shared.Conversation),
        _ => new ExchangeCitation(citation.Number, citation.Kind),
    };

    /// <summary>
    /// The source as the shared parent shows it. A branch made with 新建分支 can leave from an attempt without text, which the
    /// share leaves out (health check P2-2): it then leaves from the last message before that attempt the share keeps, which
    /// shows the same context, and the reader finds it among the parent's messages. A parent that is not shared is as stored.
    /// </summary>
    private BranchSource LeftFromShared(BranchSource source)
    {
        if (source.SourceMessage is not { } left || !ticked.Contains(source.Parent) || contents.Conversations.GetValueOrDefault(source.Parent) is not { } parent)
        {
            return source;
        }

        var shared = Messages(parent.Messages).ToList();
        if (shared.Any(m => m.Id == left) || parent.Messages.FirstOrDefault(m => m.Id == left) is not { } attempt)
        {
            return source;
        }

        var before = shared.LastOrDefault(m => m.Seq < attempt.Seq);
        return source with { SourceMessage = before?.Id, SourceBlock = null, Quote = null, AnchorJson = null, AnchorFormatVersion = null, RenderProfile = null };
    }

    /// <summary>Null for a branch that left from no message: it has its parent only. A continuation left from a message and no sentence.</summary>
    private static ExchangeBranchSource? Source(BranchSource source, int? offset) =>
        source.SourceMessage is not { } message ? null
        : source.Quote is not { } quote ? new ExchangeBranchSource(message, null, null, null)
        : new ExchangeBranchSource(
                message,
                quote,
                offset is { } at && source.SourceBlock is { } block ? new ExchangePosition(block, at) : null,
                source is { AnchorJson: { } anchor, AnchorFormatVersion: { } version, RenderProfile: { } profile } && HoldsOnly(anchor, quote) ? new ExchangeAnchor(version, profile, anchor) : null);

    /// <summary>
    /// Whether the anchor holds no text beyond the quote. It is opaque here, so every string in it is looked at: it must be
    /// part of the quote or a hash, and no name may be more than a word.
    /// </summary>
    private static bool HoldsOnly(string anchor, string quote)
    {
        try
        {
            using var parsed = JsonDocument.Parse(anchor);
            return Holds(parsed.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }

        bool Holds(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().All(p => p.Name.All(char.IsAsciiLetterOrDigit) && Holds(p.Value)),
            JsonValueKind.Array => element.EnumerateArray().All(Holds),
            JsonValueKind.String => Allowed(element.GetString()!),
            _ => true,
        };

        bool Allowed(string text) =>
            (text.Length == 64 && text.All(char.IsAsciiHexDigit))
            || text.Split(Placeholder, StringSplitOptions.TrimEntries).All(part => quote.Contains(part, StringComparison.Ordinal));
    }
}
