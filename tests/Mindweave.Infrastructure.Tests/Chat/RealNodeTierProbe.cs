using Mindweave.Application.Recommendations;
using Mindweave.Testing;
using Mindweave.Testing.Usage;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Item network-0.6.0-4 (real-plan.md step 4): recommended nodes counted by conversations, at the higher tiers. Eleven
/// conversations with summaries (tier 2: two nodes asked for when the network opens), then 31 conversations (the top tier:
/// the automatic extra request asks for the one missing). Reported: what each request asked for, and the number and bases
/// of the nodes the model gave. Two requests: <c>scripts/real-api.sh test default RealNodeTierProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealNodeTierProbe
{
    private static readonly (string Title, string Body)[] Topics =
    [
        ("斯蒂芬森与火箭号", "1829 年雨山试验中，斯蒂芬森父子的火箭号凭多管锅炉和鼓风管胜出，证明蒸汽机车可以稳定快速地牵引列车。"),
        ("标准轨距的由来", "1435 毫米的轨距沿用了英国矿山马车的轮距，随斯蒂芬森修建的铁路推广，后来成为世界通行标准。"),
        ("高铁为什么快", "高铁依靠无砟轨道、动力分散的动车组、受电弓供电和流线型车头，把运营速度提高到每小时 300 公里以上。"),
        ("无砟轨道", "无砟轨道用混凝土整体道床代替碎石道砟，轨道几何更稳定、维护更少，是高速运行的基础。"),
        ("蒸汽机车的锅炉", "火管锅炉让高温烟气穿过浸在水中的管子，受热面积越大，产生蒸汽越快，机车的牵引力就越强。"),
        ("铁路时刻表与标准时间", "铁路需要统一的时刻表，英国铁路在 1840 年代采用格林尼治时间，推动了全国标准时间的形成。"),
        ("早期铁路信号", "早期铁路靠手旗和球形信号指挥列车，后来出现臂板信号机和闭塞制度，减少了追尾事故。"),
        ("受电弓与接触网", "电力机车通过车顶的受电弓从接触网取电，接触网的张力和高度决定了高速时的受流质量。"),
        ("磁悬浮列车", "磁悬浮列车靠电磁力悬浮和导向，没有轮轨摩擦，上海磁浮线最高运营速度每小时 300 公里。"),
        ("铁路与城市扩张", "铁路车站周边形成新的商业区，通勤铁路让城市沿线路向外扩展，出现了郊区住宅。"),
        ("货运铁路与集装箱", "集装箱让货物在船、火车和卡车之间直接换装，双层集装箱列车大大提高了铁路货运效率。"),
    ];

    [Fact]
    public async Task Nodes_at_tier_two_then_the_extra_request_at_the_top_tier()
    {
        var recorder = new RealProbe.Recorder(RealProbe.Client());
        await using var h = await RealProbe.StartAsync(client: recorder);
        try
        {
            var seed = new UsageSeed(h.Database);
            var bases = new List<Core.Summaries.SummaryNodeId>();
            for (var i = 0; i < Topics.Length; i++)
            {
                var conversation = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-48 + i));
                bases.Add(await RealProbe.SeedSummaryAsync(h, conversation, Topics[i].Title, Topics[i].Body));
            }

            await OpenAsync(h);
            var tier2 = await h.Recommendations.GetNodesAsync(h.Workspace, RealProbe.Ct);
            RealProbe.Report($"11 conversations: asked '{Asked(recorder, 0)}'; {tier2.Items.Count} nodes, failure {tier2.Failure}: {Describe(tier2)}");

            for (var i = 0; i < 20; i++)
            {
                await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-20 + (i / 2.0)));
            }

            await OpenAsync(h);
            var top = await h.Recommendations.GetNodesAsync(h.Workspace, RealProbe.Ct);
            var asked = recorder.Requests.Count(FakeChatClient.IsNodeRecommendation);
            RealProbe.Report($"31 conversations: {asked} node requests in all; the extra one asked '{Asked(recorder, 1)}', and it was sent the shown questions {Sent(recorder, 1, tier2)}; {top.Items.Count} nodes: {Describe(top)}");

            Assert.Equal(2, tier2.Items.Count);
            Assert.Equal(RecommendationService.MaxNodes, top.Items.Count);
            Assert.Equal(2, asked);
            Assert.All(top.Items, n => Assert.Contains(n.Basis!.Value, bases));
        }
        finally
        {
            await RealProbe.UsageAsync(h, "node tiers");
        }
    }

    private static string Describe(NodeOffer offer) => string.Join(" | ", offer.Items.Select(i => $"{i.Question} [{i.BasisName}] ({i.Reason})"));

    /// <summary>The "推荐 N 个" phrase of the n-th node request's instructions.</summary>
    private static string Asked(RealProbe.Recorder recorder, int n)
    {
        var request = recorder.Requests.Where(FakeChatClient.IsNodeRecommendation).ElementAtOrDefault(n);
        if (request is null)
        {
            return "no request";
        }

        var text = request.Turns[0].Content;
        var at = text.IndexOf("推荐 ", StringComparison.Ordinal);
        return at < 0 ? "?" : text.Substring(at, Math.Min(6, text.Length - at));
    }

    private static bool Sent(RealProbe.Recorder recorder, int n, NodeOffer shown) =>
        recorder.Requests.Where(FakeChatClient.IsNodeRecommendation).ElementAtOrDefault(n) is { } request
        && shown.Items.All(i => request.Turns.Any(t => t.Content.Contains(i.Question, StringComparison.Ordinal)));

    /// <summary>The network opened: the background wait passes on the standing clock, and the request it starts ends.</summary>
    private static async Task OpenAsync(ChatHarness h)
    {
        h.Recommendations.SummaryNetworkOpened(h.Workspace);
        await Task.Delay(200);
        h.PreparationTime.Advance(new RecommendationOptions().Delay);
        await h.Recommendations.SettledAsync().WithinAsync(TestWaits.Seconds(240));
    }
}
