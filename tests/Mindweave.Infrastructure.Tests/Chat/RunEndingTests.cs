using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// How a run ends after a reply (health check batch 3, promise P4: a run always ends in a state the user can read and
/// continue). The request's record, the step and the answer come from one decision (C2-1); a request cut by the run's time
/// limit goes to the last request after tool results, and before them leaves what it wrote as the answer (P4-2); a reply with no text of its own is not an answer (P4-3). Through the real
/// store, coordinator and tools, with the fake provider.
/// </summary>
public class RunEndingTests
{
    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private const string Material = "第一段讲铁路的修建。\n\n第二段讲蒸汽机的发明：瓦特改良了蒸汽机。\n\n第三段讲信号灯。";

    private const string Lead = "我先查一下附件。";

    private const string Answer = "瓦特改良了蒸汽机。";

    /// <summary>How the model opens its answer, each time it starts it (P4-2).</summary>
    private const string Opening = "瓦特改良了蒸汽机，";

    /// <summary>A run duration far below what Settings allows, so the time limit is reached within a test.</summary>
    private static readonly RunLimits ShortRun = RunLimits.Default with { Duration = TimeSpan.FromSeconds(3) };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Query(string q) => JsonSerializer.Serialize(new { query = q });

    // C2-1: one decision for the record, the step and the ending.

    [Fact]
    public async Task A_stream_that_never_finishes_inside_a_run_is_recorded_as_failed_with_its_step_and_shown_in_the_failure_details()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
        h.Client.EndWithoutFinishing("说到一半");

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.Equal((MessageState.Failed, GenerationErrorKind.InvalidResponse), (answer.State, answer.ErrorKind));
        var last = (await RecordsAsync(h, answer.Id))[^1];
        Assert.Equal(AiRequestOutcome.Failed, last.Outcome);
        Assert.Equal(GenerationErrorKind.InvalidResponse, last.ErrorKind);
        var step = (await h.Runs.RunsAsync(conversation, Ct))[answer.Id].Steps[^1];
        Assert.Equal((RunStepKind.Model, RunStepState.Failed, (GenerationErrorKind?)GenerationErrorKind.InvalidResponse), (step.Kind, step.State, step.ErrorKind));
        Assert.Equal(last.Id, step.AiRequestId);
        var details = await h.Failures.ForAnswerAsync(answer.Id, Ct);
        Assert.Equal(Bilingual.T("The service closed the stream without finishing the answer.", "服务在回答完成之前关闭了数据流。"), details?.ServiceText);
    }

    [Fact]
    public async Task An_empty_reply_that_ends_the_run_is_recorded_as_failed_with_its_step_whether_the_answer_fails_or_stops()
    {
        // The first request of a run, with nothing found yet: the answer fails.
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        h.Client.Reply();
        var (conversation, failed) = await AskWithAttachmentAsync(h, "一");
        Assert.Equal((MessageState.Failed, GenerationErrorKind.InvalidResponse), (failed.State, failed.ErrorKind));
        Assert.Equal(AiRequestOutcome.Failed, (await RecordsAsync(h, failed.Id))[^1].Outcome);
        Assert.Equal(RunStepState.Failed, (await h.Runs.RunsAsync(conversation, Ct))[failed.Id].Steps[^1].State);
        Assert.Equal(Bilingual.T("The service finished without any text.", "服务已结束，但没有返回任何文字。"), (await h.Failures.ForAnswerAsync(failed.Id, Ct))?.ServiceText);

        // The last request after a limit: the answer stops with the reason, and the request is still recorded as failed.
        await using var limited = await ChatHarness.StartAsync(model: ToolModel, runLimits: RunLimits.Default with { ModelRequests = 2 });
        limited.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
        limited.Client.Reply();
        var (other, stopped) = await AskWithAttachmentAsync(limited, "二");
        Assert.Equal((MessageState.Stopped, GenerationErrorKind.InvalidResponse), (stopped.State, stopped.ErrorKind));
        Assert.Equal(AiRequestOutcome.Failed, (await RecordsAsync(limited, stopped.Id))[^1].Outcome);
        Assert.Equal(RunStepState.Failed, (await limited.Runs.RunsAsync(other, Ct))[stopped.Id].Steps[^1].State);
    }

    // P4-3: a reply with no text of its own.

    [Fact]
    public async Task An_empty_reply_after_tool_results_goes_to_the_last_request_and_the_line_before_the_call_is_not_the_answer()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"), Lead);
        h.Client.Reply(); // No text, no tool call, finished normally.
        h.Client.Reply(Answer);

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.Equal((MessageState.Complete, Lead + "\n\n" + Answer), (answer.State, answer.Text));
        var requests = h.Client.Requests.Where(FakeChatClient.IsAnswer).ToList();
        Assert.Equal(3, requests.Count);
        Assert.False(requests[^1].HasTools);
        Assert.Contains("【上一轮回复是空的】", FakeChatClient.NoteOf(requests[^1]), StringComparison.Ordinal);
        var run = (await h.Runs.RunsAsync(conversation, Ct))[answer.Id];
        Assert.Equal([RunStepKind.Model, RunStepKind.Tool, RunStepKind.Model, RunStepKind.Model], run.Steps.Select(s => s.Kind));
        Assert.Equal([RunStepState.Completed, RunStepState.Completed, RunStepState.Failed, RunStepState.Completed], run.Steps.Select(s => s.State));
        Assert.Null(run.LimitReached);
    }

    [Fact]
    public async Task An_empty_reply_after_tool_results_with_no_earlier_line_is_answered_from_the_results()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
        h.Client.Reply();
        h.Client.Reply(Answer);

        var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.Equal((MessageState.Complete, Answer), (answer.State, answer.Text));
        Assert.Equal(ToolResultStatus.Succeeded, Assert.Single(answer.Blocks.OfType<ToolResultBlock>()).Status);
    }

    [Fact]
    public async Task When_the_last_request_is_empty_too_the_line_before_the_call_is_kept_but_the_answer_is_not_complete()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"), Lead);
        h.Client.Reply();
        h.Client.Reply();

        var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？");

        Assert.Equal((MessageState.Stopped, GenerationErrorKind.InvalidResponse, Lead), (answer.State, answer.ErrorKind, answer.Text));
        Assert.Equal(3, h.Client.Requests.Count(FakeChatClient.IsAnswer));
    }

    // P4-2: the run's time limit while a request writes.

    [Fact]
    public async Task An_answering_round_cut_off_at_the_run_duration_after_tool_results_keeps_what_it_wrote_and_the_last_request_answers_after_it()
    {
        // The runner cannot tell the start of an answer from a line before a call, so after tool results it asks the last
        // request either way (question 18 (b)): the broken start stays, and the answer follows it.
        await using var h = await ChatHarness.StartAsync(model: ToolModel, runLimits: ShortRun);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
        var writing = h.Client.Hold(Opening, "这使得");
        const string Whole = Opening + "这使得工厂不再依赖水力。";
        h.Client.Reply(Whole);

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？", timeoutMs: 20_000);

        Assert.True(writing.Started.Task.IsCompleted);
        Assert.Equal(MessageState.Complete, answer.State);
        Assert.StartsWith(Opening + "这使得", answer.Text, StringComparison.Ordinal);
        Assert.EndsWith(Whole, answer.Text, StringComparison.Ordinal);
        Assert.Equal(2, answer.Text.Split(Opening).Length - 1);
        var run = (await h.Runs.RunsAsync(conversation, Ct))[answer.Id];
        Assert.Equal([RunStepState.Completed, RunStepState.Completed, RunStepState.Stopped, RunStepState.Completed], run.Steps.Select(s => s.State));
    }

    [Fact]
    public async Task A_slow_first_request_cut_off_at_the_run_duration_is_one_incomplete_answer()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel, runLimits: ShortRun);
        h.Client.Hold(Opening, "这使得");
        h.Client.Hold(Opening, "这使得工厂");

        var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？", timeoutMs: 20_000);

        Assert.Equal((MessageState.Stopped, GenerationErrorKind.Timeout, Opening + "这使得"), (answer.State, answer.ErrorKind, answer.Text));
        Assert.Equal(1, h.Client.Requests.Count(FakeChatClient.IsAnswer));
    }

    [Fact]
    public async Task A_round_cut_off_at_the_run_duration_before_it_wrote_anything_still_goes_to_the_last_request()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel, runLimits: ShortRun);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
        h.Client.Hold(); // Writes nothing before the limit.
        h.Client.Reply(Answer);

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？", timeoutMs: 20_000);

        Assert.Equal((MessageState.Complete, Answer), (answer.State, answer.Text));
        var run = (await h.Runs.RunsAsync(conversation, Ct))[answer.Id];
        Assert.Equal(RunLimit.Duration, run.LimitReached);
        Assert.False(h.Client.Requests.Where(FakeChatClient.IsAnswer).Last().HasTools);
    }

    [Fact]
    public async Task A_round_cut_off_at_the_run_duration_after_its_lead_line_and_before_its_call_still_goes_to_the_last_request()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel, runLimits: ShortRun);
        h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"), Lead);
        var calling = h.Client.HoldCalling([new ChatToolCall("call_x", SearchAttachmentsTool.ToolName, Query("信号灯"), true)], "我再查一下信号灯。");
        h.Client.Reply(Answer);

        var (conversation, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？", timeoutMs: 20_000);

        Assert.True(calling.Started.Task.IsCompleted);
        Assert.Equal((MessageState.Complete, (GenerationErrorKind?)null, true), (answer.State, answer.ErrorKind, answer.Text.EndsWith(Answer, StringComparison.Ordinal)));
        var run = (await h.Runs.RunsAsync(conversation, Ct))[answer.Id];
        Assert.Equal(RunLimit.Duration, run.LimitReached);
        var requests = h.Client.Requests.Where(FakeChatClient.IsAnswer).ToList();
        Assert.Equal(3, requests.Count);
        Assert.False(requests[^1].HasTools);
    }

    private static async Task<(ConversationId Conversation, Message Answer)> AskWithAttachmentAsync(ChatHarness h, string question, int timeoutMs = 5000)
    {
        var resource = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), Material, Ct)).Resource!.Resource.Id;
        var sent = await h.Conversations.StartAsync(h.Workspace, question, [resource], null, Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return (sent.Conversation, await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: timeoutMs));
    }

    /// <summary>The answer's request records in order (a run records each request before its next step).</summary>
    private static async Task<IReadOnlyList<AiRequestRecord>> RecordsAsync(ChatHarness h, MessageId answer)
    {
        var task = await h.Database.ReadAsync(
            c =>
            {
                using var cmd = c.Command(null, "SELECT id FROM generation_task WHERE target_message_id = $id;", ("$id", answer.ToString()));
                return GenerationTaskId.Parse((string)cmd.ExecuteScalar()!);
            },
            Ct);
        return [.. (await h.Requests.ForTaskAsync(task, Ct)).OrderBy(r => r.StartedAt)];
    }
}
