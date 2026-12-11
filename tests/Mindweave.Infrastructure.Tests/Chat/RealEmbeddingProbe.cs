using System.Globalization;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Core.Context;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Infrastructure.Ai;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing.Usage;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items meaning1-0.8.3-1 to -4 and meaning2-0.8.6-1 (real-plan.md step 5): search by meaning with a real embedding service.
/// Forty summaries on different topics are indexed through the app (ten texts a request); twelve questions, each worded
/// apart from the one summary it is about, and three about nothing here. Reported as numbers: hit in first place, hit among
/// the 8, the relevant part's score against the 8th, and how high the questions with nothing relevant score (do weak hits
/// fill the 8). Then step 2's passages for three questions, and two batches straight to the service: ten texts with one of
/// the app's largest part size, and 25. The profile's address and key, with the model in
/// <c>MINDWEAVE_REAL_EMBEDDING_MODEL</c>: <c>MINDWEAVE_REAL_EMBEDDING_MODEL=embedding-3 scripts/real-api.sh test glm RealEmbeddingProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealEmbeddingProbe
{
    private static readonly string? EmbeddingModel = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_EMBEDDING_MODEL");

    private static readonly (string Title, string Body)[] Topics =
    [
        ("火箭号机车", "1829 年雨山试验中，斯蒂芬森父子的火箭号凭多管锅炉和鼓风管胜出，证明蒸汽机车可以稳定快速地牵引列车。"),
        ("标准轨距", "1435 毫米的轨距沿用了英国矿山马车的轮距，随斯蒂芬森修建的铁路推广，后来成为世界通行标准。"),
        ("无砟轨道", "无砟轨道用混凝土整体道床代替碎石道砟，轨道几何更稳定、维护更少，是高速运行的基础。"),
        ("受电弓", "电力机车通过车顶的受电弓从接触网取电，接触网的张力和高度决定了高速时的受流质量。"),
        ("磁悬浮", "磁悬浮列车靠电磁力悬浮和导向，没有轮轨摩擦，上海磁浮线最高运营速度每小时 300 公里。"),
        ("发面与酵母", "酵母在温暖环境中分解糖产生二氧化碳，让面团膨胀，温度过高会杀死酵母。"),
        ("美拉德反应", "肉类在高温下表面氨基酸与糖反应，产生褐色和香味，煎牛排前擦干表面更容易上色。"),
        ("腌制与盐", "盐通过渗透作用抽出食物中的水分，抑制细菌生长，所以咸菜和腊肉可以久放。"),
        ("黑洞", "质量极大的恒星坍缩后形成黑洞，其引力强到连光都无法逃出事件视界。"),
        ("潮汐", "月球对地球两侧海水的引力差造成每天两次涨落，新月和满月时潮差最大。"),
        ("光合作用", "植物叶绿体利用光能把二氧化碳和水合成葡萄糖，并释放氧气。"),
        ("疫苗原理", "疫苗让免疫系统先认识减毒或灭活的病原体，产生记忆细胞，真正感染时能迅速反应。"),
        ("抗生素耐药", "滥用抗生素会筛选出耐药细菌，使原本有效的药物失效。"),
        ("二分查找", "在有序数组中每次比较中间元素，把搜索范围减半，时间复杂度是对数级。"),
        ("哈希表", "通过哈希函数把键映射到数组位置，平均情况下插入和查找都是常数时间，冲突用链表或开放寻址解决。"),
        ("版本控制", "Git 用提交记录项目的快照，分支让多人可以并行开发再合并。"),
        ("复利", "利息计入本金后继续产生利息，时间越长增长越快，72 法则可估算翻倍年数。"),
        ("通货膨胀", "货币供应增长快于商品产出时物价普遍上涨，存款的实际购买力下降。"),
        ("十二平均律", "把一个八度等分为十二个半音，相邻半音频率比是二的十二次方根，便于转调。"),
        ("和弦", "三个以上的音按三度叠置构成和弦，大三和弦明亮，小三和弦柔和忧郁。"),
        ("丝绸之路", "汉代张骞出使西域后，商队经河西走廊往来中原与中亚，丝绸、香料和佛教沿路传播。"),
        ("活字印刷", "北宋毕昇用胶泥制成单字，排版印刷后可拆下重用，比雕版更灵活。"),
        ("郑和下西洋", "明朝永乐年间郑和率船队七次远航，最远到达东非沿岸。"),
        ("工业革命", "十八世纪英国以蒸汽机和纺织机械为标志，工厂制度取代手工作坊。"),
        ("板块构造", "地壳由若干板块组成，板块碰撞形成山脉，分离处形成洋中脊，边界多地震火山。"),
        ("季风", "夏季海陆温差使湿润气流吹向大陆带来雨季，冬季风向反转，气候干冷。"),
        ("睡眠周期", "一夜睡眠由多个约九十分钟的周期组成，每个周期包括浅睡、深睡和快速眼动期。"),
        ("咖啡因", "咖啡因阻断大脑中的腺苷受体，让人暂时不觉得困，效果约持续五六个小时。"),
        ("番茄工作法", "工作二十五分钟后休息五分钟，每四轮长休息一次，帮助保持专注。"),
        ("间隔重复", "在快要遗忘时复习，复习间隔逐渐拉长，比集中突击记得更牢。"),
        ("光的折射", "光从空气进入水中速度变慢、方向偏折，所以水中的物体看起来位置偏移。"),
        ("多普勒效应", "声源靠近时听到的音调变高，远离时变低，救护车经过时最明显。"),
        ("金字塔建造", "古埃及人用铜凿和斜坡把巨石运上去，胡夫金字塔约由二百三十万块石头砌成。"),
        ("罗马引水渠", "罗马人利用重力让水沿缓坡的石砌渠道流进城市，有的跨谷段架在拱桥上。"),
        ("蜜蜂舞蹈", "工蜂用摇摆舞告诉同伴蜜源的方向和距离，舞动角度对应相对太阳的方位。"),
        ("候鸟迁徙", "许多鸟类借助地磁场、太阳和星辰导航，每年在繁殖地和越冬地之间往返。"),
        ("混凝土养护", "浇筑后的混凝土要保持湿润，水泥水化需要水分，过早干燥会开裂、强度不足。"),
        ("太阳能电池", "半导体硅片吸收光子后产生电子空穴对，在电场作用下形成电流。"),
        ("锂电池老化", "反复充放电使电极材料结构变化，满充满放和高温都会加速容量衰减。"),
        ("茶的发酵", "绿茶不发酵，乌龙茶半发酵，红茶全发酵，发酵程度决定茶汤颜色和滋味。"),
    ];

    /// <summary>Questions worded apart from the one summary each is about (its index in <see cref="Topics"/>).</summary>
    private static readonly (string Question, int Relevant)[] Questions =
    [
        ("什么天体能把光都吸进去？", 8),
        ("海水为什么每天会涨两次又退下去？", 9),
        ("做馒头时面团为什么会变大变松软？", 5),
        ("在排好序的一长串数字里怎样最快找到某个数？", 13),
        ("存钱时利滚利为什么越到后面涨得越快？", 16),
        ("钢琴上相邻两个键的音高差是怎么定出来的？", 18),
        ("宋朝人是怎样做到排版后还能把字拆下来再用的？", 21),
        ("人晚上睡觉时会经历哪些不同的阶段？", 26),
        ("喝了咖啡为什么就不困了？", 27),
        ("插在水杯里的筷子为什么看起来是弯的？", 30),
        ("小昆虫怎么告诉同伴哪里有花？", 34),
        ("手机用了两年为什么充一次电用不了多久？", 38),
    ];

    private static readonly string[] Unrelated = ["猫为什么喜欢钻纸箱？", "怎样给自行车链条上油？", "围棋里的“打劫”是什么规则？"];

    [Fact]
    public async Task Search_by_meaning_on_a_fixed_set_with_known_relevant_parts()
    {
        Assert.SkipWhen(EmbeddingModel is null, "Set MINDWEAVE_REAL_EMBEDDING_MODEL and run through scripts/real-api.sh test.");
        var http = new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = TimeSpan.FromMinutes(2) };
        var client = new EmbeddingsClient(http, new ChatClientOptions());
        await using var h = await RealProbe.StartAsync(embeddings: client);
        try
        {
            var (saved, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", RealProbe.Url!, EmbeddingModel!, RealProbe.Key) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, RealProbe.Ct);
            await h.Models.SetEmbeddingAsync(saved.ModelConfigId, saved.BaseUrl, RealProbe.Ct);

            var seed = new UsageSeed(h.Database);
            var versions = new List<string>();
            for (var i = 0; i < Topics.Length; i++)
            {
                var conversation = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-48 + i));
                var node = await RealProbe.SeedSummaryAsync(h, conversation, Topics[i].Title, Topics[i].Body);
                versions.Add(await h.Database.ReadAsync(c => c.Scalar<string>(null, "SELECT current_version_id FROM summary_node WHERE id = $id;", ("$id", node.ToString()))!, RealProbe.Ct));
            }

            var problem = await h.MeaningIndex.BuildAsync(RealProbe.Ct);
            var state = h.MeaningIndex.State;
            RealProbe.Report($"index: problem '{problem}', {state.Phase} {state.Done}/{state.Total}, model {state.Model}, error {state.Error} {state.Detail}");
            Assert.Null(problem);

            var first = 0;
            var inEight = 0;
            var lines = new List<string>();
            var relevantScores = new List<double>();
            var eighthScores = new List<double>();
            foreach (var (question, relevant) in Questions)
            {
                var result = await h.MeaningSearch.SummariesAsync(h.Workspace, question, 8, RealProbe.Ct);
                var rank = result.Hits.ToList().FindIndex(x => x.Owner == versions[relevant]);
                first += rank == 0 ? 1 : 0;
                inEight += rank >= 0 ? 1 : 0;
                var mine = rank >= 0 ? result.Hits[rank].Score : double.NaN;
                var eighth = result.Hits.Count > 0 ? result.Hits[^1].Score : double.NaN;
                if (rank >= 0)
                {
                    relevantScores.Add(mine);
                }

                eighthScores.Add(eighth);
                var top = result.Hits.Count > 0 ? Topics[versions.IndexOf(result.Hits[0].Owner)].Title : "-";
                lines.Add($"{question} → {result.Outcome}, {result.Hits.Count} hits, rank {(rank >= 0 ? rank + 1 : 0)}, relevant {F(mine)}, 8th {F(eighth)}, first '{top}' {F(result.Hits.Count > 0 ? result.Hits[0].Score : double.NaN)}");
            }

            foreach (var question in Unrelated)
            {
                var result = await h.MeaningSearch.SummariesAsync(h.Workspace, question, 8, RealProbe.Ct);
                var top = result.Hits.Count > 0 ? Topics[versions.IndexOf(result.Hits[0].Owner)].Title : "-";
                lines.Add($"(nothing relevant) {question} → {result.Outcome}, {result.Hits.Count} hits, first '{top}' {F(result.Hits.Count > 0 ? result.Hits[0].Score : double.NaN)}, 8th {F(result.Hits.Count > 0 ? result.Hits[^1].Score : double.NaN)}");
            }

            RealProbe.Report($"quality: first place {first}/{Questions.Length}, among the 8 {inEight}/{Questions.Length}; relevant score mean {F(relevantScores.DefaultIfEmpty(double.NaN).Average())} (min {F(relevantScores.DefaultIfEmpty(double.NaN).Min())}), 8th score mean {F(eighthScores.Average())}");
            foreach (var line in lines)
            {
                RealProbe.Report("  " + line);
            }

            foreach (var (question, _) in new[] { Questions[0], Questions[8], Questions[11] })
            {
                var passages = await h.Get<PassageSearch>().SearchAsync(h.Workspace, question, RealProbe.Ct);
                RealProbe.Report($"passages: {question} → {passages.Outcome}, {passages.Passages.Count}: {string.Join(" | ", passages.Passages.Take(3).Select(p => $"{p.Kind} '{p.Place}' '{RealProbe.Short(p.Excerpt, 30)}'"))}");
            }

            // Batches straight to the service: ten texts with one of the largest part size, then 25 texts.
            var snapshot = new ModelSnapshot("embed", RealProbe.Url!, ChatProtocol.ChatCompletions, EmbeddingModel!, "embed", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));
            var large = Large();
            foreach (var batch in new[] { Enumerable.Range(0, 9).Select(i => Topics[i].Body).Append(large).ToList(), Topics.Take(25).Select(t => t.Body).ToList() })
            {
                try
                {
                    var embedded = await client.EmbedAsync(snapshot, batch, RealProbe.Key!, RealProbe.Ct);
                    RealProbe.Report($"batch of {batch.Count} (longest {batch.Max(b => b.Length)} chars, about {batch.Max(TokenEstimator.Message)} tokens by the app's estimate): accepted, {embedded.Vectors.Count} vectors of {embedded.Vectors[0].Length}, {embedded.PromptTokens} tokens billed");
                    RealProbe.Report($"USAGE embedding batch: requests 1, in {embedded.PromptTokens}, out 0");
                }
                catch (Application.Ai.ChatClientException ex)
                {
                    RealProbe.Report($"batch of {batch.Count}: refused, {ex.Kind} '{RealProbe.Short(ex.Message, 200)}'");
                }
            }
        }
        finally
        {
            await RealProbe.UsageAsync(h, "embedding, index and searches");
        }
    }

    /// <summary>A text of the largest part the app makes (its chunks aim at <see cref="ResourceChunker.TargetTokens"/>).</summary>
    private static string Large()
    {
        var text = new System.Text.StringBuilder();
        var i = 0;
        while (TokenEstimator.Message(text.ToString()) < ResourceChunker.TargetTokens)
        {
            text.Append(Topics[i % Topics.Length].Body);
            i++;
        }

        return text.ToString();
    }

    private static string F(double value) => double.IsNaN(value) ? "-" : value.ToString("0.000", CultureInfo.InvariantCulture);
}
