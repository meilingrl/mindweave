using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Testing;
using Mindweave.Application;
using Mindweave.Application.Ai;
using Mindweave.Application.Credentials;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Reading;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Hosting;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>Real SQLite stores and the real coordinator and services, with a fake AI and in-memory credentials.</summary>
internal sealed class ChatHarness : IAsyncDisposable
{
    private readonly TempDataDirectory _dir;
    private readonly Core.Runs.RunLimits? _runLimits;
    private readonly Func<IPreferenceStore, IPreferenceStore>? _wrapPreferences;

    // A real embedding service for the opt-in real-service probes; the fake otherwise.
    private readonly Application.Ai.IEmbeddingClient? _embeddings;
    private readonly bool _ownsDirectory;

    // When the harness began, before its database opened: a wait that runs out says how long the test had been running.
    private readonly long _builtAt = Stopwatch.GetTimestamp();

    // Not disposed itself: DisposeAsync tears the services down in the order the stores need (flushes before the database).
    private readonly ServiceProvider _services;

    private ChatHarness(TempDataDirectory dir, bool ownsDirectory, Func<IConversationStore, IConversationStore>? wrapStore, IChatClient? client, SqliteDatabaseOptions? databaseOptions, int? slots, TimeSpan? storageRetry, IReadOnlyList<Application.Tools.ITool>? tools = null, Core.Runs.RunLimits? runLimits = null, Application.Tools.Mcp.McpOptions? mcpOptions = null, Func<IPreferenceStore, IPreferenceStore>? wrapPreferences = null, Application.Ai.IEmbeddingClient? embeddings = null)
    {
        _runLimits = runLimits;
        _wrapPreferences = wrapPreferences;
        _embeddings = embeddings;
        ActiveClient = client ?? Client;
        _dir = dir;
        _ownsDirectory = ownsDirectory;
        _services = BuildServices(dir.Paths, ActiveClient, Credentials, wrapStore, databaseOptions, slots, storageRetry, tools, mcpOptions);
        Database = _services.GetRequiredService<SqliteDatabase>();
        Store = _services.GetRequiredService<SqliteConversationStore>();
        Settings = (SqliteModelSettingsStore)_services.GetRequiredService<IModelSettingsStore>();
        Requests = (SqliteAiRequestStore)_services.GetRequiredService<IAiRequestStore>();
        Branches = (SqliteBranchStore)_services.GetRequiredService<IBranchStore>();
        ReadingStore = (SqliteReadingStateStore)_services.GetRequiredService<IReadingStateStore>();
        Summaries = (SqliteContextSummaryStore)_services.GetRequiredService<IContextSummaryStore>();
        Health = _services.GetRequiredService<StorageHealth>();
        Generation = _services.GetRequiredService<GenerationCoordinator>();
        Models = _services.GetRequiredService<ModelSettingsService>();
        Archive = (SqliteArchiveStore)_services.GetRequiredService<IConversationArchiveStore>();
        Conversations = _services.GetRequiredService<ConversationService>();
        Reading = _services.GetRequiredService<ReadingStateService>();
        SummaryNodes = (SqliteSummaryStore)_services.GetRequiredService<ISummaryStore>();
        Drafts = _services.GetRequiredService<Application.Summaries.SummaryDrafts>();
        SummaryService = _services.GetRequiredService<Application.Summaries.SummaryService>();
        SummaryNetwork = _services.GetRequiredService<Application.SummaryNetwork.SummaryNetworkService>();
        Workspaces = (SqliteWorkspaceStore)_services.GetRequiredService<IWorkspaceStore>();
        WorkspaceDeletion = _services.GetRequiredService<Application.Workspaces.WorkspaceDeletionService>();
        ConversationDeletion = _services.GetRequiredService<ConversationDeletionService>();
    }

    public SqliteDatabase Database { get; }

    public StorageHealth Health { get; }

    public SqliteConversationStore Store { get; }

    public SqliteModelSettingsStore Settings { get; }

    public SqliteAiRequestStore Requests { get; }

    public SqliteBranchStore Branches { get; }

    public SqliteArchiveStore Archive { get; }

    public SqliteReadingStateStore ReadingStore { get; }

    public SqliteContextSummaryStore Summaries { get; }

    public ReadingStateService Reading { get; }

    public MemoryCredentialStore Credentials { get; } = new();

    /// <summary>How long the harness lets the key store take before a call fails as unavailable.</summary>
    public static TimeSpan CredentialWait { get; } = TimeSpan.FromSeconds(1);

    /// <summary>Replaced keys waiting to be deleted (D2 §2.3).</summary>
    public RetiredCredentials RetiredKeys => _services.GetRequiredService<RetiredCredentials>();

    public FakeChatClient Client { get; } = new();

    /// <summary>The search service (phase 3): scripted hits, no network.</summary>
    public FakeSearchProvider Search { get; } = new();

    /// <summary>The page reader (phase 3): a table of pages, no network.</summary>
    public FakePageFetcher Pages { get; } = new();

    /// <summary>The embedding service of search by meaning (requirements §10.11.3): vectors by meaning groups, no network.</summary>
    public FakeEmbeddingClient Embeddings { get; } = new();

    /// <summary>The index for search by meaning; built by hand with <see cref="Application.MeaningSearch.MeaningIndex.BuildAsync"/>.</summary>
    public Application.MeaningSearch.MeaningIndex MeaningIndex => _services.GetRequiredService<Application.MeaningSearch.MeaningIndex>();

    public Application.MeaningSearch.MeaningSearchService MeaningSearch => _services.GetRequiredService<Application.MeaningSearch.MeaningSearchService>();

    public IEmbeddingStore EmbeddingStore => _services.GetRequiredService<IEmbeddingStore>();

    /// <summary>设置 › 工具 › 网络搜索.</summary>
    public Application.Preferences.IWebSearchSettings WebSearch => _services.GetRequiredService<Application.Preferences.IWebSearchSettings>();

    /// <summary>An answer's or a task's last failed request (D2 §2.1).</summary>
    public Application.Diagnostics.IFailureDetailsSource Failures => _services.GetRequiredService<Application.Diagnostics.IFailureDetailsSource>();

    /// <summary>Any registered service (D2's diagnostics are reached this way rather than by a property each).</summary>
    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>A service as the app builds it, with <paramref name="given"/> in place of the registered ones of their types.</summary>
    public T Create<T>(params object[] given)
        where T : notnull => ActivatorUtilities.CreateInstance<T>(_services, given);

    /// <summary>The keys the log scrubs (D2).</summary>
    public Application.Diagnostics.KnownSecrets Secrets => _services.GetRequiredService<Application.Diagnostics.KnownSecrets>();

    /// <summary>The client the coordinator uses: the fake unless a real one was supplied.</summary>
    public IChatClient ActiveClient { get; }

    public GenerationCoordinator Generation { get; }

    public ModelSettingsService Models { get; }

    public ConversationService Conversations { get; }

    public SqliteSummaryStore SummaryNodes { get; }

    public Application.Summaries.SummaryService SummaryService { get; }

    public Application.Summaries.SummaryDrafts Drafts { get; }

    public Application.SummaryNetwork.SummaryNetworkService SummaryNetwork { get; }

    public WorkspaceId Workspace { get; private set; }

    public SqliteWorkspaceStore Workspaces { get; }

    public Application.Workspaces.WorkspaceDeletionService WorkspaceDeletion { get; }

    /// <summary>Creating and renaming workspaces, as the shell uses them.</summary>
    public Application.Workspaces.WorkspaceService WorkspaceService => _services.GetRequiredService<Application.Workspaces.WorkspaceService>();

    public ConversationDeletionService ConversationDeletion { get; }

    /// <summary>The clock the background names wait on (2026-11-11): it stands still until a test moves it.</summary>
    public ManualTime PreparationTime { get; } = new();

    /// <summary>Names prepared in the background (2026-11-11); created, and listening, once first asked for.</summary>
    public Application.Workspaces.WorkspaceNamePreparer NamePreparer => _services.GetRequiredService<Application.Workspaces.WorkspaceNamePreparer>();

    /// <summary>Each workspace's kept names.</summary>
    public Application.Workspaces.IWorkspaceNameCache NameCache => _services.GetRequiredService<Application.Workspaces.IWorkspaceNameCache>();

    /// <summary>The 提示 choices, the background names among them.</summary>
    public Application.Preferences.INewsAlerts Hints => _services.GetRequiredService<Application.Preferences.INewsAlerts>();

    /// <summary>Names suggested for a workspace while renaming it (2026-11-11).</summary>
    public Application.Workspaces.WorkspaceNameSuggester NameSuggester => _services.GetRequiredService<Application.Workspaces.WorkspaceNameSuggester>();

    /// <summary>Recommended questions and nodes (2026-11-12).</summary>
    public Application.Recommendations.RecommendationService Recommendations => _services.GetRequiredService<Application.Recommendations.RecommendationService>();

    /// <summary>User-made content links between summaries (2026-11-16).</summary>
    public Application.SummaryLinks.SummaryLinkService Links => _services.GetRequiredService<Application.SummaryLinks.SummaryLinkService>();

    /// <summary>AI-suggested links the user confirms (2026-11-16).</summary>
    public Application.SummaryLinks.LinkSuggestionService LinkSuggestions => _services.GetRequiredService<Application.SummaryLinks.LinkSuggestionService>();

    public SqliteRecommendationStore RecommendationStore => (SqliteRecommendationStore)_services.GetRequiredService<IRecommendationStore>();

    /// <summary>The recommendation choices.</summary>
    public Application.Preferences.IPersonalNote PersonalNote => _services.GetRequiredService<Application.Preferences.IPersonalNote>();

    public Application.Preferences.IRecommendationSettings RecommendationSettings => _services.GetRequiredService<Application.Preferences.IRecommendationSettings>();

    /// <summary>The preference store the services remember small choices in (app_state).</summary>
    public IPreferenceStore Preferences => _services.GetRequiredService<IPreferenceStore>();

    public IWorkspaceState WorkspaceState => _services.GetRequiredService<IWorkspaceState>();

    /// <summary>Creating and reading resources (docs/design/resources.md).</summary>
    public Application.Resources.ResourceService ResourceService => _services.GetRequiredService<Application.Resources.ResourceService>();

    /// <summary>Runs and their steps (phase 2).</summary>
    public IRunStore Runs => _services.GetRequiredService<IRunStore>();

    public IResourceStore Resources => _services.GetRequiredService<IResourceStore>();

    public IStatisticsStore StatisticsStore => _services.GetRequiredService<IStatisticsStore>();

    /// <summary>设置 › 工具.</summary>
    public Application.Preferences.IToolSettings ToolSettings => _services.GetRequiredService<Application.Preferences.IToolSettings>();

    /// <summary>设置 › 工具 › MCP 服务器 (phase 4).</summary>
    public Application.Tools.Mcp.IMcpServers Mcp => _services.GetRequiredService<Application.Tools.Mcp.IMcpServers>();

    /// <summary>The third-party servers' connections (phase 4); closed when the harness is.</summary>
    public Application.Tools.Mcp.McpServerManager McpServers => _services.GetRequiredService<Application.Tools.Mcp.McpServerManager>();

    /// <summary>Short timings for third-party servers: a call times out after 3 s, an exit is retried at once.</summary>
    public static Application.Tools.Mcp.McpOptions TestMcpOptions { get; } = new()
    {
        StartTimeout = TimeSpan.FromSeconds(20),
        CommandStartTimeout = TimeSpan.FromSeconds(20),
        CallTimeout = TimeSpan.FromSeconds(3),
        Backoff = [TimeSpan.Zero],
    };

    public global::Mindweave.Infrastructure.Resources.FileResourceBlobStore Blobs => _services.GetRequiredService<global::Mindweave.Infrastructure.Resources.FileResourceBlobStore>();

    public AppPaths Paths => _dir.Paths;

    public string BackupDirectory => _dir.Paths.BackupDirectory;

    public string DataDirectory => _dir.Paths.DataDirectory;

    public string DatabasePath => _dir.Paths.DatabasePath;

    /// <summary>The smallest context window a model is saved with here (the app's floor before 2026-12-06), below the app's.</summary>
    public const int SmallestContextWindow = 2_000;

    public static async Task<ChatHarness> StartAsync(
        bool configure = true,
        TempDataDirectory? directory = null,
        Func<IConversationStore, IConversationStore>? wrapStore = null,
        IChatClient? client = null,
        ModelSettingsInput? model = null,
        SqliteDatabaseOptions? databaseOptions = null,
        int? slots = null,
        TimeSpan? storageRetry = null,
        IReadOnlyList<Application.Tools.ITool>? tools = null,
        Core.Runs.RunLimits? runLimits = null,
        Application.Tools.Mcp.McpOptions? mcpOptions = null,
        Func<IPreferenceStore, IPreferenceStore>? wrapPreferences = null,
        Application.Ai.IEmbeddingClient? embeddings = null)
    {
        var dir = directory ?? new TempDataDirectory();
        var harness = new ChatHarness(dir, directory is null, wrapStore, client, databaseOptions, slots, storageRetry, tools, runLimits, mcpOptions, wrapPreferences, embeddings);
        Assert.True((await harness.Database.OpenAsync(CancellationToken.None)).IsReady);
        var workspace = new Workspace(WorkspaceId.New(), WorkspaceName.FromStored("测试"), DateTimeOffset.UtcNow);
        await new SqliteWorkspaceStore(harness.Database).AddAsync(workspace, CancellationToken.None);
        harness.Workspace = workspace.Id;
        if (configure)
        {
            await harness.Models.SaveAsync(model ?? new ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test"), CancellationToken.None);
        }

        return harness;
    }

    /// <summary>
    /// Starts on a copy of a <see cref="SeededFolder{T}"/>: adds no workspace and takes the seed's, and holds the seed's
    /// keys, which lived only in the memory of the harness that built it. The model is the seed's, as saved.
    /// </summary>
    internal static async Task<ChatHarness> StartOnCopyAsync(
        TempDataDirectory directory,
        bool ownsDirectory,
        WorkspaceId workspace,
        IReadOnlyDictionary<string, (string Secret, DateTimeOffset? Written)> keys,
        int? slots,
        TimeSpan? storageRetry)
    {
        var harness = new ChatHarness(directory, ownsDirectory, null, null, null, slots, storageRetry);
        foreach (var (reference, (secret, written)) in keys)
        {
            harness.Credentials.Items[reference] = secret;
            if (written is { } at)
            {
                harness.Credentials.Written[reference] = at;
            }
        }

        Assert.True((await harness.Database.OpenAsync(CancellationToken.None)).IsReady);
        harness.Workspace = workspace;
        return harness;
    }

    public async Task<Message> WaitForAnswerAsync(MessageId answer, Func<Message, bool>? until = null, int timeoutMs = 5000)
    {
        until ??= m => m.IsFinished;
        timeoutMs = TestWaits.Ms(timeoutMs);
        var watch = new WaitWatch(TimeSpan.FromMilliseconds(timeoutMs));
        while (true)
        {
            watch.Poll();
            var message = await GetMessageAsync(answer);
            if (message is not null && until(message))
            {
                return message;
            }

            if (watch.IsOver)
            {
                throw new TimeoutException(
                    $"Answer {answer} is {message?.State}: '{message?.Text}'; waited {timeoutMs} ms; {await WhereItStoodAsync(message)}; {await watch.ReportAsync()}");
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Waits until the conversation's automatic title is stored and every started task's request record is written
    /// (records follow their task's finish, development findings), so later row counts are not racing background work.
    /// </summary>
    public async Task SettleAsync(ConversationId conversation)
    {
        var watch = new WaitWatch(TestWaits.Seconds(5));
        while (true)
        {
            watch.Poll();
            var title = (await Store.GetAsync(conversation, CancellationToken.None))?.Title;
            var (started, traced) = await Database.ReadAsync(
                c => (c.Scalar<long>(null, "SELECT count(*) FROM generation_task WHERE started_at IS NOT NULL;"), c.Scalar<long>(null, "SELECT count(*) FROM ai_request WHERE task_id IS NOT NULL;")),
                CancellationToken.None);
            if (title is not null && Generation.UnfinishedCount == 0 && traced >= started)
            {
                return;
            }

            if (watch.IsOver)
            {
                throw new TimeoutException(
                    $"Not settled: title {title}, {Generation.UnfinishedCount} unfinished, {traced}/{started} traced; {await watch.ReportAsync()}.");
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Waits until the answer's request is recorded. A plain answer's record is written just after the answer finishes
    /// (AnswerRunner finishes the answer, then records its request), so its Failed or Complete state alone does not mean
    /// the record is there: a test that reads, changes or deletes the record waits for this first.
    /// </summary>
    public Task RecordedAsync(MessageId answer) =>
        UntilAsync(
            async () => await Database.ReadAsync(
                    c => c.Scalar<long>(
                        null,
                        "SELECT count(*) FROM ai_request r JOIN generation_task t ON t.id = r.task_id WHERE t.target_message_id = $id;",
                        ("$id", answer.ToString())),
                    CancellationToken.None) > 0,
            expression: $"request of answer {answer} recorded");

    /// <summary>
    /// Waits until the conversation's automatic title task has ended, whatever its outcome (a failed one leaves no title),
    /// and nothing else is unfinished. "Nothing unfinished" alone is not enough: the title task is added only after the
    /// answer has finished and freed its slot (ConversationTitler reads the conversation first), so for a moment nothing
    /// is unfinished and the title task does not exist yet.
    /// </summary>
    public Task TitleEndedAsync(ConversationId conversation) =>
        UntilAsync(
            async () => await Database.ReadAsync(
                    c => c.Scalar<long>(
                        null,
                        "SELECT count(*) FROM generation_task WHERE kind = 'title' AND conversation_id = $id AND state NOT IN ('queued', 'running');",
                        ("$id", conversation.ToString())),
                    CancellationToken.None) > 0
                && Generation.UnfinishedCount == 0,
            expression: $"title task of {conversation} ended");

    /// <summary>Deletes the scope of <paramref name="selected"/> as it is now, the way the confirmation does: inspect, then delete that.</summary>
    public async Task<ConversationDeleteOutcome> DeleteAsync(params ConversationId[] selected) =>
        await ConversationDeletion.DeleteAsync(await ConversationDeletion.InspectAsync(selected, CancellationToken.None), CancellationToken.None);

    /// <summary>
    /// What a wait that ran out reports beside the answer (the run-path timeouts seen on Windows runners, 2026-12-04): whether
    /// storage was paused, how many tasks were unfinished, and the run's steps, so one failure says where the run stood.
    /// Since 2026-12-08 it also says when: how long the harness had been up and the answer had existed, and each step's start
    /// after the answer was made and how long it took (or has run so far). A whole test that was slow, a wait before the
    /// first step, a gap between steps and one slow step then read differently (WebRunFlowTests on Windows CI, 0.8.21).
    /// </summary>
    private async Task<string> WhereItStoodAsync(Message? message)
    {
        var now = DateTimeOffset.UtcNow;
        var up = Seconds(Stopwatch.GetElapsedTime(_builtAt));
        if (message is null)
        {
            return $"harness up {up}; storage {(Health.IsBlocked ? "paused" : "taking writes")}, {Generation.UnfinishedCount} unfinished, steps: no run";
        }

        var steps = "no run";
        if ((await Runs.RunsAsync(message.ConversationId, CancellationToken.None)).TryGetValue(message.Id, out var run))
        {
            steps = string.Join(", ", run.Steps.Select(s => $"{s.Kind} {s.State} +{Seconds(s.StartedAt - message.CreatedAt)} "
                    + (s.FinishedAt is { } finished ? $"took {Seconds(finished - s.StartedAt)}" : $"{Seconds(now - s.StartedAt)} so far")))
                + (run.LimitReached is { } limit ? $", limit {limit}" : string.Empty);
        }

        return $"harness up {up}, answer made {Seconds(now - message.CreatedAt)} ago; storage {(Health.IsBlocked ? "paused" : "taking writes")}, "
            + $"{Generation.UnfinishedCount} unfinished, steps (start after the answer was made, time taken): {steps}";
    }

    private static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0.000 s", CultureInfo.InvariantCulture);

    public async Task<Message?> GetMessageAsync(MessageId id)
    {
        var all = await Database.ReadAsync(
            c =>
            {
                using var cmd = c.Command(null, "SELECT conversation_id FROM message WHERE id = $id;", ("$id", id.ToString()));
                return cmd.ExecuteScalar() as string;
            },
            CancellationToken.None);
        return all is null ? null : (await Store.GetMessagesAsync(ConversationId.Parse(all), CancellationToken.None)).Single(m => m.Id == id);
    }

    public async Task<string?> TaskStateAsync(MessageId answer) =>
        await Database.ReadAsync(
            c =>
            {
                using var cmd = c.Command(null, "SELECT state FROM generation_task WHERE target_message_id = $id;", ("$id", answer.ToString()));
                return cmd.ExecuteScalar() as string;
            },
            CancellationToken.None);

    /// <summary>
    /// Polls <paramref name="condition"/> until it holds; fails after a timeout naming the condition and its caller, and
    /// with <see cref="WaitWatch"/> how often it polled and how the thread pool stood (a stalled process or slow work). The
    /// timeout counts only the time the process runs (<see cref="WaitWatch"/>): a runner that pauses it makes the wait longer.
    /// </summary>
    public static async Task UntilAsync(
        Func<bool> condition,
        int timeoutMs = 5000,
        [CallerArgumentExpression(nameof(condition))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        timeoutMs = TestWaits.Ms(timeoutMs);
        var watch = new WaitWatch(TimeSpan.FromMilliseconds(timeoutMs));
        while (true)
        {
            watch.Poll();
            if (condition())
            {
                return;
            }

            if (watch.IsOver)
            {
                throw await NotReachedAsync(watch, timeoutMs, expression, file, line);
            }

            await Task.Delay(10);
        }
    }

    /// <summary>Like <see cref="UntilAsync(Func{bool}, int, string?, string?, int)"/>, for a condition that reads storage asynchronously.</summary>
    public static async Task UntilAsync(
        Func<Task<bool>> condition,
        int timeoutMs = 5000,
        [CallerArgumentExpression(nameof(condition))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        timeoutMs = TestWaits.Ms(timeoutMs);
        var watch = new WaitWatch(TimeSpan.FromMilliseconds(timeoutMs));
        while (true)
        {
            watch.Poll();
            if (await condition())
            {
                return;
            }

            if (watch.IsOver)
            {
                throw await NotReachedAsync(watch, timeoutMs, expression, file, line);
            }

            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Checks <paramref name="condition"/> repeatedly for <paramref name="durationMs"/> and fails as soon as it breaks:
    /// a "nothing happens" check, in place of a fixed delay followed by one assertion.
    /// </summary>
    public static async Task StaysAsync(
        Func<bool> condition,
        int durationMs,
        [CallerArgumentExpression(nameof(condition))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        var until = DateTime.UtcNow.AddMilliseconds(durationMs);
        do
        {
            Assert.True(condition(), $"Condition broke within {durationMs} ms: {expression} ({Path.GetFileName(file)}:{line}).");
            await Task.Delay(10);
        }
        while (DateTime.UtcNow < until);
        Assert.True(condition(), $"Condition broke within {durationMs} ms: {expression} ({Path.GetFileName(file)}:{line}).");
    }

    /// <summary>Like <see cref="StaysAsync(Func{bool}, int, string?, string?, int)"/>, for a condition that reads storage asynchronously.</summary>
    public static async Task StaysAsync(
        Func<Task<bool>> condition,
        int durationMs,
        [CallerArgumentExpression(nameof(condition))] string? expression = null,
        [CallerFilePath] string? file = null,
        [CallerLineNumber] int line = 0)
    {
        var until = DateTime.UtcNow.AddMilliseconds(durationMs);
        do
        {
            Assert.True(await condition(), $"Condition broke within {durationMs} ms: {expression} ({Path.GetFileName(file)}:{line}).");
            await Task.Delay(10);
        }
        while (DateTime.UtcNow < until);
        Assert.True(await condition(), $"Condition broke within {durationMs} ms: {expression} ({Path.GetFileName(file)}:{line}).");
    }

    private static async Task<TimeoutException> NotReachedAsync(WaitWatch watch, int timeoutMs, string? expression, string? file, int line) =>
        new($"Condition not reached within {timeoutMs} ms: {expression} ({Path.GetFileName(file)}:{line}); {await watch.ReportAsync()}.");

    /// <summary>
    /// The app's own wiring (<see cref="InfrastructureServices.AddMindweaveInfrastructure"/> and
    /// <see cref="ApplicationServices.AddMindweaveApplication"/>) with the test doubles and short timings in place.
    /// </summary>
    private ServiceProvider BuildServices(
        AppPaths paths,
        IChatClient client,
        ICredentialStore credentials,
        Func<IConversationStore, IConversationStore>? wrapStore,
        SqliteDatabaseOptions? databaseOptions,
        int? slots,
        TimeSpan? storageRetry,
        IReadOnlyList<Application.Tools.ITool>? tools,
        Application.Tools.Mcp.McpOptions? mcpOptions)
    {
        var services = new ServiceCollection();
        // Only what Notify.All writes when a subscriber throws is kept, and a test that leaves any fails (health check C1-1).
        services.AddSingleton<ILoggerFactory>(new LoggerFactory([SubscriberFailures]));
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        // Added first: the app's defaults for these are only registered where nothing is yet.
        services.AddSingleton(client);
        // Limited as the platform store is, with a short wait (D2 §2.3: 30 s in the app).
        services.AddSingleton(global::Mindweave.Infrastructure.Credentials.CredentialStores.Limited(credentials, CredentialWait, TimeProvider.System));
        services.AddSingleton<Application.Tools.ISearchProvider>(Search);
        services.AddSingleton<Application.Tools.IWebPageFetcher>(Pages);
        services.AddSingleton<Application.Ai.IEmbeddingClient>(_embeddings ?? Embeddings);

        // The budget tests use small contexts so that a few short messages fill one; the app refuses them when saved.
        services.AddSingleton(new Application.Models.ModelSettingsOptions { MinContextWindow = SmallestContextWindow });
        // Built by hand; a failed pass waits a moment, not minutes.
        services.AddSingleton(new Application.MeaningSearch.MeaningIndexOptions
        {
            BuildAtStart = false,
            FirstPause = TimeSpan.FromMilliseconds(50),
            LongestPause = TimeSpan.FromMilliseconds(200),
            FirstRateWait = TimeSpan.FromMilliseconds(20),
            LongestRateWait = TimeSpan.FromMilliseconds(80),
        });
        services.AddSingleton<Application.Share.IShareMarkdown>(new PlainMarkdown()); // The app's own is in Desktop.
        services.AddSingleton(new StorageHealthOptions { RetryInterval = storageRetry ?? TimeSpan.FromMilliseconds(50) });
        services.AddSingleton(mcpOptions ?? TestMcpOptions);
        services.AddSingleton(new Application.AppEnvironment(
            paths.Channel, "1.2.3", paths.DataDirectory, paths.DatabasePath, paths.BackupDirectory, paths.LogDirectory, Sqlite.Migrations.MigrationCatalog.Default.LatestVersion, "abcdef1"));

        // The background's 30 s wait runs on a clock that stands still unless a test moves it.
        services.AddSingleton(new Application.Workspaces.WorkspaceNamePreparationOptions { Time = PreparationTime });
        services.AddSingleton(new Application.Recommendations.RecommendationOptions { Time = PreparationTime });
        services.AddSingleton(slots is { } count
            ? new GenerationOptions { CheckpointInterval = TimeSpan.FromMilliseconds(50), Slots = count, RetryPause = TimeSpan.FromMilliseconds(20) }
            : new GenerationOptions { CheckpointInterval = TimeSpan.FromMilliseconds(50), RetryPause = TimeSpan.FromMilliseconds(20) });
        // Reading positions and summary drafts save after a short delay.
        services.AddSingleton(new ReadingStateOptions { SaveDelay = TimeSpan.FromMilliseconds(20) });
        services.AddSingleton(new Application.Summaries.SummaryDraftOptions { SaveDelay = TimeSpan.FromMilliseconds(20) });

        if (databaseOptions is not null)
        {
            services.AddSingleton(databaseOptions);
        }

        services.AddMindweaveInfrastructure(paths);
        services.AddMindweaveApplication();

        // Tools a test adds beside the built-in ones (a slow one, one that throws).
        foreach (var tool in tools ?? [])
        {
            services.AddSingleton(tool);
        }

        // Limits outside the ranges Settings allows (a run duration of seconds), frozen into every run as they are.
        if (_runLimits is { } limits)
        {
            services.Replace(ServiceDescriptor.Singleton<Application.Preferences.IToolSettings>(sp =>
                new FixedLimits(sp.GetRequiredService<Application.Preferences.ToolSettingsService>(), limits)));
        }

        // A preference store that fails for some keys.
        if (_wrapPreferences is { } wrapPreferences)
        {
            services.Replace(ServiceDescriptor.Singleton<IPreferenceStore>(sp => wrapPreferences(new SqlitePreferenceStore(sp.GetRequiredService<SqliteDatabase>()))));
        }

        // Replaced after: the services write through the (possibly wrapped) store, while Store stays the real one.
        services.AddSingleton<SqliteConversationStore>();
        services.Replace(ServiceDescriptor.Singleton<IConversationStore>(sp =>
        {
            var store = sp.GetRequiredService<SqliteConversationStore>();
            return wrapStore?.Invoke(store) ?? store;
        }));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    /// <summary>Event subscribers that threw (health check C1-1); checked when the harness is disposed.</summary>
    public SubscriberFailureLog SubscriberFailures { get; } = new();

    /// <summary>Set by a test that throws from a subscriber on purpose.</summary>
    public bool AllowsSubscriberFailures { get; set; }

    public async ValueTask DisposeAsync()
    {
        await Generation.DisposeAsync();
        await McpServers.DisposeAsync();
        await Health.StopAsync();
        await Reading.FlushAsync();
        Reading.Dispose();
        await Drafts.FlushAsync();
        await Database.DisposeAsync();
        await Health.DisposeAsync();
        Drafts.Dispose();
        if (_ownsDirectory)
        {
            _dir.Dispose();
        }

        if (!AllowsSubscriberFailures)
        {
            SubscriberFailures.ThrowIfAny();
        }
    }
}

/// <summary>The app's tool settings, with run limits that bypass the ranges of Settings › Tools.</summary>
internal sealed class FixedLimits(Application.Preferences.IToolSettings inner, Core.Runs.RunLimits limits) : Application.Preferences.IToolSettings
{
    public Task<bool> GetEnabledAsync(CancellationToken cancellationToken) => inner.GetEnabledAsync(cancellationToken);

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken) => inner.SetEnabledAsync(enabled, cancellationToken);

    public Task<Core.Runs.RunLimits> GetLimitsAsync(CancellationToken cancellationToken) => Task.FromResult(limits);

    public Task<Core.Runs.RunLimits> SetLimitsAsync(Core.Runs.RunLimits limits, CancellationToken cancellationToken) => inner.SetLimitsAsync(limits, cancellationToken);
}
