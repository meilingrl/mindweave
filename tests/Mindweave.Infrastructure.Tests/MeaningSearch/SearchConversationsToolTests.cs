using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.MeaningSearch;

/// <summary>
/// 检索会话 (requirements §10.11.3, item 7; design ask-anywhere.md §7, first increment step 3): the model searches the
/// questions and answers of the workspace's other conversations, by keyword and by meaning; what it already has is left
/// out; a cited passage is material whose target is the message's place.
/// </summary>
public class SearchConversationsToolTests
{
    private const string Local = "http://localhost:11434/v1";

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Query(string q) => JsonSerializer.Serialize(new { query = q });

    private static async Task<(ConversationId Conversation, MessageId Answer)> AskAsync(ChatHarness h, string question, string answer, ConversationId? into = null)
    {
        h.Client.Reply(answer);
        var sent = into is { } id ? await h.Conversations.AskAsync(id, question, Ct) : await h.Conversations.StartAsync(h.Workspace, question, Ct);
        await h.WaitForAnswerAsync(sent.Answer!.Value);
        await h.TitleEndedAsync(sent.Conversation);
        return (sent.Conversation, sent.Answer!.Value);
    }

    /// <summary>Asks <paramref name="question"/> while the model searches conversations for <paramref name="query"/>; the tool's result text.</summary>
    private static async Task<(Message Answer, string Result)> SearchAsync(ChatHarness h, string question, string query, string reply, ConversationId? into = null)
    {
        h.Client.CallTool(SearchConversationsTool.ToolName, Query(query));
        h.Client.Reply(reply);
        var sent = into is { } id ? await h.Conversations.AskAsync(id, question, Ct) : await h.Conversations.StartAsync(h.Workspace, question, Ct);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal(MessageState.Complete, answer.State);
        var result = answer.Blocks.OfType<ToolResultBlock>().Single();
        return (answer, (await h.ResourceService.GetAsync(result.Resource!.Value, Ct))!.Text!);
    }

    [Fact]
    public async Task An_answer_of_another_conversation_is_found_numbered_and_cited_at_its_message()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var (earlier, rocket) = await AskAsync(h, "火箭号跑多快？", "火箭号在雨山试验中跑出了约 47 公里的时速。");

        var (answer, result) = await SearchAsync(h, "我以前问过火箭号的速度吗？", "时速", "你以前问过：火箭号的时速约 47 公里[1]。");

        Assert.Contains(SearchConversationsTool.ToolName, h.Client.Requests.Where(FakeChatClient.IsAnswer).Last(r => r.HasTools).Tools!.Select(t => t.Name));
        Assert.Contains($"[1] {FakeChatClient.DefaultTitle} · 回答（会话 {earlier}）", result, StringComparison.Ordinal);
        Assert.Contains("47 公里的时速", result, StringComparison.Ordinal);

        var citation = Assert.Single(ContentBlocks.CitationsOf(answer.Blocks));
        Assert.Equal((CitationKind.Material, FakeChatClient.DefaultTitle), (citation.Kind, citation.Title));
        var place = MessagePlace.Parse(citation.Target)!.Value;
        Assert.Equal((earlier, rocket), (place.Conversation, place.Message));
        var text = (await h.GetMessageAsync(rocket))!.Text;
        Assert.Contains("时速", text[place.Start..place.End], StringComparison.Ordinal);
        Assert.StartsWith("[1]", result[citation.Start..citation.End], StringComparison.Ordinal);

        // The step names the passage too, by its number and conversation, at the same place.
        var finding = Assert.Single(answer.Blocks.OfType<ToolResultBlock>().Single().Findings!);
        Assert.Equal(new ToolFinding(ToolFindingKind.ResourcePart, citation.Target!, FakeChatClient.DefaultTitle, 1), finding);

        // As stored and read back.
        Assert.Equal(citation, Assert.Single(ContentBlocks.CitationsOf((await h.GetMessageAsync(answer.Id))!.Blocks)));
    }

    [Fact]
    public async Task What_the_model_already_has_is_left_out_this_conversation_and_what_a_branch_carries()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var (first, firstAnswer) = await AskAsync(h, "火箭号跑多快？", "火箭号的时速约 47 公里。");
        var (other, _) = await AskAsync(h, "旅客列车跑多快？", "早期旅客列车的时速约 27 公里。");

        // Asked again in the first conversation: only the other one's answer is found.
        var (_, again) = await SearchAsync(h, "还有别的吗？", "时速", "还有旅客列车[1]。", into: first);
        Assert.Contains($"（会话 {other}）", again, StringComparison.Ordinal);
        Assert.DoesNotContain($"（会话 {first}）", again, StringComparison.Ordinal);

        // A branch of the first conversation carries its question and answer: they are not found again from there.
        var source = (await h.GetMessageAsync(firstAnswer))!;
        var branch = (await h.Conversations.CreateBranchAsync(first, BranchFlowTests.Selection(source, source.Text[..2]), Ct)).Child;
        var (_, fromBranch) = await SearchAsync(h, "火箭号这么快吗？", "时速", "是的。", into: branch);
        Assert.DoesNotContain($"（会话 {first}）", fromBranch, StringComparison.Ordinal);
        Assert.Contains($"（会话 {other}）", fromBranch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_one_conversation_in_the_workspace_it_is_not_offered()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);

        await AskAsync(h, "火箭号跑多快？", "约 47 公里。");

        Assert.All(h.Client.Requests.Where(FakeChatClient.IsAnswer), r => Assert.DoesNotContain(r.Tools ?? [], t => t.Name == SearchConversationsTool.ToolName));
    }

    [Fact]
    public async Task An_answer_found_by_meaning_alone_comes_with_the_note_that_meaning_was_used()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var (earlier, cat) = await AskAsync(h, "说说生活", "小猫在窗台上晒太阳。");
        await AskAsync(h, "明天会怎样？", "明天会下雨。");
        var (saved, _) = await h.Models.SaveAsync(new ModelSettingsInput("Embed", Local, "bge-m3", null) { Kind = ModelKind.Embedding }, ModelTarget.NewConnection, Ct);
        await h.Models.SetEmbeddingAsync(saved.ModelConfigId, Ct);
        Assert.Null(await h.MeaningIndex.BuildAsync(Ct));

        var (answer, result) = await SearchAsync(h, "我以前聊过宠物吗？", "kitten", "聊过小猫[1]。");

        Assert.Contains($"（会话 {earlier}）", result, StringComparison.Ordinal);
        Assert.Contains("小猫在窗台上晒太阳", result, StringComparison.Ordinal);
        var step = answer.Blocks.OfType<ToolResultBlock>().Single();
        Assert.EndsWith(" · 按关键词与语义", step.Detail, StringComparison.Ordinal);
        Assert.Equal(cat, MessagePlace.Parse(Assert.Single(ContentBlocks.CitationsOf(answer.Blocks)).Target)!.Value.Message);
    }

    [Theory]
    [InlineData("summary-node-id")]
    [InlineData(null)]
    [InlineData("a/b/1-2")]
    [InlineData("00000000-0000-0000-0000-000000000001/00000000-0000-0000-0000-000000000002/5-3")]
    public void A_target_that_names_no_message_is_no_place(string? target) => Assert.Null(MessagePlace.Parse(target));

    [Fact]
    public void A_place_reads_back_as_written()
    {
        var place = new MessagePlace(ConversationId.New(), MessageId.New(), 3, 40);

        Assert.Equal(place, MessagePlace.Parse(place.ToString()));
    }
}
