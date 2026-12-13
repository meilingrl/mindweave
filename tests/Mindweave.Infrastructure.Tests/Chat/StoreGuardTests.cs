using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>The database-level guards that keep late writes from rewriting history.</summary>
public class StoreGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checkpoints_never_roll_back_and_never_touch_a_finished_answer()
    {
        await using var h = await ChatHarness.StartAsync();
        var (task, answer) = await h.SeedStreamingAsync();

        Assert.True(await h.Store.CheckpointAsync(answer, ContentBlocks.FromText("abc"), 3, Ct));
        Assert.False(await h.Store.CheckpointAsync(answer, ContentBlocks.FromText("a"), 2, Ct));
        Assert.Equal("abc", (await h.GetMessageAsync(answer))!.Text);

        Assert.True(await h.Store.FinishAnswerAsync(task, answer, ContentBlocks.FromText("abcd"), 4, MessageState.Complete, null, null, DateTimeOffset.UtcNow, Ct));
        Assert.False(await h.Store.CheckpointAsync(answer, ContentBlocks.FromText("abcde-late"), 99, Ct));
        Assert.False(await h.Store.FinishAnswerAsync(task, answer, ContentBlocks.FromText("other"), 100, MessageState.Failed, GenerationErrorKind.Network, null, DateTimeOffset.UtcNow, Ct));

        var stored = await h.GetMessageAsync(answer);
        Assert.Equal("abcd", stored!.Text);
        Assert.Equal(MessageState.Complete, stored.State);
    }

    [Fact]
    public async Task Appending_while_an_answer_is_unfinished_is_rejected_inside_the_transaction()
    {
        await using var h = await ChatHarness.StartAsync();
        var (_, answer) = await h.SeedStreamingAsync();
        var conversation = (await h.GetMessageAsync(answer))!.ConversationId;
        var now = DateTimeOffset.UtcNow;
        var question = new Message(MessageId.New(), conversation, 0, MessageRole.User, ContentBlocks.FromText("q"), MessageState.Complete, 0, null, null, null, now, now);
        var pending = new Message(MessageId.New(), conversation, 0, MessageRole.Assistant, ContentBlocks.FromText(string.Empty), MessageState.Pending, 0, null, null, null, now, null);

        await Assert.ThrowsAsync<AnswerInProgressException>(() => h.Store.AppendQuestionAsync(question, pending, ChatFlow.AnswerTask(conversation, pending.Id), Ct));
    }

    [Fact]
    public async Task Task_rows_keep_the_snapshot_they_were_accepted_with()
    {
        await using var h = await ChatHarness.StartAsync();
        var sent = await h.Conversations.StartAsync(h.Workspace, "q", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        await h.Models.SaveAsync(new Application.Models.ModelSettingsInput("x", "https://other.example/v1", "other-model", "sk-new"), Ct);

        var row = await h.Database.ReadAsync(
            c =>
            {
                using var cmd = c.Command(null, "SELECT base_url, model FROM generation_task WHERE target_message_id = $id;", ("$id", sent.Answer!.Value.ToString()));
                using var r = cmd.ExecuteReader();
                r.Read();
                return (r.GetString(0), r.GetString(1));
            },
            Ct);
        Assert.Equal(("https://fake.example/v1", "fake-model"), row);
    }
}
