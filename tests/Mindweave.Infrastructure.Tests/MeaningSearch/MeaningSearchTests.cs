using System.Text.Json;
using Mindweave.Application.MeaningSearch;
using Mindweave.Application.Models;
using Mindweave.Application.Resources;
using Mindweave.Application.Runs;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.MeaningSearch;

/// <summary>
/// Search by meaning, first increment (requirements §10.11.3; design ask-anywhere.md §7, D2; architecture §18.4): the model
/// for it, the index and how it is built, and the two search tools using it, through the app's own wiring with a fake
/// embedding service. Covers the failure table: the service unreachable, a limit, a missing key, a slow answer, vectors that
/// no longer fit, and a cleared setting.
/// </summary>
public class MeaningSearchTests
{
    private const string Local = "http://localhost:11434/v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<ModelSettings> AddEmbeddingAsync(ChatHarness h, string model = "bge-m3", string url = Local, string? key = null, bool choose = true)
    {
        var (saved, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", url, model, key) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, Ct);
        if (choose)
        {
            await h.Models.SetEmbeddingAsync(saved.ModelConfigId, statedFor: url, Ct);
        }

        return saved;
    }

    /// <summary>A conversation summarized into a summary titled <paramref name="title"/> with <paramref name="body"/>.</summary>
    private static async Task<SummaryEntry> SummaryAsync(ChatHarness h, string title, string body)
    {
        h.Client.Knowledge.Replies.Enqueue($"标题：{title}\n\n{body}");
        var sent = await h.Conversations.StartAsync(h.Workspace, "问一个问题", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.True((await h.SummaryService.SummarizeAsync(sent.Conversation, Ct)).Accepted);
        await ChatHarness.UntilAsync(async () => await h.SummaryService.ForConversationAsync(sent.Conversation, Ct) is not null);
        return (await h.SummaryService.ForConversationAsync(sent.Conversation, Ct))!;
    }

    /// <summary>An attachment: <paramref name="text"/> pasted and sent with a question (the index holds no draft not yet sent).</summary>
    private static async Task<ResourceId> SentAttachmentAsync(ChatHarness h, string text)
    {
        var pasted = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), text, Ct)).Resource!.Resource.Id;
        var sent = await h.Conversations.StartAsync(h.Workspace, "看看这份材料", [pasted], null, Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        return pasted;
    }

    private static Task<ToolOutput> SearchSummariesAsync(ChatHarness h, string query) =>
        h.Get<IEnumerable<ITool>>().OfType<SearchSummariesTool>().Single()
            .ExecuteAsync(new ToolScope(h.Workspace, ConversationId.New(), []), Query(query), Ct);

    private static Task<ToolOutput> SearchAttachmentsAsync(ChatHarness h, ResourceId resource, string query) =>
        h.Get<IEnumerable<ITool>>().OfType<SearchAttachmentsTool>().Single()
            .ExecuteAsync(new ToolScope(h.Workspace, ConversationId.New(), [resource]), Query(query), Ct);

    private static JsonElement Query(string query) => JsonSerializer.SerializeToElement(new { query });

    private static Task<long> RowsAsync(ChatHarness h, string? model = null) =>
        h.Database.ReadAsync(
            c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE $model IS NULL OR model = $model;", ("$model", model)),
            CancellationToken.None);

    private static Task<long> SummaryRowsAsync(ChatHarness h) =>
        h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE summary_version_id IS NOT NULL;"), CancellationToken.None);

    private static async Task BuiltAsync(ChatHarness h) => Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

    /// <summary>A service that refuses every request holding a text with <paramref name="marker"/>, as too long for its model (health check P8-5).</summary>
    private static Func<IReadOnlyList<string>, Mindweave.Application.Ai.ChatClientException?> Refusing(string marker) =>
        texts => texts.Any(t => t.Contains(marker, StringComparison.Ordinal))
            ? new Mindweave.Application.Ai.ChatClientException(GenerationErrorKind.ContextTooLong, "HTTP 400: the input is longer than the model allows", httpStatus: 400)
            : null;

    [Fact]
    public async Task An_embedding_model_is_never_the_current_or_background_model_and_a_chat_model_never_searches_by_meaning()
    {
        await using var h = await ChatHarness.StartAsync();
        var chat = (await h.Models.GetAsync(Ct))!;
        var embedding = await AddEmbeddingAsync(h, choose: false);

        Assert.Equal(ModelKind.Embedding, embedding.Kind);
        Assert.Equal(chat.ModelConfigId, (await h.Models.GetAsync(Ct))!.ModelConfigId);
        await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetCurrentAsync(embedding.ModelConfigId, Ct));
        await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetBackgroundAsync(embedding.ModelConfigId, Ct));
        await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetEmbeddingAsync(chat.ModelConfigId, Ct));

        await h.Models.SetEmbeddingAsync(embedding.ModelConfigId, Ct);
        Assert.Equal(embedding.ModelConfigId, (await h.Models.GetEmbeddingAsync(Ct))!.ModelConfigId);
        Assert.Equal(chat.ModelConfigId, (await h.Models.GetSnapshotAsync(ModelRole.Current, Ct))!.ModelConfigId);
    }

    [Fact]
    public async Task An_embedding_model_saved_first_does_not_become_the_current_model()
    {
        await using var h = await ChatHarness.StartAsync(configure: false);

        await AddEmbeddingAsync(h, choose: false);

        Assert.Null(await h.Models.GetAsync(Ct));
    }

    [Fact]
    public async Task A_saved_model_keeps_its_kind()
    {
        await using var h = await ChatHarness.StartAsync();
        var embedding = await AddEmbeddingAsync(h, choose: false);

        var (again, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", Local, "bge-m3-v2", null) { Kind = ModelKind.Chat }, ModelTarget.Existing(embedding), Ct);

        Assert.Equal((ModelKind.Embedding, "bge-m3-v2"), (again.Kind, again.Model));
    }

    [Fact]
    public async Task With_the_setting_empty_nothing_is_sent_nothing_is_stored_and_the_tools_say_nothing_about_meaning()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var resource = await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");

        await BuiltAsync(h);
        var summaries = await SearchSummariesAsync(h, "列车");
        var attachments = await SearchAttachmentsAsync(h, resource, "蒸汽机");

        Assert.Equal(MeaningIndexPhase.Off, h.MeaningIndex.State.Phase);
        Assert.Empty(h.Embeddings.Requests);
        Assert.Equal(0, await RowsAsync(h));
        Assert.Equal("找到 1 个总结", summaries.Detail);
        Assert.Equal("找到 1 段", attachments.Detail);
    }

    [Fact]
    public async Task Building_indexes_summaries_and_attachments_once_each_and_records_every_request()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);

        await BuiltAsync(h);
        var sent = h.Embeddings.Requests.Count;
        await BuiltAsync(h);

        var state = h.MeaningIndex.State;
        Assert.Equal((MeaningIndexPhase.Ready, "bge-m3"), (state.Phase, state.Model));
        Assert.True(state.Total >= 2 && state.Done == state.Total, $"{state.Done}/{state.Total}");
        Assert.Equal(sent, h.Embeddings.Requests.Count);
        Assert.Contains(h.Embeddings.Texts, t => t.StartsWith("列车时刻\n\n", StringComparison.Ordinal));
        Assert.Contains(h.Embeddings.Texts, t => t.Contains("蒸汽机的发明", StringComparison.Ordinal));
        Assert.All(h.Embeddings.Requests, r => Assert.Equal((Local, string.Empty), (r.Model.BaseUrl, r.Key)));
        var recorded = await h.Database.ReadAsync(
            c => c.Scalar<long>(null, "SELECT count(*) FROM ai_request WHERE kind = 'embedding' AND workspace_id = $ws AND outcome = 'completed';", ("$ws", h.Workspace.ToString())),
            CancellationToken.None);
        Assert.Equal(sent, recorded);
        var report = await h.Get<Application.Statistics.IUsageStatistics>().LoadAsync(null, Application.Statistics.UsagePeriod.Daily, Ct);
        Assert.Contains(report.Usage.ByPurpose, p => p.Purpose == Application.Statistics.UsagePurpose.MeaningSearch && p.Counts.Input > 0 && p.Counts.Requests > 0);
    }

    [Fact]
    public async Task A_pass_sends_no_text_of_a_tool_result_and_the_vectors_of_what_is_no_longer_searched_go()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var (page, _) = await h.Get<RunServices>().StoreResultAsync(
            new ToolScope(h.Workspace, conversation, []), "网页",
            new ToolOutput("抓取的网页：蒸汽机的发明。", "", ResourceProvenance.External, []) { Origin = ResourceOrigin.Web }, Ct);
        await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), "草稿里的材料：铁路的修建。", Ct);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var failed = await h.Conversations.AskAsync(conversation, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[^2].Id;
        await AddEmbeddingAsync(h);

        await BuiltAsync(h);

        // Summaries, questions and answers, and attachments are searched (requirements §10.11.3, item 3): not a fetched page,
        // nor the attachment of a draft never sent.
        Assert.Contains(h.Embeddings.Texts, t => t.Contains("火车是怎么发明的？", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Embeddings.Texts, t => t.Contains("抓取的网页", StringComparison.Ordinal) || t.Contains("草稿里的材料", StringComparison.Ordinal));

        // What is no longer searched keeps no vector past the next pass, and none is read before it: a question taken back and
        // its attempt, and a fetched page an earlier version indexed (written here by hand). Keyword search still finds the page.
        Task<long> VectorsOf(string column, string owner) =>
            h.Database.ReadAsync(c => c.Scalar<long>(null, $"SELECT count(*) FROM embedding WHERE {column} = $owner;", ("$owner", owner)), CancellationToken.None);
        var attempt = failed.Answer!.Value.ToString();
        Assert.True(await VectorsOf("message_id", question.ToString()) > 0 && await VectorsOf("message_id", attempt) > 0);
        await h.Conversations.TakeBackAsync(conversation, question, null, Ct);
        await h.Database.WriteAsync(
            (c, t) => c.Execute(t, """
                INSERT INTO embedding (workspace_id, resource_id, part, start_char, end_char, model, vector, created_at)
                SELECT workspace_id, $page, 0, 0, 5, model, vector, created_at FROM embedding LIMIT 1;
                """, ("$page", page.ToString())),
            CancellationToken.None);
        var close = await h.MeaningSearch.PassagesAsync(h.Workspace, "railway", 100, Ct);
        Assert.DoesNotContain(close.Hits, hit => hit.Owner == question.ToString() || hit.Owner == attempt || hit.Owner == page.ToString());
        Assert.Equal("找到 1 段", (await SearchAttachmentsAsync(h, page, "蒸汽机")).Detail);

        await BuiltAsync(h);

        Assert.Equal(0, await VectorsOf("message_id", question.ToString()));
        Assert.Equal(0, await VectorsOf("message_id", attempt));
        Assert.Equal(0, await VectorsOf("resource_id", page.ToString()));
    }

    /// <summary>
    /// A question taken back stops acting (requirements §6.2): its attempt and its attachment, back in the draft, are searched
    /// no more than the question itself, by keyword or by meaning, and none of their text is sent to be indexed.
    /// </summary>
    [Fact]
    public async Task A_question_taken_back_leaves_its_attempt_and_its_attachment_out_of_the_index_and_the_search()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var main = new DraftSlot(h.Workspace, conversation, "main");
        var wrong = (await h.ResourceService.AttachPasteAsync(main, "错的文件：小猫晒太阳。", Ct)).Resource!.Resource.Id;
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句：小猫"]);
        var failed = await h.Conversations.AskAsync(conversation, "按附件回答", [wrong], Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[^2].Id;
        Assert.NotNull(await h.Conversations.TakeBackAsync(conversation, question, main, Ct));
        await AddEmbeddingAsync(h);

        await BuiltAsync(h);

        Assert.Contains(h.Embeddings.Texts, t => t.Contains("火车是怎么发明的？", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Embeddings.Texts, t => t.Contains("小猫", StringComparison.Ordinal));
        var found = await h.Get<PassageSearch>().SearchAsync(h.Workspace, "小猫", Ct);
        Assert.DoesNotContain(found.Passages, p => p.Excerpt.Contains("小猫", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_summary_found_by_meaning_alone_is_returned_and_the_step_details_say_both_ways_were_used()
    {
        await using var h = await ChatHarness.StartAsync();
        var trains = await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);

        var output = await SearchSummariesAsync(h, "railway");

        Assert.Equal(trains.Node.Id.Value.ToString("D"), output.Findings[0].Id);
        Assert.EndsWith(" · 按关键词与语义", output.Detail, StringComparison.Ordinal);
        Assert.Contains("火车的班次", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Searching_summaries_by_keyword_skips_what_nearly_every_text_holds_and_keeps_a_lone_character_word()
    {
        // C4-2: a lone 的, the letter a and the word of are in nearly every summary, so neither search counts them (the tool
        // counted 的, and both counted a and of); a lone 猫, or 股 of A股, names what is searched for, so both keep it.
        await using var h = await ChatHarness.StartAsync();
        var study = await SummaryAsync(h, "学习方法", "间隔重复是一种学习的方法。");
        var cat = await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳的午后。");
        var stocks = await SummaryAsync(h, "A股行情", "今天A股大涨。");
        await SummaryAsync(h, "Data pipelines", "Batch and stream processing of data.");
        var illness = await SummaryAsync(h, "常见疾病", "感冒和发烧。");

        foreach (var (query, expected) in new (string, Core.Summaries.SummaryNodeId[])[]
        {
            ("学习 的 方法", [study.Node.Id]),
            ("的", []),
            ("猫 疾病", [cat.Node.Id, illness.Node.Id]),
            ("A股", [stocks.Node.Id]),
            ("a history of rome", []),
        })
        {
            var byTool = (await SearchSummariesAsync(h, query)).Findings.Select(f => f.Id);
            var byUser = (await h.Get<PassageSearch>().SearchAsync(h.Workspace, query, Ct)).Passages.Where(p => p.Kind == PassageKind.Summary).Select(p => p.Summary!.Value);
            Assert.Equal(expected, byUser);
            Assert.Equal(byUser.Select(s => s.Value.ToString("D")), byTool);
        }
    }

    [Fact]
    public async Task A_passage_found_by_meaning_alone_is_returned_from_the_attachment()
    {
        await using var h = await ChatHarness.StartAsync();
        var resource = await SentAttachmentAsync(h, string.Join("\n\n", Enumerable.Range(0, 400).Select(i => $"第{i}句讲别的事情。")) + "\n\n最后一段：小猫喜欢晒太阳。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);

        var output = await SearchAttachmentsAsync(h, resource, "kitten");

        // The closest part comes first; the model reads its full text by resource and part.
        var parts = (await h.Resources.GetChunksAsync([resource], Ct))[resource];
        Assert.True(parts.Count > 1);
        Assert.Contains("小猫喜欢晒太阳", parts[^1] is var last ? (await h.ResourceService.GetAsync(resource, Ct))!.Text![last.Start..last.End] : string.Empty, StringComparison.Ordinal);
        Assert.Equal(parts.Count, output.Findings[0].Part);
        Assert.EndsWith(" · 按关键词与语义", output.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_the_embedding_service_fails_search_uses_keywords_alone_and_says_so()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var resource = await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);

        h.Embeddings.Unreachable(2);
        var summaries = await SearchSummariesAsync(h, "列车");
        var attachments = await SearchAttachmentsAsync(h, resource, "蒸汽机");

        Assert.Equal("找到 1 个总结 · 语义检索不可用", summaries.Detail);
        Assert.Equal("找到 1 段 · 语义检索不可用", attachments.Detail);
        Assert.Equal(2, await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM ai_request WHERE kind = 'embedding' AND outcome = 'failed';"), CancellationToken.None));
    }

    [Fact]
    public async Task A_slow_embedding_service_does_not_hold_the_keyword_results_back()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);
        var search = h.Create<MeaningSearchService>(new MeaningSearchOptions { QueryTimeout = TimeSpan.FromMilliseconds(100) });

        h.Embeddings.Hold();
        var result = await search.SummariesAsync(h.Workspace, "列车", 8, Ct);

        Assert.Equal(MeaningOutcome.Unavailable, result.Outcome);
        Assert.Empty(result.Hits);
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_search_while_nothing_in_reach_has_a_vector()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);

        var output = await SearchSummariesAsync(h, "列车");

        Assert.Equal("找到 1 个总结", output.Detail);
        Assert.Empty(h.Embeddings.Requests);
    }

    [Fact]
    public async Task A_service_that_asks_to_slow_down_makes_building_wait_then_it_goes_on()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);

        // A wait the service names is kept; otherwise it doubles from the first.
        h.Embeddings.RateLimited();
        Assert.Equal(TimeSpan.FromMilliseconds(20), await h.MeaningIndex.BuildAsync(Ct));
        Assert.Equal((MeaningIndexPhase.Waiting, GenerationErrorKind.QuotaOrRateLimited), (h.MeaningIndex.State.Phase, h.MeaningIndex.State.Error));
        h.Embeddings.RateLimited();
        Assert.Equal(TimeSpan.FromMilliseconds(40), await h.MeaningIndex.BuildAsync(Ct));
        h.Embeddings.RateLimited(TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(3), await h.MeaningIndex.BuildAsync(Ct));

        await BuiltAsync(h);
        Assert.Equal(MeaningIndexPhase.Ready, h.MeaningIndex.State.Phase);
    }

    [Fact]
    public async Task An_unreachable_service_pauses_building_with_the_reason_longer_each_time_and_it_goes_on_later()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);

        h.Embeddings.Unreachable(3);
        Assert.Equal(TimeSpan.FromMilliseconds(50), await h.MeaningIndex.BuildAsync(Ct));
        Assert.Equal(TimeSpan.FromMilliseconds(100), await h.MeaningIndex.BuildAsync(Ct));
        var paused = h.MeaningIndex.State;
        Assert.Equal((MeaningIndexPhase.Paused, GenerationErrorKind.Network, 0), (paused.Phase, paused.Error, paused.Done));
        Assert.Equal(0, await RowsAsync(h));

        // A change of the setting starts again from the shortest wait.
        await h.Models.SetEmbeddingAsync((await h.Models.GetEmbeddingAsync(Ct))!.ModelConfigId, Ct);
        Assert.Equal(TimeSpan.FromMilliseconds(50), await h.MeaningIndex.BuildAsync(Ct));

        await BuiltAsync(h);
        Assert.Equal(MeaningIndexPhase.Ready, h.MeaningIndex.State.Phase);
        Assert.True(await RowsAsync(h) > 0);
    }

    [Fact]
    public async Task A_text_the_service_always_refuses_does_not_stop_the_index_for_the_content_behind_it()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "这一段服务不接受。");
        await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳。");
        await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);
        h.Embeddings.Refuse = Refusing("服务不接受");

        for (var i = 0; i < 4; i++)
        {
            await h.MeaningIndex.BuildAsync(Ct);
        }

        var state = h.MeaningIndex.State;
        var requests = h.Embeddings.Requests.Select(r => r.Texts.Count + " texts, steam text included: " + r.Texts.Any(t => t.Contains("蒸汽机的发明", StringComparison.Ordinal)));
        Assert.True(
            await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE resource_id IS NOT NULL;"), CancellationToken.None) > 0,
            $"No attachment piece indexed. Done {state.Done} of {state.Total}, {state.Phase} {state.Error}; requests: {string.Join("; ", requests)}");
        Assert.True(state.Done > 0);

        // Found by a short text the service takes, then the refused request's texts one at a time; set aside and counted, and
        // not sent again in this run.
        Assert.Equal((MeaningIndexPhase.Ready, state.Total - 1, 1), (state.Phase, state.Done, state.SetAside));
        Assert.Equal(2 + state.Total, h.Embeddings.Requests.Count);
    }

    [Fact]
    public async Task Refused_texts_at_the_front_of_a_start_do_not_stop_the_content_behind_them()
    {
        await using var h = await ChatHarness.StartAsync();
        for (var i = 1; i <= 10; i++)
        {
            await SummaryAsync(h, $"第{i}段", "这一段服务不接受。");
        }

        await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);
        h.Embeddings.Refuse = Refusing("服务不接受");

        // Summaries are read first: at every start the first request's worth of texts is refused one by one, none taken yet.
        var reads = new PendingReads(h.EmbeddingStore);
        using var index = h.Create<MeaningIndex>(reads);
        var wait = await index.BuildAsync(Ct);

        var state = index.State;
        Assert.Equal((MeaningIndexPhase.Ready, state.Total - 10, 10, (TimeSpan?)null), (state.Phase, state.Done, state.SetAside, wait));

        // Set-aside content is left out where it is read: no read brings back more than a round's pieces.
        Assert.Equal(10, reads.Largest);
    }

    [Fact]
    public async Task A_service_that_starts_refusing_everything_partway_pauses_building_and_sets_nothing_aside()
    {
        await using var h = await ChatHarness.StartAsync();
        for (var i = 1; i <= 4; i++)
        {
            await SummaryAsync(h, $"第{i}段", "关于火车的班次。");
        }

        await AddEmbeddingAsync(h);

        // The first request is taken; after it the service refuses every request in a way one text could cause.
        var sent = 0;
        h.Embeddings.Refuse = _ => ++sent > 1
            ? new Mindweave.Application.Ai.ChatClientException(GenerationErrorKind.InvalidResponse, "HTTP 400: bad request", httpStatus: 400)
            : null;
        var wait = await h.MeaningIndex.BuildAsync(Ct);

        // The refused request and one short text, refused as well: the service refuses everything, and building pauses.
        var paused = h.MeaningIndex.State;
        Assert.Equal(
            (MeaningIndexPhase.Paused, GenerationErrorKind.InvalidResponse, 0, 3, true),
            (paused.Phase, paused.Error, paused.SetAside, h.Embeddings.Requests.Count, wait is not null));

        h.Embeddings.Refuse = null;
        await BuiltAsync(h);
        Assert.Equal((MeaningIndexPhase.Ready, paused.Total, 0), (h.MeaningIndex.State.Phase, h.MeaningIndex.State.Done, h.MeaningIndex.State.SetAside));
    }

    [Fact]
    public async Task A_limit_met_while_refused_texts_go_one_at_a_time_keeps_what_was_found()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "这一段服务不接受。");
        await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳。");
        await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);

        // The provider takes five requests in each period of its limit: fewer than the refused request and each of its texts alone.
        var sent = 0;
        var refusing = Refusing("服务不接受");
        h.Embeddings.Refuse = texts => ++sent % 6 == 0
            ? new Mindweave.Application.Ai.ChatClientException(GenerationErrorKind.QuotaOrRateLimited, "Too many requests", httpStatus: 429)
            : refusing(texts);

        for (var i = 0; i < 4; i++)
        {
            await h.MeaningIndex.BuildAsync(Ct);
        }

        var state = h.MeaningIndex.State;
        Assert.Equal((MeaningIndexPhase.Ready, state.Total - 1, 1), (state.Phase, state.Done, state.SetAside));
    }

    [Fact]
    public async Task The_running_builder_goes_on_by_itself_after_a_failure_and_adds_new_content()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);
        var index = h.Create<MeaningIndex>(new MeaningIndexOptions { FirstPause = TimeSpan.FromMilliseconds(50), IdleCheck = TimeSpan.FromHours(1) });
        try
        {
            h.Embeddings.Unreachable();
            index.Start();
            await ChatHarness.UntilAsync(() => index.State.Phase == MeaningIndexPhase.Ready);
            var before = index.State.Done;

            // New content wakes the idle builder (the answer's and the summary task's end), without the periodic look.
            await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳。");
            await ChatHarness.UntilAsync(() => index.State is { Phase: MeaningIndexPhase.Ready } state && state.Done == state.Total && state.Done == before * 2);
            Assert.Contains(h.Embeddings.Texts, t => t.StartsWith("家里的猫", StringComparison.Ordinal));
        }
        finally
        {
            await index.StopAsync();
            index.Dispose();
        }
    }

    [Fact]
    public async Task Building_goes_on_after_a_restart_where_it_stopped()
    {
        using var dir = new TempDataDirectory();
        await using (var h = await ChatHarness.StartAsync(directory: dir))
        {
            await SummaryAsync(h, "列车时刻", "关于火车的班次。");
            await AddEmbeddingAsync(h);
            await BuiltAsync(h);
            await SummaryAsync(h, "家里的猫", "小猫喜欢晒太阳。");
        }

        await using var again = await ChatHarness.StartAsync(configure: false, directory: dir);
        await BuiltAsync(again);

        // The second conversation's summary, question and answer; nothing of the first again.
        Assert.Equal(3, again.Embeddings.Texts.Count());
        Assert.Contains(again.Embeddings.Texts, t => t.StartsWith("家里的猫", StringComparison.Ordinal));
        Assert.DoesNotContain(again.Embeddings.Texts, t => t.Contains("列车时刻", StringComparison.Ordinal) || t.Contains("火车的班次", StringComparison.Ordinal));
        Assert.Equal(MeaningIndexPhase.Ready, again.MeaningIndex.State.Phase);
    }

    [Fact]
    public async Task Choosing_another_model_rebuilds_with_it_and_clearing_the_setting_deletes_every_vector()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h, "bge-m3");
        await BuiltAsync(h);
        var first = await RowsAsync(h);

        await AddEmbeddingAsync(h, "nomic-embed-text");
        await BuiltAsync(h);

        Assert.Equal(first, await RowsAsync(h, $"{Local} nomic-embed-text"));
        Assert.Equal(first, await RowsAsync(h));
        Assert.Contains(h.Embeddings.Requests, r => r.Model.Model == "nomic-embed-text");

        await h.Models.SetEmbeddingAsync(null, Ct);
        await BuiltAsync(h);

        Assert.Equal(0, await RowsAsync(h));
        Assert.Equal(MeaningIndexPhase.Off, h.MeaningIndex.State.Phase);
        Assert.Equal("找到 1 个总结", (await SearchSummariesAsync(h, "列车")).Detail);
    }

    [Fact]
    public async Task Moving_the_chosen_local_model_to_an_address_elsewhere_sends_nothing_there_unstated()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var local = await AddEmbeddingAsync(h);
        await BuiltAsync(h);
        Assert.True(await RowsAsync(h) > 0);

        await h.Models.SaveAsync(
            new ModelSettingsInput("Embed", "https://embed.example/v1", "bge-m3", "sk-embed") { Kind = ModelKind.Embedding },
            ModelTarget.Existing(local), Ct);
        await h.MeaningIndex.BuildAsync(Ct);

        Assert.DoesNotContain(h.Embeddings.Requests, r => r.Model.BaseUrl == "https://embed.example/v1");
        Assert.Null(await h.Models.GetEmbeddingAsync(Ct));

        // Chosen again, it moves on with the user's yes to the statement for the next address.
        await h.Models.SetEmbeddingAsync(local.ModelConfigId, statedFor: "https://embed.example/v1", Ct);
        await h.Models.SaveAsync(
            new ModelSettingsInput("Embed", "https://other.example/v1", "bge-m3", "sk-other") { Kind = ModelKind.Embedding, MeaningSearchStatedFor = "https://other.example/v1" },
            ModelTarget.Existing(local), Ct);
        await BuiltAsync(h);

        Assert.Contains(h.Embeddings.Requests, r => r.Model.BaseUrl == "https://other.example/v1");
    }

    [Fact]
    public async Task A_choice_made_while_a_move_elsewhere_is_saved_sends_nothing_there_unstated()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var local = await AddEmbeddingAsync(h, choose: false);

        // The user chooses the model, still on this computer, while the save that moves it waits on the key store.
        h.Credentials.WhileWriting = () => h.Models.SetEmbeddingAsync(local.ModelConfigId, Ct);
        await h.Models.SaveAsync(
            new ModelSettingsInput("Embed", "https://embed.example/v1", "bge-m3", "sk-embed") { Kind = ModelKind.Embedding },
            ModelTarget.Existing(local), Ct);
        h.Credentials.WhileWriting = null;
        await h.MeaningIndex.BuildAsync(Ct);

        Assert.DoesNotContain(h.Embeddings.Requests, r => r.Model.BaseUrl == "https://embed.example/v1");
        Assert.Null(await h.Models.GetEmbeddingAsync(Ct));

        // Chosen once the save is done, by a list that still shows the model on this computer, or under a statement made for
        // another address: refused.
        var unstated = await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetEmbeddingAsync(local.ModelConfigId, statedFor: null, Ct));
        var statedElsewhere = await Assert.ThrowsAsync<ModelSettingsException>(() => h.Models.SetEmbeddingAsync(local.ModelConfigId, "https://other.example/v1", Ct));
        Assert.Equal(ModelSettingsProblem.MeaningSearchUnstated, unstated.Problem);
        Assert.Equal(ModelSettingsProblem.MeaningSearchUnstated, statedElsewhere.Problem);
        Assert.Null(await h.Models.GetEmbeddingAsync(Ct));
    }

    [Fact]
    public async Task Turning_the_setting_off_during_a_pass_sends_nothing_more()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var embedding = await AddEmbeddingAsync(h, url: "https://embed.example/v1", key: "sk-embed");
        var index = h.Create<MeaningIndex>(new MeaningIndexOptions { BuildAtStart = false, PiecesPerRound = 1 });
        try
        {
            // One piece per round: the summary, the question and the answer take three rounds, three requests.
            var gate = h.Embeddings.Hold();
            var build = index.BuildAsync(Ct);
            await ChatHarness.UntilAsync(() => h.Embeddings.Requests.Count == 1);

            // The user chooses Off while the first request is in flight; that one request may still finish.
            await h.Models.SetEmbeddingAsync(null, Ct);
            gate.TrySetResult();
            await build;

            Assert.Single(h.Embeddings.Requests);
            Assert.Equal(MeaningIndexPhase.Off, index.State.Phase);

            // Chosen again, the user chooses Off while a request's key is read (a keychain prompt answered after it): that
            // request has not been sent, and it is not.
            await h.Models.SetEmbeddingAsync(embedding.ModelConfigId, statedFor: "https://embed.example/v1", Ct);
            h.Credentials.WhileReading = () => h.Models.SetEmbeddingAsync(null, Ct);
            await index.BuildAsync(Ct);
            h.Credentials.WhileReading = null;

            Assert.Single(h.Embeddings.Requests);
            Assert.Equal(MeaningIndexPhase.Off, index.State.Phase);
        }
        finally
        {
            index.Dispose();
        }
    }

    [Fact]
    public async Task Removing_the_connection_turns_search_by_meaning_off_and_its_vectors_go()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var embedding = await AddEmbeddingAsync(h);
        await BuiltAsync(h);

        await h.Models.RemoveConnectionAsync(embedding.ConnectionId, stopRequests: false, Ct);
        await BuiltAsync(h);

        Assert.Null(await h.Models.GetEmbeddingAsync(Ct));
        Assert.Equal(0, await RowsAsync(h));
    }

    [Fact]
    public async Task A_missing_key_pauses_building_and_a_search_says_meaning_was_not_available()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var embedding = await AddEmbeddingAsync(h, url: "https://embed.example/v1", key: "sk-embed");
        await BuiltAsync(h);
        Assert.Equal("sk-embed", h.Embeddings.Requests.First().Key);

        await h.Models.RemoveKeyAsync(embedding.ConnectionId, stopRequests: false, Ct);
        await BuiltAsync(h);
        var output = await SearchSummariesAsync(h, "列车");

        Assert.Equal((MeaningIndexPhase.Paused, GenerationErrorKind.NotConfigured), (h.MeaningIndex.State.Phase, h.MeaningIndex.State.Error));
        Assert.Equal("找到 1 个总结 · 语义检索不可用", output.Detail);
    }

    [Fact]
    public async Task Vectors_that_no_longer_fit_are_deleted_and_indexed_again()
    {
        await using var h = await ChatHarness.StartAsync();
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);
        var rows = await RowsAsync(h);

        // The service behind the same name now gives vectors of another length (the model was replaced there).
        h.Embeddings.Dimensions = 3;
        var output = await SearchSummariesAsync(h, "列车");

        // The summaries' vectors that were compared go (the conversation's are found unfit when a search compares them).
        Assert.Equal("找到 1 个总结 · 按关键词与语义", output.Detail);
        Assert.Equal(0, await SummaryRowsAsync(h));
        await BuiltAsync(h);
        Assert.Equal(rows, await RowsAsync(h));

        // A damaged vector goes the same way.
        await h.Database.WriteAsync((c, t) => c.Execute(t, "UPDATE embedding SET vector = x'0102';"), CancellationToken.None);
        await SearchSummariesAsync(h, "列车");
        Assert.Equal(0, await SummaryRowsAsync(h));
    }

    [Fact]
    public async Task Vectors_go_with_their_content_and_a_summary_keeps_only_its_current_version()
    {
        await using var h = await ChatHarness.StartAsync();
        var node = await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        var resource = await SentAttachmentAsync(h, "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明。");
        await AddEmbeddingAsync(h);
        await BuiltAsync(h);
        var chunkRows = await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE resource_id IS NOT NULL;"), CancellationToken.None);
        Assert.True(chunkRows > 0);

        await h.DeleteAsync((await h.Resources.GetAsync(resource, Ct))!.Resource.ConversationId!.Value);
        Assert.Equal(0, await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE resource_id IS NOT NULL;"), CancellationToken.None));

        // A new version of the summary: the old version's vectors go and the new one is indexed.
        var old = node.Current.Id.ToString();
        var edited = (await h.SummaryService.SaveEditAsync(node.Node.Id, node.Current.Id, "列车时刻", "新的正文：列车的班次。", Ct))!.Value.ToString();
        await BuiltAsync(h);

        Assert.Equal(0, await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE summary_version_id = $old;", ("$old", old)), CancellationToken.None));
        Assert.True(await h.Database.ReadAsync(c => c.Scalar<long>(null, "SELECT count(*) FROM embedding WHERE summary_version_id = $v;", ("$v", edited)), CancellationToken.None) > 0);
    }

    [Fact]
    public async Task Index_work_waits_for_every_other_request()
    {
        await using var h = await ChatHarness.StartAsync(slots: 1);
        await SummaryAsync(h, "列车时刻", "关于火车的班次。");
        await AddEmbeddingAsync(h);
        var held = h.Client.Hold();
        var sent = await h.Conversations.StartAsync(h.Workspace, "再问一个", Ct);
        await held.Started.Task.WaitAsync(Ct);

        var build = h.MeaningIndex.BuildAsync(Ct);
        await ChatHarness.StaysAsync(() => h.Embeddings.Requests.IsEmpty, 200);

        held.Release.TrySetResult();
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Null(await build);
        Assert.NotEmpty(h.Embeddings.Requests);
    }

    /// <summary>The store, noting the most content one read of pending content brought back.</summary>
    private sealed class PendingReads(IEmbeddingStore store) : IEmbeddingStore
    {
        public int Largest { get; private set; }

        public async Task<IReadOnlyList<PendingContent>> PendingAsync(string model, int limit, IReadOnlyCollection<PendingKey> skip, CancellationToken cancellationToken)
        {
            var pending = await store.PendingAsync(model, limit, skip, cancellationToken);
            Largest = Math.Max(Largest, pending.Count);
            return pending;
        }

        public Task<IReadOnlyList<PendingKey>> StillPendingAsync(string model, IReadOnlyCollection<PendingKey> keys, CancellationToken cancellationToken) =>
            store.StillPendingAsync(model, keys, cancellationToken);

        public Task<int> DeleteOthersAsync(string? model, CancellationToken cancellationToken) => store.DeleteOthersAsync(model, cancellationToken);

        public Task SaveAsync(string model, WorkspaceId workspace, IReadOnlyList<EmbeddedPiece> pieces, DateTimeOffset at, CancellationToken cancellationToken) =>
            store.SaveAsync(model, workspace, pieces, at, cancellationToken);

        public Task DeleteAsync(IReadOnlyCollection<(EmbeddedKind Kind, string Owner)> owners, CancellationToken cancellationToken) => store.DeleteAsync(owners, cancellationToken);

        public Task<EmbeddingProgress> ProgressAsync(string model, CancellationToken cancellationToken) => store.ProgressAsync(model, cancellationToken);

        public Task<long> IndexedCharactersAsync(CancellationToken cancellationToken) => store.IndexedCharactersAsync(cancellationToken);

        public Task<IReadOnlyList<StoredEmbedding>> SummaryVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken) =>
            store.SummaryVectorsAsync(workspace, model, cancellationToken);

        public Task<IReadOnlyList<StoredEmbedding>> WorkspaceVectorsAsync(WorkspaceId workspace, string model, CancellationToken cancellationToken) =>
            store.WorkspaceVectorsAsync(workspace, model, cancellationToken);

        public Task<IReadOnlyList<StoredEmbedding>> ChunkVectorsAsync(IReadOnlyCollection<ResourceId> resources, string model, CancellationToken cancellationToken) =>
            store.ChunkVectorsAsync(resources, model, cancellationToken);
    }
}
