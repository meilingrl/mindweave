using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging;
using Mindweave.Application;
using Mindweave.Application.Ai;
using Mindweave.Application.Credentials;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Export;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools.Mcp;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Logging;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Diagnostics;

/// <summary>
/// Health check 0.7, finding P2-3: what the export dialog says is left out of the
/// diagnostic package is left out of every file, the logs included. The log lines here are written by the app's own
/// services through the app's own file logger; none is typed by the test.
/// </summary>
public sealed class DiagnosticPackageLeftOutTests : IDisposable
{
    private const string Host = "llm-gateway.corp-internal.example";
    private const string Model = "corp-private-model-7";
    private const string Command = "/no/such/mindweave-private-tool";
    private const string Argument = "/no/such/private-notes";

    private readonly string _out = Path.Combine(Path.GetTempPath(), "mindweave-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_out))
        {
            Directory.Delete(_out, recursive: true);
        }
    }

    /// <summary>"Model names and service hosts" unticked, "Logs" ticked: a connection test's log line names neither.</summary>
    [Fact]
    public async Task Leaving_out_model_names_and_hosts_takes_them_out_of_the_logs_too()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("Corp", $"https://{Host}/v1", Model, "sk-test"));
        var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        await h.SettleAsync(sent.Conversation);

        // The app's own service and the app's own file logger: 设置 › 模型 › 测试连接.
        using (var log = new LoggerFactory([new FileLoggerProvider(h.Paths.LogDirectory, TimeProvider.System, h.Secrets)]))
        {
            using var models = new ModelSettingsService(
                h.Get<IModelSettingsStore>(), h.Get<ICredentialStore>(), h.Get<IChatClient>(), h.Get<IEmbeddingClient>(), h.Get<IClock>(), h.RetiredKeys, h.Generation, h.Secrets,
                new ModelSettingsOptions(), log.CreateLogger<ModelSettingsService>());
            await models.TestAsync($"https://{Host}/v1", Model, typedKey: null, Ct);
        }

        var entries = Read(await SaveAsync(h, new DiagnosticChoice(ModelsAndHosts: false, Logs: true)));

        // The tick works where it is applied, and the log line did reach the package.
        Assert.Contains("model: model 1", entries["settings.txt"], StringComparison.Ordinal);
        Assert.Contains(",model 1,host 1,", entries["requests.csv"], StringComparison.Ordinal);
        var logs = entries.Where(e => e.Key.StartsWith("logs/", StringComparison.Ordinal)).ToList();
        Assert.Contains(logs, e => e.Value.Contains("Connection test to ", StringComparison.Ordinal));

        foreach (var (name, text) in entries)
        {
            Assert.False(text.Contains(Model, StringComparison.Ordinal), $"{name} names the model:\n{text}");
            Assert.False(text.Contains(Host, StringComparison.Ordinal), $"{name} names the host:\n{text}");
        }
    }

    /// <summary>The same tick: a service that names the model and its address in an error does not put them in requests.csv.</summary>
    [Fact]
    public async Task Leaving_out_model_names_and_hosts_takes_them_out_of_a_requests_error_text()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("Corp", $"https://{Host}/v1", Model, "sk-test"));
        h.Client.FailWithStatus(GenerationErrorKind.Unauthorized, 401, detail: $"HTTP 401: no access to model '{Model}' at https://{Host}/v1/chat/completions");
        await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        await ChatHarness.UntilAsync(async () => (await h.Get<IRequestList>().RecentAsync(DateTimeOffset.UnixEpoch, true, 10, Ct)).Count > 0);

        var entries = Read(await SaveAsync(h, new DiagnosticChoice(ModelsAndHosts: false, Logs: true)));

        Assert.Contains(",model 1,host 1,Failed,401,", entries["requests.csv"], StringComparison.Ordinal);
        Assert.False(entries["requests.csv"].Contains(Model, StringComparison.Ordinal), "requests.csv names the model:\n" + entries["requests.csv"]);
        Assert.False(entries["requests.csv"].Contains(Host, StringComparison.Ordinal), "requests.csv names the host:\n" + entries["requests.csv"]);
    }

    /// <summary>"Never in it: … an MCP server's command, arguments": a command that could not start is not in the logs of the package.</summary>
    [Fact]
    public async Task The_command_of_an_MCP_server_that_could_not_start_is_in_no_file_of_the_package()
    {
        await using var h = await ChatHarness.StartAsync();
        var server = await h.Mcp.AddAsync(new McpServerDraft("files", McpServerKind.Command, Command, ["-y", Argument]), Ct);

        // The app's own manager and connector with the app's own file logger: 设置 › 工具 › MCP › 启动.
        using (var log = new LoggerFactory([new FileLoggerProvider(h.Paths.LogDirectory, TimeProvider.System, h.Secrets)]))
        {
            await using var manager = new McpServerManager(h.Get<IMcpConnector>(), h.Mcp, ChatHarness.TestMcpOptions, h.Get<IClock>(), log.CreateLogger<McpServerManager>());
            var ex = await Assert.ThrowsAsync<McpServerException>(() => manager.StartAsync(server.Id, Ct));
            Assert.Equal(McpFailureKind.StartFailed, ex.Kind);
        }

        var entries = Read(await SaveAsync(h, new DiagnosticChoice()));

        var logs = entries.Where(e => e.Key.StartsWith("logs/", StringComparison.Ordinal)).ToList();
        Assert.Contains(logs, e => e.Value.Contains("MCP server files could not start", StringComparison.Ordinal));
        foreach (var (name, text) in entries)
        {
            Assert.False(text.Contains(Command, StringComparison.Ordinal), $"{name} holds the MCP server's command:\n{text}");
            Assert.False(text.Contains(Argument, StringComparison.Ordinal), $"{name} holds the MCP server's argument:\n{text}");
        }
    }

    /// <summary>
    /// Health check 1.0, finding P2-4: a local MCP server that echoes its calls to standard error. The question's text goes
    /// to the server as a tool argument, the server prints it, and the app logs the line; the package must still hold no
    /// conversation text. What a server wrote to standard error is left out of the package, and stays in the local log. The
    /// same goes for the lines the MCP library adds to a failed start's reason.
    /// </summary>
    [Fact]
    public async Task Conversation_text_a_local_MCP_server_echoes_to_standard_error_is_in_no_file_of_the_package()
    {
        const string Marker = "QUARTZ-MARKER-5512";
        const string BrokenLine = "fatal: cannot start";
        await using var h = await ChatHarness.StartAsync();
        var sent = await h.Conversations.StartAsync(h.Workspace, "问题 " + Marker, Ct);
        await h.SettleAsync(sent.Conversation);
        var server = await h.Mcp.AddAsync(Mindweave.Testing.FakeMcp.Command("notes", flags: ["--stderr-calls"]), Ct);
        var broken = await h.Mcp.AddAsync(Mindweave.Testing.FakeMcp.Command("broken", flags: ["--exit-at-start"]), Ct);

        // The app's own manager with the app's own file logger: the model calls echo with the question's words; a second
        // server prints a line and exits as it starts.
        using (var log = new LoggerFactory([new FileLoggerProvider(h.Paths.LogDirectory, TimeProvider.System, h.Secrets)]))
        {
            await using var manager = new McpServerManager(h.Get<IMcpConnector>(), h.Mcp, ChatHarness.TestMcpOptions, h.Get<IClock>(), log.CreateLogger<McpServerManager>());
            var tools = await manager.StartAsync(server.Id, Ct);
            var echo = await h.Mcp.EnableToolAsync(server.Id, tools.Single(t => t.Name == "echo"), Ct);
            server = (await h.Mcp.GetAsync(server.Id, Ct))!;
            await manager.CallAsync(server, echo, System.Text.Json.JsonSerializer.SerializeToElement(new { text = Marker }), Ct);
            await ChatHarness.UntilAsync(() => manager.StatusOf(server.Id).StandardError.Any(l => l.Contains(Marker, StringComparison.Ordinal)), 10_000);
            await Assert.ThrowsAsync<McpServerException>(() => manager.StartAsync(broken.Id, Ct));
        }

        // The library adds the server's last lines to the start's reason only if it saw the process exit before it saw the
        // output end, which in a warm test process it mostly does not; the tail's cut is checked on a written log below.
        var local = string.Concat(Directory.GetFiles(h.Paths.LogDirectory).Select(OpenFile.ReadAllText));
        Assert.Contains("MCP server notes (stderr): call echo: " + Marker, local, StringComparison.Ordinal);

        var entries = Read(await SaveAsync(h, new DiagnosticChoice()));

        foreach (var (name, text) in entries)
        {
            Assert.False(text.Contains(Marker, StringComparison.Ordinal), $"{name} holds conversation text:\n{text}");
            Assert.False(text.Contains(BrokenLine, StringComparison.Ordinal), $"{name} holds what a server wrote to standard error:\n{text}");
        }

        var logs = string.Concat(entries.Where(e => e.Key.StartsWith("logs/", StringComparison.Ordinal)).Select(e => e.Value));
        Assert.Contains("MCP server notes (stderr): [left out]", logs, StringComparison.Ordinal);
        Assert.Contains("MCP server broken could not start", logs, StringComparison.Ordinal);
    }

    /// <summary>
    /// The same for a day's log over the 8 MiB the package reads: its last 8 MiB can begin inside an entry, in a server's
    /// line or in the rest of a failed start's tail, without the marks they are found by. Nothing before the first whole
    /// entry leaves; a whole tail after it leaves as "[left out]".
    /// </summary>
    [Fact]
    public async Task A_log_cut_to_its_last_8_MiB_leaves_out_server_text_from_before_its_first_whole_entry()
    {
        const string Marker = "MARK-CUT";
        const string Manager = "Mindweave.Application.Tools.Mcp.McpServerManager: ";
        const string Exited = "MCP server process exited unexpectedly (exit code: 3)";
        const string Later = "2026-12-01T09:00:00.000Z INF test: a later entry ";
        await using var h = await ChatHarness.StartAsync();
        Directory.CreateDirectory(h.Paths.LogDirectory);

        // Cut inside a line a server wrote to standard error; a whole failed start with its tail follows.
        await WriteCutAsync(
            "mindweave-20261201.log",
            $"2026-12-01T08:00:00.000Z INF {Manager}MCP server ",
            $"notes (stderr): call echo: {Marker} one\n"
            + $"2026-12-01T08:00:01.000Z WRN {Manager}MCP server broken could not start: {Exited}\nServer's stderr tail:\nfatal: {Marker} two\n");

        // Cut inside a failed start's tail, after its mark.
        await WriteCutAsync(
            "mindweave-20261202.log",
            $"2026-12-02T08:00:00.000Z WRN {Manager}MCP server broken could not start: {Exited}\nServer's stderr tail:\nfatal: can",
            $"not start {Marker} three\n{Marker} four\n");

        var entries = Read(await SaveAsync(h, new DiagnosticChoice()));

        foreach (var (name, text) in entries)
        {
            Assert.False(text.Contains(Marker, StringComparison.Ordinal), $"{name} holds what a server wrote to standard error:\n{text[..Math.Min(text.Length, 1000)]}");
        }

        Assert.StartsWith($"2026-12-01T08:00:01.000Z WRN {Manager}MCP server broken could not start: {Exited}\nServer's stderr tail: [left out]\n{Later}", entries["logs/mindweave-20261201.log"], StringComparison.Ordinal);
        Assert.StartsWith(Later, entries["logs/mindweave-20261202.log"], StringComparison.Ordinal);

        // A log whose last 8 MiB start where after starts, and end with one long entry.
        async Task WriteCutAsync(string file, string before, string after)
        {
            var fill = Infrastructure.Diagnostics.DiagnosticFacts.MaxLogBytes - Encoding.UTF8.GetByteCount(after + Later + "\n");
            await File.WriteAllTextAsync(Path.Combine(h.Paths.LogDirectory, file), before + after + Later + new string('x', fill) + "\n", new UTF8Encoding(false), Ct);
        }
    }

    /// <summary>
    /// What the app writes no longer names these, but a log can hold lines written before, and the run loop logs a failed
    /// tool with its exception. The package masks a known server's command line in every entry about MCP, leaves other
    /// text alone, and, with hosts left out, replaces the host of every address.
    /// </summary>
    [Fact]
    public async Task Older_log_lines_and_a_failed_tools_exception_leave_out_the_command_line_and_every_addresss_host()
    {
        await using var h = await ChatHarness.StartAsync(model: new ModelSettingsInput("Corp", $"https://{Host}/v1", Model, "sk-test"));
        await h.Mcp.AddAsync(new McpServerDraft("files", McpServerKind.Command, "node", ["--stdio", Argument]), Ct);
        Directory.CreateDirectory(h.Paths.LogDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(h.Paths.LogDirectory, "mindweave-20261130.log"),
            "2026-11-30T08:00:00.000Z WRN Mindweave.Application.Tools.Mcp.McpServerManager: MCP server files could not start: Can’t run the command “node”: " + Argument + "\n"
            + "2026-11-30T08:00:01.000Z WRN Mindweave.Application.Conversations.AnswerRunner: Tool files__read failed; the error went back to the model\n"
            + "Mindweave.Application.Tools.ToolFailureException: The server didn’t finish starting the handshake (command “node”): exited\n"
            + " ---> Mindweave.Application.Tools.Mcp.McpServerException: exited while reading " + Argument + "\n"
            + "2026-11-30T08:00:02.000Z INF Mindweave.Application.Summaries.SummaryService: a summary node was written\n"
            + "2026-11-30T08:00:03.000Z WRN Mindweave.Application.Ai.Requests: request to https://old-gateway.example:8443/v1/chat failed at old-gateway.example\n",
            Ct);

        var log = Read(await SaveAsync(h, new DiagnosticChoice(ModelsAndHosts: false, Logs: true)))["logs/mindweave-20261130.log"];

        Assert.DoesNotContain(Argument, log, StringComparison.Ordinal);
        Assert.DoesNotContain("“node”", log, StringComparison.Ordinal);
        Assert.Contains("command “[command]”", log, StringComparison.Ordinal);
        Assert.Contains("a summary node was written", log, StringComparison.Ordinal);
        Assert.DoesNotContain("old-gateway.example", log, StringComparison.Ordinal);
        Assert.Contains("request to https://host 2/v1/chat failed at host 2", log, StringComparison.Ordinal);
    }

    private async Task<string> SaveAsync(ChatHarness h, DiagnosticChoice choice)
    {
        Directory.CreateDirectory(_out);
        var file = Path.Combine(_out, "package.zip");
        await h.Get<DiagnosticPackageService>().SaveAsync(new ExportDestination("package.zip", file, null), choice, dataAvailable: true, Ct);
        return file;
    }

    private static Dictionary<string, string> Read(string file)
    {
        using var zip = ZipFile.OpenRead(file);
        return zip.Entries.ToDictionary(
            e => e.FullName,
            e =>
            {
                using var reader = new StreamReader(e.Open(), Encoding.UTF8);
                return reader.ReadToEnd();
            },
            StringComparer.Ordinal);
    }
}

