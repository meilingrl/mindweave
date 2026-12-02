using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P5-2: with web search 开 (On), a first question that is only an attachment has no
/// text to search with, and the search before the first request must not fall back to the attachment's own text.
/// </summary>
public class PreSearchAttachmentOnlyTests
{
    private const string Key = "tvly-secret-key-1234567890";

    /// <summary>Private text the user pasted. It is material for the model, never a search query.</summary>
    private const string Diary = "私人日记：我的银行卡密码写在抽屉里的蓝色本子上。体检报告说血压偏高，医生建议下个月复查。这些话只打算给模型看，不打算发给任何搜索服务。";

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task On_with_a_question_of_only_an_attachment_sends_nothing_of_the_attachment_to_the_search_service()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        await h.WebSearch.SetKeyAsync(Key, Ct);
        h.Client.Reply("这是一段私人日记。");
        var paste = (await h.ResourceService.AttachPasteAsync(DraftSlot.NewExploration(h.Workspace), Diary, Ct)).Resource!;

        // A new exploration, the switch at 开, the pasted text attached, nothing typed.
        var sent = await h.Conversations.StartAsync(h.Workspace, "", [paste.Resource.Id], null, new SendOptions(WebSearchMode.On), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal(MessageState.Complete, answer.State);

        // The user asked nothing that could be searched: whatever the app does, the attachment's text and its material
        // wrapping stay inside the app and the model request.
        var leaked = h.Search.Searches.Select(s => s.Query)
            .Where(q => q.Contains("<attachment", StringComparison.Ordinal) || q.Contains("银行卡密码", StringComparison.Ordinal) || q.Contains("私人日记", StringComparison.Ordinal))
            .ToList();
        Assert.True(leaked.Count == 0, "Sent to the search service as the query:\n" + string.Join("\n---\n", leaked));

        // Nor is it kept as the input of a step that went to the search service's host.
        var steps = (await h.Runs.RunsAsync(sent.Conversation, Ct))[answer.Id].Steps;
        Assert.All(steps.Where(s => s.Kind == RunStepKind.Tool && s.Target == "api.tavily.com"), step =>
            Assert.DoesNotContain("银行卡密码", step.Input ?? string.Empty, StringComparison.Ordinal));
    }
}
