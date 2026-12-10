using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.MeaningSearch;

/// <summary>Where the index for search by meaning stands, as Settings show it.</summary>
public enum MeaningIndexPhase
{
    /// <summary>No model for search by meaning is chosen: search is by keyword, as before.</summary>
    Off,

    /// <summary>Vectors are being made.</summary>
    Building,

    /// <summary>The provider asked to slow down; building waits and goes on by itself (it does not fail).</summary>
    Waiting,

    /// <summary>The model could not be used (<see cref="MeaningIndexState.Error"/>); building continues later by itself.</summary>
    Paused,

    /// <summary>Everything there is has a vector; new content is added once it is saved.</summary>
    Ready,
}

/// <summary>
/// The index's state: how many summaries, questions and answers, and attachments' chunks have vectors of <paramref name="Model"/> out of how many there are, and,
/// when paused, why (<paramref name="Error"/> and the service's <paramref name="Detail"/>). <paramref name="SetAside"/> of
/// those without a vector were refused by the service and are not sent again in this run of the app (health check P8-5).
/// </summary>
public sealed record MeaningIndexState(MeaningIndexPhase Phase, int Done, int Total, string? Model = null, GenerationErrorKind? Error = null, string? Detail = null, int SetAside = 0)
{
    public static MeaningIndexState Off { get; } = new(MeaningIndexPhase.Off, 0, 0);
}

/// <summary>The index for search by meaning as Settings use it (requirements §10.11.3, items 2 and 4).</summary>
public interface IMeaningIndex
{
    /// <summary>The state changed. Raised on worker threads.</summary>
    event EventHandler? Changed;

    MeaningIndexState State { get; }

    /// <summary>Starts building once the data is open (the application's start; tests build by hand).</summary>
    void Start();

    /// <summary>About how many characters building the index sends, in all workspaces (what Settings state before a model elsewhere is chosen).</summary>
    Task<long> IndexedCharactersAsync(CancellationToken cancellationToken);
}

/// <summary>Timings of the index builder; tests shorten them.</summary>
public sealed class MeaningIndexOptions
{
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>While ready, a look for content that came in without a signal (an attachment's text, an import).</summary>
    public TimeSpan IdleCheck { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The first wait after the provider failed or could not be reached; it doubles up to <see cref="LongestPause"/>.</summary>
    public TimeSpan FirstPause { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan LongestPause { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The first wait after a 429 that named none; it doubles up to <see cref="LongestRateWait"/>.</summary>
    public TimeSpan FirstRateWait { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan LongestRateWait { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Texts per embedding request: some services take no more than ten.</summary>
    public int TextsPerRequest { get; init; } = 10;

    /// <summary>Pieces of content read per round.</summary>
    public int PiecesPerRound { get; init; } = 10;

    /// <summary>Start building once <see cref="MeaningIndex.Start"/> is called; tests build by hand with <see cref="MeaningIndex.BuildAsync"/>.</summary>
    public bool BuildAtStart { get; init; } = true;
}

/// <summary>
/// Builds and keeps the index for search by meaning (requirements §10.11.3, item 4; architecture §18.4). It holds what item 3
/// lists and nothing else: summaries, questions and answers, and attachments; never a tool result, a draft not yet sent, or a
/// question taken back with its attempts and attachments. A background loop of the lowest priority: each embedding request
/// takes a slot of the generation coordinator at idle priority, so it starts only when no other work waits and gives its slot
/// up as soon as some does. It works in rounds of a few pieces, writes each round's vectors at once, and so continues after a
/// restart where it stopped. Another model's vectors are deleted first, with those of content no longer searched (a question
/// taken back, its attempts and attachments, a summary's earlier version); with no
/// model chosen, all are. A provider that cannot be reached pauses building, and a provider that asks to slow down
/// makes it wait; either way it goes on by itself, and at once when the setting changes. Each request reads the setting
/// first and again once its key is read, so a pass that finds it changed sends nothing more to the model it started with and
/// begins again. A request the service refuses for its text (too long, filtered, a vector that cannot be used) is sent again
/// one text at a time, and the content whose text it refuses is set aside for this run of the app, so it does not stop the
/// content behind it; but when nothing in a pass is taken, the service is refusing everything and building pauses. New
/// content is added when work ends (an answer, a summary) and in a periodic look.
/// </summary>
public sealed partial class MeaningIndex : IMeaningIndex, IDisposable
{
    private readonly IEmbeddingStore _store;
    private readonly ModelSettingsService _models;
    private readonly GenerationCoordinator _generation;
    private readonly EmbeddingRequests _requests;
    private readonly MeaningIndexOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<MeaningIndex> _logger;
    private readonly BackgroundTasks _work;
    private readonly SemaphoreSlim _building = new(1, 1);
    private TaskCompletionSource _contentSignal = NewSignal();
    private TaskCompletionSource _settingsSignal = NewSignal();
    private MeaningIndexState _state = MeaningIndexState.Off;
    private int _started;

    public MeaningIndex(
        IEmbeddingStore store,
        ModelSettingsService models,
        GenerationCoordinator generation,
        EmbeddingRequests requests,
        MeaningIndexOptions options,
        IClock clock,
        ILogger<MeaningIndex> logger)
    {
        _store = store;
        _models = models;
        _generation = generation;
        _requests = requests;
        _options = options;
        _clock = clock;
        _logger = logger;
        _work = new BackgroundTasks(ex => LogCrashed(_logger, ex));
        _models.Changed += OnSettingsChanged;
        _generation.AnswerFinished += OnContentSaved;
        _generation.SummaryTaskFinished += OnContentSaved;
    }

    public event EventHandler? Changed;

    public MeaningIndexState State => Volatile.Read(ref _state);

    public Task<long> IndexedCharactersAsync(CancellationToken cancellationToken) => _store.IndexedCharactersAsync(cancellationToken);

    /// <summary>Starts building, once, as soon as the data is open (the application's start).</summary>
    public void Start()
    {
        if (_options.BuildAtStart && Interlocked.Exchange(ref _started, 1) == 0)
        {
            _work.Track(LoopAsync());
        }
    }

    /// <summary>Stops building (the session ends) and completes once no request is in flight, before the database closes.</summary>
    public Task StopAsync()
    {
        _work.Stop();
        return _work.SettledAsync();
    }

    /// <summary>Something was saved that may have new content: an idle builder looks at once.</summary>
    public void Notice() => Volatile.Read(ref _contentSignal).TrySetResult();

    /// <summary>
    /// One pass: brings the stored vectors in line with the chosen model and indexes everything pending, round by round.
    /// Returns how long to wait before the next pass when it had to stop (a failure or the provider's limit), or null when it
    /// is done. Tests call it by hand.
    /// </summary>
    public async Task<TimeSpan?> BuildAsync(CancellationToken cancellationToken)
    {
        await _building.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await PassAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _building.Release();
        }
    }

    private TimeSpan _pause = TimeSpan.Zero;
    private TimeSpan _rateWait = TimeSpan.Zero;

    /// <summary>
    /// Content whose text the service refused, set aside for this run of the app and for <see cref="_setAsideFor"/> (health
    /// check P8-5): a later pass does not send it again, so it does not stop the content behind it. Nothing is stored about it,
    /// so the next start tries it again. Read and written only inside a pass.
    /// </summary>
    private readonly HashSet<ContentKey> _setAside = [];
    private ModelSnapshot? _setAsideFor;

    private async Task<TimeSpan?> PassAsync(CancellationToken stop)
    {
        var chosen = await _models.GetEmbeddingAsync(stop).ConfigureAwait(false);
        var model = await _models.GetSnapshotAsync(ModelRole.Embedding, stop).ConfigureAwait(false);
        if (chosen is null)
        {
            // The setting is empty (or its connection was removed): no vectors are kept, search is by keyword.
            if (await _store.DeleteOthersAsync(null, stop).ConfigureAwait(false) > 0)
            {
                LogCleared(_logger);
            }

            SetState(MeaningIndexState.Off);
            return null;
        }

        var identity = EmbeddingRequests.IdentityOf(model ?? new ModelSnapshot(chosen.ModelConfigId, chosen.BaseUrl, chosen.Protocol, chosen.Model, chosen.CredentialRef, null, chosen.Capabilities));
        await _store.DeleteOthersAsync(identity, stop).ConfigureAwait(false);
        var progress = await _store.ProgressAsync(identity, stop).ConfigureAwait(false);
        if (model is null)
        {
            // Chosen, but its key was removed: nothing can be sent until the connection has one again.
            SetState(new MeaningIndexState(MeaningIndexPhase.Paused, progress.Done, progress.Total, chosen.Model, GenerationErrorKind.NotConfigured, null));
            return null;
        }

        if (_setAsideFor != model)
        {
            // Another model, or its connection changed: what the last one refused gets a new chance.
            _setAside.Clear();
            _setAsideFor = model;
        }

        // Until the service takes some text in this pass, a refusal may be the service's, not the text's: such content is
        // skipped for the rest of the pass and set aside once the service takes something. When it takes nothing, building
        // pauses with the reason, as for any other failure.
        var taken = false;
        var suspects = new HashSet<ContentKey>();
        var refusedTexts = 0;
        ChatClientException? lastRefusal = null;
        while (true)
        {
            stop.ThrowIfCancellationRequested();
            var pending = await _store.PendingAsync(identity, _options.PiecesPerRound + _setAside.Count + suspects.Count, stop).ConfigureAwait(false);
            var round = pending.Where(p => !_setAside.Contains(KeyOf(p)) && !suspects.Contains(KeyOf(p))).Take(_options.PiecesPerRound).ToList();
            if (round.Count == 0)
            {
                if (suspects.Count > 0)
                {
                    return Paused(lastRefusal!, model, progress);
                }

                // All that is left of the set-aside content was read above; content deleted meanwhile is no longer counted.
                _setAside.IntersectWith(pending.Select(KeyOf));
                _pause = TimeSpan.Zero;
                SetState(new MeaningIndexState(MeaningIndexPhase.Ready, progress.Done, progress.Total, model.Model, SetAside: _setAside.Count));
                return null;
            }

            if (State.Phase is not MeaningIndexPhase.Paused and not MeaningIndexPhase.Waiting || progress.Done != State.Done)
            {
                SetState(new MeaningIndexState(MeaningIndexPhase.Building, progress.Done, progress.Total, model.Model, SetAside: _setAside.Count));
            }

            foreach (var workspace in round.GroupBy(p => p.Workspace))
            {
                var pieces = workspace.SelectMany(Cut).ToList();
                var vectors = new float[]?[pieces.Count];
                var refused = new HashSet<ContentKey>();
                foreach (var batch in Enumerable.Range(0, pieces.Count).Chunk(Math.Max(1, _options.TextsPerRequest)))
                {
                    var sent = await EmbedAsync(model, workspace.Key, [.. batch.Select(i => pieces[i].Text)], progress, stop).ConfigureAwait(false);
                    if (sent.Refusal is null)
                    {
                        if (sent.Vectors is null)
                        {
                            // No wait: the setting no longer names the model read above (turned off, another model chosen, its
                            // connection changed or lost its key). Nothing more goes to it; the pass begins again with the setting
                            // as it is now, which deletes the vectors that no longer fit.
                            return sent.Wait ?? await PassAsync(stop).ConfigureAwait(false);
                        }

                        for (var k = 0; k < batch.Length; k++)
                        {
                            vectors[batch[k]] = sent.Vectors[k];
                        }

                        taken = true;
                        continue;
                    }

                    // A request is refused whole: its texts go one at a time, to find those the service refuses.
                    foreach (var i in batch)
                    {
                        var one = batch.Length == 1 ? sent : await EmbedAsync(model, workspace.Key, [pieces[i].Text], progress, stop).ConfigureAwait(false);
                        if (one.Vectors is { } vector)
                        {
                            vectors[i] = vector[0];
                            taken = true;
                        }
                        else if (one.Refusal is { } refusal)
                        {
                            refused.Add(pieces[i].Content);
                            lastRefusal = refusal;
                            refusedTexts++;
                        }
                        else
                        {
                            return one.Wait ?? await PassAsync(stop).ConfigureAwait(false);
                        }
                    }

                    if (!taken && refusedTexts >= Math.Max(1, _options.TextsPerRequest))
                    {
                        // A request's worth of texts refused one by one and none taken: the service refuses everything.
                        return Paused(lastRefusal!, model, progress);
                    }
                }

                if (taken)
                {
                    var before = _setAside.Count;
                    _setAside.UnionWith(suspects);
                    _setAside.UnionWith(refused);
                    suspects.Clear();
                    if (_setAside.Count > before)
                    {
                        LogSetAside(_logger, lastRefusal!.Kind, _setAside.Count - before);
                    }
                }
                else
                {
                    suspects.UnionWith(refused);
                }

                // The other content is saved; of refused content nothing is, so it stays pending for the next start.
                var kept = Enumerable.Range(0, pieces.Count).Where(i => !refused.Contains(pieces[i].Content)).ToList();
                if (kept.Count > 0)
                {
                    await _store.SaveAsync(
                            identity,
                            workspace.Key,
                            [.. kept.Select(i => new EmbeddedPiece(pieces[i].Kind, pieces[i].Owner, pieces[i].Part, pieces[i].Start, pieces[i].End, vectors[i]!))],
                            _clock.UtcNow,
                            stop)
                        .ConfigureAwait(false);
                }
            }

            progress = await _store.ProgressAsync(identity, stop).ConfigureAwait(false);
            SetState(new MeaningIndexState(MeaningIndexPhase.Building, progress.Done, progress.Total, model.Model, SetAside: _setAside.Count));
        }
    }

    /// <summary>The result of one request: its vectors; or how long to wait; or the service's refusal of its text.</summary>
    private readonly record struct Sent(float[][]? Vectors, TimeSpan? Wait, ChatClientException? Refusal);

    /// <summary>
    /// One request in an idle slot. Returns the vectors, or how long to wait: the provider's limit makes building wait (and
    /// say so); a failure pauses it with the reason, longer each time. A slot given up to other work is asked for again. A
    /// failure that may be about the texts sent (too long, filtered, refused as invalid, a vector that cannot be used) is
    /// returned as the refusal, and the caller decides. No vectors, no wait and no refusal: the setting no longer names
    /// <paramref name="model"/>, and nothing was sent.
    /// </summary>
    private async Task<Sent> EmbedAsync(ModelSnapshot model, WorkspaceId workspace, IReadOnlyList<string> texts, EmbeddingProgress progress, CancellationToken stop)
    {
        while (true)
        {
            float[][]? vectors = null;
            var changed = false;
            try
            {
                var refusal = await _generation.RunInSlotAsync(
                        model,
                        GenerationPriority.Idle,
                        async slot =>
                        {
                            // Each request reads the setting once it has its slot, after any wait for other work, and again
                            // once its key is read, just before it is sent: the key store can wait on the user (a keychain
                            // prompt) for up to its time limit. The user may have turned search by meaning off or chosen
                            // another model meanwhile (health check P8-1); nothing is sent then.
                            if (!await StillChosenAsync(model, slot).ConfigureAwait(false))
                            {
                                changed = true;
                                return;
                            }

                            var key = await _requests.ReadKeyAsync(model, slot).ConfigureAwait(false);
                            if (!await StillChosenAsync(model, slot).ConfigureAwait(false))
                            {
                                changed = true;
                                return;
                            }

                            vectors = await _requests.EmbedAsync(model, workspace, texts, key, slot).ConfigureAwait(false);
                        },
                        stop)
                    .ConfigureAwait(false);
                switch (refusal)
                {
                    case null when changed:
                        return default;
                    case null:
                        _rateWait = TimeSpan.Zero;
                        return new Sent(vectors, null, null);
                    case TransientRefusal.Preempted:
                        continue;
                    default:
                        // An exit closed the coordinator, or storage paused: try again later, quietly.
                        return new Sent(null, _options.FirstPause, null);
                }
            }
            catch (ChatClientException ex) when (ex.Kind == GenerationErrorKind.QuotaOrRateLimited && ex.HttpStatus == 429)
            {
                _rateWait = ex.RetryAfter ?? Next(_rateWait, _options.FirstRateWait, _options.LongestRateWait);
                SetState(new MeaningIndexState(MeaningIndexPhase.Waiting, progress.Done, progress.Total, model.Model, ex.Kind, ex.Message, _setAside.Count));
                return new Sent(null, _rateWait, null);
            }
            catch (ChatClientException ex) when (MayBeAboutTheText(ex))
            {
                return new Sent(null, null, ex);
            }
            catch (ChatClientException ex)
            {
                return new Sent(null, Paused(ex, model, progress), null);
            }
        }
    }

    /// <summary>The setting still names <paramref name="model"/>, its connection unchanged and its key not removed.</summary>
    private async Task<bool> StillChosenAsync(ModelSnapshot model, CancellationToken stop) =>
        await _models.GetSnapshotAsync(ModelRole.Embedding, stop).ConfigureAwait(false) == model;

    /// <summary>
    /// A failure that one text can cause while others pass: the text is too long for the model, a filter refused it, the service
    /// refused the request as invalid (a 4xx it names no other cause for), or a vector came back that cannot be used. Not a
    /// redirect, which is about the address.
    /// </summary>
    private static bool MayBeAboutTheText(ChatClientException ex) => ex.Kind switch
    {
        GenerationErrorKind.ContextTooLong or GenerationErrorKind.ContentFiltered => true,
        GenerationErrorKind.InvalidResponse => ex.HttpStatus is not (>= 300 and < 400),
        _ => false,
    };

    /// <summary>Building pauses with the reason, longer each time; it goes on by itself.</summary>
    private TimeSpan Paused(ChatClientException ex, ModelSnapshot model, EmbeddingProgress progress)
    {
        _pause = Next(_pause, _options.FirstPause, _options.LongestPause);
        LogPaused(_logger, ex.Kind, (int)_pause.TotalSeconds);
        SetState(new MeaningIndexState(MeaningIndexPhase.Paused, progress.Done, progress.Total, model.Model, ex.Kind, ex.Message, _setAside.Count));
        return _pause;
    }

    private static TimeSpan Next(TimeSpan last, TimeSpan first, TimeSpan longest) =>
        last <= TimeSpan.Zero ? first : TimeSpan.FromTicks(Math.Min(longest.Ticks, last.Ticks * 2));

    /// <summary>One content as the pending list names it: a summary version, a message, or an attachment's chunk.</summary>
    private readonly record struct ContentKey(EmbeddedKind Kind, string Owner, int Part);

    private static ContentKey KeyOf(PendingContent content) => new(content.Kind, content.Owner, content.Part);

    /// <summary>A piece to embed: its content, its owner, part and characters in the owner's text, and the text sent for it.</summary>
    private sealed record Piece(ContentKey Content, EmbeddedKind Kind, string Owner, int Part, int Start, int End, string Text);

    /// <summary>
    /// The pieces of one content: a summary in parts of about a chunk each (architecture §15.2's chunker), each sent with the
    /// summary's title; an attachment's chunk as it is, with the attachment's name. The title helps a short part find its meaning.
    /// </summary>
    private static IEnumerable<Piece> Cut(PendingContent content) => content.Kind switch
    {
        EmbeddedKind.Chunk => [new Piece(KeyOf(content), content.Kind, content.Owner, content.Part, content.Start, content.Start + content.Text.Length, WithTitle(content.Title, content.Text))],
        _ => ResourceChunker.Split(content.Text).Select(c => new Piece(KeyOf(content), content.Kind, content.Owner, c.Ordinal, c.Start, c.End, WithTitle(content.Title, content.Text[c.Start..c.End]))),
    };

    private static string WithTitle(string title, string text) => title.Length == 0 ? text : $"{title}\n\n{text}";

    private async Task LoopAsync()
    {
        var stop = _work.Token;
        while (!stop.IsCancellationRequested)
        {
            // Fresh signals before each pass: anything saved or chosen meanwhile brings the next pass at once.
            Interlocked.Exchange(ref _contentSignal, NewSignal());
            Interlocked.Exchange(ref _settingsSignal, NewSignal());
            TimeSpan? wait;
            try
            {
                wait = await BuildAsync(stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A pass that fails (storage, a closing database) writes nothing more; the next one tries again.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogPassFailed(_logger, ex);
                wait = _options.FirstPause;
            }

            try
            {
                // Done: any saved content wakes it, or the periodic look. Stopped by a failure or a limit: only the time,
                // or a change of the setting, so a provider that is down is not asked again on every answer.
                var woken = wait is null
                    ? new[] { Volatile.Read(ref _contentSignal).Task, Volatile.Read(ref _settingsSignal).Task }
                    : [Volatile.Read(ref _settingsSignal).Task];
                await Task.WhenAny([.. woken, Task.Delay(wait ?? _options.IdleCheck, _options.Time, stop)]).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        _pause = TimeSpan.Zero;
        _rateWait = TimeSpan.Zero;
        Volatile.Read(ref _settingsSignal).TrySetResult();
    }

    private void OnContentSaved(object? sender, object? e) => Notice();

    private void SetState(MeaningIndexState state)
    {
        if (Interlocked.Exchange(ref _state, state) != state)
        {
            Notify.All(Changed, this, _logger);
        }
    }

    public void Dispose()
    {
        _models.Changed -= OnSettingsChanged;
        _generation.AnswerFinished -= OnContentSaved;
        _generation.SummaryTaskFinished -= OnContentSaved;
        _work.Stop();
        _building.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The vectors of search by meaning were deleted: no model is chosen")]
    private static partial void LogCleared(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Building the index for search by meaning paused ({Error}); it continues in {Seconds} s")]
    private static partial void LogPaused(ILogger logger, GenerationErrorKind error, int seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "The embedding service refused the text of {Count} contents ({Error}); they are set aside until the next start")]
    private static partial void LogSetAside(ILogger logger, GenerationErrorKind error, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A pass of the index for search by meaning failed")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The index builder for search by meaning crashed")]
    private static partial void LogCrashed(ILogger logger, Exception exception);
}
