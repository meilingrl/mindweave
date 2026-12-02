using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P4-4. Decision L6 (docs/design/agent-loop.md): a middle round cut off at its
/// output limit while calling a tool goes to the last request. Here the round arrives through the real Chat Completions
/// adapter, as it does in the app, not through the fake client.
/// </summary>
public class CutOffCallThroughAdapterTests
{
    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private const string Material = "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明：瓦特改良了蒸汽机。\n\n第三段讲信号灯。";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Query(string q) => JsonSerializer.Serialize(new { query = q });

    [Theory]
    [InlineData("")] // The round wrote nothing before the call: the empty-text half of the L6 condition.
    [InlineData("我来查一下。")] // The round wrote a line and then started the call: the half the finding is about.
    public async Task A_middle_round_cut_off_while_calling_a_tool_goes_to_the_last_request(string said)
    {
        var service = new ScriptedService(
            // Round 1: a whole call.
            Call(SearchAttachmentsTool.ToolName, Query("蒸汽机")) + Finish("tool_calls"),
            // Round 2: (a line,) the start of a call, and the service stops at the output limit before the arguments are whole.
            (said.Length == 0 ? string.Empty : Text(said)) + Call(SearchAttachmentsTool.ToolName, "{\"query\":\"信") + Finish("length"),
            // Round 3: the last request answers.
            Text("瓦特改良了蒸汽机。") + Finish("stop"));
        using var http = new HttpClient(service);
        await using var h = await ChatHarness.StartAsync(client: new ChatCompletionsClient(http, new ChatClientOptions()), model: ToolModel);

        var resource = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), Material, Ct)).Resource!.Resource.Id;
        var sent = await h.Conversations.StartAsync(h.Workspace, "蒸汽机是谁改良的？", [resource], null, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value);

        // L6: the run does not end at the cut-off round; the last request answers from what the run has.
        // What the round wrote stays in the answer; the last request's answer follows it after a blank line.
        Assert.Equal((MessageState.Complete, (GenerationErrorKind?)null, said.Length == 0 ? "瓦特改良了蒸汽机。" : said + "\n\n瓦特改良了蒸汽机。"), (answer.State, answer.ErrorKind, answer.Text));
        Assert.Equal(3, service.Answers.Count);
        var run = (await h.Runs.RunsAsync(sent.Conversation, Ct))[answer.Id];
        Assert.Equal([RunStepKind.Model, RunStepKind.Tool, RunStepKind.Model, RunStepKind.Model], run.Steps.Select(s => s.Kind));
        Assert.Null(service.Answers.Last()["tools"]);
    }

    private static string Text(string text) => Chunk(new JsonObject { ["content"] = text });

    private static string Call(string tool, string arguments) => Chunk(new JsonObject
    {
        ["tool_calls"] = new JsonArray(new JsonObject
        {
            ["index"] = 0,
            ["id"] = "call_1",
            ["function"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        }),
    });

    private static string Finish(string reason) =>
        "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject(), ["finish_reason"] = reason }) }.ToJsonString()
        + "\n\ndata: [DONE]\n\n";

    private static string Chunk(JsonObject delta) =>
        "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = delta }) }.ToJsonString() + "\n\n";

    /// <summary>
    /// A Chat Completions service at the HTTP level: each answer request gets the next scripted stream; a title request
    /// gets a title.
    /// </summary>
    private sealed class ScriptedService(params string[] streams) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> _streams = new(streams);

        /// <summary>The bodies of the answer requests, in order.</summary>
        public ConcurrentQueue<JsonNode> Answers { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[]}") };
            }

            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            var system = body["messages"]?[0]?["content"] is JsonValue value && value.TryGetValue<string>(out var content) ? content : string.Empty;
            string stream;
            if (system.Contains("起一个简短标题", StringComparison.Ordinal) || system.Contains("Give the conversation below a short title", StringComparison.Ordinal))
            {
                stream = Text("火车历史") + Finish("stop");
            }
            else
            {
                Answers.Enqueue(body);
                stream = _streams.TryDequeue(out var next) ? next : Text("（脚本用完了）") + Finish("stop");
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(stream, Encoding.UTF8, "text/event-stream") };
        }
    }
}
