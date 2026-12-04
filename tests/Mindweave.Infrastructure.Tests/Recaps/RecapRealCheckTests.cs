using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Mindweave.Application.Ai;
using Mindweave.Application.Languages;
using Mindweave.Application.Prompts;
using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;

namespace Mindweave.Infrastructure.Tests.Recaps;

/// <summary>
/// Opt-in, paid: the recaps of real conversations written the way of 4e6ee0c (each message cut at its first 3,000
/// characters, 12,000 in all, the first prompt) and the current way, by the same model, read by the same parser. Reads a
/// copy of a data folder's database (<c>MINDWEAVE_RECAP_CHECK_DB</c>), and the conversations that have a recap there
/// unless <c>MINDWEAVE_RECAP_CHECK_IDS</c> names them. Two requests per conversation. Writes a Markdown report
/// (<c>MINDWEAVE_RECAP_CHECK_REPORT</c>). Run through <c>scripts/real-api.sh test &lt;profile&gt; RecapRealCheck</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RecapRealCheckTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");
    private static readonly string? Db = Environment.GetEnvironmentVariable("MINDWEAVE_RECAP_CHECK_DB");

    /// <summary>The Chinese recap prompt as of 4e6ee0c.</summary>
    private const string FirstPrompt =
        "下面是一个学习工作区里的一段会话。请写一份简短的回顾，供用户几天后回来时阅读。先给出一到两条要点：这段会话得出了什么，每条一句话，不超过 50 个字。再给出最多两个这段会话留下的未解决的问题：用户问过但没有解决的，或回答引出却没有回答的下一个问题。每个问题是一句完整、具体的提问，不超过 30 个字，用户可以在这段会话里接着问。没有未解决的问题就不写，不要编造。不要给出“不再提出”里的问题，也不要只是换个说法。使用对话所用的语言。只输出下面这几行，不加其他文字：\n要点：…\n要点：…\n未解决：…\n未解决：…";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RecapRealCheck_the_first_and_the_current_way_on_real_conversations()
    {
        Assert.SkipWhen(Key is null || Url is null || Model is null || Db is null, "Set MINDWEAVE_RECAP_CHECK_DB and run through scripts/real-api.sh test <profile> RecapRealCheck.");
        CurrentLanguage.Set(UiLanguage.Chinese);
        try
        {
            var conversations = await ReadAsync(Db!);
            var model = new ModelSnapshot("check", Url!, ChatProtocol.ChatCompletions, Model!, "check", null, ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions));
            using var http = new HttpClient(Infrastructure.Ai.ChatCompletionsClient.CreateHandler()) { Timeout = TimeSpan.FromMinutes(3) };
            var client = new Infrastructure.Ai.ChatCompletionsClient(http, new Infrastructure.Ai.ChatClientOptions());
            var report = new StringBuilder($"# Recaps, the first way and the current way\n\nModel: {Model} @ {new Uri(Url!).Host}. One request each.\n");
            foreach (var (id, title, messages) in conversations)
            {
                report.Append(CultureInfo.InvariantCulture, $"\n## {title}\n\n`{id}`: {messages.Count(m => m.Role == MessageRole.User)} questions, longest answer {messages.Where(m => m.Role == MessageRole.Assistant).Select(m => m.Text.Length).DefaultIfEmpty().Max()} characters.\n");
                var current = RecapPrompt.SelectInput(title, messages, null, [])!;
                var first = FirstInput(title, messages);
                foreach (var (name, system, input) in new[] { ("First", FirstPrompt, first), ("Current", PromptLibrary.Get("recap"), current) })
                {
                    var request = new ChatRequest(model with { MaxOutputTokens = RecapPrompt.OutputTokens },
                        [new ChatTurn(ChatRole.System, system), new ChatTurn(ChatRole.User, RecapPrompt.UserText(input))]);
                    var (text, prompt, completion) = await SendAsync(client, request);
                    var draft = RecapPrompt.Parse(text, new HashSet<string>());
                    report.Append(CultureInfo.InvariantCulture, $"\n**{name}** ({input.Turns.Sum(t => t.Text.Length)} characters sent, {input.Left} messages left out; tokens {prompt} in, {completion} out)\n\n");
                    if (draft is null)
                    {
                        report.Append("(nothing usable)\n\n```\n").Append(text).Append("\n```\n");
                        continue;
                    }

                    foreach (var point in draft.KeyPoints)
                    {
                        report.Append("- 要点：").Append(point).Append('\n');
                    }

                    foreach (var question in draft.Questions)
                    {
                        report.Append("- 未解决：").Append(question).Append('\n');
                    }

                    TestContext.Current.SendDiagnosticMessage($"{title} / {name}: {draft.KeyPoints.Count} key points, {draft.Questions.Count} questions");
                }
            }

            var path = Environment.GetEnvironmentVariable("MINDWEAVE_RECAP_CHECK_REPORT") ?? Path.Combine(Path.GetTempPath(), $"mindweave-recap-check-{DateTime.UtcNow:yyyyMMdd-HHmmss}.md");
            await File.WriteAllTextAsync(path, report.ToString(), Ct);
            TestContext.Current.SendDiagnosticMessage($"Report: {path}");
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.English);
        }
    }

    /// <summary>The input as of 4e6ee0c: every message cut at its first 3,000 characters, 12,000 in all, the newest kept.</summary>
    private static RecapInput FirstInput(string name, IReadOnlyList<Message> messages)
    {
        var last = messages.Where(m => m.Role == MessageRole.Assistant).Max(m => m.Seq);
        var sent = messages.Where(m => m.Seq <= last)
            .Select(m => new RecapTurn(m.Role, m.Text.Trim().Length <= 3_000 ? m.Text.Trim() : m.Text.Trim()[..2_999] + "…"))
            .Where(t => t.Text.Length > 0).ToList();
        var kept = new List<RecapTurn>();
        var used = 0;
        for (var i = sent.Count - 1; i >= 0; i--)
        {
            if (kept.Count > 0 && used + sent[i].Text.Length > 12_000)
            {
                break;
            }

            kept.Insert(0, sent[i]);
            used += sent[i].Text.Length;
        }

        return new RecapInput(name, null, kept, sent.Count - kept.Count, last, []);
    }

    private static async Task<(string Text, int? Prompt, int? Completion)> SendAsync(Infrastructure.Ai.ChatCompletionsClient client, ChatRequest request)
    {
        var text = new StringBuilder();
        int? prompt = null, completion = null;
        await foreach (var item in client.StreamAsync(request, Key!, Ct))
        {
            switch (item)
            {
                case ChatStreamEvent.TextDelta delta:
                    text.Append(delta.Text);
                    break;
                case ChatStreamEvent.Usage usage:
                    (prompt, completion) = (usage.PromptTokens, usage.CompletionTokens);
                    break;
            }
        }

        return (text.ToString(), prompt, completion);
    }

    /// <summary>The questions and complete answers of each conversation, from the text blocks of its messages.</summary>
    private static async Task<List<(string Id, string Title, List<Message> Messages)>> ReadAsync(string path)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ToString());
        await connection.OpenAsync(Ct);
        var ids = Environment.GetEnvironmentVariable("MINDWEAVE_RECAP_CHECK_IDS") is { Length: > 0 } named
            ? [.. named.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : await ListAsync(connection, "select conversation_id from recap order by generated_at");
        var result = new List<(string, string, List<Message>)>();
        foreach (var id in ids)
        {
            await using var title = connection.CreateCommand();
            title.CommandText = "select coalesce(title, '') from conversation where id = $id";
            title.Parameters.AddWithValue("$id", id);
            var name = (string)(await title.ExecuteScalarAsync(Ct))!;
            await using var read = connection.CreateCommand();
            read.CommandText = """
                select m.seq, m.role, group_concat(b.text, '') from message m
                join (select * from message_block where kind = 'text' order by message_id, ordinal) b on b.message_id = m.id
                where m.conversation_id = $id and (m.role = 'user' or m.state = 'complete')
                group by m.id order by m.seq
                """;
            read.Parameters.AddWithValue("$id", id);
            var conversation = ConversationId.Parse(id);
            var at = DateTimeOffset.UnixEpoch;
            var messages = new List<Message>();
            await using var reader = await read.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                var role = reader.GetString(1) == "user" ? MessageRole.User : MessageRole.Assistant;
                messages.Add(new Message(MessageId.New(), conversation, reader.GetInt32(0), role, ContentBlocks.FromText(reader.GetString(2)), MessageState.Complete, 0, null, null, null, at, at));
            }

            result.Add((id, name, messages));
        }

        return result;
    }

    private static async Task<List<string>> ListAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var list = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }
}
