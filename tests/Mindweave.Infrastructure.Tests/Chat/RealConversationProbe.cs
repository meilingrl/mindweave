using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.Share;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Export;
using Mindweave.Infrastructure.Import;
using Mindweave.Infrastructure.Share;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Import;
using Mindweave.Testing.Usage;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items import-0.6.18-4, newbranch-0.6.32-3, recaps-0.7.13-2, note-0.6.38-2 (the note) and extend-0.8.14-2 (real-plan.md
/// step 2): conversation features with a real model. Each case plants a fact where the feature should carry it and reports
/// whether the answer used it. About 13 requests: <c>scripts/real-api.sh test default RealConversationProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public sealed class RealConversationProbe : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mindweave-real-probe", Guid.NewGuid().ToString("N"));

    public RealConversationProbe() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static CancellationToken Ct => RealProbe.Ct;

    /// <summary>A question at the end of an imported conversation builds on the turns that came in the file.</summary>
    [Fact]
    public async Task Import_a_question_after_received_turns_uses_them()
    {
        await using var h = await RealProbe.StartAsync();
        var root = SharedParts.Conversation(null, "我的猫", null,
            SharedParts.Question(0, "我养了一只橘猫，名字叫“琥珀”，今年三岁。请记住。"),
            SharedParts.Answer(1, "好的，我记住了：你的橘猫叫琥珀，今年三岁。"));
        var branch = SharedParts.Conversation(root, "名字", SharedParts.From(root.Content!.Messages[1], "琥珀"),
            SharedParts.Question(0, "这个名字有什么寓意？"),
            SharedParts.Answer(1, "琥珀是树脂化石，颜色温暖金黄，很配橘猫的毛色。"));
        var path = Path.Combine(_dir, "share.html");
        await Shares(h).SaveAsync(SharedParts.Document(root, branch), new ExportDestination("share.html", path, null), Ct);
        var read = await new SharedFileReader().ReadAsync(path, Ct);
        Assert.Null(read.Refusal);
        var imported = await ImportContentFlowTests.Imports(h).ImportAsync(read.Document!, ImportTarget.Existing(h.Workspace), Ct);
        Assert.Equal(ImportStatus.Imported, imported.Status);

        var (own, answer) = await RealProbe.AskAsync(h, branch.Id, "我的猫叫什么名字，几岁了？只回答名字和年龄。");

        RealProbe.Report($"import: continued in its own conversation {own != branch.Id}; answer '{RealProbe.Short(answer.Text)}'");
        await RealProbe.UsageAsync(h, "conversation, import");
        Assert.Contains("琥珀", answer.Text, StringComparison.Ordinal);
        Assert.True(answer.Text.Contains('三', StringComparison.Ordinal) || answer.Text.Contains('3', StringComparison.Ordinal), answer.Text);
    }

    /// <summary>A question in a branch made with 新建分支 has the parent's turns as its context.</summary>
    [Fact]
    public async Task New_branch_a_question_uses_the_parents_turns()
    {
        await using var h = await RealProbe.StartAsync();
        var (root, _) = await RealProbe.AskAsync(h, null, "请记住：我的实验编号是 QX-2209。只回答“好的”。");
        var branch = await h.Conversations.ContinueInBranchAsync(root, Ct);
        Assert.True(branch.Accepted, branch.Rejection?.ToString());

        var (_, answer) = await RealProbe.AskAsync(h, branch.Child, "我的实验编号是什么？只回答编号。");

        RealProbe.Report($"new branch: answer '{RealProbe.Short(answer.Text)}'");
        await RealProbe.UsageAsync(h, "conversation, new branch");
        Assert.Contains("QX-2209", answer.Text, StringComparison.Ordinal);
    }

    /// <summary>A question that matches a recap's key points in another conversation gets them, and the answer uses them.</summary>
    [Fact]
    public async Task Recap_key_points_of_another_conversation_reach_the_answer()
    {
        var recorder = new RealProbe.Recorder(RealProbe.Client());
        await using var h = await RealProbe.StartAsync(client: recorder);
        var seed = new UsageSeed(h.Database);
        var recapped = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddDays(-2));
        await seed.QuestionAsync(recapped, DateTimeOffset.UtcNow.AddDays(-2));
        await h.Conversations.RenameAsync(recapped, "无砟轨道的结构", Ct);
        string[] points = ["用户的试验段把无砟轨道的轨道板厚度定为 237 毫米", "轨道板下面铺沥青砂浆调整层"];
        Assert.True(await h.Get<IRecapStore>().SaveAsync(recapped, new RecapDraft(points, []), 0, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        var (_, answer) = await RealProbe.AskAsync(h, null, "我之前定下的无砟轨道轨道板厚度是多少毫米？");

        var sent = recorder.Requests.Where(FakeChatClient.IsAnswer).Last();
        var carried = sent.Turns.Any(t => t.Content.Contains("237", StringComparison.Ordinal));
        RealProbe.Report($"recap: key points sent with the question {carried}; answer '{RealProbe.Short(answer.Text)}'");
        await RealProbe.UsageAsync(h, "conversation, recap");
        Assert.True(carried, "The key points did not go with the question.");
        Assert.Contains("237", answer.Text, StringComparison.Ordinal);
    }

    /// <summary>A personal note asking for traditional characters, on an answer and on a summary.</summary>
    [Fact]
    public async Task Personal_note_traditional_characters_in_the_answer_and_the_summary()
    {
        await using var h = await RealProbe.StartAsync();
        await h.PersonalNote.SetAsync("请一律使用繁体中文（正体字）回答和书写。", Ct);

        try
        {
        var (conversation, answer) = await RealProbe.AskAsync(h, null, "请用三四句话介绍一下蒸汽机车的锅炉是怎样产生动力的。");
        var task = await RealProbe.SummarizeAsync(h, conversation);
        Assert.True(task.State == GenerationTaskState.Completed, $"summary {task.State}: {task.Error} {task.Detail}");
        var summary = (await h.SummaryService.ForConversationAsync(conversation, Ct))!;
        var body = (await h.SummaryService.GetAsync(summary.Node.Id, Ct))!.Current.Body;

        var (answerTraditional, answerSimplified) = Script(answer.Text);
        var (summaryTraditional, summarySimplified) = Script(summary.Current.Title + body);
        RealProbe.Report($"note: answer traditional {answerTraditional} / simplified {answerSimplified} '{RealProbe.Short(answer.Text, 80)}'; "
            + $"summary traditional {summaryTraditional} / simplified {summarySimplified}, title '{summary.Current.Title}', body '{RealProbe.Short(body, 80)}'");
        Assert.True(answerTraditional > answerSimplified, "The answer is not in traditional characters.");
        Assert.True(summaryTraditional > summarySimplified, "The summary is not in traditional characters.");
        }
        finally
        {
            await RealProbe.UsageAsync(h, "conversation, personal note");
        }
    }

    /// <summary>延伸 on a dot with a summary and on a dot with only a recap: three nodes each, extending that dot.</summary>
    [Fact]
    public async Task Extend_a_dot_with_a_summary_and_a_dot_with_a_recap()
    {
        await using var h = await RealProbe.StartAsync();
        var seed = new UsageSeed(h.Database);
        var summarized = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-3));
        await seed.QuestionAsync(summarized, DateTimeOffset.UtcNow.AddHours(-3));
        await SummaryAsync(h, summarized, "无砟轨道", "无砟轨道用混凝土整体道床代替碎石道砟，轨道几何更稳定、维护更少，是高速铁路的基础。轨道板之间用沥青砂浆调整层找平。");
        var recapped = await seed.ConversationAsync(h.Workspace, DateTimeOffset.UtcNow.AddHours(-2));
        await seed.QuestionAsync(recapped, DateTimeOffset.UtcNow.AddHours(-2));
        await h.Conversations.RenameAsync(recapped, "蒸汽机车的锅炉", Ct);
        Assert.True(await h.Get<IRecapStore>().SaveAsync(recapped, new RecapDraft(["火管锅炉让烟气穿过浸在水里的管子", "受热面积越大，产生蒸汽越快"], ["为什么锅炉会爆炸？"]), 0, Guid.NewGuid(), DateTimeOffset.UtcNow, Ct));

        var fromSummary = await h.Recommendations.ExtendAsync(h.Workspace, summarized, Ct);
        var fromRecap = await h.Recommendations.ExtendAsync(h.Workspace, recapped, Ct);
        var offer = await h.Recommendations.GetNodesAsync(h.Workspace, Ct);

        string Of(ConversationId dot) => string.Join(" | ", offer.Extensions.Where(n => n.ExtendsDot == dot).Select(n => $"{n.Question} [{n.BasisName}] ({n.Reason})"));
        RealProbe.Report($"extend, summary dot: {fromSummary.Added} added, problem {fromSummary.Problem} {fromSummary.Error}; {Of(summarized)}");
        RealProbe.Report($"extend, recap dot: {fromRecap.Added} added, problem {fromRecap.Problem} {fromRecap.Error}; {Of(recapped)}");
        await RealProbe.UsageAsync(h, "conversation, extend");
        Assert.Equal(3, offer.Extensions.Count(n => n.ExtendsDot == summarized));
        Assert.Equal(3, offer.Extensions.Count(n => n.ExtendsDot == recapped));
    }

    private static async Task SummaryAsync(ChatHarness h, ConversationId conversation, string title, string body)
    {
        var node = Core.Summaries.SummaryNodeId.New();
        var version = Guid.NewGuid().ToString("D");
        var at = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds();
        await h.Database.WriteAsync(
            (c, t) =>
            {
                c.Execute(t, """
                    INSERT INTO summary_node (id, workspace_id, conversation_id, current_version_id, base_title, display_name, name_source, created_at, updated_at)
                    VALUES ($id, $ws, $conv, $version, $title, $title, 'base', $at, $at);
                    """, ("$id", node.ToString()), ("$ws", h.Workspace.ToString()), ("$conv", conversation.ToString()), ("$version", version), ("$title", title), ("$at", at));
                return c.Execute(t, """
                    INSERT INTO summary_version (id, node_id, seq, title, body, to_seq, origin, created_at)
                    VALUES ($id, $node, 1, $title, $body, 0, 'generated', $at);
                    """, ("$id", version), ("$node", node.ToString()), ("$title", title), ("$body", body), ("$at", at));
            },
            Ct);
    }

    /// <summary>Characters that differ between the two scripts, counted on each side.</summary>
    private static (int Traditional, int Simplified) Script(string text)
    {
        const string traditional = "這們車機爐為與發會時個說來過動氣鍋熱進產壓種將後歷蒸鍋汽轉輪觸傳導續屬";
        const string simplified = "这们车机炉为与发会时个说来过动气锅热进产压种将后历蒸锅汽转轮触传导续属";
        var t = 0;
        var s = 0;
        for (var i = 0; i < traditional.Length; i++)
        {
            if (traditional[i] == simplified[i])
            {
                continue;
            }

            t += text.Count(c => c == traditional[i]);
            s += text.Count(c => c == simplified[i]);
        }

        return (t, s);
    }

    private static ShareService Shares(ChatHarness h) =>
        new(h.Store, h.SummaryNodes, new SqliteSummaryNetworkStore(h.Database), new SqliteSummaryLinkStore(h.Database), new SharePageWriter(new PlainMarkdown()), new AtomicFileWriter(NullLogger<AtomicFileWriter>.Instance), NullLogger<ShareService>.Instance);
}
