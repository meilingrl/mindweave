using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Models;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Prompt caching, step 3 (requirements §10.11.4, item 3; architecture §18.5; design ask-anywhere.md, "Prompt caching for
/// branch trees"): where an answer request may be cached, and that each point stands where the next request repeats.
/// </summary>
public class CachePointsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ChatTurn T(ChatRole role) => new(role, role.ToString());

    [Fact]
    public void A_question_in_a_branch_marks_the_instructions_the_ancestors_and_the_conversation_before_it()
    {
        ChatTurn[] turns = [T(ChatRole.System), T(ChatRole.User), T(ChatRole.Assistant), T(ChatRole.User), T(ChatRole.Assistant), T(ChatRole.User)];

        Assert.Equal([0, 2, 4], CachePoints.For(turns, ancestorTurns: 2, inRun: false));
        Assert.Equal([0, 4], CachePoints.For(turns, ancestorTurns: 0, inRun: false));
    }

    [Fact]
    public void A_run_marks_its_whole_request_and_later_steps_the_end_of_the_previous_one()
    {
        ChatTurn[] first = [T(ChatRole.System), T(ChatRole.User), T(ChatRole.Assistant), T(ChatRole.User)];
        ChatTurn[] later = [.. first, T(ChatRole.Assistant), T(ChatRole.Tool), T(ChatRole.User)];

        Assert.Equal([0, 2, 3], CachePoints.For(first, ancestorTurns: 0, inRun: true));
        Assert.Equal([0, 1, 3, 6], CachePoints.For(later, ancestorTurns: 1, inRun: true, previousEnd: 3));
        Assert.True(CachePoints.For(later, 2, inRun: true, previousEnd: 3).Count <= CachePoints.Most);
    }

    [Fact]
    public void A_first_question_without_history_marks_only_the_instructions()
    {
        Assert.Equal([0], CachePoints.For([T(ChatRole.System), T(ChatRole.User)], 0, inRun: false));
        Assert.Empty(CachePoints.For([], 0, inRun: false));
    }

    /// <summary>Through the real runner: a branch's answer marks its parent's turns; the marked turns are what a sibling repeats.</summary>
    [Fact]
    public async Task The_answer_of_a_branch_carries_points_at_the_ancestors_end_and_before_its_question()
    {
        await using var h = await ChatHarness.StartAsync();
        var root = await h.Conversations.StartAsync(h.Workspace, "火车从哪里来？", Ct);
        await h.WaitForAnswerAsync(root.Answer!.Value);
        var second = await h.Conversations.AskAsync(root.Conversation, "蒸汽机呢？", Ct);
        await h.WaitForAnswerAsync(second.Answer!.Value);

        var request = h.Client.Requests.Last(FakeChatClient.IsAnswer);

        Assert.Equal(ChatRole.System, request.Turns[0].Role);
        Assert.Equal([0, request.Turns.Count - 2], request.CachePoints);
    }

    /// <summary>Scenario 6's ground: sibling branches mark the end of what they share, their ancestors, at the same turn.</summary>
    [Fact]
    public async Task Sibling_branches_mark_the_end_of_their_shared_ancestors_at_the_same_turn()
    {
        await using var h = await ChatHarness.StartAsync();
        var (root, answer) = await h.RootWithAnswerAsync("火车从哪里来？");
        var asked = h.Client.Requests.Count(FakeChatClient.IsAnswer);

        var first = await h.BranchAsync(root, answer, answer.Text[..2]);
        await h.AskAsync(first, "细说第一点");
        var second = await h.BranchAsync(root, answer, answer.Text[..2]);
        await h.AskAsync(second, "细说第二点");

        var requests = h.Client.Requests.Where(FakeChatClient.IsAnswer).Skip(asked).ToList();
        var shared = requests.Select(r => r.CachePoints![1]).ToList();
        Assert.Equal(2, shared[0]); // instructions, the root's question, the root's answer
        Assert.Equal(shared[0], shared[1]);
        Assert.Equal(requests[0].Turns.Take(shared[0] + 1), requests[1].Turns.Take(shared[1] + 1));
        _ = second;
    }

    [Fact]
    public async Task Each_step_of_a_run_marks_where_the_previous_request_ended()
    {
        var tool = new FixedTool();
        await using var h = await ChatHarness.StartAsync(
            model: new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true }),
            tools: [tool]);
        h.Client.CallTool(tool.Name, "{}");
        h.Client.CallTool(tool.Name, "{\"again\":1}");
        h.Client.Reply("好。");

        var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);

        var steps = h.Client.Requests.Where(FakeChatClient.IsAnswer).ToList();
        Assert.Equal(3, steps.Count);
        for (var i = 1; i < steps.Count; i++)
        {
            var previousEnd = steps[i - 1].Turns.Count - 1;
            Assert.Contains(previousEnd, steps[i].CachePoints!);
            Assert.Equal(steps[i].Turns.Count - 1, steps[i].CachePoints![^1]);
        }
    }

    private sealed class FixedTool : ITool
    {
        public string Name => "fixed_tool";

        public string DisplayName => Name;

        public string Description => "测试用的工具";

        public string ParametersSchema => "{\"type\":\"object\"}";

        public Core.Runs.ToolRisk Risk => Core.Runs.ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(System.Text.Json.JsonElement arguments) => string.Empty;

        public Task<ToolOutput> ExecuteAsync(ToolScope scope, System.Text.Json.JsonElement arguments, CancellationToken cancellationToken) =>
            Task.FromResult(new ToolOutput("完成", "完成", Core.Resources.ResourceProvenance.Workspace, []));
    }
}
