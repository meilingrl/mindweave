using Mindweave.Application.Conversations;
using Mindweave.Application.Import;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.SummaryNetwork;

/// <summary>
/// A conversation as the network draws it: short label, full name for details, its summary's markers (if it has one),
/// where it came from and how much was asked.
/// </summary>
/// <param name="Conversation">The dot's identity: every conversation is a dot (requirements v0.25).</param>
/// <param name="Root">The root conversation of its exploration.</param>
/// <param name="SourceArchived">The conversation is hidden by an archive; its dot and place stay (D-021).</param>
/// <param name="Ancestors">Every conversation from the exploration's root down to the parent, root first; empty for a root.</param>
/// <param name="Summary">The conversation's summary node, which a dot may have; null when it has none.</param>
/// <param name="Weight">How much was asked in the conversation and its branches (<see cref="ConversationWeights"/>).</param>
public sealed record SummaryNetworkNode(
    ConversationId Conversation,
    ConversationId Root,
    string ShortTitle,
    string DisplayName,
    SummaryMarkers Markers,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ConversationId> Ancestors,
    bool SourceArchived = false,
    SummaryNodeId? Summary = null,
    int Weight = 1,
    string? FirstQuestion = null)
{
    /// <summary>The conversation has a summary (drawn as a ring).</summary>
    public bool HasSummary => Summary is not null;

    /// <summary>
    /// The other titles a summarized dot is found by (architecture §10.2): its conversation's name in the sidebar and the
    /// summary's own title. A dot without a summary shows its conversation's name already.
    /// </summary>
    public IReadOnlyList<string> OtherTitles { get; init; } = [];

    /// <summary>It came from a shared file and nothing was said in it: a hollow dot, not explored yet (requirements §10.7).</summary>
    public bool IsUnexplored { get; init; }

    /// <summary>The shared file it came from; null for the user's own.</summary>
    public ImportMark? Import { get; init; }

    /// <summary>How many questions its recap left open (requirements v0.33 §10.10.4); any at all draws a dashed ring.</summary>
    public int OpenQuestions { get; init; }

    public bool HasOpenQuestions => OpenQuestions > 0;

    /// <summary>Its conversation has a recap, with questions left open or not: what the 有回顾 filter keeps (requirements §10.10.4).</summary>
    public bool HasRecap { get; init; }
}

public enum SummaryNetworkEdgeKind
{
    /// <summary>A branch from its parent conversation.</summary>
    Branch,

    /// <summary>Consecutive explorations in time (between roots).</summary>
    TimeThread,
}

/// <summary>A line of the network between two conversations: real lineage, or the time thread between explorations (architecture §11).</summary>
public sealed record SummaryNetworkEdge(ConversationId From, ConversationId To, SummaryNetworkEdgeKind Kind = SummaryNetworkEdgeKind.Branch);

public sealed record SummaryNetworkProjection(IReadOnlyList<SummaryNetworkNode> Nodes, IReadOnlyList<SummaryNetworkEdge> Edges);

/// <summary>
/// The workspace's network, derived from conversations, branch sources and summaries on every read (no second graph
/// store), plus the explorations' saved places. Never reads summary bodies.
/// </summary>
public sealed class SummaryNetworkService(ISummaryStore summaries, ISummaryNetworkStore network, IConversationStore conversations, IClock clock, IImportStore imports, IRecapStore recaps) : ISummaryNetworkLayout
{
    /// <summary>
    /// Every conversation as a node (a summary is an attribute of its node, not a node of its own), branch edges from
    /// parent to child and a time thread through the roots in creation order.
    /// </summary>
    public async Task<SummaryNetworkProjection> ProjectAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        var listed = await conversations.ListAsync(workspace, cancellationToken).ConfigureAwait(false);
        var entries = await summaries.ListAsync(workspace, cancellationToken).ConfigureAwait(false);
        var chains = await network.AncestorChainsAsync(workspace, cancellationToken).ConfigureAwait(false);
        var questions = await network.QuestionCountsAsync(workspace, cancellationToken).ConfigureAwait(false);
        var longQuestions = listed.Any(c => c.FirstQuestion?.Length >= ConversationRules.FirstQuestionExcerptLength)
            ? await network.LongFirstQuestionsAsync(workspace, cancellationToken).ConfigureAwait(false)
            : new Dictionary<ConversationId, string>();
        var marks = await imports.MarksAsync(workspace, cancellationToken).ConfigureAwait(false);
        var recapMarks = await recaps.MarksAsync(workspace, cancellationToken).ConfigureAwait(false);
        var summarized = entries.ToDictionary(e => e.Node.Conversation);
        var weights = ConversationWeights.Of(listed.ToDictionary(c => c.Conversation.Id, c => c.Parent), questions);

        var nodes = new List<SummaryNetworkNode>(listed.Count);
        foreach (var item in listed.OrderBy(c => c.Conversation.CreatedAt).ThenBy(c => c.Conversation.Id.Value))
        {
            var id = item.Conversation.Id;
            var ancestors = chains.TryGetValue(id, out var chain) ? chain : [];
            var root = ancestors.Count > 0 ? ancestors[0] : id;
            var archived = item.IsArchived || item.IsHidden;
            if (summarized.TryGetValue(id, out var entry))
            {
                nodes.Add(new SummaryNetworkNode(
                    id, root, SummaryRules.ShortTitleOf(entry.Current.Title, entry.Current.ShortTitle),
                    entry.Node.DisplayName, entry.Markers, item.Conversation.CreatedAt, ancestors, archived,
                    entry.Node.Id, weights[id], longQuestions.TryGetValue(id, out var whole) ? whole : item.FirstQuestion)
                {
                    OtherTitles = [ConversationNames.Of(item.Conversation.Title, item.Quote, item.FirstQuestion), entry.Current.Title],
                    Import = marks.GetValueOrDefault(id),
                    OpenQuestions = recapMarks.GetValueOrDefault(id).OpenQuestions,
                    HasRecap = recapMarks.ContainsKey(id),
                });
                continue;
            }

            // Named as the sidebar names the conversation (title, quote, first question, 新会话): the whole title, never
            // cut, since the timeline sizes each column to its widest label; the rest on one line and cut. The name is also
            // the display name, so the list and links never show a whole question. It is read in the language of the
            // moment; a language switch rebuilds the page, which projects again.
            var shortTitle = ConversationNames.Of(item.Conversation.Title, item.Quote, item.FirstQuestion);
            nodes.Add(new SummaryNetworkNode(
                id, root, shortTitle, shortTitle,
                new SummaryMarkers(false, false, false), item.Conversation.CreatedAt, ancestors, archived,
                null, weights[id], longQuestions.TryGetValue(id, out var wholeQuestion) ? wholeQuestion : item.FirstQuestion)
            {
                IsUnexplored = item.IsUnexplored,
                Import = marks.GetValueOrDefault(id),
                OpenQuestions = recapMarks.GetValueOrDefault(id).OpenQuestions,
                HasRecap = recapMarks.ContainsKey(id),
            });
        }

        var edges = new List<SummaryNetworkEdge>();
        var listedIds = nodes.Select(n => n.Conversation).ToHashSet();
        var parentOf = listed.ToDictionary(c => c.Conversation.Id, c => c.Parent);
        foreach (var node in nodes)
        {
            if (parentOf[node.Conversation] is { } parent && listedIds.Contains(parent))
            {
                edges.Add(new SummaryNetworkEdge(parent, node.Conversation));
            }
        }

        var roots = nodes.Where(n => n.Root == n.Conversation).ToList();
        for (var i = 1; i < roots.Count; i++)
        {
            edges.Add(new SummaryNetworkEdge(roots[i - 1].Conversation, roots[i].Conversation, SummaryNetworkEdgeKind.TimeThread));
        }

        return new SummaryNetworkProjection(nodes, edges);
    }

    public Task<IReadOnlyDictionary<ConversationId, ExplorationPlace>> GetExplorationPlacesAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        network.GetExplorationPlacesAsync(workspace, cancellationToken);

    public Task<int> SaveExplorationPlacesAsync(WorkspaceId workspace, IReadOnlyDictionary<ConversationId, ExplorationPlace> places, CancellationToken cancellationToken) =>
        network.SaveExplorationPlacesAsync(workspace, places, clock.UtcNow, cancellationToken);
}
