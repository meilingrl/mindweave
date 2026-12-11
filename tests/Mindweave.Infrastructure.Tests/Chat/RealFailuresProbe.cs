using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items failures-0.6.36-3 and model-3 (real-plan.md step 3): a real service's error responses as the app shows them, and
/// the answer output limit. A wrong key and an unknown model are refused, not billed, on every profile. The two limit cases
/// are billed and run only with <c>MINDWEAVE_REAL_PROBE_BILLED=1</c>: 256 tokens on a question that needs a long answer
/// (does it stop with the output-limit mark, or fail when reasoning takes it all), and 1,000,000 (refused, then sent again
/// within the limit the service states). <c>scripts/real-api.sh test &lt;profile&gt; RealFailuresProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealFailuresProbe
{
    [Fact]
    public async Task A_wrong_key_is_refused_and_said_so()
    {
        await using var h = await RealProbe.StartAsync(key: "wrong-mindweave-probe-key-0000000000000000");
        var (_, answer) = await RealProbe.AskAsync(h, null, "你好", mustComplete: false);
        RealProbe.Report($"wrong key: {await DescribeAsync(h, answer)}");
        await RealProbe.UsageAsync(h, "failures, wrong key");
        Assert.Equal(MessageState.Failed, answer.State);
    }

    [Fact]
    public async Task An_unknown_model_is_refused_and_said_so()
    {
        await using var h = await RealProbe.StartAsync(model: "mindweave-no-such-model");
        var (_, answer) = await RealProbe.AskAsync(h, null, "你好", mustComplete: false);
        RealProbe.Report($"unknown model: {await DescribeAsync(h, answer)}");
        await RealProbe.UsageAsync(h, "failures, unknown model");
        Assert.Equal(MessageState.Failed, answer.State);
    }

    [Fact]
    public async Task A_limit_of_256_on_a_long_answer()
    {
        Assert.SkipUnless(RealProbe.Billed, "Billed: set MINDWEAVE_REAL_PROBE_BILLED=1.");
        await using var h = await RealProbe.StartAsync(maxOutputTokens: 256);
        try
        {
            var (_, answer) = await RealProbe.AskAsync(h, null, "请详细讲述铁路的发展史，至少 1500 字。", mustComplete: false);
            RealProbe.Report($"limit 256: {await DescribeAsync(h, answer)}; ends '{Tail(answer.Text)}'");
        }
        finally
        {
            await RealProbe.UsageAsync(h, "failures, limit 256");
        }
    }

    [Fact]
    public async Task A_limit_of_a_million_is_refused_then_sent_within_the_stated_limit()
    {
        Assert.SkipUnless(RealProbe.Billed, "Billed: set MINDWEAVE_REAL_PROBE_BILLED=1.");
        await using var h = await RealProbe.StartAsync(maxOutputTokens: 1_000_000, contextWindow: 2_000_000);
        try
        {
            var (_, answer) = await RealProbe.AskAsync(h, null, "用一句话回答：蒸汽机车是谁发明的？", mustComplete: false);
            RealProbe.Report($"limit 1,000,000: {await DescribeAsync(h, answer)}");
            Assert.Equal(MessageState.Complete, answer.State);
        }
        finally
        {
            await RealProbe.UsageAsync(h, "failures, limit 1,000,000");
        }
    }

    private static string Tail(string text) => RealProbe.Short(text.Length <= 60 ? text : "…" + text[^60..], 80);

    /// <summary>The answer as stored, and each request of its task: outcome, HTTP status, error, tokens.</summary>
    private static async Task<string> DescribeAsync(ChatHarness h, Message answer)
    {
        await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0, 120_000);
        await h.RecordedAsync(answer.Id);
        var requests = await h.Database.ReadAsync(
            c =>
            {
                using var command = Sqlite.SqliteCommands.Command(c, null, """
                    SELECT r.outcome, r.http_status, r.error_kind, r.error_detail, r.prompt_tokens, r.completion_tokens, r.output_chars
                    FROM ai_request r JOIN generation_task t ON t.id = r.task_id WHERE t.target_message_id = $id ORDER BY r.started_at, r.rowid;
                    """, ("$id", answer.Id.ToString()));
                using var reader = command.ExecuteReader();
                var list = new List<string>();
                while (reader.Read())
                {
                    list.Add($"[{reader.GetString(0)} http {(reader.IsDBNull(1) ? "-" : reader.GetInt32(1))} {(reader.IsDBNull(2) ? string.Empty : reader.GetString(2))} "
                        + $"'{(reader.IsDBNull(3) ? string.Empty : RealProbe.Short(reader.GetString(3), 200))}' tokens {(reader.IsDBNull(4) ? "-" : reader.GetInt32(4))}/{(reader.IsDBNull(5) ? "-" : reader.GetInt32(5))}, {reader.GetInt32(6)} chars]");
                }

                return list;
            },
            CancellationToken.None);
        return $"answer {answer.State} {answer.ErrorKind} '{RealProbe.Short(answer.ErrorDetail ?? string.Empty, 200)}', {answer.Text.Length} chars; requests {string.Join(" ", requests)}";
    }
}
