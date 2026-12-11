using Mindweave.Core.Conversations;
using Mindweave.Core.Runs;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Defect F13 (docs/reviews/f13-20261212) against the real service over Messages, prompt caching off: the probe's ledger
/// question, at most two requests. The first volume is longer than a result sent whole, so it is cut and 检索附件 joins the
/// tools and the instructions in the second request; the thinking of the first reply was written before that. The service
/// refuses such a block (HTTP 400, "bound to a different conversation"), so the adapter leaves it out. Inconclusive (skipped)
/// when the model wrote no thinking before its call. Two requests, about 0.02 USD on claude-opus-5-5:
/// <c>scripts/real-api.sh test claude-official RealThinkingBindingProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealThinkingBindingProbe
{
    [Fact]
    public async Task Thinking_from_before_检索附件_joined_does_not_fail_the_run()
    {
        RealProbe.Gate("messages");
        var recorder = new RealProbe.Recorder(RealProbe.Client());
        var tool = new RealCacheRunProbe.LedgerTool(entries: 75);
        await using var h = await RealProbe.StartAsync(client: recorder, tools: [tool], maxOutputTokens: 1_024, runLimits: RunLimits.Default with { ModelRequests = 2 }, capabilities: RealProbe.Capabilities(caching: false));
        try
        {
            var (_, answer) = await RealProbe.AskAsync(h, null, "请依次用 read_ledger 工具读取第 1、2、3 册账本（每次读一册，读完一册再读下一册），然后用一句话告诉我三册里出现次数最多的站名。", mustComplete: false);
            var requests = recorder.Requests.Where(Testing.FakeChatClient.IsAnswer).ToList();
            var carried = requests.Count > 1 && requests[1].Turns.Any(t => t.ReasoningState is not null);
            var joined = requests.Count > 1 && (requests[1].Tools ?? requests[1].WithheldTools ?? []).Any(t => t.Name == Application.Tools.SearchAttachmentsTool.ToolName);
            RealProbe.Report($"F13: {answer.State} {answer.ErrorKind} {RealProbe.Short(answer.ErrorDetail ?? string.Empty, 200)}; tool calls {tool.Calls}; requests {requests.Count}; 检索附件 joined {joined}; thinking carried into request 2 {carried}");
            Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
            Assert.True(joined, "The first result was sent whole, so nothing changed before the thinking.");
            Assert.SkipUnless(carried, "Inconclusive: the model wrote no thinking before its call.");
        }
        finally
        {
            await RealProbe.UsageAsync(h, "thinking binding");
        }
    }
}
