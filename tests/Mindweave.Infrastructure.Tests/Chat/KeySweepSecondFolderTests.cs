using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Credentials;
using Mindweave.Application.Startup;
using Mindweave.Application.Tools.Mcp;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check before 0.7.0, finding P3-2: the key store is named by the channel only, so two data folders of one channel
/// share it. A start on one folder must not take the keys the other folder refers to.
/// </summary>
public class KeySweepSecondFolderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The main data has a model key, a web search key and an MCP server's secrets. The same build is then started on a new,
    /// empty data folder of the same channel (MINDWEAVE_DATA_DIR), with the main window still open. The main data keeps its keys.
    /// </summary>
    [Fact]
    public async Task A_start_on_another_data_folder_of_the_channel_keeps_the_first_folders_keys()
    {
        await using var main = await ChatHarness.StartAsync();
        var model = (await main.Models.GetAsync(Ct))!.CredentialRef;
        await main.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        var server = await main.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        var search = (await main.Preferences.GetAsync(Application.Preferences.WebSearchSettingsService.CredentialKey, Ct))!;
        var kept = new[] { model, search, server.Credential! }.Order(StringComparer.Ordinal).ToArray();

        // The keys were entered on an earlier day, not in the last two seconds.
        foreach (var reference in main.Credentials.Items.Keys)
        {
            main.Credentials.Written[reference] = DateTimeOffset.UtcNow - TimeSpan.FromHours(1);
        }

        // Control: the main data's own sweep removes nothing, so every item is referred to there.
        Assert.Equal(0, await main.Get<KeySweep>().SweepAsync(Ct));
        Assert.Equal(kept, main.Credentials.Items.Keys.Order(StringComparer.Ordinal));

        // The second folder: same channel, another directory, no database yet. The key store is the channel's, so it is the same one.
        using var other = new TempDataDirectory();
        Assert.Equal(main.Paths.Channel, other.Paths.Channel);
        Assert.NotEqual(main.Paths.DataDirectory, other.Paths.DataDirectory);
        Assert.NotEqual(main.Paths.InstanceKey, other.Paths.InstanceKey); // Its own single-instance lock: both may run at once.
        await using var database = other.Database();
        var store = new SqliteConversationStore(database);
        using var sweep = TestKeySweep.For(database, store, main.Credentials);

        Assert.IsType<StartupOutcome.NeedsFirstWorkspace>(await Startup(database, store, sweep).StartAsync(Ct));
        await sweep.Latest;

        // The main window is still open: its next question is answered.
        var sent = await main.Conversations.StartAsync(main.Workspace, "问", Ct);
        Assert.Null(sent.Rejection);
        var answer = await main.WaitForAnswerAsync(sent.Answer!.Value);

        Assert.Multiple(
            () => Assert.Equal(kept, main.Credentials.Items.Keys.Order(StringComparer.Ordinal)),
            () => Assert.Equal((MessageState.Complete, (GenerationErrorKind?)null), (answer.State, answer.ErrorKind)),
            () => Assert.NotNull(main.Models.GetActiveSnapshotAsync(Ct).GetAwaiter().GetResult()),
            () => Assert.True(main.WebSearch.HasKeyAsync(Ct).GetAwaiter().GetResult()),
            () => Assert.Equal("secret-value-123", main.Mcp.ReadSecretsAsync(server, Ct).GetAwaiter().GetResult().Environment["TOKEN"]));
    }

    /// <summary>
    /// The second case: the database file is not there at start (moved away by hand). A new one is created. Putting the file
    /// back afterwards gives the data back with its keys.
    /// </summary>
    [Fact]
    public async Task A_start_without_the_database_file_keeps_the_keys_of_the_file_put_back_later()
    {
        using var dir = new TempDataDirectory();
        var credentials = new MemoryCredentialStore();
        string model;
        await using (var h = await ChatHarness.StartAsync(directory: dir))
        {
            model = (await h.Models.GetAsync(Ct))!.CredentialRef;
        }

        credentials.Items[model] = "sk-test"; // No write time: an item an earlier run wrote.
        var aside = Path.Combine(dir.Paths.DataDirectory, "aside");
        Directory.CreateDirectory(aside);
        foreach (var file in Directory.GetFiles(dir.Paths.DataDirectory, "mindweave.db*"))
        {
            File.Move(file, Path.Combine(aside, Path.GetFileName(file)));
        }

        await using (var created = dir.Database())
        {
            var store = new SqliteConversationStore(created);
            using var sweep = TestKeySweep.For(created, store, credentials);
            Assert.IsType<StartupOutcome.NeedsFirstWorkspace>(await Startup(created, store, sweep).StartAsync(Ct));
            await sweep.Latest;
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(dir.Paths.DataDirectory, "mindweave.db*"))
        {
            File.Delete(file);
        }

        foreach (var file in Directory.GetFiles(aside))
        {
            File.Move(file, Path.Combine(dir.Paths.DataDirectory, Path.GetFileName(file)));
        }

        // The file is back and still names its key; the key store still has it.
        await using var back = dir.Database();
        Assert.True((await back.OpenAsync(Ct)).IsReady);
        Assert.Contains(model, await new SqliteModelSettingsStore(back).ConnectionCredentialRefsAsync(Ct));
        Assert.Equal(model, Assert.Single(credentials.Items).Key);
    }

    private static StartupCoordinator Startup(SqliteDatabase database, SqliteConversationStore store, KeySweep sweep) =>
        new(database, new SqliteWorkspaceStore(database), store, new SystemClock(), new SqliteLocationStore(database, new SystemClock()),
            NullLogger<StartupCoordinator>.Instance, new NoResources(), sweep);
}

