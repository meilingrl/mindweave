using Mindweave.Application.Conversations;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;
using Mindweave.Testing.Usage;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// “延伸” (Extend) on a dot (requirements §10.10.5, return-and-review.md R7) over the real stores and coordinator: up to 3
/// recommended nodes beside the dot, based on its summary or, without one, on its recap; what is sent; that they hold no
/// slot of the automatic number and 换一批推荐 leaves them; what a second 延伸 does; and when nothing is asked.
/// </summary>
public class ExtendTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_dot_with_a_recap_and_no_summary_gets_three_nodes_based_on_its_conversation()
    {
        await using var h = await ChatHarness.StartAsync();
        var seed = new UsageSeed(h.Database);
        var dot = await RecappedAsync(h, seed, ["蒸汽机车靠蒸汽推动活塞", "铁路让运输变快"], ["为什么铁轨是钢的？"]);

        var outcome = await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct);

        Assert.Equal(new RecommendationOutcome(3), outcome);
        var request = Assert.Single(h.Client.Requests, FakeChatClient.IsExtension);
        Assert.Contains("推荐 3 个", request.Turns[0].Content, StringComparison.Ordinal);
        var sent = request.Turns[^1].Content;
        Assert.Contains("要延伸的会话：会话\n它的回顾：\n- 蒸汽机车靠蒸汽推动活塞\n- 铁路让运输变快\n", sent, StringComparison.Ordinal);
        Assert.Contains("它留下的未解决的问题（在它里面继续）：\n- 为什么铁轨是钢的？", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("它的总结", sent, StringComparison.Ordinal);

        var offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);
        Assert.Empty(offer.Items);
        Assert.Equal(["蒸汽机车是怎样加水的？", "早期铁路怎样排时刻表？", "蒸汽机车的司机要做哪些事？"], offer.Extensions.Select(n => n.Question));
        Assert.All(offer.Extensions, n => Assert.Equal((dot, (SummaryNodeId?)null, "会话", RecommendationKind.Node), (n.ExtendsDot!.Value, n.Basis, n.BasisName, n.Kind)));
        Assert.Equal("从动力往补给延伸", offer.Extensions[0].Reason);
        Assert.Empty(offer.Extending);

        // Counted with the recommended nodes in the usage records.
        Assert.Equal(RequestAttribution.RecommendNodes, Assert.Single(await h.Requests.ForWorkspaceAsync(h.Workspace, Ct)).Attribution!.Kind);
    }

    [Fact]
    public async Task A_dot_with_a_summary_is_extended_from_its_summary_which_becomes_the_basis()
    {
        await using var h = await ChatHarness.StartAsync();
        var seed = new UsageSeed(h.Database);
        var dot = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-1));
        await seed.SummaryAsync(dot, DateTimeOffset.UtcNow.AddMinutes(-30));
        await SaveRecapAsync(h, dot, ["回顾里的要点"], []);
        var summary = Assert.Single(await SummaryNodesAsync(h));

        Assert.Equal(3, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Added);

        var sent = Assert.Single(h.Client.Requests, FakeChatClient.IsExtension).Turns[^1].Content;
        Assert.Contains("它的总结：", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("回顾里的要点", sent, StringComparison.Ordinal);
        var offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);
        Assert.All(offer.Extensions, n => Assert.Equal((dot, (SummaryNodeId?)summary), (n.ExtendsDot!.Value, n.Basis)));

        // When the basis summary goes, so do its pending nodes (§10.10.5).
        await h.Database.WriteAsync(
            (c, t) => c.Execute(t, "DELETE FROM summary_version WHERE node_id = $id;", ("$id", summary.ToString()))
                + c.Execute(t, "DELETE FROM summary_node WHERE id = $id;", ("$id", summary.ToString())),
            Ct);
        Assert.Empty((await h.Recommendations.GetNodesAsync(h.Workspace, Ct)).Extensions);
    }

    [Fact]
    public async Task Extensions_hold_no_slot_and_a_new_batch_of_automatic_nodes_leaves_them()
    {
        await using var h = await ChatHarness.StartAsync();
        var seed = new UsageSeed(h.Database);
        var summarized = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-1));
        await seed.SummaryAsync(summarized, DateTimeOffset.UtcNow.AddMinutes(-30));
        var dot = await RecappedAsync(h, seed, ["要点"], []);

        Assert.Equal(1, (await h.Recommendations.RefreshNodesAsync(h.Workspace, Ct)).Added);
        Assert.Equal(3, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Added);
        var offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);
        Assert.Single(offer.Items);
        Assert.Equal(3, offer.Extensions.Count);

        // 换一批推荐 replaces the automatic one only.
        h.Client.NodeRecommendations.Replies.Enqueue("[{\"question\":\"铁路怎样跨过大河？\",\"reason\":\"相邻\",\"basis\":\"S1\"}]");
        Assert.Equal(1, (await h.Recommendations.RefreshNodesAsync(h.Workspace, Ct)).Added);
        offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);
        Assert.Equal("铁路怎样跨过大河？", Assert.Single(offer.Items).Question);
        Assert.Equal(3, offer.Extensions.Count);

        // Ignoring or exploring an extension spends no slot of the tier the network was filled for.
        var plan = await h.Get<IWorkspaceState>().GetAsync(h.Workspace, RecommendationService.NodePlanKeyPrefix, Ct);
        await h.Recommendations.IgnoreAsync(offer.Extensions[0], Ct);
        await h.Recommendations.MarkUsedAsync(h.Workspace, offer.Extensions[1].Id, Ct);
        Assert.Equal(plan, await h.Get<IWorkspaceState>().GetAsync(h.Workspace, RecommendationService.NodePlanKeyPrefix, Ct));
        offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);
        Assert.Single(offer.Items);
        Assert.Equal("蒸汽机车的司机要做哪些事？", Assert.Single(offer.Extensions).Question);
    }

    [Fact]
    public async Task A_second_extend_replaces_the_dots_pending_nodes_with_different_ones_and_keeps_them_when_nothing_new_came()
    {
        await using var h = await ChatHarness.StartAsync();
        var seed = new UsageSeed(h.Database);
        var dot = await RecappedAsync(h, seed, ["要点"], ["为什么铁轨是钢的？"]);
        Assert.Equal(3, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Added);

        // The same answer again repeats only what is shown: nothing new, and the shown ones stay.
        Assert.Equal(RecommendationProblem.Empty, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Problem);
        var second = h.Client.Requests.Where(FakeChatClient.IsExtension).Last().Turns[^1].Content;
        Assert.Contains("不再推荐：\n- 蒸汽机车是怎样加水的？\n- 早期铁路怎样排时刻表？\n- 蒸汽机车的司机要做哪些事？", second, StringComparison.Ordinal);
        Assert.Equal(3, (await h.Recommendations.GetNodesAsync(h.Workspace, Ct)).Extensions.Count);

        // A question the dot left open, or a repeat, is dropped; the rest replace the dot's pending ones.
        h.Client.Extensions.Replies.Enqueue("[{\"question\":\"为什么铁轨是钢的？\",\"reason\":\"x\"},{\"question\":\"蒸汽机车能开多快？\",\"reason\":\"速度\"}]");
        Assert.Equal(1, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Added);
        Assert.Equal("蒸汽机车能开多快？", Assert.Single((await h.Recommendations.GetNodesAsync(h.Workspace, Ct)).Extensions).Question);
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_dot_with_neither_summary_nor_recap_without_a_model_or_while_nodes_are_off()
    {
        await using var h = await ChatHarness.StartAsync();
        var seed = new UsageSeed(h.Database);
        var bare = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-1));
        Assert.Equal(RecommendationProblem.NoContent, (await h.Recommendations.ExtendAsync(h.Workspace, bare, Ct)).Problem);

        var dot = await RecappedAsync(h, seed, ["要点"], []);
        await h.RecommendationSettings.SetNodesAsync(false, Ct);
        Assert.Equal(RecommendationProblem.Disabled, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Problem);
        await h.RecommendationSettings.SetNodesAsync(true, Ct);

        await h.Database.WriteAsync((c, t) => c.Execute(t, "DELETE FROM app_state WHERE key = 'active_model_config_id';"), Ct);
        Assert.Equal(RecommendationProblem.NotConfigured, (await h.Recommendations.ExtendAsync(h.Workspace, dot, Ct)).Problem);
        Assert.DoesNotContain(h.Client.Requests, FakeChatClient.IsExtension);
    }

    [Fact]
    public async Task Asking_again_while_one_runs_joins_it_and_the_offer_says_the_dot_is_being_extended()
    {
        await using var h = await ChatHarness.StartAsync();
        var dot = await RecappedAsync(h, new UsageSeed(h.Database), ["要点"], []);
        var gate = h.Client.Extensions.Hold();

        var first = h.Recommendations.ExtendAsync(h.Workspace, dot, Ct);
        await UntilAsync(() => h.Client.Requests.Any(FakeChatClient.IsExtension));
        Assert.True(h.Recommendations.IsExtending(h.Workspace, dot));
        Assert.Contains(dot, (await h.Recommendations.GetNodesAsync(h.Workspace, Ct)).Extending);
        var second = h.Recommendations.ExtendAsync(h.Workspace, dot, Ct);
        gate.SetResult();

        Assert.Equal(3, (await first).Added);
        Assert.Equal(3, (await second).Added);
        Assert.Single(h.Client.Requests, FakeChatClient.IsExtension);
        Assert.False(h.Recommendations.IsExtending(h.Workspace, dot));
    }

    /// <summary>A titled conversation with one question and a recap of these key points and questions left open.</summary>
    private static async Task<ConversationId> RecappedAsync(ChatHarness h, UsageSeed seed, IReadOnlyList<string> points, IReadOnlyList<string> questions)
    {
        var dot = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-2));
        await seed.QuestionAsync(dot, DateTimeOffset.UtcNow.AddHours(-2));
        await SaveRecapAsync(h, dot, points, questions);
        return dot;
    }

    private static async Task SaveRecapAsync(ChatHarness h, ConversationId dot, IReadOnlyList<string> points, IReadOnlyList<string> questions) =>
        Assert.True(await h.Get<IRecapStore>().SaveAsync(dot, new RecapDraft(points, questions), 0, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

    private static Task<List<SummaryNodeId>> SummaryNodesAsync(ChatHarness h) =>
        h.Database.ReadAsync(
            c =>
            {
                using var command = c.Command(null, "SELECT id FROM summary_node WHERE workspace_id = $ws;", ("$ws", h.Workspace.ToString()));
                using var reader = command.ExecuteReader();
                var list = new List<SummaryNodeId>();
                while (reader.Read())
                {
                    list.Add(SummaryNodeId.Parse(reader.GetString(0)));
                }

                return list;
            },
            Ct);

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condition());
    }
}
