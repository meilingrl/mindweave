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
/// Health check 0.7, finding P3-1: a local MCP server that cannot start and prints one of its secrets to standard error
/// before it exits. The secret must not reach the model's service, the stored answer, the step's error detail or the
/// server's error in Settings (requirements §10.4.6, adding a server, item 1; docs/design/mcp.md, decision M13).
/// Same harness as <see cref="McpRunFlowTests"/>: the real store, run loop, settings and MCP connection, the fake server as
/// a real process. Whether the SDK's error carries the server's standard error depends on which of its paths sees the exit
/// first, so the two tests through a question fail only some of the time without the fix; the one through 启动 fails every
/// time, and <c>SdkMcpConnectorTests</c> covers the same scrub over HTTP without a race.
/// </summary>
public class McpStartErrorSecretTests
{
    /// <summary>The value the neighbouring test uses. After "token=" it has a shape <c>Redaction</c> knows.</summary>
    private const string Token = "very-secret-token-value";

    /// <summary>A database address with a password: no shape <c>Redaction</c> knows, so only the known value can remove it.</summary>
    private const string Password = "Xq7hunterPass2931";

    private const string Address = "postgres://app:" + Password + "@db.internal:5432/main";

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Text(string value) => JsonSerializer.Serialize(new { text = value });

    /// <summary>A server with a secret in its environment that prints it to standard error and exits; its one tool is on.</summary>
    private static async Task<(ChatHarness H, McpServerConfig Server)> BrokenAsync(string secret)
    {
        var h = await ChatHarness.StartAsync(model: ToolModel);
        var server = await h.Mcp.AddAsync(
            FakeMcp.Command("broken", new Dictionary<string, string> { ["SECRET_TOKEN"] = secret }, "--stderr-secret", "--exit-at-start"),
            Ct);
        await h.Mcp.EnableToolAsync(server.Id, new McpToolInfo("echo", null, "回声", """{"type":"object"}""", ReadOnlyHint: true), Ct);
        return (h, server);
    }

    private static async Task<(SendOutcome Sent, Message Answer)> AskAsync(ChatHarness h, string question)
    {
        var sent = await h.Conversations.StartAsync(h.Workspace, question, [], null, new SendOptions(WebSearchMode.Auto), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return (sent, await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 30_000));
    }

    /// <summary>Every place of one failed call where <paramref name="secret"/> shows, with the text found there.</summary>
    private static async Task<List<string>> PlacesAsync(ChatHarness h, McpServerConfig server, SendOutcome sent, Message answer, string secret)
    {
        var places = new List<string>();
        foreach (var turn in h.Client.Requests.Where(FakeChatClient.IsAnswer).SelectMany(r => r.Turns))
        {
            if (turn.Content.Contains(secret, StringComparison.Ordinal))
            {
                places.Add("request to the model (" + turn.Role + " turn): " + turn.Content);
            }
        }

        foreach (var block in answer.Blocks.OfType<ToolResultBlock>())
        {
            if (block.Preview.Contains(secret, StringComparison.Ordinal))
            {
                places.Add("stored answer, tool result block: " + block.Preview);
            }
        }

        foreach (var step in (await h.Runs.RunsAsync(sent.Conversation, Ct))[answer.Id].Steps.Where(s => s.Kind == RunStepKind.Tool))
        {
            if (step.ErrorDetail?.Contains(secret, StringComparison.Ordinal) == true)
            {
                places.Add("stored step, error detail: " + step.ErrorDetail);
            }
        }

        if (h.McpServers.StatusOf(server.Id).Error?.ToString() is { } error && error.Contains(secret, StringComparison.Ordinal))
        {
            places.Add("Settings, the server's error: " + error);
        }

        return places;
    }

    /// <summary>The lines in Settings are clean (decision M13): the app knows the value and removes it there.</summary>
    private static async Task StandardErrorIsCleanAsync(ChatHarness h, McpServerConfig server, string secret)
    {
        await ChatHarness.UntilAsync(() => h.McpServers.StatusOf(server.Id).StandardError.Any(l => l.Contains("starting with", StringComparison.Ordinal)), 10_000);
        var lines = h.McpServers.StatusOf(server.Id).StandardError;
        Assert.DoesNotContain(lines, l => l.Contains(secret, StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("[redacted]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_token_printed_by_a_server_that_cannot_start_does_not_reach_the_model_or_the_stored_answer()
    {
        var (h, server) = await BrokenAsync(Token);
        await using var _ = h;
        h.Client.CallTool("broken__echo", Text("x"));
        h.Client.Reply("服务器坏了。");

        var (sent, answer) = await AskAsync(h, "问");

        // The state the finding starts from: the call failed because the server did not start, and the run went on.
        Assert.Equal(MessageState.Complete, answer.State);
        Assert.Equal(ToolResultStatus.Failed, answer.Blocks.OfType<ToolResultBlock>().Single().Status);
        await StandardErrorIsCleanAsync(h, server, Token);

        var places = await PlacesAsync(h, server, sent, answer, Token);
        Assert.True(places.Count == 0, "The token shows in:\n" + string.Join("\n---\n", places));
    }

    [Fact]
    public async Task A_database_password_printed_by_a_server_that_cannot_start_does_not_show_in_the_servers_error_in_settings()
    {
        var (h, server) = await BrokenAsync(Address);
        await using var _ = h;

        // 设置 › 工具 › MCP 服务器 › 启动.
        var thrown = await Assert.ThrowsAsync<McpServerException>(() => h.McpServers.StartAsync(server.Id, Ct));

        Assert.Equal(McpServerState.Failed, h.McpServers.StatusOf(server.Id).State);
        await StandardErrorIsCleanAsync(h, server, Password);
        var error = h.McpServers.StatusOf(server.Id).Error!.ToString();
        Assert.False(error.Contains(Password, StringComparison.Ordinal), "The server's error in Settings: " + error);
        Assert.False(thrown.Message.Contains(Password, StringComparison.Ordinal), "The exception of the start: " + thrown.Message);
    }

    [Fact]
    public async Task A_database_password_does_not_reach_the_model_again_from_the_kept_error_of_a_halted_server()
    {
        var (h, server) = await BrokenAsync(Address);
        await using var _ = h;

        // Five questions, five failed starts: the server is halted and its last error is kept.
        for (var n = 0; n < McpOptionsDefaults.MaxExits; n++)
        {
            h.Client.CallTool("broken__echo", Text("x"));
            h.Client.Reply("服务器坏了。");
            await AskAsync(h, "问 " + n);
        }

        Assert.Equal(McpServerState.Halted, h.McpServers.StatusOf(server.Id).State);
        var before = h.Client.Requests.Count;
        h.Client.CallTool("broken__echo", Text("x"));
        h.Client.Reply("还是坏的。");

        var (_, answer) = await AskAsync(h, "再问");

        // No new start: the refusal carries the kept error.
        var result = answer.Blocks.OfType<ToolResultBlock>().Single();
        Assert.Equal(ToolResultStatus.Failed, result.Status);
        Assert.Contains("已停止自动重启", result.Preview, StringComparison.Ordinal);
        var sentNow = h.Client.Requests.Skip(before).Where(FakeChatClient.IsAnswer).SelectMany(r => r.Turns).Where(t => t.Content.Contains(Password, StringComparison.Ordinal)).Select(t => t.Content).ToList();
        Assert.True(sentNow.Count == 0, "Sent to the model after the halt:\n" + string.Join("\n---\n", sentNow));
    }

    private static class McpOptionsDefaults
    {
        public static int MaxExits => ChatHarness.TestMcpOptions.MaxExits;
    }
}
