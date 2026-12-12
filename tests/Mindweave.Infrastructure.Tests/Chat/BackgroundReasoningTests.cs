using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Ai;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Local finding 1 (local servers review, 2026-12-10): a local reasoning model spent a title request's whole output limit on
/// reasoning and came back cut off with no text, so the conversation stayed without a title. A request of the app's own that
/// ends so is sent once more with a larger limit, within what the window leaves, only to a server on this computer (V05,
/// the owner's answer of 2026-12-11): a service elsewhere is not sent a paid request the user did not see. The title goes
/// through the real Chat Completions adapter, against a stand-in server.
/// </summary>
public class BackgroundReasoningTests
{
    private const int Window = 16_384;

    /// <summary>A server on this computer, where a request sent again for room costs nothing.</summary>
    private const string Local = "http://127.0.0.1:8080/v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_title_cut_off_while_reasoning_is_asked_again_with_more_room()
    {
        var server = new StandInServer();
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("local", Local, "qwen3.5-4b", "sk-test", Window));

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车是怎么发明的？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await ChatHarness.UntilAsync(() => h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state FROM generation_task WHERE kind = 'title' AND state NOT IN ('queued', 'running');"),
            CancellationToken.None).Result is not null);

        var conversation = (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Conversation;
        Assert.Equal((TitleSource.Auto, "火车的发明"), (conversation.TitleSource, conversation.Title));
        var limits = server.Titles.Select(t => (int)t["max_tokens"]!).ToArray();
        Assert.Equal(2, limits.Length);
        Assert.True(limits[1] > limits[0], $"limits {limits[0]} then {limits[1]}");
        Assert.True(limits[1] < Window, $"second limit {limits[1]} in a window of {Window}");
    }

    /// <summary>
    /// A service elsewhere may bill each request, so a title cut off while reasoning is not asked again: the conversation
    /// stays without a title, as before V05.
    /// </summary>
    [Fact]
    public async Task A_title_cut_off_while_reasoning_at_a_service_elsewhere_is_not_asked_again()
    {
        var server = new StandInServer();
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("remote", "https://fake.example/v1", "qwen3.5-4b", "sk-test", Window));

        var sent = await h.Conversations.StartAsync(h.Workspace, "火车是怎么发明的？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await ChatHarness.UntilAsync(() => h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state FROM generation_task WHERE kind = 'title' AND state NOT IN ('queued', 'running');"),
            CancellationToken.None).Result is not null);

        Assert.Single(server.Titles);
        Assert.Equal(TitleSource.None, (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Conversation.TitleSource);
    }

    /// <summary>
    /// A context summary already asks for all the room the window leaves, up to 16,384, and is asked once more after a
    /// cut-off. Only a window that leaves more than that beside its input has room to give the second request: here 32,000,
    /// with chunks of about 5,000. The model reasons just past the usual allowance.
    /// </summary>
    [Fact]
    public async Task A_context_summary_spent_on_reasoning_is_asked_again_with_the_room_the_window_leaves()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("fake", Local, "fake-model", "sk-test", 32_000));
        h.Client.Reply(new string('史', 5_000));
        var sent = await h.Conversations.StartAsync(h.Workspace, "问题 0", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        for (var i = 1; i < 5; i++)
        {
            h.Client.Reply(new string('史', 5_000));
            await h.AskAsync(sent.Conversation, $"问题 {i}");
        }

        Assert.Equal(0, h.Client.Requests.Count(FakeChatClient.IsSummary));
        h.Client.ContextSummaries.ReasoningTokens = ContextCompressor.SummaryOutputTokens + 1;

        var answer = await h.AskAsync(sent.Conversation, "最后的问题");

        Assert.Equal(MessageState.Complete, answer.State);
        Assert.NotEmpty(await h.Summaries.ListAsync([sent.Conversation], Ct));
    }

    /// <summary>
    /// An attachment digest asks, like a context summary, for all the room up to 16,384 and once more after a cut-off; each
    /// segment is cut to leave that much, so the second request gains only what the window leaves beyond it.
    /// </summary>
    [Fact]
    public async Task An_attachment_digest_spent_on_reasoning_is_asked_again_with_the_room_the_window_leaves()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("fake", Local, "fake-model", "sk-test", 32_000));
        var text = string.Concat(Enumerable.Range(0, 200).Select(i => $"第{i}节。" + new string('村', 195) + "\n\n"));
        var paste = (await h.ResourceService.AttachPasteAsync(Application.Storage.DraftSlot.NewExploration(h.Workspace), text, Ct)).Resource!;
        h.Client.ResourceSummaries.ReasoningTokens = ContextCompressor.SummaryOutputTokens + 1;

        var sent = await h.Conversations.StartAsync(h.Workspace, "第41节说了什么？", [paste.Resource.Id], null, Ct);

        Assert.Equal(MessageState.Complete, (await h.WaitForAnswerAsync(sent.Answer!.Value)).State);
        Assert.Contains(h.Client.Requests, r => FakeChatClient.IsResourceSummary(r) && r.Model.MaxOutputTokens > ContextCompressor.SummaryOutputTokens);
    }

    /// <summary>
    /// A second request with barely more room than the first is cut off the same way: in Ollama's 4,096 window a title with
    /// a long question had 1,068 against its 1,024 (review of V05, 2026-12-11). Here the window leaves about 1,500. Such a
    /// request is sent only when the window leaves at least twice what the first had.
    /// </summary>
    [Fact]
    public async Task A_title_is_not_asked_again_when_the_window_leaves_little_more_room()
    {
        var server = new StandInServer(answer: new string('车', 500));
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("local", Local, "qwen3:4b", "sk-test", 4_096));

        var sent = await h.Conversations.StartAsync(h.Workspace, new string('火', 1_000), Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await ChatHarness.UntilAsync(() => h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state FROM generation_task WHERE kind = 'title' AND state NOT IN ('queued', 'running');"),
            CancellationToken.None).Result is not null);

        Assert.Equal(1_024, (int)Assert.Single(server.Titles)["max_tokens"]!);
    }

    /// <summary>
    /// A local server that runs one request at a time queues the user's next question behind a title's second request,
    /// which may reason for minutes (V05 B, the owner's answer of 2026-12-11: the question comes first). The question
    /// cancels that request: the title ends as its first request ended, and the second is recorded as stopped.
    /// </summary>
    [Fact]
    public async Task A_question_cancels_a_title_asked_again_for_room()
    {
        var server = new StandInServer(holdRetry: TimeSpan.FromSeconds(10));
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("local", Local, "qwen3.5-4b", "sk-test", Window));
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车是怎么发明的？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await ChatHarness.UntilAsync(() => server.Titles.Count == 2);

        await h.AskAsync(sent.Conversation, "第一台蒸汽机车叫什么？");

        Assert.True(server.RetryCancelled.Task.IsCompleted, "the title's second request was still held when the answer ended");
        await ChatHarness.UntilAsync(() => h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state FROM generation_task WHERE kind = 'title' AND state NOT IN ('queued', 'running');"),
            CancellationToken.None).Result is not null);
        Assert.Equal(TitleSource.None, (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Conversation.TitleSource);
        var detail = await h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state || ': ' || error_detail FROM generation_task WHERE kind = 'title';"),
            CancellationToken.None);
        Assert.Contains(detail, new[]
        {
            "failed: 模型把输出上限全部用于思考，没有写出内容，未保存。",
            "failed: The model spent its whole output limit on reasoning and wrote nothing; nothing was saved.",
        });
        var outcomes = await h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT group_concat(outcome, ',') FROM (SELECT r.outcome FROM ai_request r JOIN generation_task t ON t.id = r.task_id WHERE t.kind = 'title' ORDER BY r.started_at);"),
            CancellationToken.None);
        Assert.Equal("failed,stopped", outcomes);
    }

    /// <summary>
    /// The other half of V05 B (iii): a title whose first request comes back cut off while the user's next answer runs is
    /// not asked again. Only one title request is sent, and the title ends as that request ended.
    /// </summary>
    [Fact]
    public async Task A_title_cut_off_while_an_answer_runs_is_not_asked_again()
    {
        var releaseTitle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseAnswer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new StandInServer(firstTitleHeldUntil: releaseTitle.Task, laterAnswersHeldUntil: releaseAnswer.Task);
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("local", Local, "qwen3.5-4b", "sk-test", Window));
        var sent = await h.Conversations.StartAsync(h.Workspace, "火车是怎么发明的？", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await ChatHarness.UntilAsync(() => !server.Titles.IsEmpty);

        var second = await h.Conversations.AskAsync(sent.Conversation, "第一台蒸汽机车叫什么？", Ct);
        await server.LaterAnswerSent.Task.WithinAsync(TestWaits.Seconds(5), Ct);
        releaseTitle.SetResult();
        await ChatHarness.UntilAsync(() => h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT state FROM generation_task WHERE kind = 'title' AND state NOT IN ('queued', 'running');"),
            CancellationToken.None).Result is not null);
        releaseAnswer.SetResult();
        await h.WaitForAnswerAsync(second.Answer!.Value);

        Assert.Single(server.Titles);
        Assert.Equal(TitleSource.None, (await h.Conversations.LoadAsync(sent.Conversation, Ct))!.Conversation.TitleSource);
        var outcomes = await h.Database.ReadAsync(
            c => c.Scalar<string?>(null, "SELECT group_concat(r.outcome, ',') FROM ai_request r JOIN generation_task t ON t.id = r.task_id WHERE t.kind = 'title';"),
            CancellationToken.None);
        Assert.Equal("failed", outcomes);
    }

    /// <summary>
    /// A Chat Completions server whose model reasons: the first title request spends its whole limit on reasoning
    /// (<c>reasoning_content</c>, then <c>finish_reason: length</c>), once <paramref name="firstTitleHeldUntil"/> completes when
    /// one is given; every later one writes the title, after <paramref name="holdRetry"/> when one is given, unless it is
    /// cancelled first. Answers are written; every one after the first once <paramref name="laterAnswersHeldUntil"/> completes
    /// when one is given.
    /// </summary>
    private sealed class StandInServer(
        string answer = "斯蒂芬森造出了实用的蒸汽机车。", TimeSpan? holdRetry = null, Task? firstTitleHeldUntil = null, Task? laterAnswersHeldUntil = null)
        : HttpMessageHandler
    {
        private int _answers;

        /// <summary>The bodies of the title requests, in order.</summary>
        public ConcurrentQueue<JsonNode> Titles { get; } = new();

        /// <summary>Completed once a held title request is cancelled.</summary>
        public TaskCompletionSource RetryCancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completed once an answer after the first is sent, and held.</summary>
        public TaskCompletionSource LaterAnswerSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[]}") };
            }

            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            var system = body["messages"]?[0]?["content"]?.GetValue<string>() ?? string.Empty;
            string stream;
            if (system.Contains("起一个简短标题", StringComparison.Ordinal) || system.Contains("Give the conversation below a short title", StringComparison.Ordinal))
            {
                Titles.Enqueue(body);
                var first = Titles.Count == 1;
                if (first && firstTitleHeldUntil is { } held)
                {
                    await held.WaitAsync(cancellationToken);
                }

                if (!first && holdRetry is { } hold)
                {
                    using (cancellationToken.Register(() => RetryCancelled.TrySetResult()))
                    {
                        await Task.Delay(hold, cancellationToken);
                    }
                }

                stream = first
                    ? Delta("reasoning_content", "用户问火车的发明。") + Delta("reasoning_content", "标题要短，想想……") + Finish("length")
                    : Delta("content", "火车的发明") + Finish("stop");
            }
            else
            {
                if (Interlocked.Increment(ref _answers) > 1 && laterAnswersHeldUntil is { } held)
                {
                    LaterAnswerSent.TrySetResult();
                    await held.WaitAsync(cancellationToken);
                }

                stream = Delta("content", answer) + Finish("stop");
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(stream, Encoding.UTF8, "text/event-stream") };
        }

        private static string Delta(string field, string text) =>
            "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { [field] = text } }) }.ToJsonString() + "\n\n";

        private static string Finish(string reason) =>
            "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject(), ["finish_reason"] = reason }) }.ToJsonString()
            + "\n\ndata: [DONE]\n\n";
    }
}
