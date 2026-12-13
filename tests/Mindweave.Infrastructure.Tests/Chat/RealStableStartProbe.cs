using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Item replyq-0.6.37-1, the stable start (real-plan.md step 11): three questions in one conversation on another provider,
/// and the input each answer request read from the provider's cache. A stable start (the instructions and the earlier turns
/// unchanged at the front) lets the second and third requests read it. About four requests:
/// <c>scripts/real-api.sh test dashscope RealStableStartProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealStableStartProbe
{
    [Fact]
    public async Task Later_questions_read_the_stable_start_from_the_cache()
    {
        await using var h = await RealProbe.StartAsync(maxOutputTokens: 1_024);
        try
        {
            var lines = new List<string>();
            ConversationId? conversation = null;
            foreach (var question in new[] { "用两三句话说说潮汐锁定是什么。", "月球为什么总是同一面朝向地球？用两三句话回答。", "水星也被潮汐锁定了吗？用两三句话回答。" })
            {
                var (id, answer) = await RealProbe.AskAsync(h, conversation, question);
                conversation = id;
                await h.RecordedAsync(answer.Id);
                var record = await h.Database.ReadAsync(
                    c =>
                    {
                        using var command = Sqlite.SqliteCommands.Command(c, null, """
                            SELECT r.prompt_tokens, r.cache_read_tokens, r.completion_tokens FROM ai_request r JOIN generation_task t ON t.id = r.task_id
                            WHERE t.target_message_id = $id ORDER BY r.started_at DESC, r.rowid DESC LIMIT 1;
                            """, ("$id", answer.Id.ToString()));
                        using var reader = command.ExecuteReader();
                        reader.Read();
                        return $"prompt {(reader.IsDBNull(0) ? "-" : reader.GetInt32(0))}, read from cache {(reader.IsDBNull(1) ? "not reported" : reader.GetInt32(1))}, output {(reader.IsDBNull(2) ? "-" : reader.GetInt32(2))}";
                    },
                    CancellationToken.None);
                lines.Add($"'{question}': {record}");
            }

            RealProbe.Report("stable start: " + string.Join(" | ", lines));
        }
        finally
        {
            await RealProbe.UsageAsync(h, "stable start");
        }
    }
}
