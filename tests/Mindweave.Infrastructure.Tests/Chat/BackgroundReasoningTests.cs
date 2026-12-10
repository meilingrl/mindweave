using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mindweave.Application.Models;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Ai;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Local finding 1 (local servers review, 2026-12-10): a local reasoning model spent a title request's whole output limit on
/// reasoning and came back cut off with no text, so the conversation stayed without a title. A request of the app's own that
/// ends so is sent once more with a larger limit, within what the window leaves. Here through the real Chat Completions
/// adapter, against a stand-in server.
/// </summary>
public class BackgroundReasoningTests
{
    private const int Window = 16_384;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_title_cut_off_while_reasoning_is_asked_again_with_more_room()
    {
        var server = new StandInServer();
        using var http = new HttpClient(server);
        await using var h = await ChatHarness.StartAsync(
            client: new ChatCompletionsClient(http, new ChatClientOptions()),
            model: new ModelSettingsInput("local", "https://fake.example/v1", "qwen3.5-4b", "sk-test", Window));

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
    /// A Chat Completions server whose model reasons: the first title request spends its whole limit on reasoning
    /// (<c>reasoning_content</c>, then <c>finish_reason: length</c>); every later one writes the title. Answers are written.
    /// </summary>
    private sealed class StandInServer : HttpMessageHandler
    {
        /// <summary>The bodies of the title requests, in order.</summary>
        public ConcurrentQueue<JsonNode> Titles { get; } = new();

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
                stream = Titles.Count == 1
                    ? Delta("reasoning_content", "用户问火车的发明。") + Delta("reasoning_content", "标题要短，想想……") + Finish("length")
                    : Delta("content", "火车的发明") + Finish("stop");
            }
            else
            {
                stream = Delta("content", "斯蒂芬森造出了实用的蒸汽机车。") + Finish("stop");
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
