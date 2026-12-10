using System.Diagnostics;
using System.Globalization;
using Mindweave.Application.Tools.Mcp;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Tools;

/// <summary>
/// 设置 › 工具 › MCP 服务器 and the servers' lifecycle (requirements §10.4.6, docs/design/mcp.md M2–M6, M9, M11): what the
/// confirmation shows and refuses, names, one start at a time, repeated exits, and every process ended when the app quits.
/// </summary>
public class McpServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_confirmation_shows_the_full_command_line_the_folder_and_only_the_names_of_the_environment()
    {
        await using var h = await ChatHarness.StartAsync();
        var draft = new McpServerDraft("文件", McpServerKind.Command, "npx", ["-y", "@modelcontextprotocol/server-filesystem", "/Users/me/notes"], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" });

        var preview = h.Mcp.Preview(draft);

        Assert.True(preview.CanAdd);
        Assert.Equal("npx", preview.Command);
        Assert.Equal(["-y", "@modelcontextprotocol/server-filesystem", "/Users/me/notes"], preview.Arguments);
        Assert.Equal(["TOKEN"], preview.EnvironmentNames);
        Assert.Equal(Path.Combine(h.DataDirectory, "mcp", draft.Id), preview.WorkingDirectory);

        var added = await h.Mcp.AddAsync(draft, Ct);
        Assert.Equal(("文件", "mcp", McpServerKind.Command), (added.Name, added.Slug, added.Kind));
        Assert.Equal(McpServerState.NotStarted, h.McpServers.StatusOf(added.Id).State);
        Assert.False(Directory.Exists(preview.WorkingDirectory));
    }

    [Fact]
    public async Task Spaces_around_an_argument_line_are_dropped_and_blank_lines_ignored()
    {
        await using var h = await ChatHarness.StartAsync();
        var draft = new McpServerDraft("文件", McpServerKind.Command, " npx ", ["-y ", "  @scope/server  ", "   ", "/Users/me/my notes"]);

        var preview = h.Mcp.Preview(draft);
        var added = await h.Mcp.AddAsync(draft, Ct);

        Assert.Equal("npx", preview.Command);
        Assert.Equal(["-y", "@scope/server", "/Users/me/my notes"], preview.Arguments);
        Assert.Equal(["-y", "@scope/server", "/Users/me/my notes"], added.Arguments);
    }

    [Theory]
    [InlineData("", McpServerKind.Command, "npx", null, null, null, "名称")]
    [InlineData("a", McpServerKind.Command, " ", null, null, null, "命令")]
    [InlineData("a", McpServerKind.Http, null, "ftp://x.example", null, null, "http")]
    [InlineData("a", McpServerKind.Http, null, "https://user:pw@x.example/mcp", null, null, "用户名")]
    [InlineData("a", McpServerKind.Http, null, "https://x.example/mcp", "Bad Header", "v", "不合法")]
    [InlineData("a", McpServerKind.Http, null, "https://x.example/mcp", "Authorization", null, "值")]
    public async Task A_draft_that_cannot_run_is_refused_with_the_reason(string name, McpServerKind kind, string? command, string? url, string? header, string? value, string problem)
    {
        await using var h = await ChatHarness.StartAsync();
        var draft = new McpServerDraft(name, kind, command, [], null, url, header, value);

        var preview = h.Mcp.Preview(draft);

        Assert.False(preview.CanAdd);
        Assert.Contains(problem, preview.Problem?.ToString(), StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Mcp.AddAsync(draft, Ct));
    }

    /// <summary>
    /// Health check 0.7, finding P3-3: a header for a plain http address off this computer crosses the network unencrypted.
    /// Plain http stays allowed (a server on a home network often has no certificate), and the confirmation says so.
    /// </summary>
    [Theory]
    [InlineData("http://192.168.1.20:8080/mcp", "Authorization", true)]
    [InlineData("http://mcp.example.com/v1", "X-Api-Key", true)]
    [InlineData("https://192.168.1.20:8443/mcp", "Authorization", false)]
    [InlineData("http://127.0.0.1:8080/mcp", "Authorization", false)]
    [InlineData("http://localhost:8080/mcp", "Authorization", false)]
    [InlineData("http://[::1]:8080/mcp", "Authorization", false)]
    [InlineData("http://192.168.1.20:8080/mcp", null, false)]
    public async Task A_header_for_a_plain_http_address_off_this_computer_is_flagged_at_the_confirmation(string url, string? header, bool flagged)
    {
        await using var h = await ChatHarness.StartAsync();
        var draft = new McpServerDraft("Home server", McpServerKind.Http, Url: url, HeaderName: header, HeaderValue: header is null ? null : "Bearer plain-secret-0123456789");

        var preview = h.Mcp.Preview(draft);

        Assert.True(preview.CanAdd);
        Assert.Equal(flagged, preview.HeaderInPlainText);
    }

    [Fact]
    public async Task An_address_shows_the_address_and_the_headers_name_and_keeps_the_value_secret()
    {
        await using var h = await ChatHarness.StartAsync();
        var draft = new McpServerDraft("Remote API", McpServerKind.Http, Url: "https://mcp.example.com/v1", HeaderName: "Authorization", HeaderValue: "Bearer abcdefgh-123");

        var preview = h.Mcp.Preview(draft);
        var added = await h.Mcp.AddAsync(draft, Ct);

        Assert.Equal((new Uri("https://mcp.example.com/v1"), "Authorization"), (preview.Url, preview.HeaderName));
        Assert.Equal("remote_api", added.Slug);
        Assert.DoesNotContain("abcdefgh-123", await h.Preferences.GetAsync(McpServerSettings.Key, Ct), StringComparison.Ordinal);
        Assert.Equal("Bearer abcdefgh-123", (await h.Mcp.ReadSecretsAsync(added, Ct)).HeaderValue);
    }

    [Theory]
    [InlineData("GitHub Tools", "github_tools")]
    [InlineData("文件系统", "mcp")]
    [InlineData("a very long server name indeed", "a_very_long_serv")]
    [InlineData("--x--", "x")]
    public void Short_names_take_the_ascii_letters_and_digits(string name, string slug) =>
        Assert.Equal(slug, McpNames.Slug(name, []));

    [Fact]
    public void Names_are_unique_valid_and_at_most_64_characters()
    {
        Assert.Equal("files2", McpNames.Slug("files", ["files"]));
        Assert.Equal("files__read_file", McpNames.ToolName("files", "read.file", []));
        var taken = McpNames.ToolName("files", "echo", ["files__echo"]);
        Assert.StartsWith("files__echo_", taken, StringComparison.Ordinal);
        var longName = McpNames.ToolName("files", new string('x', 100), []);
        Assert.True(longName.Length <= McpNames.MaxName);
        Assert.Matches("^[A-Za-z0-9_-]+$", longName);
        Assert.Matches("^[A-Za-z0-9_-]+$", McpNames.ToolName("mcp", "读取 文件", []));
    }

    [Fact]
    public async Task A_tools_risk_comes_from_its_hints_when_enabled_and_the_users_choice_is_kept()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files"), Ct);
        var readOnly = new McpToolInfo("read", null, "读", """{"type":"object"}""", ReadOnlyHint: true);
        var unknown = new McpToolInfo("write", null, "写", """{"type":"object"}""");

        Assert.Equal(ToolRisk.NetworkRead, (await h.Mcp.EnableToolAsync(server.Id, readOnly, Ct)).Risk);
        Assert.Equal(ToolRisk.SideEffect, (await h.Mcp.EnableToolAsync(server.Id, unknown, Ct)).Risk);
        await h.Mcp.SetRiskAsync(server.Id, "read", ToolRisk.LocalRead, Ct);
        Assert.Equal(ToolRisk.LocalRead, (await h.Mcp.GetAsync(server.Id, Ct))!.Tool("read")!.Risk);

        // Turned off and on again: the user's choice is forgotten with the setting; the name stays the same shape.
        await h.Mcp.DisableToolAsync(server.Id, "read", Ct);
        Assert.Null((await h.Mcp.GetAsync(server.Id, Ct))!.Tool("read"));
        Assert.Equal(("files__read", ToolRisk.NetworkRead), ((await h.Mcp.EnableToolAsync(server.Id, readOnly, Ct)).ModelName, ToolRisk.NetworkRead));
    }

    /// <summary>
    /// Health check 1.0, C2-1: the saved list names kinds and risks by words of its own, as every build so far wrote them, so a
    /// renamed member cannot make every saved server read as none (and the list be overwritten at the next add).
    /// </summary>
    [Fact]
    public async Task The_saved_server_list_reads_and_writes_its_kinds_and_risks_by_fixed_words()
    {
        const string stored = """[{"id":"s1","name":"Files","slug":"files","kind":"command","command":"npx","arguments":["-y","server"],"environment":["TOKEN"],"credential":"mcp/s1/ref","tools":[{"name":"read","modelName":"files__read","description":"Reads","schema":"{}","readOnly":true,"hash":"h1","defaultRisk":"localRead","risk":"sideEffect","enabled":true},{"name":"fetch","modelName":"files__fetch","schema":"{}","hash":"h2","defaultRisk":"networkRead","enabled":true}]},{"id":"s2","name":"Remote","slug":"remote","kind":"http","arguments":[],"environment":[],"url":"https://mcp.example.com/v1","header":"Authorization","tools":[{"name":"write","modelName":"remote__write","schema":"{}","hash":"h3","defaultRisk":"sideEffect","risk":"localRead","enabled":false,"disabledReason":"Gone."}]}]""";
        await using var h = await ChatHarness.StartAsync();
        await h.Preferences.SetAsync(McpServerSettings.Key, stored, Ct);

        var servers = await h.Mcp.ListAsync(Ct);

        Assert.Equal([McpServerKind.Command, McpServerKind.Http], servers.Select(s => s.Kind));
        Assert.Equal(
            [(ToolRisk.LocalRead, (ToolRisk?)ToolRisk.SideEffect), (ToolRisk.NetworkRead, null), (ToolRisk.SideEffect, ToolRisk.LocalRead)],
            servers.SelectMany(s => s.Tools).Select(t => (t.DefaultRisk, t.ChosenRisk)));

        // A change that leaves every value as it was writes the list again: the same text.
        await h.Mcp.SetRiskAsync("s1", "read", ToolRisk.SideEffect, Ct);
        Assert.Equal(stored, await h.Preferences.GetAsync(McpServerSettings.Key, Ct));
    }

    [Fact]
    public async Task Starting_twice_at_once_starts_one_process()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("files", flags: "--pid-file"), Ct);

        var both = await Task.WhenAll(h.McpServers.StartAsync(server.Id, Ct), h.McpServers.StartAsync(server.Id, Ct));

        Assert.Equal(both[0].Count, both[1].Count);
        Assert.Single(Directory.GetFiles(Path.Combine(h.DataDirectory, "mcp", server.Id), "pid.txt"));
    }

    [Fact]
    public async Task After_five_failed_starts_the_server_is_halted_until_started_by_hand()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("broken", flags: "--exit-at-start"), Ct);
        var tool = await h.Mcp.EnableToolAsync(server.Id, new McpToolInfo("echo", null, "回声", """{"type":"object"}""", ReadOnlyHint: true), Ct);
        server = (await h.Mcp.GetAsync(server.Id, Ct))!;

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<McpServerException>(() => h.McpServers.VerifyAsync(server, tool, Ct));
        }

        var status = h.McpServers.StatusOf(server.Id);
        Assert.Equal(McpServerState.Halted, status.State);
        Assert.Contains("已停止自动重启", status.Error?.ToString(), StringComparison.Ordinal);
        var refused = await Assert.ThrowsAsync<McpServerException>(() => h.McpServers.VerifyAsync(server, tool, Ct));
        Assert.Contains("已停止自动重启", refused.Message, StringComparison.Ordinal);

        // 启动 by hand tries again (and fails again, but no longer refuses at once).
        await Assert.ThrowsAsync<McpServerException>(() => h.McpServers.StartAsync(server.Id, Ct));
        Assert.Equal(McpServerState.Failed, h.McpServers.StatusOf(server.Id).State);
    }

    [Fact]
    public async Task A_server_that_never_answers_the_handshake_times_out()
    {
        await using var h = await ChatHarness.StartAsync();
        await using var manager = new McpServerManager(
            new Infrastructure.Tools.Mcp.SdkMcpConnector(h.Paths), h.Mcp,
            new McpOptions { CommandStartTimeout = TimeSpan.FromSeconds(2) }, new Application.SystemClock(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<McpServerManager>.Instance);
        var server = await h.Mcp.AddAsync(FakeMcp.Command("silent", flags: ["--no-handshake", "--pid-file"]), Ct);

        var ex = await Assert.ThrowsAsync<McpServerException>(() => manager.StartAsync(server.Id, Ct));

        Assert.Equal(McpFailureKind.Timeout, ex.Kind);
        Assert.Contains("2 秒内没有完成启动与握手", ex.Message, StringComparison.Ordinal);
        await AssertEndsAsync(Path.Combine(h.DataDirectory, "mcp", server.Id, "pid.txt"));
    }

    /// <summary>
    /// A local command has its own, longer start limit (requirements v0.59): a first npx start downloads the server first,
    /// which took 27 s of the 30 allowed for server-everything (2026-12-07). Here the general limit is 1 s and the start 2 s.
    /// </summary>
    [Fact]
    public async Task A_local_command_that_is_slow_to_start_gets_the_longer_limit()
    {
        await using var h = await ChatHarness.StartAsync();
        await using var manager = new McpServerManager(
            new Infrastructure.Tools.Mcp.SdkMcpConnector(h.Paths), h.Mcp,
            new McpOptions { StartTimeout = TimeSpan.FromSeconds(1) }, new Application.SystemClock(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<McpServerManager>.Instance);
        var server = await h.Mcp.AddAsync(FakeMcp.Command("slow", flags: ["--slow-start", "2000"]), Ct);

        var tools = await manager.StartAsync(server.Id, Ct);

        Assert.NotEmpty(tools);
        Assert.Equal(McpServerState.Connected, manager.StatusOf(server.Id).State);
    }

    [Fact]
    public async Task Quitting_ends_every_server_process()
    {
        await using var h = await ChatHarness.StartAsync();
        var first = await h.Mcp.AddAsync(FakeMcp.Command("one", flags: "--pid-file"), Ct);
        var second = await h.Mcp.AddAsync(FakeMcp.Command("two", flags: "--pid-file"), Ct);
        await h.McpServers.StartAsync(first.Id, Ct);
        await h.McpServers.StartAsync(second.Id, Ct);
        var pids = new[] { first, second }.Select(s => Path.Combine(h.DataDirectory, "mcp", s.Id, "pid.txt")).ToList();
        Assert.All(pids, p => Assert.True(Running(p)));

        await h.McpServers.DisposeAsync();

        foreach (var pid in pids)
        {
            await AssertEndsAsync(pid);
        }
    }

    [Fact]
    public async Task Stopping_a_server_ends_its_process_and_it_starts_again_on_demand()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(FakeMcp.Command("one", flags: "--pid-file"), Ct);
        await h.McpServers.StartAsync(server.Id, Ct);
        var pid = Path.Combine(h.DataDirectory, "mcp", server.Id, "pid.txt");

        await h.McpServers.StopAsync(server.Id);

        await AssertEndsAsync(pid);
        Assert.Equal(McpServerState.NotStarted, h.McpServers.StatusOf(server.Id).State);
        await h.McpServers.StartAsync(server.Id, Ct);
        Assert.Equal(McpServerState.Connected, h.McpServers.StatusOf(server.Id).State);
    }

    [Fact]
    public async Task A_chatty_server_logs_at_most_the_cap_and_one_note_and_keeps_its_latest_lines()
    {
        await using var h = await ChatHarness.StartAsync();
        var log = new ListLogger();
        await using var manager = new McpServerManager(
            new Infrastructure.Tools.Mcp.SdkMcpConnector(h.Paths), h.Mcp, new McpOptions(), new Application.SystemClock(), log);
        var server = await h.Mcp.AddAsync(FakeMcp.Command("chatty", flags: ["--stderr-lines", "250"]), Ct);

        await manager.StartAsync(server.Id, Ct);
        await ChatHarness.UntilAsync(() => manager.StatusOf(server.Id).StandardError.Contains("chatty line 250"), 10_000);

        var lines = log.Messages.Where(m => m.Contains("(stderr)", StringComparison.Ordinal)).ToList();
        Assert.Equal(101, lines.Count);
        Assert.EndsWith("chatty line 100", lines[99], StringComparison.Ordinal);
        Assert.Contains("the rest is not logged", lines[100], StringComparison.Ordinal);
        Assert.Equal(20, manager.StatusOf(server.Id).StandardError.Count);
    }

    /// <summary>Keeps the formatted messages a component logs.</summary>
    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger<McpServerManager>
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }
    }

    private static bool Running(string pidFile)
    {
        var id = int.Parse(File.ReadAllText(pidFile), CultureInfo.InvariantCulture);
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static Task AssertEndsAsync(string pidFile) => ChatHarness.UntilAsync(() => File.Exists(pidFile) && !Running(pidFile), 10_000);
}
