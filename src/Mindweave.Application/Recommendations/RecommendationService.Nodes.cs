using System.Globalization;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Recommendations;

/// <summary>
/// What the summary network shows (requirements §10.3.2): whether nodes are on, how many summaries the workspace has,
/// the pending nodes (at most <see cref="RecommendationService.NodeTarget"/>), whether they are hidden
/// (隐藏推荐), whether a request runs for them, and the last background failure to mention quietly.
/// <see cref="Extensions"/> are the pending nodes asked for with “延伸” (Extend) on a dot, outside the automatic number
/// (§10.10.5), and <see cref="Extending"/> the dots a 延伸 runs for.
/// </summary>
public sealed record NodeOffer(bool Enabled, int SummaryCount, IReadOnlyList<Recommendation> Items, bool Hidden, bool IsPreparing, RecommendationOutcome? Failure, bool AutoPrepares = true)
{
    public static NodeOffer Off { get; } = new(false, 0, [], false, false, null);

    public IReadOnlyList<Recommendation> Extensions { get; init; } = [];

    public IReadOnlySet<ConversationId> Extending { get; init; } = new HashSet<ConversationId>();
}

/// <summary>
/// The tier a network was last filled for and from when (§10.3.2): a node used or ignored since then keeps its slot
/// empty, one whose basis summary went frees it. <paramref name="Spent"/> counts the slots spent (忽略, 开始探索) since
/// then, so a slot stays spent even when its row later goes with its basis summary (review 2026-11-13: deleting the
/// summary an ignored node extended must not refill that slot).
/// </summary>
internal readonly record struct NodePlan(int Tier, DateTimeOffset Since, int Spent = 0)
{
    public static NodePlan None { get; } = new(0, DateTimeOffset.MinValue);

    public string Format() => string.Create(CultureInfo.InvariantCulture, $"{Tier}|{Since.ToUnixTimeMilliseconds()}|{Spent}");

    public static NodePlan? Parse(string? text)
    {
        var parts = text?.Split('|');
        var spent = 0;
        return parts is [var tier, var since, ..] && parts.Length <= 3
            && int.TryParse(tier, NumberStyles.None, CultureInfo.InvariantCulture, out var t)
            && long.TryParse(since, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms)
            && (parts.Length == 2 || int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out spent))
            && t is >= 0 and <= RecommendationService.MaxNodes
            && ms >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && ms <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? new NodePlan(t, DateTimeOffset.FromUnixTimeMilliseconds(ms), Math.Min(spent, RecommendationService.MaxNodes))
            : null;
    }
}

public sealed partial class RecommendationService
{
    /// <summary>The most nodes a network shows (over 30 conversations).</summary>
    public const int MaxNodes = 3;

    /// <summary>Preference key prefix: the tier a workspace's network was last filled for, and since when.</summary>
    public const string NodePlanKeyPrefix = "recommend.nodes.plan:";

    /// <summary>Preference key prefix: 隐藏推荐 is on for the workspace (absent: shown).</summary>
    public const string NodesHiddenKeyPrefix = "recommend.nodes.hidden:";

    /// <summary>How many nodes a network with <paramref name="conversations"/> conversations shows: 0; 1–10 → 1; 11–30 → 2; more → 3.</summary>
    public static int NodeTarget(int conversations) => conversations switch
    {
        <= 0 => 0,
        <= 10 => 1,
        <= 30 => 2,
        _ => MaxNodes,
    };

    /// <summary>The same for a workspace: none without a summary, since every node extends one (§10.3.2, v0.25).</summary>
    private static int NodeTarget(RecommendationBases bases) => bases.Count == 0 ? 0 : NodeTarget(bases.Conversations);

    public async Task<NodeOffer> GetNodesAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        if (!await _settings.GetNodesAsync(cancellationToken).ConfigureAwait(false))
        {
            return NodeOffer.Off;
        }

        var bases = await _store.ListBasesAsync(workspace, 0, 1, cancellationToken).ConfigureAwait(false);
        var rows = await _store.ListAsync(workspace, RecommendationKind.Node, cancellationToken).ConfigureAwait(false);

        // Below a tier the extra ones are not shown even before they are removed. Those asked for with 延伸 are apart.
        var pending = rows.Where(r => r.State == RecommendationState.Pending && !r.IsExtension).Take(NodeTarget(bases)).ToList();
        var extensions = rows.Where(r => r.State == RecommendationState.Pending && r.IsExtension).ToList();

        // No model, or its key refused: none is drawn (§10.3 共同规则); 换一批推荐 is still there to say why.
        if (!await UsableModelAsync(workspace, cancellationToken).ConfigureAwait(false))
        {
            pending = [];
            extensions = [];
        }

        var hidden = await IsHiddenAsync(workspace, cancellationToken).ConfigureAwait(false);
        var auto = await _settings.GetAutoPrepareAsync(cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            var preparing = _running.ContainsKey((workspace, RecommendationKind.Node));
            return new NodeOffer(true, bases.Count, pending, hidden, preparing, preparing ? null : _failures.GetValueOrDefault((workspace, RecommendationKind.Node)), auto)
            {
                Extensions = extensions,
                Extending = _extending.Keys.Where(k => k.Item1 == workspace).Select(k => k.Item2).ToHashSet(),
            };
        }
    }

    public void SummaryNetworkOpened(WorkspaceId workspace) => Arm(workspace, RecommendationKind.Node, opened: false);

    public async Task<RecommendationOutcome> RefreshNodesAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        if (!await _settings.GetNodesAsync(cancellationToken).ConfigureAwait(false))
        {
            return RecommendationOutcome.Refused(RecommendationProblem.Disabled);
        }

        var tier = NodeTarget(await _store.ListBasesAsync(workspace, 0, 1, cancellationToken).ConfigureAwait(false));
        if (tier == 0)
        {
            return RecommendationOutcome.Refused(RecommendationProblem.NoContent);
        }

        return await RunAsync(workspace, RecommendationKind.Node, tier, manual: true, replace: true, planTier: tier).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetNodesHiddenAsync(WorkspaceId workspace, bool hidden, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            // Applies at once for this run, even when the write then fails (as the other hints).
            _hidden[workspace] = hidden;
        }

        Notify.All(Changed, this, workspace, _logger);
        if (!hidden)
        {
            await _workspaceState.RemoveAsync(workspace, NodesHiddenKeyPrefix, cancellationToken).ConfigureAwait(false);

            // Shown again: what was not prepared while hidden may be prepared now.
            Arm(workspace, RecommendationKind.Node, opened: false);
        }
        else if (!await _workspaceState.SetAsync(workspace, NodesHiddenKeyPrefix, "1", cancellationToken).ConfigureAwait(false))
        {
            // A click that landed after the workspace was deleted: nothing was kept, and nothing is held for it either.
            lock (_gate)
            {
                if (_hidden.TryGetValue(workspace, out var chosen) && chosen)
                {
                    _hidden.Remove(workspace);
                }
            }
        }
    }

    private async Task<bool> IsHiddenAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_hidden.TryGetValue(workspace, out var chosen))
            {
                return chosen;
            }
        }

        var hidden = await _workspaceState.GetAsync(workspace, NodesHiddenKeyPrefix, cancellationToken).ConfigureAwait(false) == "1";
        lock (_gate)
        {
            // A choice made while this read ran wins over what was stored before it. What was read is not kept.
            return _hidden.TryGetValue(workspace, out var chosen) ? chosen : hidden;
        }
    }

    /// <summary>
    /// §10.3.2's rules, on opening the network or a change of its conversations. A drop below a tier removes the extra pending
    /// nodes (no request). With 自动准备推荐 on and the nodes shown, a request is made only when the network never had any
    /// (fill the tier), when it rose to a higher tier than it was filled for (fill up to it, the empty slots included), or
    /// when a node's basis summary was deleted (fill that slot). A slot emptied by 忽略 or by exploring stays empty.
    /// Never twice for the same state in one run.
    /// </summary>
    private async Task ConsiderNodesAsync(WorkspaceId workspace)
    {
        if (_work.IsStopped || _generation.IsClosed || _health.IsBlocked
            || !await _settings.GetNodesAsync(CancellationToken.None).ConfigureAwait(false))
        {
            return;
        }

        var key = (workspace, RecommendationKind.Node);
        lock (_gate)
        {
            if (_running.ContainsKey(key))
            {
                return;
            }
        }

        var target = NodeTarget(await _store.ListBasesAsync(workspace, 0, 1, CancellationToken.None).ConfigureAwait(false));

        // Nodes asked for with 延伸 hold no slot of the tier (§10.10.5): only the automatic ones are counted here.
        var rows = (await _store.ListAsync(workspace, RecommendationKind.Node, CancellationToken.None).ConfigureAwait(false)).Where(r => !r.IsExtension).ToList();
        var pending = rows.Where(r => r.State == RecommendationState.Pending).ToList();
        if (pending.Count > target)
        {
            // Fewer conversations than the tier the nodes were made for: the newest extra ones go, without a request.
            var extra = pending.Skip(target).Select(r => r.Id).ToList();
            await _store.RemovePendingAsync(workspace, RecommendationKind.Node, extra, CancellationToken.None).ConfigureAwait(false);
            pending = [.. pending.Take(target)];
            Notify.All(Changed, this, workspace, _logger);
        }

        var plan = await ReadPlanAsync(workspace).ConfigureAwait(false) ?? NodePlan.None;
        if (target < plan.Tier)
        {
            plan = plan with { Tier = target };
            await WritePlanAsync(workspace, plan).ConfigureAwait(false);
        }

        if (target == 0
            || await IsHiddenAsync(workspace, CancellationToken.None).ConfigureAwait(false)
            || !await _settings.GetAutoPrepareAsync(CancellationToken.None).ConfigureAwait(false))
        {
            return;
        }

        int missing;
        int? planTier;
        if (target > plan.Tier)
        {
            // Never filled, or a higher tier: every slot up to it, the ones left empty by 忽略 included.
            missing = target - pending.Count;
            planTier = target;
            if (missing <= 0)
            {
                await WritePlanAsync(workspace, new NodePlan(target, _clock.UtcNow)).ConfigureAwait(false);
                return;
            }
        }
        else
        {
            // Same tier: slots spent since it was filled stay spent; a node gone with its basis summary left one free.
            var spent = Math.Max(plan.Spent, rows.Count(r => r.State != RecommendationState.Pending && r.UpdatedAt >= plan.Since));
            missing = plan.Tier - pending.Count - spent;
            planTier = null;
            if (missing <= 0)
            {
                return;
            }
        }

        // Without a model nothing would be sent; not starting at all keeps the network from flashing "正在准备推荐…".
        if (!await HasModelAsync(CancellationToken.None).ConfigureAwait(false))
        {
            return;
        }

        var signature = string.Create(CultureInfo.InvariantCulture, $"{target}|{plan.Format()}|{string.Join(',', rows.Select(r => r.Id))}|{missing}");
        lock (_gate)
        {
            if (_disposed || _tried.GetValueOrDefault(key) == signature)
            {
                return;
            }

            _tried[key] = signature;
        }

        var outcome = await RunAsync(workspace, RecommendationKind.Node, missing, manual: false, replace: false, planTier).ConfigureAwait(false);
        if (outcome.NothingSent)
        {
            lock (_gate)
            {
                if (_tried.GetValueOrDefault(key) == signature)
                {
                    _tried.Remove(key);
                }
            }
        }
    }

    /// <summary>A node was ignored or explored: its slot is spent for the tier the network was filled for.</summary>
    private async Task SpendNodeSlotAsync(WorkspaceId workspace)
    {
        if (await ReadPlanAsync(workspace).ConfigureAwait(false) is { } plan)
        {
            await WritePlanAsync(workspace, plan with { Spent = Math.Min(plan.Spent + 1, MaxNodes) }).ConfigureAwait(false);
        }
    }

    private async Task<NodePlan?> ReadPlanAsync(WorkspaceId workspace) =>
        NodePlan.Parse(await _workspaceState.GetAsync(workspace, NodePlanKeyPrefix, CancellationToken.None).ConfigureAwait(false));

    /// <summary>Kept only while the workspace exists: a plan written after its delete lands nowhere (false).</summary>
    private Task<bool> WritePlanAsync(WorkspaceId workspace, NodePlan plan) =>
        _workspaceState.SetAsync(workspace, NodePlanKeyPrefix, plan.Format(), CancellationToken.None);
}
