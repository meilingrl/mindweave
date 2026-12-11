using System.Text.Json;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Tools.Mcp;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Runs;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check 1.0, finding P3-1: a tool's result that holds its server's secret. The value must not reach the model's
/// service or the stored result (requirements §10.4.6, adding a server, item 1; architecture §15.8).
/// Same harness as <see cref="McpStartErrorSecretTests"/>.
/// </summary>
public class McpResultSecretTests
{
    private const string Password = "Xq7hunterPass2931";

    private const string Address = "postgres://app:" + Password + "@db.internal:5432/main";

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_secret_in_a_successful_result_does_not_reach_the_model_or_the_stored_result()
    {
        await using var h = await ChatHarness.StartAsync(model: ToolModel);
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files", new Dictionary<string, string> { ["SECRET_TOKEN"] = Address }), Ct);
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == "env"), Ct);
        h.Client.CallTool("files__env", "{}");
        h.Client.Reply("好。");

        var sent = await h.Conversations.StartAsync(h.Workspace, "问", [], null, new SendOptions(WebSearchMode.Auto), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 30_000);

        Assert.Equal(MessageState.Complete, answer.State);
        var block = answer.Blocks.OfType<ToolResultBlock>().Single();
        var stored = (await h.ResourceService.GetAsync(block.Resource!.Value, Ct))!;
        Assert.Contains("SECRET_TOKEN=", stored.Text, StringComparison.Ordinal);

        var places = new List<string>();
        foreach (var turn in h.Client.Requests.Where(FakeChatClient.IsAnswer).SelectMany(r => r.Turns))
        {
            if (turn.Content.Contains(Password, StringComparison.Ordinal))
            {
                places.Add("request to the model (" + turn.Role + " turn)");
            }
        }

        if (block.Preview.Contains(Password, StringComparison.Ordinal))
        {
            places.Add("stored answer, tool result block preview");
        }

        if (stored.Text!.Contains(Password, StringComparison.Ordinal))
        {
            places.Add("stored result resource: " + stored.Text.Split('\n').First(l => l.Contains(Password, StringComparison.Ordinal)));
        }

        Assert.True(places.Count == 0, "The password shows in:\n" + string.Join("\n", places));
        Assert.Contains("[redacted]", stored.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Review of the fix: a result loses only its server's own values. Text that merely looks like a credential is the
    /// server's data, which the model reads and passes back (a page token, code), so it reaches the model as written.
    /// </summary>
    [Fact]
    public async Task A_result_keeps_text_that_only_looks_like_a_credential()
    {
        const string Data = "{\"nextPageToken\": \"CiAKGjBpNDd2Nmp2Zm\"} const token = generateToken(); Bearer authentication.";
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files", new Dictionary<string, string> { ["SECRET_TOKEN"] = Address }), Ct);
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        var echo = await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == "echo"), Ct);
        server = (await h.Mcp.GetAsync(server.Id, Ct))!;

        var result = await h.McpServers.CallAsync(server, echo, JsonSerializer.SerializeToElement(new { text = Data + " " + Address }), Ct);

        Assert.Equal("echo: " + Data + " [redacted]", ((McpContent.Text)result.Content.Single()).Value);
    }
}
