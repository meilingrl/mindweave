using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items cache-0.6.47-1 and cache-0.6.47-2 (real-plan.md step 9): cache points moving along a long run, and the 5-minute
/// lifetime, against the real service over Messages. A run with the lifetime at 5 minutes and three tool calls, each returning
/// about 1,800 tokens (under the 2,000-token cut, so each is sent whole; 75 entries were over it, defect F13), so the start passes the minimum a model caches; each request's tokens read from and written to the
/// cache are reported. After 6 minutes one more question: nothing of the run should be read any more, and the start is
/// written again. About six requests:
/// <c>MINDWEAVE_REAL_API_PROTOCOL=messages scripts/real-api.sh test claude-official RealCacheRunProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealCacheRunProbe
{
    [Fact]
    public async Task Cache_points_move_along_a_run_and_expire_after_five_minutes()
    {
        RealProbe.Gate("messages");
        var tool = new RealProbe.LedgerTool();

        // 1,024 output tokens was too few for the closing answer: with adaptive thinking it was cut twice (2026-12-12, F13 fix).
        await using var h = await RealProbe.StartAsync(tools: [tool], maxOutputTokens: 4_096, cacheLifetime: CacheLifetime.FiveMinutes, capabilities: RealProbe.Capabilities(caching: true));
        try
        {
            var (conversation, answer) = await RealProbe.AskAsync(h, null, "请依次用 read_ledger 工具读取第 1、2、3 册账本（每次读一册，读完一册再读下一册），然后用一句话告诉我三册里出现次数最多的站名。", mustComplete: false);
            RealProbe.Report($"run: {answer.State} {answer.ErrorKind} {RealProbe.Short(answer.ErrorDetail ?? string.Empty, 120)}; tool calls {tool.Calls}; requests: {await RequestsAsync(h, answer.Id)}");
            Assert.Equal(MessageState.Complete, answer.State);

            await Task.Delay(TimeSpan.FromMinutes(6), RealProbe.Ct);
            var (_, later) = await RealProbe.AskAsync(h, conversation, "第 2 册的第一条记录是哪一年？只回答年份。", mustComplete: false);
            RealProbe.Report($"after 6 minutes: {later.State} {later.ErrorKind}; requests: {await RequestsAsync(h, later.Id)}");
        }
        finally
        {
            await RealProbe.UsageAsync(h, "cache run");
        }
    }

    private static async Task<string> RequestsAsync(ChatHarness h, MessageId answer)
    {
        await h.RecordedAsync(answer);
        var task = await h.Database.ReadAsync(
            c => GenerationTaskId.Parse(Sqlite.SqliteCommands.Scalar<string>(c, null, "SELECT id FROM generation_task WHERE target_message_id = $id;", ("$id", answer.ToString()))!),
            CancellationToken.None);
        var records = await h.Requests.ForTaskAsync(task, RealProbe.Ct);
        return string.Join("; ", records.Select((r, i) => $"#{i + 1} {r.Outcome} prompt {r.PromptTokens}, read {r.CacheReadTokens}, written {r.CacheWriteTokens}, output {r.CompletionTokens}"));
    }
}
