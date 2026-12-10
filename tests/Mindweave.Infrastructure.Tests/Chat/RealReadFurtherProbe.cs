using System.Text;
using System.Text.Json;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Item 0.6.10-1 (real-plan.md step 7): a tool returns a long text (not a page) whose answer lies past the start the model
/// is sent. Does the model call 检索附件 (search_attachments) to read on, and answer from what it read? Two runs, since the
/// choice varies. About ten requests: <c>scripts/real-api.sh test default RealReadFurtherProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealReadFurtherProbe
{
    /// <summary>The planted reading, in entry 87 of 120: far past the 2,000 tokens the model is sent.</summary>
    private const string Planted = "4.73 兆欧";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task The_model_reads_past_the_start_of_a_long_result(int run)
    {
        var tool = new ReportTool();
        await using var h = await RealProbe.StartAsync(tools: [tool]);
        try
        {
            var (_, answer) = await RealProbe.AskAsync(h, null, "请用 fetch_inspection_report 工具取出昨晚的设备巡检报告，告诉我第 87 号设备的绝缘电阻读数是多少。", mustComplete: false);
            var calls = answer.Blocks.OfType<ToolCallBlock>().Select(c => $"{c.Tool}({RealProbe.Short(c.Arguments, 60)})").ToList();
            RealProbe.Report($"run {run}: {answer.State} {answer.ErrorKind}; calls {calls.Count}: {string.Join(", ", calls)}; planted reading in the answer {answer.Text.Contains(Planted, StringComparison.Ordinal)}; answer '{RealProbe.Short(answer.Text, 140)}'");
            Assert.Equal(MessageState.Complete, answer.State);
            Assert.Contains(answer.Blocks.OfType<ToolCallBlock>(), c => c.Tool == SearchAttachmentsTool.ToolName);
            Assert.Contains(Planted, answer.Text, StringComparison.Ordinal);
        }
        finally
        {
            await RealProbe.UsageAsync(h, $"read further, run {run}");
        }
    }

    private sealed class ReportTool : ITool
    {
        public string Name => "fetch_inspection_report";

        public string DisplayName => "fetch_inspection_report";

        public string Description => "Fetches last night's equipment inspection report as plain text (all entries, in order).";

        public string ParametersSchema => """{"type":"object","properties":{}}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => "巡检报告";

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            var text = new StringBuilder("设备巡检报告（昨晚 22:00–06:00），共 120 台设备，按编号排列。\n\n");
            for (var i = 1; i <= 120; i++)
            {
                var reading = i == 87 ? Planted : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(100 + (i * 37 % 400)) / 10.0:0.0} 兆欧");
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"第 {i} 号设备：位于 {(char)('A' + (i % 6))} 区 {i % 13 + 1} 号机柜，外观无异常，运行温度 {30 + i % 17} 摄氏度，振动值 {i % 9 + 1}.{i % 7} 毫米每秒，绝缘电阻 {reading}，接地良好，巡检员 {(i % 2 == 0 ? "王" : "李")}师傅签字确认，备注：按计划继续观察。\n");
            }

            return Task.FromResult(new ToolOutput(text.ToString(), "120 台设备", ResourceProvenance.Workspace, []));
        }
    }
}
