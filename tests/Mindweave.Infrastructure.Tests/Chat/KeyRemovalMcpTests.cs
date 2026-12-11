using System.Text.Json;
using Mindweave.Application.Credentials;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Tools.Mcp;
using Mindweave.FakeMcpServer;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check 0.7, finding P3-4: after “移除所有密钥” a connected MCP server no longer works with the removed secret: it is
/// stopped, and starting it again finds its secrets missing.
/// </summary>
public class KeyRemovalMcpTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JsonElement NoArguments => JsonSerializer.SerializeToElement(new { });

    /// <summary>The line of the env tool's result for a server that holds its TOKEN.</summary>
    private static string HeldSecret => "TOKEN=" + Redaction.Mask;

    /// <summary>A local command started with a secret in its environment: after the removal it is not connected and a call is refused.</summary>
    [Fact]
    public async Task Removing_all_keys_ends_a_connected_local_server_that_holds_a_secret()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files", new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        var env = await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == "env"), Ct);
        server = (await h.Mcp.GetAsync(server.Id, Ct))!;
        var before = await h.McpServers.CallAsync(server, env, NoArguments, Ct);

        // The process holds the secret: a result shows it masked (P3-1 of the 1.0 health check), so the mask is the proof.
        Assert.Contains(HeldSecret, ((McpContent.Text)before.Content[0]).Value, StringComparison.Ordinal);

        var removed = await h.Get<KeyRemovalService>().RemoveAllAsync(Ct);

        // The removal itself did what it says: no item is left, and the server's secrets read as missing.
        Assert.Equal(0, removed.Left);
        Assert.Empty(h.Credentials.Items);
        var missing = await Assert.ThrowsAsync<McpServerException>(() => h.Mcp.ReadSecretsAsync(server, Ct));
        Assert.Equal(McpServerSettings.SecretsMissing, missing.Text);

        // What the user should get: the server no longer runs with the removed secret.
        var state = h.McpServers.StatusOf(server.Id).State;
        string? after = null;
        Exception? refused = null;
        try
        {
            after = ((McpContent.Text)(await h.McpServers.CallAsync(server, env, NoArguments, Ct)).Content[0]).Value;
        }
        catch (McpServerException ex)
        {
            refused = ex;
        }

        Assert.Multiple(
            () => Assert.NotEqual(McpServerState.Connected, state),
            () => Assert.True(refused is not null, "A tool call after the removal succeeded."),
            () => Assert.False(
                after?.Contains(HeldSecret, StringComparison.Ordinal) ?? false,
                "The server process still has the removed secret in its environment and answered a call with it."));
    }

    /// <summary>An address with a secret header: after the removal no request carries the header.</summary>
    [Fact]
    public async Task Removing_all_keys_ends_a_connected_address_that_sends_a_secret_header()
    {
        await using var h = await ChatHarness.StartAsync();
        await using var http = new FakeHttpServer(requiredHeader: ("Authorization", "Bearer fixed-key-123456"));
        var server = await h.Mcp.AddAsync(
            new McpServerDraft("remote", McpServerKind.Http, Url: http.Url.AbsoluteUri, HeaderName: "Authorization", HeaderValue: "Bearer fixed-key-123456"), Ct);
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        var echo = await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == "echo"), Ct);
        server = (await h.Mcp.GetAsync(server.Id, Ct))!;

        var removed = await h.Get<KeyRemovalService>().RemoveAllAsync(Ct);

        Assert.Equal(0, removed.Left);
        Assert.Empty(h.Credentials.Items);
        int requestsBefore;
        lock (http.Server.Headers)
        {
            requestsBefore = http.Server.Headers.Count;
        }

        var state = h.McpServers.StatusOf(server.Id).State;
        string? after = null;
        try
        {
            after = ((McpContent.Text)(await h.McpServers.CallAsync(server, echo, JsonSerializer.SerializeToElement(new { text = "还在吗" }), Ct)).Content[0]).Value;
        }
        catch (McpServerException)
        {
        }

        List<IReadOnlyDictionary<string, string>> later;
        lock (http.Server.Headers)
        {
            later = [.. http.Server.Headers.Skip(requestsBefore)];
        }

        Assert.Multiple(
            () => Assert.NotEqual(McpServerState.Connected, state),
            () => Assert.Null(after),
            () => Assert.DoesNotContain(later, r => r.TryGetValue("Authorization", out var value) && value == "Bearer fixed-key-123456"));
    }

    /// <summary>A locked key store stops the removal before anything changes: a connected server keeps running.</summary>
    [Fact]
    public async Task Removing_all_keys_with_a_locked_store_leaves_a_connected_server_running()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files", new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        await h.McpServers.StartAsync(server.Id, Ct);
        h.Credentials.Unavailable = true;

        await Assert.ThrowsAsync<CredentialUnavailableException>(() => h.Get<KeyRemovalService>().RemoveAllAsync(Ct));

        Assert.Equal(McpServerState.Connected, h.McpServers.StatusOf(server.Id).State);
    }
}
