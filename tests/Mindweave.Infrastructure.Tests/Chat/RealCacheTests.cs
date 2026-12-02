using Mindweave.Application.Diagnostics;
using Mindweave.Application.Models;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Infrastructure.Ai;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Prompt caching step 3 against the real service (design ask-anywhere.md, "Prompt caching for branch trees", acceptance
/// scenarios 5–7). Opt-in, billed: a profile whose protocol is <c>messages</c>,
/// <c>scripts/real-api.sh test &lt;profile&gt; RealCache</c>. The first question carries some 6,000 tokens of material, so the
/// start is above every model's minimum for caching; answers are kept short. About six requests.
/// </summary>
[Trait("Category", "RealApi")]
public class RealCacheTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");
    private static readonly string? Protocol = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_PROTOCOL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Material long enough to be cached: numbered railway notes, each line different.</summary>
    private static readonly string Material = string.Join('\n', Enumerable.Range(1, 260).Select(i =>
        $"Note {i}: in year {1800 + (i % 120)} the line from station {i * 7 % 97} to station {i * 13 % 89} carried {i * 37 % 900} passengers a day."));

    private static async Task<ChatHarness> StartAsync(CacheLifetime lifetime)
    {
        Assert.SkipWhen(Key is null || Url is null || Model is null || Protocol != "messages", "Run through scripts/real-api.sh test with a profile whose protocol is messages.");
        var http = new HttpClient(ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new ProtocolChatClient(new ChatCompletionsClient(http, new ChatClientOptions()), new MessagesClient(http, new ChatClientOptions()));
        return await ChatHarness.StartAsync(
            client: client,
            model: new ModelSettingsInput("real", Url!, Model!, Key!, MaxOutputTokens: 1_024,
                Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.Messages) with { PromptCaching = true })
            { Protocol = ChatProtocol.Messages, CacheLifetime = lifetime });
    }

    private static async Task<AiRequestRecord> AnswerRequestAsync(ChatHarness h, MessageId answer)
    {
        var task = await h.Database.ReadAsync(
            c => GenerationTaskId.Parse(Sqlite.SqliteCommands.Scalar<string>(c, null, "SELECT id FROM generation_task WHERE target_message_id = $id;", ("$id", answer.ToString()))!),
            CancellationToken.None);
        IReadOnlyList<AiRequestRecord> found = [];
        await ChatHarness.UntilAsync(async () => (found = await h.Requests.ForTaskAsync(task, Ct)).Count > 0);
        return found[^1];
    }

    private static async Task<Message> AskAsync(ChatHarness h, ConversationId conversation, string question)
    {
        var sent = await h.Conversations.AskAsync(conversation, question, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 180_000);
        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");
        return answer;
    }

    /// <summary>Scenarios 5 and 6: a second question, and a sibling branch, read what came before from the cache.</summary>
    [Fact]
    public async Task A_later_question_and_a_branch_read_the_earlier_conversation_from_the_cache()
    {
        await using var h = await StartAsync(CacheLifetime.OneHour);
        var first = await h.Conversations.StartAsync(h.Workspace, Material + "\n\nIn one sentence: what are these notes about?", Ct);
        var firstAnswer = await h.WaitForAnswerAsync(first.Answer!.Value, timeoutMs: 180_000);
        Assert.True(firstAnswer.State == MessageState.Complete, $"{firstAnswer.State}: {firstAnswer.ErrorKind} {firstAnswer.ErrorDetail}");
        var written = await AnswerRequestAsync(h, firstAnswer.Id);

        var second = await AskAsync(h, first.Conversation, "Which year appears in note 3? Answer with the year only.");
        var reread = await AnswerRequestAsync(h, second.Id);

        var branch = await h.BranchAsync(first.Conversation, firstAnswer, firstAnswer.Text[..Math.Min(8, firstAnswer.Text.Length)]);
        var inBranch = await AskAsync(h, branch, "In five words: why might such notes be kept?");
        var branchRead = await AnswerRequestAsync(h, inBranch.Id);

        Report($"first: {Describe(written)}; second: {Describe(reread)}; branch: {Describe(branchRead)}");
        Assert.True(written.CacheWriteTokens > 0, "The first request wrote nothing to the cache.");
        Assert.True(reread.CacheReadTokens > 0, "The second question read nothing from the cache.");
        Assert.True(branchRead.CacheReadTokens > 0, "The branch read nothing from the cache.");
    }

    /// <summary>Scenario 7: with the lifetime off, nothing is marked and nothing is written.</summary>
    [Fact]
    public async Task With_the_lifetime_off_nothing_is_written_to_the_cache()
    {
        await using var h = await StartAsync(CacheLifetime.Off);
        var sent = await h.Conversations.StartAsync(h.Workspace, Material + "\n\nIn one sentence: what are these notes about?", Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 180_000);
        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");

        var request = await AnswerRequestAsync(h, answer.Id);

        Report($"off: {Describe(request)}");
        Assert.True(request.CacheWriteTokens is null or 0, $"Written: {request.CacheWriteTokens}.");
    }

    /// <summary>The counts also go to the file <c>MINDWEAVE_REAL_REPORT</c> names, when it is set, to state what a check spent.</summary>
    private static void Report(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }

    private static string Describe(AiRequestRecord r) => $"prompt {r.PromptTokens}, read {r.CacheReadTokens}, written {r.CacheWriteTokens}, output {r.CompletionTokens}";
}
