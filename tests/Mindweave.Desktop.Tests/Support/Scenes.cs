using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Startup;
using Mindweave.Application.Statistics;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Application.SummaryLinks;
using Mindweave.Application.Tools;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Reading;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Markdown;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Sqlite.Migrations;
using Mindweave.Testing;
using Mindweave.Testing.Usage;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The scenes the screenshot gallery and the cut-off page checks both start from: the seeded train-history workspace,
/// its statistics, links, recommendations and backups, and the pages opened on them. Kept apart from both, so a gallery
/// scene can change without touching the check that blocks CI, and the reverse.
/// </summary>
internal static class Scenes
{
    internal const string RootQuestion = "火车是怎么发明的？";

    internal const string RootAnswer = """
        火车的诞生不是一次发明，而是**蒸汽动力**与**轨道运输**两条技术线索在十九世纪初的汇合。早在 16 世纪，欧洲矿山就用木轨让马拉的矿车省力；1804 年，理查德·特里维西克造出第一台在轨道上行驶的蒸汽机车，但沉重的机车常常压断铸铁轨道。

        真正让铁路走向实用的是乔治·斯蒂芬森。1825 年他主持修建的斯托克顿—达灵顿铁路通车，1829 年他和儿子罗伯特设计的**“火箭号”**在雨山试验中胜出，证明蒸汽机车可以稳定、快速地牵引列车。此后几十年间的关键改进包括：

        1. **多管锅炉**：增加受热面积，使蒸汽产生得更快；
        2. **鼓风管**：用排出的废汽抽风，让炉火更旺；
        3. **熟铁轨道**：取代易碎的铸铁轨，能承受更重的机车；
        4. **标准轨距**：1435 毫米的轨距逐渐成为英国乃至世界的通行标准。

        衡量一台蒸汽机车的牵引能力，工程师常用一个简化公式估算起动牵引力：

        $$F = \frac{0.85\,p\,d^2 s}{D}$$

        其中 $p$ 是锅炉压力，$d$ 是汽缸直径，$s$ 是活塞行程，$D$ 是动轮直径。加大汽缸、提高压力或缩小动轮都能增加牵引力，但缩小动轮会限制速度——这正是货运机车与客运机车外形不同的原因。
        """;

    internal const string RainhillAnswer = """
        雨山试验是 1829 年 10 月利物浦—曼彻斯特铁路公司举办的机车比赛，目的是决定新线路用什么方式牵引列车。规则要求参赛机车：

        - 自重不超过 6 吨，并牵引三倍于自重的负载；
        - 在约 2.4 公里的试验段上往返 20 次，相当于两城之间的全程；
        - 平均速度不低于每小时 16 公里。

        五台参赛机车中，只有斯蒂芬森的**火箭号**完成了全部试验，最高时速约 47 公里。它的成功让铁路公司放弃了用固定蒸汽机拉缆绳的方案。
        """;

    internal const string CableAnswer = """
        固定蒸汽机方案把蒸汽机装在沿线的机房里，用滚筒卷动长长的缆绳，把车厢一段一段地拖过去。它适合坡度很大的矿区线路，但缆绳磨损快、一段出故障全线停运，速度也受卷筒限制。

        火箭号证明了**机车自带动力**更灵活，此后缆索牵引只在少数陡坡上保留。
        """;

    internal const string GaugeAnswer = """
        1435 毫米（4 英尺 8.5 英寸）并不是计算出来的最优值，而是沿用了英格兰东北部煤矿马车道的轨距。斯蒂芬森修建早期铁路时直接采用了它，随着他参与的线路越来越多，这一尺寸就成了事实标准。

        1846 年英国《轨距法》规定新建客运铁路必须采用这一轨距，此后它随英国的机车与工程师传播到世界各地。
        """;

    internal const string WheelAnswer = "动轮每转一圈，列车前进的距离等于动轮周长 $\\pi D$。活塞往复的频率有上限，所以动轮越大，同样的转速下跑得越快；但同样的汽缸推力作用在更大的轮子上，起动牵引力就更小。客运机车因此用大动轮，货运机车用小动轮。";

    internal const string HighSpeedQuestion = "高铁为什么能跑这么快？";

    internal const string HighSpeedAnswer = """
        高铁的速度来自几项技术的共同作用，而不是单纯加大功率：

        1. **无砟轨道**：用混凝土道床代替碎石道砟，轨道几何形状长期稳定，高速下不易变形；
        2. **动力分散**：牵引电机分布在多节车厢上，加速快、黏着利用好；
        3. **受电弓与接触网**：从高压电网持续取电，功率不受车载燃料限制；
        4. **流线型车头**：降低空气阻力和隧道中的压力波。

        在 300 km/h 以上，空气阻力约占总阻力的八成以上，它大致与速度的平方成正比：$F_d = \frac{1}{2}\rho v^2 C_d A$。
        """;

    internal const string BallastlessAnswer = "无砟轨道把钢轨固定在预制的混凝土轨道板上，轨道板下面是水泥沥青砂浆层和混凝土底座。它几乎不需要日常捣固维护，平顺性好，代价是建造成本高、出现沉降后很难调整。";

    internal const string DistributedAnswer = "动力集中把电机都放在机车上，像一个车头拉着一串车厢；动力分散把电机分到多节车厢的转向架上。后者每根车轴都能出力，起动和制动更快，也更不容易打滑，所以 250 km/h 以上的列车几乎都采用动力分散。";

    internal const string PantographAnswer = "受电弓是车顶上可升降的铰接框架，用弹簧或气囊把碳滑板压在接触线上。高速下它要在接触线的轻微起伏中保持稳定的接触压力，否则会产生电弧、磨损接触线。";

    internal const string FirstRailwayQuestion = "中国第一条铁路是哪条？";

    internal const string FirstRailwayAnswer = "通常认为是 1876 年英国商人修建的**吴淞铁路**，从上海到吴淞，全长约 15 公里。它运营一年多后被清政府买下拆除。中国人自己主持修建的第一条铁路是 1881 年的唐胥铁路。";

    /// <summary>Backups of every kind in a scene's data directory (empty files: only their names and sizes are shown).</summary>
    internal static async Task GalleryBackupsAsync(DesktopHarness app)
    {
        var backups = Path.Combine(app.Paths.DataDirectory, "backups");
        System.IO.Directory.CreateDirectory(backups);
        var current = MigrationCatalog.Default.LatestVersion;
        await File.WriteAllBytesAsync(Path.Combine(backups, $"mindweave-v{current}-20260313T221000000Z-before-restore.db"), new byte[1300 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(backups, $"mindweave-v{current - 1}-20260310T090500000Z-before-delete.db"), new byte[980 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(backups, $"mindweave-v{current}-20260308T181200000Z-before-conversation-delete.db"), new byte[860 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(backups, "mindweave-v7-20260301T081500000Z.db"), new byte[412 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(backups, $"mindweave-v{current + 1}-20260226T120000000Z.db"), new byte[1100 * 1024]);
        await File.WriteAllBytesAsync($"{app.Paths.DatabasePath}.replaced-20260212T193000000Z", new byte[(int)(2.4 * 1024 * 1024)]);
    }

    internal static async Task<StorageDetailsViewModel> OpenStorageDetailsAsync(DesktopHarness app, MainWindow window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        await SettleAsync(window);
        var details = Find<Button>(window, "StorageDetailsButton");
        details.Command!.Execute(details.CommandParameter);
        var page = Assert.IsType<StorageDetailsViewModel>(app.Workbench.CurrentPage);
        await SettleAsync(window);
        return page;
    }

    internal static void RightClickRow(MainWindow window, ConversationId id)
    {
        window.UpdateLayout();
        var row = window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is ConversationItemViewModel item && item.Id == id && b.Classes.Contains("nav"));
        var title = row.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Single(t => t.Name == "RowTitle");
        var point = title.TranslatePoint(new Point(24, title.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        Assert.True(row.ContextMenu!.IsOpen);
    }

    internal static void CloseRowMenu(MainWindow window, ConversationId id)
    {
        var row = window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is ConversationItemViewModel item && item.Id == id && b.Classes.Contains("nav"));
        row.ContextMenu!.Close();
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(new Point(700, 700));
    }

    /// <summary>The statistics' "today" and zone in the gallery: the gallery's own day, in a fixed UTC+8.</summary>
    private static readonly DateTimeOffset StatisticsNow = new(2026, 3, 14, 18, 0, 0, TimeSpan.FromHours(8));

    private static readonly TimeZoneInfo StatisticsZone = TimeZoneInfo.CreateCustomTimeZone("Gallery/UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    internal static void FixedStatistics(IServiceCollection services) =>
        services.AddSingleton(new UsageStatisticsOptions { Time = new ManualTime(StatisticsNow), Zone = StatisticsZone });

    internal static async Task LinkGalleryAsync(DesktopHarness app, Seed seed)
    {
        var links = app.Services.GetRequiredService<Application.SummaryLinks.ISummaryLinks>();
        await links.CreateAsync(seed.Nodes[seed.Wheels], seed.Nodes[seed.HighSpeed], "对比", CancellationToken.None);
        await links.CreateAsync(seed.Nodes[seed.Gauge], seed.Nodes[seed.HighSpeed], null, CancellationToken.None);
    }

    /// <summary>
    /// The summarized train workspace with three questions made the way 换一批 makes them (two extend a summary), and 新探索
    /// open with the input empty and focused.
    /// </summary>
    internal static async Task<(NewConversationViewModel Page, NewConversationView View)> OpenRecommendationsAsync(DesktopHarness app, MainWindow window, string first = "缆索牵引在今天的山区铁路还有用武之地吗？")
    {
        await SeedAsync(app, summaries: true);
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var bases = await app.Services.GetRequiredService<IRecommendationStore>().ListBasesAsync(workspace, Application.Recommendations.RecommendationPrompt.MaxSummaries, 10, CancellationToken.None);
        string Label(string name) => "S" + (bases.Listed.ToList().FindIndex(b => b.DisplayName.StartsWith(name, StringComparison.Ordinal)) + 1);
        app.Client.Recommendations.Replies.Enqueue(
            $"[{{\"question\":\"{first}\",\"reason\":\"顺着缆索牵引的局限往后看\",\"basis\":\"{Label("缆索牵引")}\"}}," +
            $"{{\"question\":\"无砟轨道遇到地基沉降时怎么修复？\",\"reason\":\"接着无砟轨道的代价\",\"basis\":\"{Label("无砟轨道")}\"}}," +
            "{\"question\":\"蒸汽机车是怎样一步步被内燃机车取代的？\",\"reason\":\"还没问过的相邻方向\",\"basis\":\"\"}]");
        var outcome = await app.Services.GetRequiredService<Application.Recommendations.IRecommendations>().RefreshQuestionsAsync(workspace, CancellationToken.None);
        Assert.Equal(3, outcome.Added);
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var page = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<NewConversationView>().Single();
        await UiWait.UntilAsync(() => Find<GhostTextBox>(view, "Input").IsFocused);
        return (page, view);
    }

    /// <summary>
    /// The train workspace (its own answers and titles report their usage), plus 30 days of requests on two more models
    /// and every purpose, and a second workspace with half a year of questions and summaries behind it, so the milestones
    /// and the monthly chart have something to show. Fixed numbers (a seeded random), so frames repeat.
    /// </summary>
    internal static async Task SeedStatisticsAsync(DesktopHarness app)
    {
        app.Client.PromptTokens = _ => 1_800;
        app.Client.CompletionTokens = _ => 420;
        app.Client.CacheReadTokens = _ => 1_024;
        app.Client.CacheWriteTokens = _ => 640;
        var seed = await SeedAsync(app, summaries: true);
        var usage = new UsageSeed(app.Services.GetRequiredService<SqliteDatabase>());
        var random = new Random(20261112);
        const string DeepSeek = "https://api.deepseek.com";
        const string Glm = "https://open.bigmodel.cn/api/paas/v4";
        ConversationId[] train = [seed.Root, seed.Rainhill, seed.Gauge, seed.HighSpeed, seed.FirstRailway];

        var other = await usage.WorkspaceAsync("摄影史", StatisticsNow.AddDays(-200));
        var history = await usage.ConversationAsync(other, StatisticsNow.AddDays(-176));
        for (var day = 176; day >= 1; day--)
        {
            var at = StatisticsNow.AddDays(-day).AddHours(-random.Next(1, 9));
            var asked = day > 40 ? (random.Next(4) == 0 ? 1 : 0) : random.Next(5) == 0 ? 0 : random.Next(1, 4);
            for (var q = 0; q < asked; q++)
            {
                await usage.QuestionAsync(history, at.AddMinutes(q * 7));
                // Prompt caching (requirements §10.11.4): DeepSeek reports what it read from its cache, here only for the
                // last 20 days, as if the older requests were recorded before the app kept the number; GLM reports nothing.
                var input = random.Next(2_000, 14_000);
                await usage.RequestAsync(history, "answer", "deepseek-flash", at.AddMinutes(q * 7), input, random.Next(400, 1_800), DeepSeek,
                    cacheRead: day <= 20 ? input * random.Next(30, 80) / 100 : null);
            }

            if (day <= 30 && asked > 0)
            {
                var conversation = train[random.Next(train.Length)];
                await usage.RequestAsync(conversation, "answer", "glm-5", at.AddMinutes(40), random.Next(3_000, 12_000), random.Next(600, 2_000), Glm);
                if (random.Next(3) == 0)
                {
                    await usage.RequestAsync(conversation, "summary", "glm-5", at.AddMinutes(50), random.Next(6_000, 16_000), random.Next(500, 900), Glm);
                }

                if (random.Next(4) == 0)
                {
                    await usage.RequestAsync(conversation, "title", "deepseek-flash", at.AddMinutes(41), random.Next(300, 600), random.Next(10, 30), DeepSeek);
                }
            }

            if (day % 9 == 0)
            {
                await usage.WorkspaceRequestAsync(other, "deepseek-flash", at.AddMinutes(55), random.Next(500, 900), random.Next(40, 80), DeepSeek);
            }
        }

        // Two requests whose service reported no usage, and one stopped answer that was billed.
        await usage.RequestAsync(seed.Gauge, "answer", "deepseek-flash", StatisticsNow.AddDays(-4), null, null, DeepSeek, outcome: "failed");
        await usage.RequestAsync(seed.Gauge, "naming", "glm-5", StatisticsNow.AddDays(-2), null, null, Glm);
        await usage.RequestAsync(seed.Wheels, "answer", "deepseek-flash", StatisticsNow.AddDays(-2), 5_200, 310, DeepSeek, outcome: "stopped");

        for (var i = 0; i < 6; i++)
        {
            var summarized = await usage.ConversationAsync(other, StatisticsNow.AddDays(-150 + (i * 20)));
            await usage.QuestionAsync(summarized, StatisticsNow.AddDays(-150 + (i * 20)));
            await usage.SummaryAsync(summarized, StatisticsNow.AddDays(-149 + (i * 20)), versions: 1 + (i % 3), read: i % 2 == 0);
        }

        await usage.ArchiveAsync(history, StatisticsNow.AddDays(-1));
    }

    internal static async Task<(UsageStatisticsViewModel Page, UsageStatisticsView View)> OpenStatisticsAsync(DesktopHarness app, MainWindow window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        await SettleAsync(window);
        await SettingsInput.OpenAsync(window, "StatisticsButton");
        var page = Assert.IsType<UsageStatisticsViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        await SettleAsync(window);
        return (page, window.GetVisualDescendants().OfType<UsageStatisticsView>().Single());
    }

    /// <summary>The conversations of the seeded workspace, and the summary node of each summarized one.</summary>
    internal sealed record Seed(
        ConversationId Root,
        ConversationId Rainhill,
        ConversationId Cable,
        ConversationId Gauge,
        ConversationId Wheels,
        ConversationId HighSpeed,
        ConversationId FirstRailway,
        IReadOnlyDictionary<ConversationId, SummaryNodeId> Nodes);

    /// <summary>
    /// Workspace "火车历史": the train-history exploration (root, three branches, one second-level branch), a
    /// high-speed rail exploration with three branches, and a lone conversation. With <paramref name="summaries"/>:
    /// eight summaries across the two explorations (the first branch has none, so its child links to the root by a
    /// "via" edge), some read, one with an edited current version and a waiting candidate.
    /// </summary>
    internal static async Task<Seed> SeedAsync(DesktopHarness app, bool summaries = false, bool anchored = false)
    {
        await app.StartWithWorkspaceAsync("火车历史");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;

        var root = await StartAsync(conversations, workspace, "火车的发明", RootQuestion, RootAnswer, app);
        var rainhill = await BranchAsync(conversations, root, "雨山试验", "雨山试验的比赛规则", "雨山试验具体比了什么？", RainhillAnswer, app, anchored);
        var cable = await BranchAsync(conversations, rainhill, "用固定蒸汽机拉缆绳的方案", "缆索牵引", "固定蒸汽机拉缆绳是怎样运作的？", CableAnswer, app, anchored);
        var gauge = await BranchAsync(conversations, root, "1435 毫米的轨距", "标准轨距的由来", "为什么偏偏是 1435 毫米？", GaugeAnswer, app, anchored);
        var wheels = await BranchAsync(conversations, root, "缩小动轮会限制速度", "动轮与速度", "动轮大小和速度有什么关系？", WheelAnswer, app, anchored);
        var highSpeed = await StartAsync(conversations, workspace, "高铁为什么快", HighSpeedQuestion, HighSpeedAnswer, app);
        var ballastless = await BranchAsync(conversations, highSpeed, "无砟轨道", "无砟轨道", "无砟轨道是什么结构？", BallastlessAnswer, app, anchored);
        var distributed = await BranchAsync(conversations, highSpeed, "动力分散", "动力分散与集中", "动力分散和动力集中有什么区别？", DistributedAnswer, app, anchored);
        var pantograph = await BranchAsync(conversations, highSpeed, "受电弓与接触网", "受电弓", "受电弓怎么保证高速下不断电？", PantographAnswer, app, anchored);
        var first = await StartAsync(conversations, workspace, "中国第一条铁路", FirstRailwayQuestion, FirstRailwayAnswer, app);
        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Count == 10);

        // Seeded behind the user's back, every answer finished off screen; the scenes start with all of them seen.
        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        ConversationId[] all = [root, rainhill, cable, gauge, wheels, highSpeed, ballastless, distributed, pantograph, first];
        await UiWait.UntilAsync(() => all.All(marks.IsUnread));
        foreach (var id in all)
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.All(i => !i.IsUnread));

        // The hints those answers popped up in the open workspace go with their marks.
        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);

        var nodes = new Dictionary<ConversationId, SummaryNodeId>();
        if (summaries)
        {
            var service = app.Services.GetRequiredService<SummaryService>();
            var plan = new (ConversationId Conversation, string Title, string Short, string Body, bool Read)[]
            {
                (root, "火车的发明：蒸汽动力与轨道的汇合", "火车的发明", "## 要点\n\n- 1804 年特里维西克造出第一台轨道蒸汽机车。\n- 斯蒂芬森的斯托克顿—达灵顿铁路（1825）和火箭号（1829）让铁路走向实用。\n- 关键改进：多管锅炉、鼓风管、熟铁轨道、标准轨距。\n\n起动牵引力可用 $F = \\frac{0.85\\,p\\,d^2 s}{D}$ 估算。", true),
                (cable, "缆索牵引及其局限", "缆索牵引", "固定蒸汽机通过滚筒卷动缆绳拖动车厢，**适合陡坡**，但缆绳易磨损、一处故障全线停运。\n\n所需功率约为缆绳拉力与速度之积：\n\n$$P = F\\,v$$\n\n**“火箭号”**之后只在少数陡坡保留。", false),
                (gauge, "标准轨距 1435 毫米的由来", "标准轨距", "沿用英格兰东北部煤矿马车道的轨距；斯蒂芬森的线路使它成为事实标准，1846 年《轨距法》将其定为英国客运铁路标准。", true),
                (wheels, "动轮直径与速度、牵引力的取舍", "动轮与速度", "列车每转一圈前进 $\\pi D$。大动轮跑得快、牵引力小，用于客运；小动轮牵引力大，用于货运。", false),
                (highSpeed, "高铁高速的四项关键技术", "高铁速度", "1. 无砟轨道\n2. 动力分散\n3. 受电弓与接触网\n4. 流线型车头\n\n高速下空气阻力约与速度平方成正比。", true),
                (ballastless, "无砟轨道的结构与代价", "无砟轨道", "预制混凝土轨道板加砂浆层与底座；平顺、少维护，但造价高、沉降后难调整。", false),
                (distributed, "动力分散与动力集中", "动力分散", "动力分散把牵引电机分到多节车厢，起动、制动更快、不易打滑；250 km/h 以上列车几乎都采用。", true),
                (pantograph, "受电弓如何稳定取电", "受电弓", "碳滑板被弹簧或气囊压在接触线上；高速下需保持稳定接触压力，避免电弧和磨损。", false),
            };
            foreach (var (conversation, title, shortName, body, read) in plan)
            {
                app.Client.Knowledge.Replies.Enqueue($"标题：{title}\n短名：{shortName}\n\n{body}");
                await SummarizeAsync(service, conversation);
                var entry = (await service.ForConversationAsync(conversation, CancellationToken.None))!;
                nodes[conversation] = entry.Node.Id;
                if (read)
                {
                    await service.SetReadAsync(entry.Node.Id, entry.Current.Id, true, CancellationToken.None);
                }
            }

            // The gauge summary: edited by hand, then regenerated, so a candidate waits beside the edited version.
            var gaugeNode = nodes[gauge];
            var detail = (await service.GetAsync(gaugeNode, CancellationToken.None))!;
            await service.SaveEditAsync(gaugeNode, detail.Current.Id, detail.Current.Title, detail.Current.Body + "\n\n我的笔记：美国南北战争后，南方铁路在 1886 年的两天之内统一改成了这一轨距。", CancellationToken.None);
            app.Client.Knowledge.Replies.Enqueue("标题：标准轨距 1435 毫米的由来与推广\n短名：标准轨距\n\n- 来源：煤矿马车道的轨距。\n- 推广：斯蒂芬森的线路、1846 年《轨距法》。\n- 例外：西班牙、俄罗斯等采用宽轨，日本早期采用窄轨。");
            await SummarizeAsync(service, gauge);
        }

        return new Seed(root, rainhill, cable, gauge, wheels, highSpeed, first, nodes);
    }

    private static async Task<ConversationId> StartAsync(ConversationService conversations, WorkspaceId workspace, string title, string question, string answer, DesktopHarness app)
    {
        app.Client.Reply(answer);
        var sent = await conversations.StartAsync(workspace, question, CancellationToken.None);
        Assert.Null(sent.Rejection);

        // A manual title before the answer finishes, so no automatic title is requested.
        await conversations.RenameAsync(sent.Conversation, title, CancellationToken.None);
        await FinishedAsync(conversations, sent.Conversation);
        return sent.Conversation;
    }

    private static async Task<ConversationId> BranchAsync(ConversationService conversations, ConversationId parent, string quote, string title, string question, string answer, DesktopHarness app, bool anchored)
    {
        var source = (await conversations.LoadAsync(parent, CancellationToken.None))!.Messages.Last(m => m.Role == MessageRole.Assistant);
        Assert.True(source.Text.Contains(quote, StringComparison.Ordinal), $"Quote not in its source: {quote}");
        var selection = anchored
            ? Passage(source.Id, source.Text, quote)
            : new BranchSelection(source.Id, 0, quote, "{\"v\":1}", 1, "gallery");
        var branch = await conversations.CreateBranchAsync(parent, selection, CancellationToken.None);
        Assert.True(branch.Accepted, branch.Rejection?.ToString());
        var child = branch.Child;
        await conversations.RenameAsync(child, title, CancellationToken.None);
        app.Client.Reply(answer);
        var sent = await conversations.AskAsync(child, question, CancellationToken.None);
        Assert.Null(sent.Rejection);
        await FinishedAsync(conversations, child);
        return child;
    }

    /// <summary>Only scenes showing the source need to render the texts and capture real selections.</summary>
    private static BranchSelection Passage(MessageId message, string markdown, string quote)
    {
        MarkdownSetup.EnsureRegistered();
        var renderer = new MarkdownRenderer { DocumentUpdate = new MarkdownDocumentUpdate.Full(AnswerMarkdown.Parse(markdown)) };
        var window = new Window { Content = renderer, Width = 800, Height = 700 };
        window.Show();
        try
        {
            window.UpdateLayout();
            var block = SourceAnchors.Blocks(renderer).Single(b => b.LayoutText.Contains(quote, StringComparison.Ordinal));
            block.SelectionStart = block.LayoutText.IndexOf(quote, StringComparison.Ordinal);
            block.SelectionEnd = block.SelectionStart + quote.Length;
            var anchor = SourceAnchors.Capture(markdown, renderer);
            Assert.Equal(quote, SourceAnchors.QuoteOf(anchor));
            return new BranchSelection(message, 0, quote, SourceAnchors.Serialize(anchor), SourceAnchors.FormatVersion, SourceAnchors.RenderProfile);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The answers as stored are final: one ends on screen a moment before its last write, and archiving is refused until then.</summary>
    internal static Task FinishedAsync(ConversationService conversations, ConversationId conversation) =>
        UiWait.AnswersStoredAsync(conversations, conversation);

    internal static async Task SummarizeAsync(SummaryService service, ConversationId conversation)
    {
        var outcome = await service.SummarizeAsync(conversation, CancellationToken.None);
        Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
        await UiWait.UntilAsync(() => service.LatestTaskAsync(conversation, CancellationToken.None).Result is { State: GenerationTaskState.Completed });
    }

    // ── Pages ────────────────────────────────────────────────────────────────

    internal static async Task<ConversationViewModel> OpenConversationAsync(DesktopHarness app, MainWindow window, ConversationId id)
    {
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(id)));
        var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        window.UpdateLayout();
        await UiWait.UntilAsync(() => window.GetVisualDescendants().OfType<ConversationView>().SingleOrDefault() is { } view && view.DataContext == page && view.Restored.IsCompleted);
        await UiWait.UntilAsync(() => Answers(window).All(a => a.IsLayoutCurrent));
        await SettleAsync(window);
        return page;
    }

    internal static async Task<SummaryViewModel> OpenSummaryAsync(DesktopHarness app, MainWindow window, SummaryNodeId node)
    {
        app.Workbench.Navigate(new NavigationRequest(MainSection.SummaryNetwork, new SummaryRoute(node)));
        var summary = Assert.IsType<SummaryViewModel>(app.Workbench.CurrentPage);
        await summary.Loaded;
        await UiWait.UntilAsync(() => summary.Shown is not null);
        await SettleAsync(window);
        return summary;
    }

    /// <summary>Lets bindings, Markdown layout and deferred work settle before a frame is taken.</summary>
    internal static async Task SettleAsync(MainWindow window)
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            await Task.Delay(50);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    /// <summary>A question answered with two web search sources cited, its answer finished and laid out.</summary>
    internal static async Task<ConversationViewModel> AskWithSourcesAsync(DesktopHarness app, Window window)
    {
        await app.StartWithWorkspaceAsync("火车历史");
        var capabilities = ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true };
        await app.Services.GetRequiredService<ModelSettingsService>().SaveAsync(
            new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", null, capabilities), CancellationToken.None);
        await app.Services.GetRequiredService<IWebSearchSettings>().SetKeyAsync("tvly-ui-test-key", CancellationToken.None);
        app.Client.CallTool(WebSearchTool.ToolName, JsonSerializer.Serialize(new { query = "瓦特 蒸汽机" }));
        app.Client.Reply("1769 年，瓦特取得了分离冷凝器的专利[1]。第一条公共铁路在 1825 年通车[2]。");
        app.ShellPage.Conversations.NewCommand.Execute(null);
        await UiWait.UntilAsync(() => app.Workbench.CurrentPage is NewConversationViewModel);
        var draft = (NewConversationViewModel)app.Workbench.CurrentPage!;
        await draft.Composer.WebSearch!.Loaded;
        draft.Composer.Text = "瓦特对蒸汽机做了什么？";
        await draft.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => app.Workbench.CurrentPage is ConversationViewModel { Messages.Count: 2 } p && p.Messages[1] is { State: MessageState.Complete, IsLive: false }, timeoutMs: 10_000);
        await UiWait.LayoutSettledAsync(window);
        await Task.Delay(250);
        window.UpdateLayout();
        return (ConversationViewModel)app.Workbench.CurrentPage!;
    }
}
