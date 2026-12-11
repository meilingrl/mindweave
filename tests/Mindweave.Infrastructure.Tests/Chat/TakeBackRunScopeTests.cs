using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P5-2 (requirements §6.2, D-061): a question taken back, with its attempts, leaves what later questions send:
/// its attachment leaves the run's scope, and its text leaves the 开 search's query, the addresses read without asking and
/// the title.
/// </summary>
public class TakeBackRunScopeTests
{
    private const string Key = "tvly-secret-key-1234567890";

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The chip's remove button keeps the file, since the folded question still holds it; the next run cannot reach it.</summary>
    [Fact]
    public async Task The_attachment_of_a_question_taken_back_is_out_of_the_next_run_s_scope()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var wrong = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), "错的文件：蓝色本子", Ct)).Resource!.Resource.Id;
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var started = await h.Conversations.StartAsync(h.Workspace, "按附件回答", [wrong], null, Ct);
        Assert.True(started.Accepted, started.Rejection?.ToString());
        await h.WaitForAnswerAsync(started.Answer!.Value);
        var conversation = started.Conversation;
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];
        Assert.NotNull(await h.Conversations.TakeBackAsync(conversation, question.Id, new DraftSlot(h.Workspace, conversation, "main"), Ct));
        await h.ResourceService.DeleteUnattachedAsync(wrong, Ct);

        h.Client.Reply("好的。");
        var asked = await h.Conversations.AskAsync(conversation, "不看附件，火车是谁发明的？", Ct);
        Assert.True(asked.Accepted, asked.Rejection?.ToString());
        await h.WaitForAnswerAsync(asked.Answer!.Value);

        var request = h.Client.Requests.Last(FakeChatClient.IsAnswer);
        Assert.False(request.HasTools, "offered: " + string.Join(", ", (request.Tools ?? []).Select(t => t.Name)));
    }

    /// <summary>
    /// A branch keeps a turn whole only when its question was taken back after the branch was made (§6.2). One that left from
    /// an attempt already taken back gets nothing of that turn: not the question, the text of its attachment or the answer,
    /// and the attachment is out of the run's scope. The page offers no branch from such an attempt; the one made here
    /// stands for a 新建分支 that left from it before U09, which stored data may hold (artificial setup: the take-back is
    /// dated a minute back, so that the branch is surely made after it).
    /// </summary>
    [Fact]
    public async Task A_branch_from_an_attempt_already_taken_back_gets_nothing_of_its_turn()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var (root, first) = await h.RootWithAnswerAsync("火车是怎么发明的？");
        var wrong = (await h.ResourceService.AttachPasteAsync(new DraftSlot(h.Workspace, root, "main"), "错的文件：蓝色本子", Ct)).Resource!.Resource.Id;
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句话"]);
        var failed = await h.Conversations.AskAsync(root, "按附件回答", [wrong], Ct);
        Assert.True(failed.Accepted, failed.Rejection?.ToString());
        await h.WaitForAnswerAsync(failed.Answer!.Value);
        var stored = await h.Store.GetMessagesAsync(root, Ct);
        await h.Store.TakeBackAsync(root, stored[^2].Id, DateTimeOffset.UtcNow.AddMinutes(-1), null, Ct);
        var child = await h.BranchAsync(root, stored[^1], "半句");

        h.Client.Reply("好的。");
        await h.AskAsync(child, "不看附件，火车是谁发明的？");

        // The tools' part of the instructions is a turn of its own: the root is another conversation to search.
        var request = h.Client.Requests.Last(FakeChatClient.IsAnswer);
        Assert.Equal(
            ["火车是怎么发明的？", first.Text, BranchContext.QuotedQuestion("半句", "不看附件，火车是谁发明的？", ModelPhrases.Current)],
            FakeChatClient.Dialogue(request).Where(t => t.Role != ChatRole.System).Select(t => t.Content));
        Assert.DoesNotContain(SearchAttachmentsTool.ToolName, (request.Tools ?? []).Select(t => t.Name));
    }

    /// <summary>
    /// With no title yet (the first answer failed), a short question is searched alone, not with the one taken back; an address
    /// in that one is read only after asking; and the title made afterwards, which later short questions are searched with,
    /// comes from the question that stands.
    /// </summary>
    [Fact]
    public async Task The_web_run_and_the_title_do_not_carry_a_question_taken_back()
    {
        const string Report = "https://report.example/renhe";
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        await h.WebSearch.SetKeyAsync(Key, Ct);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var started = await h.Conversations.StartAsync(h.Workspace, $"我在仁和医院的体检报告说血压偏高，该怎么办？报告在 {Report}", [], null, new SendOptions(WebSearchMode.Off), Ct);
        Assert.True(started.Accepted, started.Rejection?.ToString());
        await h.WaitForAnswerAsync(started.Answer!.Value);
        var conversation = started.Conversation;
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];
        Assert.NotNull(await h.Conversations.TakeBackAsync(conversation, question.Id, new DraftSlot(h.Workspace, conversation, "main"), Ct));

        h.Pages.Page(Report, "体检报告", "血压 150/95。");
        h.Client.CallTool(FetchPageTool.ToolName, JsonSerializer.Serialize(new { url = Report }));
        h.Client.Reply("好的。");
        var asked = await h.Conversations.AskAsync(conversation, "高铁有多快？", [], new SendOptions(WebSearchMode.On), Ct);
        Assert.True(asked.Accepted, asked.Rejection?.ToString());
        var live = h.Conversations.Observe(asked.Answer!.Value)!;
        await ChatHarness.UntilAsync(() => Task.FromResult(live.Snapshot().PendingApproval is not null || !h.Pages.Fetched.IsEmpty));
        Assert.Empty(h.Pages.Fetched);
        var card = live.Snapshot().PendingApproval!;
        Assert.Equal(Report, card.Target);
        Assert.True(h.Conversations.DecideApproval(asked.Answer!.Value, card.CallId, allow: false));
        await h.WaitForAnswerAsync(asked.Answer!.Value);

        Assert.Equal("高铁有多快？", Assert.Single(h.Search.Searches).Query);
        await ChatHarness.UntilAsync(() => Task.FromResult(h.Client.Requests.Any(FakeChatClient.IsTitle)));
        var title = Assert.Single(h.Client.Requests, FakeChatClient.IsTitle).Turns[^1].Content;
        Assert.Contains("高铁有多快？", title, StringComparison.Ordinal);
        Assert.DoesNotContain("仁和医院", title, StringComparison.Ordinal);
    }
}
