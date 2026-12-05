using Mindweave.Desktop.SummaryNetwork;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// What a recommended node must not cover (requirements §10.3.2): every node with its label, and every caption, as the
/// canvas draws them at zoom 1. A dot is as large as its weight and summary ring make it, and a date sits
/// above a timeline root or under a spatial root's placed label, inside that label's block (spec §4.4).
/// </summary>
internal static class SummaryNetworkObstacles
{
    /// <summary>The boxes, in canvas units at zoom 1, of <paramref name="nodes"/> and <paramref name="captions"/>.</summary>
    internal static List<CanvasBox> Of(IReadOnlyList<NodeView> nodes, IReadOnlyList<GroupCaption> captions, bool timeline)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        var obstacles = new List<CanvasBox>(nodes.Select(OfDot));
        foreach (var caption in captions)
        {
            var members = caption.Members.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            if (!timeline)
            {
                // Every spatial dot has a placed label (SummaryNetworkSpatialTests), whose block already holds its root's
                // date line (OfDot).
                continue;
            }

            // Above the root, from its dot's edge (SummaryNetworkLayout.CaptionGap).
            var width = SummaryNetworkLayout.LabelWidth(caption.Text);
            var top = members.Min(n => n.Y);
            var start = members.Min(n => n.X - SummaryNetworkLayout.DotRadius(n.Weight));
            const double headroom = SummaryNetworkLayout.CaptionGap + SummaryNetworkLayout.CaptionLineHeight;
            obstacles.Add(new CanvasBox(start, top - headroom, start + width, top - (SummaryNetworkLayout.NodeHeight / 2)));
        }

        return obstacles;
    }

    /// <summary>
    /// A dot: its footprint (the dot and its summary ring) with half the layout's padding round it, and its label
    /// from where the canvas starts it, after the dot.
    /// </summary>
    private static CanvasBox OfDot(NodeView node)
    {
        var footprint = SummaryNetworkLayout.DotFootprintRadius(node.Weight, node.HasSummary, node.HasOpenRing);
        if (node.Placed is { } placed)
        {
            // The spatial layout placed the label on any side and wrapped it: the dot and the label's reserved block,
            // its date line included, with half the layout's padding round both.
            var pad = SummaryNetworkLayout.LabelPadding / 2;
            var (l, t, r, b) = SpatialLayout.BlockAround(placed, footprint, node.Dated);
            return new CanvasBox(
                node.X + Math.Min(-footprint, l) - pad,
                node.Y + Math.Min(-footprint, t) - pad,
                node.X + Math.Max(footprint, r) + pad,
                node.Y + Math.Max(footprint, b) + pad);
        }

        var half = Math.Max(SummaryNetworkLayout.NodeHeight / 2, footprint + (SummaryNetworkLayout.LabelPadding / 2));
        return new CanvasBox(
            node.X - footprint - (SummaryNetworkLayout.LabelPadding / 2),
            node.Y - half,
            node.X + SummaryNetworkLayout.DotRadius(node.Weight) + SummaryNetworkLayout.LabelGap + node.LabelWidth + (SummaryNetworkLayout.LabelPadding / 2),
            node.Y + half);
    }
}
