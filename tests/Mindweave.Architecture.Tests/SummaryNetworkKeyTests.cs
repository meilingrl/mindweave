using System.Reflection;
using Mindweave.Core.Summaries;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// Health check C3-4: every dot of the summary network is a conversation, and a summary is something a dot may have.
/// So everything drawn is keyed by <c>ConversationId</c>: the canvas and its geometry (<c>Views/Pages</c>), the layouts
/// and the session (<c>SummaryNetwork/</c>) never use <see cref="SummaryNodeId"/>. The page view model keeps the summary
/// ids of the Application records and owns the one map from a summary to its dot.
/// </summary>
public class SummaryNetworkKeyTests
{
    private static readonly Assembly Desktop = typeof(Mindweave.Desktop.ViewModels.ViewModelBase).Assembly;

    private static readonly string[] Drawn = ["Mindweave.Desktop.Views.Pages", "Mindweave.Desktop.SummaryNetwork"];

    [Fact]
    public void What_draws_the_network_never_uses_a_summary_node_id()
    {
        var offenders = Desktop.GetTypes()
            .Where(t => t.DeclaringType is null && Drawn.Contains(t.Namespace))
            .Where(t => TypeUse.WithNested(t).Contains(typeof(SummaryNodeId)))
            .Select(t => t.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0, "Key these by ConversationId (the page maps a summary to its dot): " + string.Join(", ", offenders));
    }

    [Fact]
    public void The_drawn_namespaces_exist()
    {
        var namespaces = Desktop.GetTypes().Select(t => t.Namespace).ToHashSet();
        Assert.All(Drawn, n => Assert.Contains(n, namespaces));
    }
}
