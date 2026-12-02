using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A dot of the summary network is its conversation (health check C3-4); links, suggestions and recommendations name the
/// summary a dot may have. Tests that start from one find the other here, as the page does.
/// </summary>
internal static class NetworkDots
{
    /// <summary>The dot of <paramref name="summary"/>.</summary>
    public static ConversationId DotOf(this SummaryNetworkHomeViewModel network, SummaryNodeId summary) =>
        network.Session.Projection.Nodes.Single(n => n.Summary == summary).Conversation;

    /// <summary>The summary of the dot <paramref name="dot"/>, which must have one.</summary>
    public static SummaryNodeId SummaryOf(this SummaryNetworkHomeViewModel network, ConversationId dot) =>
        network.Session.Projection.Nodes.Single(n => n.Conversation == dot).Summary!.Value;
}
