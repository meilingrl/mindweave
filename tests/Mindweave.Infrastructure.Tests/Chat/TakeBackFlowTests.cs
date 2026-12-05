using Microsoft.Data.Sqlite;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Taking a question back (requirements v0.50 §6.2, architecture §5, D-061): the last question whose answer did not
/// complete is marked, never edited; it and its attempts stay readable and leave what the model is given.
/// </summary>
public class TakeBackFlowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_question_taken_back_is_kept_marked_and_left_out_of_the_next_request()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var failed = await h.Conversations.AskAsync(conversation, "蒸汽机车谁造的？", Ct);
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[^2];

        var at = DateTimeOffset.FromUnixTimeMilliseconds(1_765_000_000_000);
        var marked = await h.Store.TakeBackAsync(conversation, question.Id, at, Ct);

        Assert.Equal(at, marked.TakenBackAt);
        var stored = await h.Store.GetMessagesAsync(conversation, Ct);
        Assert.Equal(4, stored.Count);
        Assert.Equal(at, stored[2].TakenBackAt);
        Assert.Equal(question.Text, stored[2].Text);
        Assert.Null(stored[3].TakenBackAt);

        // Twice is refused: it is no longer a question that may be taken back.
        await Assert.ThrowsAsync<AnswerInProgressException>(() => h.Store.TakeBackAsync(conversation, question.Id, at, Ct));

        await h.AskAsync(conversation, "第一台蒸汽机车是谁造的？");
        var dialogue = FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content).ToList();
        Assert.Equal(["火车是怎么发明的？", first.Text, "第一台蒸汽机车是谁造的？"], dialogue);
    }

    [Fact]
    public async Task A_completed_answer_s_question_cannot_be_taken_back()
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, _) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];

        await Assert.ThrowsAsync<AnswerInProgressException>(() => h.Store.TakeBackAsync(conversation, question.Id, DateTimeOffset.UtcNow, Ct));
        Assert.Null((await h.Store.GetMessagesAsync(conversation, Ct))[0].TakenBackAt);
    }

    [Fact]
    public async Task Only_a_question_can_carry_the_mark()
    {
        await using var h = await ChatHarness.StartAsync();
        var (_, answer) = await h.RootWithAnswerAsync("火车是怎么发明的？");

        var refused = await Assert.ThrowsAsync<SqliteException>(() => h.Database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction, "UPDATE message SET taken_back_at = 1 WHERE id = $id;", ("$id", answer.Id.ToString())),
            Ct));
        Assert.Contains("CHECK", refused.Message, StringComparison.Ordinal);
    }
}
