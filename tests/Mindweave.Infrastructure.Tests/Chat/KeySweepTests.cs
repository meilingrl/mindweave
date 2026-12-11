using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Conversations;
using Mindweave.Application.Credentials;
using Mindweave.Application.Models;
using Mindweave.Application.Startup;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools.Mcp;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// D2 increment 4 (diagnostics-and-upkeep.md §2.3, §2.6, §2.7 scenario 8): items of this channel's key store that this data
/// folder once referred to and nothing refers to now are deleted at start-up, and “移除所有密钥” deletes every item. An item
/// "left behind" is planted here together with the record of an earlier sweep that saw it referred to (<see cref="SeenAsync"/>).
/// </summary>
public class KeySweepTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// What is referred to stays: the connection's key, the web search key and an MCP server's secrets. The rest goes. Every
    /// item is made to look written by an earlier run, so only the references decide.
    /// </summary>
    [Fact]
    public async Task Only_items_nothing_refers_to_are_deleted()
    {
        await using var h = await ChatHarness.StartAsync();
        var model = (await h.Models.GetAsync(Ct))!.CredentialRef;
        await h.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        var server = await h.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        h.Credentials.Items["c/left-behind"] = "sk-old";
        h.Credentials.Items["websearch/tavily/older"] = "tvly-old";
        await SeenAsync(h.Preferences, "c/left-behind", "websearch/tavily/older");
        var kept = new[] { model, (await h.Preferences.GetAsync(Application.Preferences.WebSearchSettingsService.CredentialKey, Ct))!, server.Credential! };
        h.Credentials.Written.Clear();

        var removed = await h.Get<KeySweep>().SweepAsync(Ct);

        Assert.Equal(2, removed);
        Assert.Equal(kept.Order(StringComparer.Ordinal), h.Credentials.Items.Keys.Order(StringComparer.Ordinal));
        Assert.NotNull(await h.Models.GetActiveSnapshotAsync(Ct));
        Assert.True(await h.WebSearch.HasKeyAsync(Ct));
        Assert.Equal("secret-value-123", (await h.Mcp.ReadSecretsAsync(server, Ct)).Environment["TOKEN"]);
    }

    /// <summary>
    /// A save writes its item before it stores the reference. An item written since the sweep began, or just before it, is
    /// kept: it may be a save in progress.
    /// </summary>
    [Fact]
    public async Task An_item_written_since_the_sweep_began_is_kept()
    {
        await using var h = await ChatHarness.StartAsync();
        var now = DateTimeOffset.UtcNow;
        h.Credentials.Items["c/being-saved"] = "sk-new";
        h.Credentials.Written["c/being-saved"] = now;
        h.Credentials.Items["c/just-before"] = "sk-new-2";
        h.Credentials.Written["c/just-before"] = now - TimeSpan.FromSeconds(1);
        h.Credentials.Items["c/an-hour-ago"] = "sk-old";
        h.Credentials.Written["c/an-hour-ago"] = now - TimeSpan.FromHours(1);
        await SeenAsync(h.Preferences, "c/being-saved", "c/just-before", "c/an-hour-ago");

        using var sweep = new KeySweep(h.RetiredKeys, h.Credentials, h.Settings, h.Store, h.Preferences, new FixedClock(now), NullLogger<KeySweep>.Instance);

        Assert.Equal(1, await sweep.SweepAsync(Ct));

        Assert.False(h.Credentials.Items.ContainsKey("c/an-hour-ago"));
        Assert.True(h.Credentials.Items.ContainsKey("c/being-saved"));
        Assert.True(h.Credentials.Items.ContainsKey("c/just-before"));
    }

    /// <summary>§2.7 scenario 8: an item nothing refers to is gone after start-up, and the log says one was removed, nothing more.</summary>
    [Fact]
    public async Task An_item_left_behind_is_gone_after_start_up_and_the_log_gives_only_the_count()
    {
        using var dir = new TempDataDirectory();
        string active;
        await using (var h = await ChatHarness.StartAsync(directory: dir))
        {
            active = (await h.Models.GetAsync(Ct))!.CredentialRef;
            await SeenAsync(h.Preferences, "c/left-behind-0123");
        }

        await using var database = dir.Database();
        var store = new SqliteConversationStore(database);
        var credentials = new MemoryCredentialStore();
        credentials.Items[active] = "sk-test";
        credentials.Items["c/left-behind-0123"] = "sk-left-behind-value";
        var log = new ListLogger<KeySweep>();
        using var sweep = TestKeySweep.For(database, store, credentials, log);

        Assert.IsType<StartupOutcome.ReadyToWork>(await Startup(database, store, sweep).StartAsync(Ct));
        await sweep.Latest;

        Assert.Equal(active, Assert.Single(credentials.Items).Key);
        var line = Assert.Single(log.Lines);
        Assert.Equal("Information Removed 1 keys nothing refers to from the system's key store; 1 kept, 0 could not be removed", line);
    }

    /// <summary>§2.6: a sweep that fails is a log line; start-up goes on, and the next start tries again.</summary>
    [Fact]
    public async Task A_locked_store_is_a_log_line_and_start_up_goes_on()
    {
        using var dir = new TempDataDirectory();
        await using (var h = await ChatHarness.StartAsync(directory: dir))
        {
            await SeenAsync(h.Preferences, "c/left-behind");
        }

        await using var database = dir.Database();
        var store = new SqliteConversationStore(database);
        var credentials = new MemoryCredentialStore { Unavailable = true };
        credentials.Items["c/left-behind"] = "sk-old";
        var log = new ListLogger<KeySweep>();
        using var sweep = TestKeySweep.For(database, store, credentials, log);

        Assert.IsType<StartupOutcome.ReadyToWork>(await Startup(database, store, sweep).StartAsync(Ct));
        await sweep.Latest;

        Assert.True(credentials.Items.ContainsKey("c/left-behind"));
        Assert.Equal("Warning Sweep of keys nothing refers to failed; the next start tries again [exception]", Assert.Single(log.Lines));

        credentials.Unavailable = false;
        Assert.Equal(1, await sweep.SweepAsync(Ct));
        Assert.Empty(credentials.Items);
    }

    /// <summary>
    /// §2.3 leaving: every item goes, referred to or not. The connection and web search read as without a key; an answer
    /// using the key is stopped and keeps what arrived; an MCP server says its secrets are missing.
    /// </summary>
    [Fact]
    public async Task Removing_all_keys_deletes_every_item_and_stops_what_uses_the_key()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        var server = await h.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        h.Credentials.Items["c/left-behind"] = "sk-old";
        var held = h.Client.Hold("已经");
        var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        await held.Started.Task.WaitAsync(TestWaits.Seconds(5), Ct);

        var removed = await h.Get<KeyRemovalService>().RemoveAllAsync(Ct);

        Assert.Equal(new AllKeysRemoval(4, 0), removed);
        Assert.Empty(h.Credentials.Items);
        var answer = await h.WaitForAnswerAsync(sent.Answer!.Value);
        Assert.Equal(MessageState.Stopped, answer.State);
        Assert.Equal("已经", answer.Text);
        Assert.Null(await h.Models.GetActiveSnapshotAsync(Ct));
        Assert.Equal(string.Empty, (await h.Models.GetAsync(Ct))!.CredentialRef);
        Assert.False(await h.WebSearch.HasKeyAsync(Ct));
        var missing = await Assert.ThrowsAsync<McpServerException>(() => h.Mcp.ReadSecretsAsync(server, Ct));
        Assert.Equal(McpServerSettings.SecretsMissing, missing.Text);
        Assert.Equal(SendRejection.NotConfigured, (await h.Conversations.StartAsync(h.Workspace, "还在吗？", Ct)).Rejection);
    }

    /// <summary>
    /// Several connections (0.6.42): a connection that is not the current model keeps its key through the sweep, and Remove all
    /// keys marks every connection as without one.
    /// </summary>
    [Fact]
    public async Task Every_connection_counts_for_the_sweep_and_for_removing_all_keys()
    {
        await using var h = await ChatHarness.StartAsync();
        var (other, _) = await h.Models.SaveAsync(new ModelSettingsInput("Other", "https://other.example/v1", "big", "sk-other"), ModelTarget.NewConnection, Ct);
        Assert.NotEqual(other.ConnectionId, (await h.Models.GetAsync(Ct))!.ConnectionId);
        h.Credentials.Written.Clear();

        Assert.Equal(0, await h.Get<KeySweep>().SweepAsync(Ct));
        Assert.Equal(2, h.Credentials.Items.Count);

        Assert.Equal(new AllKeysRemoval(2, 0), await h.Get<KeyRemovalService>().RemoveAllAsync(Ct));
        Assert.Empty(h.Credentials.Items);
        Assert.All(await h.Models.ListAsync(Ct), m => Assert.Equal(string.Empty, m.CredentialRef));
    }

    /// <summary>§2.6: with the store locked nothing is removed and nothing is marked removed; the user is told to unlock and retry.</summary>
    [Fact]
    public async Task Removing_all_keys_with_a_locked_store_changes_nothing()
    {
        await using var h = await ChatHarness.StartAsync();
        var saved = (await h.Models.GetAsync(Ct))!;
        h.Credentials.Unavailable = true;

        await Assert.ThrowsAsync<CredentialUnavailableException>(() => h.Get<KeyRemovalService>().RemoveAllAsync(Ct));

        h.Credentials.Unavailable = false;
        Assert.Equal(saved, await h.Models.GetAsync(Ct));
        Assert.Single(h.Credentials.Items);
    }

    /// <summary>
    /// An item the store will not delete (on macOS one another build of the app wrote can refuse, OSStatus -25244) is counted
    /// and skipped: the others still go, by the sweep and by “移除所有密钥”.
    /// </summary>
    [Fact]
    public async Task An_item_the_store_will_not_delete_does_not_hold_up_the_rest()
    {
        await using var h = await ChatHarness.StartAsync();
        var refusing = new RefusingDeletes(h.Credentials, "c/refuses");
        h.Credentials.Items["c/refuses"] = "sk-a";
        h.Credentials.Items["c/goes"] = "sk-b";
        await SeenAsync(h.Preferences, "c/refuses", "c/goes");
        var log = new ListLogger<KeySweep>();
        using var sweep = new KeySweep(h.RetiredKeys, refusing, h.Settings, h.Store, h.Preferences, new SystemClock(), log);

        Assert.Equal(1, await sweep.SweepAsync(Ct));
        Assert.True(h.Credentials.Items.ContainsKey("c/refuses"));
        Assert.False(h.Credentials.Items.ContainsKey("c/goes"));
        Assert.Contains("Information Removed 1 keys nothing refers to from the system's key store; 1 kept, 1 could not be removed", log.Lines);

        Assert.Equal((1, 1), await sweep.RemoveEveryItemAsync(Ct));
        Assert.Equal("c/refuses", Assert.Single(h.Credentials.Items).Key);
    }

    /// <summary>
    /// Health check P3-2: the record of what this folder saw. A key referred to at one start and dropped later without being
    /// deleted goes at the next; one this folder never referred to (another data folder's) stays.
    /// </summary>
    [Fact]
    public async Task Only_a_key_this_folder_referred_to_before_goes_once_nothing_refers_to_it()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        var search = (await h.Preferences.GetAsync(Application.Preferences.WebSearchSettingsService.CredentialKey, Ct))!;
        h.Credentials.Items["c/another-folders"] = "sk-other";
        h.Credentials.Written.Clear();

        Assert.Equal(0, await h.Get<KeySweep>().SweepAsync(Ct));
        Assert.Contains(search, await SeenOfAsync(h.Preferences));
        Assert.DoesNotContain("c/another-folders", await SeenOfAsync(h.Preferences));

        // The reference is dropped and the item is left, as a crash between the two would leave it.
        await h.Preferences.RemoveAsync(Application.Preferences.WebSearchSettingsService.CredentialKey, Ct);

        Assert.Equal(1, await h.Get<KeySweep>().SweepAsync(Ct));
        Assert.False(h.Credentials.Items.ContainsKey(search));
        Assert.True(h.Credentials.Items.ContainsKey("c/another-folders"));
        Assert.DoesNotContain(search, await SeenOfAsync(h.Preferences));
    }

    /// <summary>
    /// Health check P3-2: a web search key and an MCP server's secrets, dropped in the run they were saved in while the key
    /// store does not answer, go at the next start. No sweep saw them referred to, so the retired list is what holds them.
    /// </summary>
    [Fact]
    public async Task Keys_the_store_did_not_delete_when_they_were_dropped_go_at_the_next_start()
    {
        await using var h = await ChatHarness.StartAsync();
        var model = (await h.Models.GetAsync(Ct))!.CredentialRef;
        await h.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        var server = await h.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        Assert.Equal(3, h.Credentials.Items.Count);

        h.Credentials.Unavailable = true;
        Assert.True(await h.WebSearch.RemoveKeyAsync(Ct)); // The key store kept it, and the removal says so (V04 b).
        Assert.True(await h.Mcp.RemoveAsync(server.Id, Ct));
        h.Credentials.Unavailable = false;
        h.Credentials.Written.Clear();

        var sweep = h.Get<KeySweep>();
        sweep.SweepSoon();
        await sweep.Latest;

        Assert.Equal(model, Assert.Single(h.Credentials.Items).Key);
    }

    /// <summary>
    /// Health check P3-2, after review: a key the key store took for a save that storage then refused (busy here; full,
    /// read-only or a cancellation alike) leaves the key store. The save stored no reference, so nothing names the item and
    /// no cleanup or sweep would ever delete it. One save of each writer: a typed model key, the web search key, an MCP
    /// server's secrets.
    /// </summary>
    [Fact]
    public async Task A_key_written_for_a_save_storage_refused_leaves_the_key_store()
    {
        await using var h = await ChatHarness.StartAsync();
        var model = (await h.Models.GetAsync(Ct))!.CredentialRef;

        h.Database.BeforeCommitForTests = (_, _) => throw new Microsoft.Data.Sqlite.SqliteException("injected: database is locked", 5);
        await Assert.ThrowsAsync<StorageWriteException>(() => h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-new-typed"), Ct));
        await Assert.ThrowsAsync<StorageWriteException>(() => h.WebSearch.SetKeyAsync("tvly-new", Ct));
        await Assert.ThrowsAsync<StorageWriteException>(() =>
            h.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct));
        h.Database.BeforeCommitForTests = null;

        Assert.Equal(model, Assert.Single(h.Credentials.Items).Key);
    }

    /// <summary>
    /// U10's leftover: a key a save replaced leaves the key store though storage refused the write that retires it (busy here;
    /// full or read-only alike). The reference is kept for the rest of the run, so a cleanup deletes the key.
    /// </summary>
    [Fact]
    public async Task A_key_whose_retire_write_storage_refused_still_leaves_the_key_store()
    {
        await using var h = await ChatHarness.StartAsync();

        // Storage takes the connection's write, which stops naming the old key, and refuses every write after it.
        var commits = 0;
        h.Database.BeforeCommitForTests = (_, _) =>
        {
            if (++commits > 1)
            {
                throw new Microsoft.Data.Sqlite.SqliteException("injected: database is locked", 5);
            }
        };
        await Assert.ThrowsAsync<StorageWriteException>(() => h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-new-typed"), Ct));
        h.Database.BeforeCommitForTests = null;

        await h.RetiredKeys.CleanUpAsync(Ct);

        Assert.Equal("sk-new-typed", Assert.Single(h.Credentials.Items).Value);
    }

    /// <summary>
    /// Health check C1-4: one key of each holder (a connection, web search, an MCP server, an unfinished task) is kept by the
    /// sweep and known to the scrub of the diagnostic package.
    /// </summary>
    [Fact]
    public async Task Every_holder_is_kept_by_the_sweep_and_known_to_the_scrub()
    {
        await using var h = await ChatHarness.StartAsync();
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-the-tasks-key"), Ct);
        var held = h.Client.Hold("一");
        var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
        await held.Started.Task.WaitAsync(TestWaits.Seconds(5), Ct);
        await h.Models.SaveAsync(new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-connection"), Ct);
        await h.WebSearch.SetKeyAsync("tvly-search-key", Ct);
        await h.Mcp.AddAsync(new McpServerDraft("文件", McpServerKind.Command, "npx", [], new Dictionary<string, string> { ["TOKEN"] = "secret-value-123" }), Ct);
        await SeenAsync(h.Preferences, [.. h.Credentials.Items.Keys]);
        h.Credentials.Written.Clear();

        Assert.Equal(0, await h.Get<KeySweep>().SweepAsync(Ct));
        Assert.Equal(4, h.Credentials.Items.Count);
        var scrub = await h.Get<StoredKeys>().ReadAllAsync(dataAvailable: true, Ct);
        Assert.True(scrub.StoreAnswered);
        Assert.Contains("sk-the-tasks-key", scrub.Keys); // the unfinished task's key, retired by the save
        Assert.Contains("sk-connection", scrub.Keys);
        Assert.Contains("tvly-search-key", scrub.Keys);
        Assert.Contains("secret-value-123", scrub.Keys);

        held.Finish("完");
        await h.WaitForAnswerAsync(sent.Answer!.Value);
    }

    private static Task SeenAsync(Application.Storage.IPreferenceStore preferences, params string[] references) =>
        preferences.SetAsync(KeySweep.SeenKey, JsonSerializer.Serialize(references), Ct);

    private static async Task<string[]> SeenOfAsync(Application.Storage.IPreferenceStore preferences) =>
        JsonSerializer.Deserialize<string[]>((await preferences.GetAsync(KeySweep.SeenKey, Ct))!)!;

    private static StartupCoordinator Startup(SqliteDatabase database, SqliteConversationStore store, KeySweep sweep) =>
        TestStartup.For(database, store, sweep);

    /// <summary>The sweep's clock, fixed, so a loaded machine cannot move "just before" out of the margin.</summary>
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>The memory store, refusing to delete one item as the keychain refuses an item another program owns.</summary>
    private sealed class RefusingDeletes(MemoryCredentialStore inner, string refused) : ICredentialStore
    {
        public Task<string?> ReadAsync(string reference, CancellationToken cancellationToken) => inner.ReadAsync(reference, cancellationToken);

        public Task WriteAsync(string reference, string secret, CancellationToken cancellationToken) => inner.WriteAsync(reference, secret, cancellationToken);

        public Task DeleteAsync(string reference, CancellationToken cancellationToken) =>
            reference == refused ? Task.FromException(new CredentialUnavailableException("Keychain delete failed (OSStatus -25244).")) : inner.DeleteAsync(reference, cancellationToken);

        public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);
    }

    /// <summary>Each entry as "Level message", with "[exception]" when one was given.</summary>
    private sealed class ListLogger<T> : ILogger<T>
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return [.. _lines];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines)
            {
                _lines.Add($"{logLevel} {formatter(state, exception)}{(exception is null ? "" : " [exception]")}");
            }
        }
    }
}
