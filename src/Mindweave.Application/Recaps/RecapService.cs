using Microsoft.Extensions.Logging;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Storage;
using Mindweave.Application.SummaryNetwork;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Recaps;

/// <summary>A recap was written, or one of its questions ended: pages showing the conversation read it again.</summary>
public sealed record RecapChange(WorkspaceId Workspace, ConversationId Conversation);

/// <summary>Why a recap asked for (“写回顾”, requirements §10.10.8) was not written.</summary>
public enum RecapRequestProblem
{
    /// <summary>Its recap already covers its last finished answer: with no new messages there is no new recap.</summary>
    UpToDate,

    /// <summary>It is archived, gone, or has no finished answer yet.</summary>
    NothingToRecap,

    /// <summary>No model is set for background work.</summary>
    NotConfigured,

    /// <summary>Storage is paused: nothing can be saved.</summary>
    StoragePaused,

    /// <summary>The application is closing.</summary>
    Unavailable,

    /// <summary>The service failed; <see cref="RecapRequestOutcome.Error"/> says how.</summary>
    Failed,

    /// <summary>The answer had no usable key point.</summary>
    Unusable,

    /// <summary>A newer answer came while it was written, so it was not saved.</summary>
    MovedOn,
}

/// <summary>What a recap asked for came to: written, or the problem (and, when the service failed, how).</summary>
public sealed record RecapRequestOutcome(RecapRequestProblem? Problem, GenerationErrorKind? Error = null)
{
    public static readonly RecapRequestOutcome Written = new((RecapRequestProblem?)null);

    public bool IsWritten => Problem is null;

    public static RecapRequestOutcome Refused(RecapRequestProblem problem, GenerationErrorKind? error = null) => new(problem, error);
}

/// <summary>What the pages read of recaps and change in them.</summary>
public interface IRecaps
{
    event EventHandler<RecapChange>? Changed;

    /// <summary>The conversation's recap with its open questions; null when it has none (or it cannot be read).</summary>
    Task<ConversationRecap?> GetAsync(ConversationId conversation, CancellationToken cancellationToken);

    /// <summary>The recaps of those of <paramref name="conversations"/> that have one: the branch entries of a page (R3).</summary>
    Task<IReadOnlyDictionary<ConversationId, ConversationRecap>> GetManyAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="limit"/> open questions of the workspace's visible conversations, newest recap first (R4).</summary>
    Task<IReadOnlyList<WaitingQuestion>> OpenQuestionsAsync(WorkspaceId workspace, int limit, CancellationToken cancellationToken);

    /// <summary>For each conversation of the workspace with a recap, how many of its questions are open.</summary>
    Task<IReadOnlyDictionary<ConversationId, RecapMark>> MarksAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>A question left open was asked or marked “不感兴趣” (not interested). False when it was no longer open.</summary>
    Task<bool> EndQuestionAsync(WorkspaceId workspace, OpenQuestionId question, OpenQuestionState state, CancellationToken cancellationToken);

    /// <summary>
    /// “写回顾”: writes the conversation's recap now, at the priority of a summary, outside the limits per check and per day
    /// and with “自动写回顾” off too (requirements §10.10.8). A second request while one runs for it joins that one.
    /// </summary>
    Task<RecapRequestOutcome> WriteNowAsync(WorkspaceId workspace, ConversationId conversation, CancellationToken cancellationToken);
}

/// <summary>Starts the recap checks once the data is open (the application's start; tests check by hand).</summary>
public interface IRecapChecks
{
    void Start();
}

/// <summary>When the recap check runs: <see cref="Time"/> is its clock, which tests stand still.</summary>
public sealed class RecapOptions
{
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Between two checks while the application runs.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Check as soon as <see cref="RecapService.Start"/> is called; tests turn it off and check by hand.</summary>
    public bool CheckAtStart { get; init; } = true;
}

/// <summary>
/// Writes recaps (requirements v0.33 §10.10; return-and-review.md R1, R2). A check at start and once an hour reads stored
/// times, weights and the user's actions only (<see cref="RecapSchedule"/>); each due conversation then gets one request through the
/// generation coordinator at idle priority, recorded as <c>recap</c>, one after another. A request that is refused or
/// fails saves nothing and ends the check: the rest wait for the next. Nothing is re-sent after a restart.
/// </summary>
public sealed partial class RecapService : IRecaps, IRecapChecks, IDisposable
{
    private readonly IRecapStore _store;
    private readonly IWorkspaceStore _workspaces;
    private readonly IConversationStore _conversations;
    private readonly ISummaryNetworkStore _network;
    private readonly ModelSettingsService _models;
    private readonly StorageHealth _health;
    private readonly GenerationCoordinator _generation;
    private readonly IRecapSettings _settings;
    private readonly RecapOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<RecapService> _logger;
    private readonly BackgroundTasks _work;
    private readonly Lock _gate = new();
    private Task<int>? _checking;
    private readonly Dictionary<ConversationId, Task<RecapRequestOutcome>> _asked = [];
    private readonly List<DateTimeOffset> _askedAt = [];
    private int _started;

    public RecapService(
        IRecapStore store,
        IWorkspaceStore workspaces,
        IConversationStore conversations,
        ISummaryNetworkStore network,
        ModelSettingsService models,
        StorageHealth health,
        GenerationCoordinator generation,
        IRecapSettings settings,
        RecapOptions options,
        IClock clock,
        ILogger<RecapService> logger)
    {
        _store = store;
        _workspaces = workspaces;
        _conversations = conversations;
        _network = network;
        _models = models;
        _health = health;
        _generation = generation;
        _settings = settings;
        _options = options;
        _clock = clock;
        _logger = logger;
        _work = new BackgroundTasks(ex => LogCrashed(_logger, ex));
    }

    public event EventHandler<RecapChange>? Changed;

    /// <summary>Starts the checks, once: the first now (unless the options say not), then one per interval.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
        {
            _work.Track(LoopAsync());
        }
    }

    /// <summary>Stops the checks (the session ends) and completes once none is in flight, before the database closes.</summary>
    public Task StopAsync()
    {
        _work.Stop();
        return _work.SettledAsync();
    }

    public async Task<ConversationRecap?> GetAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        await _store.GetAsync(conversation, cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyDictionary<ConversationId, ConversationRecap>> GetManyAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        conversations.Count == 0
            ? Task.FromResult<IReadOnlyDictionary<ConversationId, ConversationRecap>>(new Dictionary<ConversationId, ConversationRecap>())
            : _store.GetManyAsync(conversations, cancellationToken);

    public Task<IReadOnlyList<WaitingQuestion>> OpenQuestionsAsync(WorkspaceId workspace, int limit, CancellationToken cancellationToken) =>
        _store.OpenQuestionsAsync(workspace, limit, cancellationToken);

    public Task<IReadOnlyDictionary<ConversationId, RecapMark>> MarksAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        _store.MarksAsync(workspace, cancellationToken);

    public async Task<bool> EndQuestionAsync(WorkspaceId workspace, OpenQuestionId question, OpenQuestionState state, CancellationToken cancellationToken)
    {
        if (state == OpenQuestionState.Open)
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "A question left open never opens again.");
        }

        if (await _store.EndQuestionAsync(question, state, _clock.UtcNow, cancellationToken).ConfigureAwait(false) is not { } conversation)
        {
            return false;
        }

        Notify.All(Changed, this, new RecapChange(workspace, conversation), _logger);
        return true;
    }

    /// <summary>
    /// One check: works out which conversations are due and writes their recaps, one after another. Returns how many were
    /// written. Does nothing while recaps are off, no model is connected, or storage is paused. A check asked for while
    /// one runs is that one.
    /// </summary>
    public Task<int> CheckAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return _checking is { IsCompleted: false } running ? running : _checking = CheckOnceAsync(cancellationToken);
        }
    }

    private async Task<int> CheckOnceAsync(CancellationToken stop)
    {
        if (!CanSend || !await _settings.GetAutoAsync(stop).ConfigureAwait(false))
        {
            return 0;
        }

        if (await _models.GetSnapshotAsync(ModelRole.Background, stop).ConfigureAwait(false) is null)
        {
            return 0;
        }

        var now = _clock.UtcNow;
        var candidates = new List<RecapCandidate>();
        var listed = new Dictionary<ConversationId, (WorkspaceId Workspace, ConversationSummary Item)>();
        foreach (var workspace in await _workspaces.ListAsync(stop).ConfigureAwait(false))
        {
            var conversations = await _conversations.ListAsync(workspace.Id, stop).ConfigureAwait(false);
            var questions = await _network.QuestionCountsAsync(workspace.Id, stop).ConfigureAwait(false);
            var times = (await _store.TimesAsync(workspace.Id, stop).ConfigureAwait(false)).ToDictionary(t => t.Conversation);
            var weights = ConversationWeights.Of(conversations.ToDictionary(c => c.Conversation.Id, c => c.Parent), questions);
            var actions = await _store.ActionsAsync(workspace.Id, RecapSchedule.ComeBackGap, stop).ConfigureAwait(false);
            foreach (var item in conversations)
            {
                var id = item.Conversation.Id;
                listed[id] = (workspace.Id, item);
                var time = times.GetValueOrDefault(id);
                candidates.Add(new RecapCandidate(
                    id, workspace.Id, questions.GetValueOrDefault(id), weights[id], item.IsArchived || item.IsHidden,
                    time?.LastAnswerAt, time?.LastReadAt, time?.LastCompleteSeq, time?.RecapCoversSeq, actions.GetValueOrDefault(id) ?? RecapActions.None));
            }
        }

        // Recaps written on request are outside the limit per day; those of this session are not counted against it.
        var since = now - TimeSpan.FromDays(1);
        int askedToday;
        lock (_gate)
        {
            askedToday = _askedAt.Count(at => at >= since);
        }

        var today = Math.Max(0, await _store.CountWrittenSinceAsync(since, stop).ConfigureAwait(false) - askedToday);
        var written = 0;
        foreach (var due in RecapSchedule.Due(candidates, now, today))
        {
            var (workspace, item) = listed[due.Conversation];
            var outcome = await WriteAsync(workspace, item, stop).ConfigureAwait(false);
            if (outcome == Written.Stop)
            {
                break;
            }

            if (outcome == Written.Saved)
            {
                written++;
            }
        }

        return written;
    }

    private bool CanSend => !_work.IsStopped && !_generation.IsClosed && !_health.IsBlocked;

    public Task<RecapRequestOutcome> WriteNowAsync(WorkspaceId workspace, ConversationId conversation, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_asked.TryGetValue(conversation, out var running))
            {
                return running;
            }

            var task = AskedAsync(workspace, conversation, cancellationToken);
            _asked[conversation] = task;
            return task;
        }
    }

    private async Task<RecapRequestOutcome> AskedAsync(WorkspaceId workspace, ConversationId conversation, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Yield();
            return await WriteAskedAsync(workspace, conversation, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _asked.Remove(conversation);
            }
        }
    }

    private async Task<RecapRequestOutcome> WriteAskedAsync(WorkspaceId workspace, ConversationId id, CancellationToken stop)
    {
        if (_work.IsStopped || _generation.IsClosed)
        {
            return RecapRequestOutcome.Refused(RecapRequestProblem.Unavailable);
        }

        if (_health.IsBlocked)
        {
            return RecapRequestOutcome.Refused(RecapRequestProblem.StoragePaused);
        }

        if (await _models.GetSnapshotAsync(ModelRole.Background, stop).ConfigureAwait(false) is not { } model)
        {
            return RecapRequestOutcome.Refused(RecapRequestProblem.NotConfigured);
        }

        var item = (await _conversations.ListAsync(workspace, stop).ConfigureAwait(false)).FirstOrDefault(c => c.Conversation.Id == id);
        if (item is null || item.IsArchived || item.IsHidden)
        {
            return RecapRequestOutcome.Refused(RecapRequestProblem.NothingToRecap);
        }

        var messages = await _conversations.GetMessagesAsync(id, stop).ConfigureAwait(false);
        var earlier = await _store.GetAsync(id, stop).ConfigureAwait(false);
        var dismissed = await _store.DismissedAsync(id, stop).ConfigureAwait(false);
        var name = ConversationNames.Of(item.Conversation.Title, item.Quote, item.FirstQuestion);
        if (RecapPrompt.SelectInput(name, messages, earlier, dismissed) is not { } input)
        {
            return RecapRequestOutcome.Refused(earlier is not null ? RecapRequestProblem.UpToDate : RecapRequestProblem.NothingToRecap);
        }

        // Asked for, it queues at the priority of a summary (return-and-review.md R2, “写回顾”): with the user's own work.
        var result = await _generation.TryRequestTransientAsync(
            RecapPrompt.Request(model, input),
            stop,
            GenerationPriority.User,
            new RequestAttribution(workspace, RequestAttribution.Recap)).ConfigureAwait(false);
        switch (result)
        {
            case TransientResult.Refused { Reason: TransientRefusal.StoragePaused }:
                return RecapRequestOutcome.Refused(RecapRequestProblem.StoragePaused);
            case TransientResult.Refused:
                return RecapRequestOutcome.Refused(RecapRequestProblem.Unavailable);
            case TransientResult.Failed { Kind: var kind }:
                LogNotWritten(_logger, result);
                return RecapRequestOutcome.Refused(RecapRequestProblem.Failed, kind);
        }

        if (RecapPrompt.Parse(((TransientResult.Done)result).Text, dismissed.Select(RecommendationText.Normalize).ToHashSet(StringComparer.Ordinal)) is not { } draft)
        {
            LogUnusable(_logger);
            return RecapRequestOutcome.Refused(RecapRequestProblem.Unusable);
        }

        var at = _clock.UtcNow;
        try
        {
            if (!await _store.SaveAsync(id, draft, input.CoversSeq, Guid.CreateVersion7(), at, CancellationToken.None).ConfigureAwait(false))
            {
                return RecapRequestOutcome.Refused(RecapRequestProblem.MovedOn);
            }
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            return RecapRequestOutcome.Refused(RecapRequestProblem.StoragePaused);
        }

        lock (_gate)
        {
            _askedAt.RemoveAll(t => t < at - TimeSpan.FromDays(1));
            _askedAt.Add(at);
        }

        Notify.All(Changed, this, new RecapChange(workspace, id), _logger);
        return RecapRequestOutcome.Written;
    }

    private async Task<Written> WriteAsync(WorkspaceId workspace, ConversationSummary item, CancellationToken stop)
    {
        // Each request asks again: the choice may have been turned off, or the model removed, while an earlier one ran.
        if (!CanSend || !await _settings.GetAutoAsync(stop).ConfigureAwait(false)
            || await _models.GetSnapshotAsync(ModelRole.Background, stop).ConfigureAwait(false) is not { } model)
        {
            return Written.Stop;
        }

        var id = item.Conversation.Id;
        var messages = await _conversations.GetMessagesAsync(id, stop).ConfigureAwait(false);
        var earlier = await _store.GetAsync(id, stop).ConfigureAwait(false);
        var dismissed = await _store.DismissedAsync(id, stop).ConfigureAwait(false);
        var name = ConversationNames.Of(item.Conversation.Title, item.Quote, item.FirstQuestion);
        if (RecapPrompt.SelectInput(name, messages, earlier, dismissed) is not { } input)
        {
            return Written.Skipped;
        }

        // The choice is read again once the request has its idle slot: turned off while it waited, nothing is sent.
        var result = await _generation.TryRequestTransientAsync(
            RecapPrompt.Request(model, input),
            stop,
            GenerationPriority.Idle,
            new RequestAttribution(workspace, RequestAttribution.Recap),
            stillWanted: _settings.GetAutoAsync).ConfigureAwait(false);
        if (result is not TransientResult.Done { Text: var output })
        {
            LogNotWritten(_logger, result);
            return Written.Stop;
        }

        if (RecapPrompt.Parse(output, dismissed.Select(RecommendationText.Normalize).ToHashSet(StringComparer.Ordinal)) is not { } draft)
        {
            LogUnusable(_logger);
            return Written.Skipped;
        }

        try
        {
            if (!await _store.SaveAsync(id, draft, input.CoversSeq, Guid.CreateVersion7(), _clock.UtcNow, CancellationToken.None).ConfigureAwait(false))
            {
                return Written.Skipped;
            }
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            return Written.Stop;
        }

        Notify.All(Changed, this, new RecapChange(workspace, id), _logger);
        return Written.Saved;
    }

    private async Task LoopAsync()
    {
        var stop = _work.Token;
        var first = _options.CheckAtStart;
        while (!stop.IsCancellationRequested)
        {
            if (first)
            {
                try
                {
                    await CheckAsync(stop).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
#pragma warning disable CA1031 // A check that fails (storage, a closing database) writes nothing; the next one tries again.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    LogCheckFailed(_logger, ex);
                }
            }

            first = true;
            try
            {
                await Task.Delay(_options.Interval, _options.Time, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public void Dispose() => _work.Stop();

    private enum Written
    {
        Saved,
        Skipped,
        Stop,
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Recap not written: {Result}")]
    private static partial void LogNotWritten(ILogger logger, TransientResult result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recap not written: the answer had no usable key point")]
    private static partial void LogUnusable(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recap check failed; the next check tries again")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recaps stopped unexpectedly")]
    private static partial void LogCrashed(ILogger logger, Exception exception);
}
