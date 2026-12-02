using Mindweave.Core.Conversations;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check finding P5-3, decision D-051: the answer text that stands on the page under a question is what the model
/// is given with the next question; one that did not complete is marked as cut off. Before the fix the controls (an answer
/// the user stopped, one cut off at the output limit) passed and the other cases failed with no answer sent at all.
/// </summary>
public class ShownAnswerInContextTests
{
    private const string Question = "怎样泡一壶红茶？";
    private const string Next = "解释第二步";
    private static readonly string[] Chunks = ["第一步：烧水。", "第二步：温壶。"];
    private static readonly string Shown = string.Concat(Chunks);

    /// <summary>What goes out for the shown text of an answer that did not complete.</summary>
    private static readonly string SentCutOff = Shown + "\n\n" + Mindweave.Application.Languages.ModelPhrases.Current.AnswerCutOff;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>How the answer on the page ended, with its text kept.</summary>
    public enum Ending
    {
        /// <summary>Control: the user pressed stop. Stored as Stopped.</summary>
        StoppedByUser,

        /// <summary>Control: the service stopped at its output limit. Stored as Stopped with a reason.</summary>
        CutOffAtOutputLimit,

        /// <summary>The finding: the network dropped half way. Stored as Failed.</summary>
        NetworkDropped,

        /// <summary>The finding: the service closed the stream without finishing. Stored as Failed.</summary>
        StreamClosed,
    }

    [Theory]
    [InlineData(Ending.StoppedByUser, MessageState.Stopped)]
    [InlineData(Ending.CutOffAtOutputLimit, MessageState.Stopped)]
    [InlineData(Ending.NetworkDropped, MessageState.Failed)]
    [InlineData(Ending.StreamClosed, MessageState.Failed)]
    public async Task The_text_of_an_unfinished_answer_on_the_page_is_sent_with_the_next_question(Ending ending, MessageState stored)
    {
        await using var h = await ChatHarness.StartAsync();
        FakeChatClient.HeldReply? held = null;
        switch (ending)
        {
            case Ending.StoppedByUser:
                held = h.Client.Hold(Chunks);
                break;
            case Ending.CutOffAtOutputLimit:
                h.Client.CutOff(Chunks);
                break;
            case Ending.NetworkDropped:
                h.Client.Fail(GenerationErrorKind.Network, "connection reset", Chunks);
                break;
            case Ending.StreamClosed:
                h.Client.EndWithoutFinishing(Chunks);
                break;
        }

        var sent = await h.Conversations.StartAsync(h.Workspace, Question, Ct);
        if (held is not null)
        {
            await held.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
            await h.Conversations.StopAsync(sent.Answer!.Value);
        }

        // What the page shows under the question: the kept text, with its state line.
        var shown = await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal((stored, Shown), (shown.State, shown.Text));

        // The user reads it and asks the next question instead of pressing retry.
        await h.AskAsync(sent.Conversation, Next);

        Assert.Equal([Question, SentCutOff, Next], DialogueOfLastAnswer(h));
    }

    [Fact]
    public async Task The_text_of_an_interrupted_answer_on_the_page_is_sent_with_the_next_question()
    {
        using var dir = new TempDataDirectory();
        ConversationId conversation;
        MessageId answer;
        await using (var before = await ChatHarness.StartAsync(directory: dir))
        {
            var held = before.Client.Hold(Chunks);
            var sent = await before.Conversations.StartAsync(before.Workspace, Question, Ct);
            conversation = sent.Conversation;
            answer = sent.Answer!.Value;
            await before.WaitForAnswerAsync(answer, m => m.Text == Shown);

            // The process dies before it could stop the answer (as in ConversationFlowTests' restart test).
            await before.Database.CloseAsync();
            held.Finish();
        }

        await using var after = await ChatHarness.StartAsync(directory: dir);
        await after.Store.RecoverUnfinishedAsync(DateTimeOffset.UtcNow, Ct);
        var shown = await after.GetMessageAsync(answer);
        Assert.Equal((MessageState.Interrupted, Shown), (shown!.State, shown.Text));

        await after.AskAsync(conversation, Next);

        Assert.Equal([Question, SentCutOff, Next], DialogueOfLastAnswer(after));
    }

    [Theory]
    [InlineData(false)] // The new attempt fails before any text arrives.
    [InlineData(true)] // The user stops the new attempt before any text arrives.
    public async Task After_a_regenerate_that_ended_without_text_the_complete_answer_still_on_the_page_is_sent(bool stoppedByUser)
    {
        await using var h = await ChatHarness.StartAsync();
        var (conversation, original) = await h.RootWithAnswerAsync(Question);
        Assert.Equal((MessageState.Complete, "答：" + Question), (original.State, original.Text));

        FakeChatClient.HeldReply? held = null;
        if (stoppedByUser)
        {
            held = h.Client.Hold();
        }
        else
        {
            h.Client.Fail(GenerationErrorKind.Network, "connection reset");
        }

        await ChatHarness.UntilAsync(() => !h.Generation.HasUnfinishedAnswer(conversation));
        var regenerate = await h.Conversations.RetryAsync(conversation, original.Id, Ct);
        Assert.True(regenerate.Accepted, regenerate.Rejection?.ToString());
        if (held is not null)
        {
            await held.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
            await h.Conversations.StopAsync(regenerate.Answer!.Value);
        }

        // The page now shows the complete first answer, dimmed as "较早的尝试", and under it an attempt with no text.
        var attempt = await h.WaitForAnswerAsync(regenerate.Answer!.Value);
        Assert.Equal((stoppedByUser ? MessageState.Stopped : MessageState.Failed, string.Empty, (MessageId?)original.Id), (attempt.State, attempt.Text, attempt.Supersedes));

        await h.AskAsync(conversation, Next);

        Assert.Equal([Question, original.Text, Next], DialogueOfLastAnswer(h));
    }

    /// <summary>The questions and answers in the last answer request, without the answer instructions and the app's notes.</summary>
    private static string[] DialogueOfLastAnswer(ChatHarness h) =>
        [.. FakeChatClient.Dialogue(h.Client.Requests.Last(FakeChatClient.IsAnswer)).Select(t => t.Content)];
}
