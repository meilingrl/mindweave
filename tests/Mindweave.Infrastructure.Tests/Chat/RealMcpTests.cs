using System.Diagnostics;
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
/// Third-party servers that are not the fake one (docs/design/mcp.md §5 items 1, 2 and 4), with the app's own timings
/// (decision M11: 30 s to start, 60 s a call). Opt-in, they need the network: <c>MINDWEAVE_REAL_MCP=1 dotnet test
/// tests/Mindweave.Infrastructure.Tests --filter "FullyQualifiedName~RealMcpTests"</c>. The server checks are free (npm
/// and a public server); the one with a real model also needs a profile: <c>MINDWEAVE_REAL_MCP=1 scripts/real-api.sh test
/// &lt;profile&gt; RealMcpTests</c>. What each saw is reported, and appended to the file <c>MINDWEAVE_REAL_REPORT</c> names.
/// </summary>
[Trait("Category", "RealApi")]
public class RealMcpTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_URL");
    private static readonly string? Model = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_MODEL");
    private static readonly string? Key = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_API_KEY");

    /// <summary>
    /// A public server that needs no login, on Streamable HTTP (reachable 2026-12-07). Its old SSE endpoint answers 410
    /// Gone since SSE was deprecated, and no public SSE server was found, so the SSE fallback has no real check.
    /// </summary>
    private const string RemoteHttp = "https://mcp.deepwiki.com/mcp";

    private static readonly McpOptions AppTimings = new();

    private static readonly ModelSettingsInput FakeToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void Gate() =>
        Assert.SkipWhen(Environment.GetEnvironmentVariable("MINDWEAVE_REAL_MCP") != "1", "Set MINDWEAVE_REAL_MCP=1: these start real servers from npm or the network.");

    /// <summary>
    /// The first <c>npx</c> download, from an empty npm cache, within the app's 30-second start limit; then a call through a
    /// run. The cache is the server's own variable, as a user would set it, so the user's own cache is not touched.
    /// </summary>
    [Fact]
    public async Task Server_everything_starts_from_an_empty_npm_cache_within_the_start_limit_and_answers_a_call()
    {
        Gate();
        using var cache = new TempDataDirectory();
        await using var h = await ChatHarness.StartAsync(model: FakeToolModel, mcpOptions: AppTimings);
        var server = await h.Mcp.AddAsync(Npx("everything", "@modelcontextprotocol/server-everything", cache.Paths.DataDirectory), Ct);

        var cold = Stopwatch.StartNew();
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        cold.Stop();
        await h.McpServers.StopAsync(server.Id);
        var warm = Stopwatch.StartNew();
        tools = await h.McpServers.StartAsync(server.Id, Ct);
        warm.Stop();

        Report($"server-everything: cold start {cold.Elapsed.TotalSeconds:0.0} s, warm {warm.Elapsed.TotalSeconds:0.0} s; {tools.Count} tools: {Describe(tools)}");
        var echo = await EnableAsync(h, server, tools, "echo", ToolRisk.LocalRead);
        h.Client.CallTool(echo.ModelName, JsonSerializer.Serialize(new { message = "你好 Mindweave" }));
        h.Client.Reply("它回显了。");
        var answer = await AskAsync(h, "回显一句话");

        Assert.Equal(MessageState.Complete, answer.State);
        var result = answer.Blocks.OfType<ToolResultBlock>().Single();
        Report($"server-everything echo: {result.Status}, '{Short(result.Preview)}'");
        Assert.Equal(ToolResultStatus.Succeeded, result.Status);
        Assert.Contains("你好 Mindweave", result.Preview, StringComparison.Ordinal);
    }

    /// <summary>The filesystem server on a folder of its own: it lists its tools and reads a file there.</summary>
    [Fact]
    public async Task Server_filesystem_reads_a_file_in_its_folder()
    {
        Gate();
        using var shared = new TempDataDirectory();
        var folder = Path.Combine(shared.Paths.DataDirectory, "notes");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "bridge.txt"), "白鹭村的石桥有七个桥孔。", Ct);
        await using var h = await ChatHarness.StartAsync(model: FakeToolModel, mcpOptions: AppTimings);
        var draft = Npx("files", "@modelcontextprotocol/server-filesystem", null) with { Arguments = ["-y", "@modelcontextprotocol/server-filesystem", folder] };
        var server = await h.Mcp.AddAsync(draft, Ct);

        var started = Stopwatch.StartNew();
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        Report($"server-filesystem: start {started.Elapsed.TotalSeconds:0.0} s; {tools.Count} tools: {Describe(tools)}");
        var read = tools.Any(t => t.Name == "read_text_file") ? "read_text_file" : "read_file";
        var setting = await EnableAsync(h, server, tools, read, null);
        h.Client.CallTool(setting.ModelName, JsonSerializer.Serialize(new { path = Path.Combine(folder, "bridge.txt") }));
        h.Client.Reply("七个桥孔。");
        var answer = await AskAsync(h, "读一下笔记");

        var result = answer.Blocks.OfType<ToolResultBlock>().Single();
        Report($"server-filesystem {read} (default risk {setting.DefaultRisk}): {result.Status}, '{Short(result.Preview)}'");
        Assert.Equal(MessageState.Complete, answer.State);
        Assert.Contains("七个桥孔", result.Preview, StringComparison.Ordinal);
    }

    /// <summary>A remote server on Streamable HTTP (M14).</summary>
    [Fact]
    public async Task A_remote_server_lists_its_tools_and_answers_a_call()
    {
        Gate();
        const string url = RemoteHttp;
        await using var h = await ChatHarness.StartAsync(model: FakeToolModel, mcpOptions: AppTimings);
        var server = await h.Mcp.AddAsync(new McpServerDraft("deepwiki", McpServerKind.Http, Url: url), Ct);

        var started = Stopwatch.StartNew();
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        Report($"remote {url}: start {started.Elapsed.TotalSeconds:0.0} s; {tools.Count} tools: {Describe(tools)}");
        var structure = await EnableAsync(h, server, tools, "read_wiki_structure", ToolRisk.NetworkRead);
        h.Client.CallTool(structure.ModelName, JsonSerializer.Serialize(new { repoName = "modelcontextprotocol/csharp-sdk" }));
        h.Client.Reply("有目录。");
        var answer = await AskAsync(h, "看看这个仓库的文档目录");

        var result = answer.Blocks.OfType<ToolResultBlock>().Single();
        Report($"remote {url} read_wiki_structure: {result.Status}, '{Short(result.Preview)}'");
        Assert.Equal(MessageState.Complete, answer.State);
        Assert.Equal(ToolResultStatus.Succeeded, result.Status);
    }

    /// <summary>
    /// A real model with a real server (mcp.md §5 item 4): it calls the read-only tool by the prefixed name it was given,
    /// and when the user denies a side-effect call it goes on to answer instead of asking again and again.
    /// </summary>
    [Fact]
    public async Task A_real_model_uses_the_prefixed_names_and_answers_after_a_denial()
    {
        Gate();
        Assert.SkipWhen(Key is null || Url is null || Model is null, "Run through scripts/real-api.sh test <profile> RealMcpTests.");
        var client = new Infrastructure.Ai.ChatCompletionsClient(new HttpClient(Infrastructure.Ai.ChatCompletionsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan }, new Infrastructure.Ai.ChatClientOptions());
        await using var h = await ChatHarness.StartAsync(
            client: client,
            mcpOptions: AppTimings,
            model: new ModelSettingsInput("real", Url!, Model!, Key!, Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true }));
        var server = await h.Mcp.AddAsync(Npx("everything", "@modelcontextprotocol/server-everything", null), Ct);
        var tools = await h.McpServers.StartAsync(server.Id, Ct);
        var echo = await EnableAsync(h, server, tools, "echo", ToolRisk.LocalRead);
        var sum = tools.FirstOrDefault(t => t.Name is "get-sum" or "add")?.Name ?? throw new InvalidOperationException($"No sum tool: {Describe(tools)}");
        var add = await EnableAsync(h, server, tools, sum, ToolRisk.SideEffect);

        var sent = await h.Conversations.StartAsync(h.Workspace, $"请先用回显工具回显“你好，Mindweave”，再用加法工具算 17 加 25，告诉我两个结果。", [], null, new SendOptions(WebSearchMode.Off), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var cards = new List<PendingApproval>();
        var deadline = DateTime.UtcNow.AddMinutes(4);
        Message answer;
        while (true)
        {
            answer = (await h.GetMessageAsync(sent.Answer!.Value))!;
            if (answer.IsFinished || DateTime.UtcNow > deadline)
            {
                break;
            }

            if (h.Conversations.Observe(sent.Answer!.Value)?.Snapshot().PendingApproval is { } card && cards.All(c => c.CallId != card.CallId))
            {
                cards.Add(card);
                h.Conversations.DecideApproval(sent.Answer!.Value, card.CallId, allow: false);
            }

            await Task.Delay(100, Ct);
        }

        var calls = answer.Blocks.OfType<ToolCallBlock>().ToList();
        var results = answer.Blocks.OfType<ToolResultBlock>().ToList();
        Report($"real model with server-everything: {answer.State}; offered {echo.ModelName}, {add.ModelName}; calls {string.Join(", ", calls.Select(c => c.Tool))}; " +
            $"results {string.Join(", ", results.Select(r => r.Status))}; cards {cards.Count} ({string.Join(", ", cards.Select(c => c.Tool))}), all denied; answer '{Short(answer.Text, 400)}'");
        Assert.Equal(MessageState.Complete, answer.State);
        Assert.All(calls, c => Assert.Contains(c.Tool, new[] { echo.ModelName, add.ModelName }));
        Assert.Contains(calls, c => c.Tool == echo.ModelName);
        Assert.NotEmpty(cards);
        Assert.Contains("你好，Mindweave", answer.Text, StringComparison.Ordinal);
    }

    private static McpServerDraft Npx(string name, string package, string? npmCache) =>
        new(name, McpServerKind.Command, "npx", ["-y", package], npmCache is null ? null : new Dictionary<string, string> { ["npm_config_cache"] = npmCache });

    private static async Task<McpToolSetting> EnableAsync(ChatHarness h, McpServerConfig server, IReadOnlyList<McpToolInfo> tools, string name, ToolRisk? risk)
    {
        var setting = await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == name), Ct);
        if (risk is { } chosen && chosen != setting.DefaultRisk)
        {
            await h.Mcp.SetRiskAsync(server.Id, name, chosen, Ct);
        }

        return setting;
    }

    private static async Task<Message> AskAsync(ChatHarness h, string question)
    {
        var sent = await h.Conversations.StartAsync(h.Workspace, question, [], null, new SendOptions(WebSearchMode.Auto), Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        return await h.WaitForAnswerAsync(sent.Answer!.Value, timeoutMs: 120_000);
    }

    private static string Describe(IReadOnlyList<McpToolInfo> tools) =>
        string.Join(", ", tools.Select(t => $"{t.Name}{(t.ReadOnlyHint == true ? " (read-only)" : string.Empty)}"));

    private static string Short(string text, int length = 160) =>
        (text.Length <= length ? text : text[..length] + "…").ReplaceLineEndings(" ");

    private static void Report(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }
}
