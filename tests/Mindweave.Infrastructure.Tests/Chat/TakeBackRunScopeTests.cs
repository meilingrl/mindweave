using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P5-2 (requirements §6.2, D-061): a question taken back, with its attempts, leaves what later questions send:
/// its attachment leaves the run's scope, and its text leaves the 开 search's query.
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

    /// <summary>With no title yet (the first answer failed), a short question is searched alone, not with the one taken back.</summary>
    [Fact]
    public async Task The_on_search_does_not_carry_a_question_taken_back()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        await h.WebSearch.SetKeyAsync(Key, Ct);
        h.Client.Fail(GenerationErrorKind.Network, "connection reset", ["半句"]);
        var started = await h.Conversations.StartAsync(h.Workspace, "我在仁和医院的体检报告说血压偏高，该怎么办？", [], null, new SendOptions(WebSearchMode.Off), Ct);
        Assert.True(started.Accepted, started.Rejection?.ToString());
        await h.WaitForAnswerAsync(started.Answer!.Value);
        var conversation = started.Conversation;
        var question = (await h.Store.GetMessagesAsync(conversation, Ct))[0];
        Assert.NotNull(await h.Conversations.TakeBackAsync(conversation, question.Id, new DraftSlot(h.Workspace, conversation, "main"), Ct));

        h.Client.Reply("好的。");
        var asked = await h.Conversations.AskAsync(conversation, "高铁有多快？", [], new SendOptions(WebSearchMode.On), Ct);
        Assert.True(asked.Accepted, asked.Rejection?.ToString());
        await h.WaitForAnswerAsync(asked.Answer!.Value);

        Assert.Equal("高铁有多快？", Assert.Single(h.Search.Searches).Query);
    }
}
