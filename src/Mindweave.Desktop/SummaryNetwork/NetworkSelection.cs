using Mindweave.Application.Recommendations;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.SummaryNetwork;

/// <summary>
/// What is selected on the summary network: nothing, a dot, a recommended node, or a suggestion's line. They exclude each
/// other, so the page holds one value and changes it in one place (health check C3-6). Only a dot outlives the page, in
/// <see cref="SummaryNetworkSession.Selected"/>; "关联到…" is a mode on top of a selected dot, not a selection.
/// </summary>
public abstract record NetworkSelection
{
    private NetworkSelection()
    {
    }

    public static NetworkSelection None { get; } = new Empty();

    public static NetworkSelection Of(ConversationId? dot) => dot is { } id ? new Dot(id) : None;

    /// <summary>The selected dot's conversation; null for anything else.</summary>
    public ConversationId? DotOrNull => (this as Dot)?.Conversation;

    /// <summary>The selected recommended node; null for anything else.</summary>
    public RecommendationId? RecommendationOrNull => (this as Recommended)?.Recommendation;

    /// <summary>The suggestion whose line was clicked; null for anything else.</summary>
    public LinkSuggestionId? SuggestionOrNull => (this as Suggestion)?.Id;

    public sealed record Empty : NetworkSelection;

    public sealed record Dot(ConversationId Conversation) : NetworkSelection;

    public sealed record Recommended(RecommendationId Recommendation) : NetworkSelection;

    public sealed record Suggestion(LinkSuggestionId Id) : NetworkSelection;
}
