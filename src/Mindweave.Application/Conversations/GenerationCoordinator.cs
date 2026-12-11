using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Conversations;

/// <summary>
/// Owns every AI request for the lifetime of the application, independent of any view: a two-slot
/// scheduler with user work ahead of background work, and idle work (prepared in advance) after both, giving its slot up
/// to them; per-answer checkpoint loops, and guarded terminal
/// writes. A late chunk or checkpoint can never overwrite a terminal answer, and nothing is ever re-sent
/// automatically.
/// </summary>
public sealed partial class GenerationCoordinator : IGenerationExit, IGenerationEvents, IRunSlots, IAsyncDisposable
{
    private readonly GenerationRequests _requests;
    private readonly GenerationOptions _options;
    private readonly ILogger<GenerationCoordinator> _logger;

    private readonly Lock _gate = new();
    private readonly LinkedList<GenerationWork> _userQueue = new();
    private readonly LinkedList<GenerationWork> _backgroundQueue = new();
    private readonly LinkedList<GenerationWork> _idleQueue = new();
    private readonly Dictionary<GenerationTaskId, Running> _running = [];

    /// <summary>Runs whose approval was decided, waiting for a slot again: served before any queue (architecture §15.5).</summary>
    private readonly LinkedList<(Running Run, TaskCompletionSource Slot)> _resuming = new();
    private readonly ConcurrentDictionary<MessageId, LiveAnswer> _live = new();

    // Answers that ended, waiting to leave _live once no terminal write is kept unsaved (performance-8). Guarded by _gate.
    private readonly List<LiveAnswer> _ended = [];

    // Requests sent only for room, running now, with their task and service (V05 B iii). Guarded by _gate.
    private readonly List<(GenerationTaskId Task, string BaseUrl, CancellationTokenSource Cancellation)> _roomRetries = [];

    // The exit's cancellation of queued work, still writing; a later stop waits for it too (gap-lifecycle-3).
    private Task _cancellingQueued = Task.CompletedTask;
    private readonly StorageHealth _health;
    private readonly TerminalWrites _writes;
    private readonly AnswerRunner _answers;
    private readonly TaskRunners _tasks;
    private readonly IClock _clock;
    private readonly Credentials.RetiredCredentials _retired;

    private bool _closed;
    private int _shutDown;

    public GenerationCoordinator(
        IConversationStore store,
        GenerationRequests requests,
        StorageHealth health,
        IClock clock,
        GenerationOptions options,
        ILogger<GenerationCoordinator> logger,
        Credentials.RetiredCredentials retired)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(retired);
        _retired = retired;
        _requests = requests;
        _health = health;
        _options = options;
        _logger = logger;
        _clock = clock;
        _writes = new TerminalWrites(health, logger);
        _answers = new AnswerRunner(store, requests, _writes, health, clock, options, this, logger) { Slots = this };
        _tasks = new TaskRunners(store, requests, _writes, health, clock, this, logger);
        requests.Coordinator = this;
        health.Changed += (_, _) =>
        {
            // Accepted work never sent waits while storage is blocked (D2) and starts once it recovers.
            Pump();
            ReleaseEnded();
            RaiseChanged();
        };
    }

    /// <summary>Any queue, task or storage-health change. Raised on worker threads.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// An answer reached its terminal state in memory, the moment the reader sees it end: raised before the terminal write,
    /// so whatever depends on what was on screen then (the "new answer" mark) is not decided after a slow disk sync, when the
    /// reader may already have moved on (2026-11-06). Raised on a worker thread.
    /// </summary>
    public event EventHandler<AnswerOutcome>? AnswerEnded;

    /// <summary>An answer reached a terminal state (after its terminal write was attempted).</summary>
    public event EventHandler<AnswerOutcome>? AnswerFinished;

    /// <summary>An automatic title was stored for this conversation.</summary>
    public event EventHandler<ConversationId>? TitleSaved;

    /// <summary>An automatic title task was stopped or cancelled before it produced a title (for example on exit).</summary>
    public event EventHandler<ConversationId>? TitleAbandoned;

    /// <summary>A summary or naming task reached a terminal state (after its terminal write was attempted).</summary>
    public event EventHandler<GenerationTaskRecord>? SummaryTaskFinished;

    /// <summary>Queued plus running tasks of every kind — what the exit prompt counts.</summary>
    public int UnfinishedCount
    {
        get
        {
            lock (_gate)
            {
                return _userQueue.Count + _backgroundQueue.Count + _idleQueue.Count + _running.Count;
            }
        }
    }

    /// <summary>Unfinished answers only (titles and other background work excluded).</summary>
    public int UnfinishedAnswerCount
    {
        get
        {
            lock (_gate)
            {
                return _userQueue.Count(w => w is AnswerWork) + _running.Values.Count(r => r.Work is AnswerWork);
            }
        }
    }

    /// <summary>
    /// Answers and summaries the user started, running or queued, counted separately. Titles and naming are
    /// background work the exit prompt does not ask about; they are cancelled silently.
    /// </summary>
    public UnfinishedUserWork UnfinishedUserWork
    {
        get
        {
            lock (_gate)
            {
                // Like HasUnfinishedAnswer: a running answer whose live state is already terminal is finished, even
                // though its slot is released only after the terminal write and its listeners.
                var pending = _userQueue.Concat(_backgroundQueue)
                    .Concat(_running.Values.Select(r => r.Work).Where(w => w is not AnswerWork a || IsLive(a)))
                    .ToList();
                return new UnfinishedUserWork(pending.Count(w => w is AnswerWork), pending.Count(w => w is SummaryWork));
            }
        }
    }

    /// <summary>True while new work is refused: between an exit's stop step and <see cref="Reopen"/>, or after shutdown.</summary>
    public bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// The live state of an answer the coordinator owns: from when it is queued until its run has ended and its terminal
    /// write has landed. Null for any other answer; its stored state is then the newest.
    /// </summary>
    public LiveAnswer? Observe(MessageId answer) => _live.GetValueOrDefault(answer);

    public bool HasUnfinishedAnswer(ConversationId conversation)
    {
        lock (_gate)
        {
            // A running answer counts until its live state is terminal — not until its slot is released,
            // which happens a moment after the terminal write a retry may already be reacting to.
            return _userQueue.Any(w => w is AnswerWork a && a.Task.ConversationId == conversation)
                || _running.Values.Any(r => r.Work is AnswerWork a && a.Task.ConversationId == conversation && IsLive(a));
        }
    }

    /// <summary>
    /// Completes once every answer of the conversation that has ended in memory has also been through its terminal write
    /// (and its run has finished). An answer ends on screen before that write lands; a follow-up sent in between would be
    /// refused by the store (the stored answer is still streaming) and would plan from the stored, possibly partial, text
    /// (2026-11-06, slow disk syncs). Answers still running are not waited for.
    /// </summary>
    public Task AnswerWritesSettledAsync(ConversationId conversation)
    {
        Task[] ending;
        lock (_gate)
        {
            ending = [.. _running.Values
                .Where(r => r.Work is AnswerWork a && a.Task.ConversationId == conversation && !IsLive(a))
                .Select(r => r.Completion)];
        }

        return Task.WhenAll(ending);
    }

    /// <summary>A summary of the conversation is queued or being generated (naming and titles do not count).</summary>
    public bool HasUnfinishedSummary(ConversationId conversation)
    {
        lock (_gate)
        {
            return _userQueue.Concat(_backgroundQueue).Any(w => w is SummaryWork s && s.Task.ConversationId == conversation)
                || _running.Values.Any(r => r.Work is SummaryWork s && s.Task.ConversationId == conversation);
        }
    }

    private static bool IsLive(AnswerWork answer) => answer.Live.State is MessageState.Pending or MessageState.Streaming;

    /// <summary>
    /// An answer's run has ended (or it was cancelled before it ran): its live state is let go, so a long session does not
    /// keep every answer's text (performance-8). While any terminal write is kept unsaved, the stored state may still be
    /// older than the live one, so ended answers are let go only once none is (a page reads the live state of an answer
    /// whose stored state is unfinished).
    /// </summary>
    private void ReleaseEnded(LiveAnswer? ended = null)
    {
        lock (_gate)
        {
            if (ended is not null)
            {
                _ended.Add(ended);
            }

            if (_writes.HoldsUnsaved)
            {
                return;
            }

            foreach (var live in _ended)
            {
                // Only this instance: a retry may already have put a new live answer under the same id.
                _live.TryRemove(KeyValuePair.Create(live.MessageId, live));
            }

            _ended.Clear();
        }
    }

    /// <summary>
    /// Queues work whose task row is already stored; once shutdown has begun (an exit started while the row was being
    /// written), the stored answer or task is finished as cancelled instead, and false is returned (low finding
    /// concurrency-3: the throw reached the command, and an answer left pending locked its conversation). A cancelled title
    /// is reported abandoned and anything else finished, as when an exit takes it off the queue (health check C4-4).
    /// </summary>
    public async Task<bool> EnqueueOrCancelAsync(TaskWork work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (TryEnqueue(work))
        {
            return true;
        }

        await CancelQueuedAsync(work).ConfigureAwait(false);
        return false;
    }

    /// <summary>Queues the work unless shutdown has begun; the check and the queueing happen under one lock.</summary>
    private bool TryEnqueue(GenerationWork work)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return false;
            }

            if (work is AnswerWork answer)
            {
                _live[answer.Live.MessageId] = answer.Live;
            }

            QueueFor(work.Priority).AddLast(work);
        }

        if (work.Priority == GenerationPriority.User)
        {
            CancelRoomRetriesFor(work);
        }

        Pump();
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Runs one request whose output is only shown, never stored as content (<see cref="TransientWork"/>), in a slot at
    /// <paramref name="priority"/> (user when asked for, idle when prepared in advance), and returns its complete text, or
    /// why there is none (health check C4-1): refused when new work is refused or an exit stopped it, when storage paused
    /// before it was sent, or when idle work gave its slot up (never when <paramref name="yields"/> is false: such idle work
    /// waits its turn but is not interrupted once it runs, except a second request sent only for room); failed when the
    /// service failed or its output was cut off or empty. The request is recorded for <paramref name="attribution"/> when
    /// one is given. Work sent because a setting is on gives <paramref name="stillWanted"/>
    /// (<see cref="TransientWork.StillWanted"/>): refused as withdrawn, with nothing sent, when the setting was turned off
    /// while it waited. Cancelling <paramref name="cancellationToken"/> takes it off the queue or stops it, and the returned
    /// task is then cancelled. A defect still throws.
    /// </summary>
    internal async Task<TransientResult> TryRequestTransientAsync(ChatRequest request, CancellationToken cancellationToken, GenerationPriority priority = GenerationPriority.User, RequestAttribution? attribution = null, bool yields = true, Func<CancellationToken, Task<bool>>? stillWanted = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var work = new TransientWork(request, priority, attribution, yields, stillWanted);
        if (!TryEnqueue(work))
        {
            return new TransientResult.Refused(TransientRefusal.Unavailable);
        }

        try
        {
            // Registered after the work is queued, so a stop always finds it (queued or running); a token already cancelled
            // runs the callback at once.
            using (cancellationToken.Register(() => _ = StopTaskAsync(work.Id)))
            {
                return await work.Output.Task.ConfigureAwait(false) is { } text
                    ? new TransientResult.Done(text)
                    : new TransientResult.Refused(TransientRefusal.Withdrawn);
            }
        }
        catch (GenerationPreemptedException)
        {
            return new TransientResult.Refused(TransientRefusal.Preempted);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Stopped, but not by the caller: an exit took it off the queue or stopped it.
            return new TransientResult.Refused(TransientRefusal.Unavailable);
        }
        catch (StorageAdmissionRefusedException)
        {
            return new TransientResult.Refused(TransientRefusal.StoragePaused);
        }
        catch (ChatClientException ex)
        {
            return new TransientResult.Failed(ex.Kind, ex.Message);
        }
    }

    /// <summary>
    /// Runs <paramref name="send"/> in a slot at <paramref name="priority"/> (<see cref="SlotWork"/>), once storage admits
    /// work. Refused, as for <see cref="TryRequestTransientAsync"/>, when new work is refused or an exit stopped it, when
    /// storage paused, or when idle work gave its slot up; a failure of <paramref name="send"/> is thrown. Cancelling
    /// <paramref name="cancellationToken"/> takes it off the queue or stops it, and the returned task is then cancelled.
    /// </summary>
    internal async Task<TransientRefusal?> RunInSlotAsync(Core.Models.ModelSnapshot model, GenerationPriority priority, Func<CancellationToken, Task> send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(send);
        cancellationToken.ThrowIfCancellationRequested();
        var work = new SlotWork(model, priority, send);
        if (!TryEnqueue(work))
        {
            return TransientRefusal.Unavailable;
        }

        try
        {
            using (cancellationToken.Register(() => _ = StopTaskAsync(work.Id)))
            {
                await work.Done.Task.ConfigureAwait(false);
                return null;
            }
        }
        catch (GenerationPreemptedException)
        {
            return TransientRefusal.Preempted;
        }
        catch (StorageAdmissionRefusedException)
        {
            return TransientRefusal.StoragePaused;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TransientRefusal.Unavailable;
        }
    }

    /// <summary>Stops an answer: a queued one becomes cancelled, a running one stops and keeps what arrived.</summary>
    public async Task StopAsync(MessageId answer)
    {
        GenerationWork? queued = null;
        Running? running = null;
        lock (_gate)
        {
            queued = RemoveQueued(w => w is AnswerWork a && a.Live.MessageId == answer);
            if (queued is null)
            {
                running = _running.Values.FirstOrDefault(r => r.Work is AnswerWork a && a.Live.MessageId == answer);
            }
        }

        if (queued is not null)
        {
            await CancelQueuedAsync(queued).ConfigureAwait(false);
            RaiseChanged();
        }
        else if (running is not null)
        {
            await running.Cancellation.CancelAsync().ConfigureAwait(false);
            await running.Completion.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops a summary, naming or transient task: a queued one becomes cancelled, a running one stops and stores nothing.
    /// </summary>
    public async Task StopTaskAsync(GenerationTaskId task)
    {
        GenerationWork? queued;
        Running? running = null;
        lock (_gate)
        {
            queued = RemoveQueued(w => w is not AnswerWork && w.Id == task);
            if (queued is null)
            {
                running = _running.Values.FirstOrDefault(r => r.Work is not AnswerWork && r.Work.Id == task);
            }
        }

        if (queued is not null)
        {
            await CancelQueuedAsync(queued).ConfigureAwait(false);
            RaiseChanged();
        }
        else if (running is not null)
        {
            await running.Cancellation.CancelAsync().ConfigureAwait(false);
            await running.Completion.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Unfinished work of every kind that was accepted with this key: queued, running (an answer only while it is still
    /// live), or waiting for an approval. What removing the key would stop (D2 §2.3).
    /// </summary>
    public int CountUsing(string credentialRef)
    {
        lock (_gate)
        {
            return _userQueue.Concat(_backgroundQueue).Concat(_idleQueue).Count(w => Uses(w, credentialRef))
                + _running.Values.Count(r => Uses(r.Work, credentialRef) && (r.Work is not AnswerWork a || IsLive(a)));
        }
    }

    /// <summary>
    /// Stops all work accepted with this key, as the user's stop does: a queued answer or task becomes cancelled, a running
    /// answer keeps what arrived, a running task stores nothing. Completes once the stopped runs have ended.
    /// </summary>
    public Task StopUsingAsync(string credentialRef) => StopWhereAsync(w => Uses(w, credentialRef));

    private static bool Uses(GenerationWork work, string credentialRef) => string.Equals(work.Model.CredentialRef, credentialRef, StringComparison.Ordinal);

    /// <summary>
    /// Cancels the background work (titles and naming) of these conversations before they are archived or deleted
    /// (MW-C14): queued tasks become cancelled, running ones are stopped, and this waits until they have ended. A title
    /// stopped this way is asked for again after the next answer, like one stopped by an exit.
    /// </summary>
    public Task CancelBackgroundAsync(IReadOnlySet<ConversationId> conversations)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        return StopWhereAsync(w => w is TitleWork or NamingWork && conversations.Contains(((TaskWork)w).Task.ConversationId));
    }

    /// <summary>
    /// Stops all work that matches, as the user's stop does: queued work becomes cancelled, a running answer keeps what
    /// arrived, a running task stores nothing. Completes once the stopped runs have ended.
    /// </summary>
    private async Task StopWhereAsync(Func<GenerationWork, bool> match)
    {
        var queued = new List<GenerationWork>();
        List<Running> running;
        lock (_gate)
        {
            while (RemoveQueued(match) is { } work)
            {
                queued.Add(work);
            }

            running = [.. _running.Values.Where(r => match(r.Work))];
        }

        foreach (var work in queued)
        {
            await CancelQueuedAsync(work).ConfigureAwait(false);
        }

        foreach (var r in running)
        {
            await r.Cancellation.CancelAsync().ConfigureAwait(false);
        }

        await Task.WhenAll(running.Select(r => r.Completion)).ConfigureAwait(false);
        if (queued.Count + running.Count > 0)
        {
            RaiseChanged();
        }
    }

    /// <summary>
    /// Exit sequence step 3 (architecture §12.3): close the entry, stop running work keeping received text, cancel queued
    /// work, and wait up to <paramref name="wait"/> for the stopped tasks to write their terminal states and the queued
    /// ones their cancellation. Running work is stopped first, so it does not go on streaming (and billing) while the
    /// writer is busy, and the queued cancellations are under the same bound (gap-lifecycle-3). An answer that does not
    /// acknowledge in time keeps its last checkpoint and is marked interrupted on the next start; a queued one is marked
    /// interrupted the same way. Returns false when something was still running or writing at the deadline. Unlike <see cref="ShutdownAsync"/>, failed
    /// terminal writes stay queued for retry and the entry can be opened again with <see cref="Reopen"/>.
    /// </summary>
    public async Task<bool> StopForExitAsync(TimeSpan wait)
    {
        List<GenerationWork> queued;
        List<Running> running;
        Task cancellingQueued;
        lock (_gate)
        {
            // Re-entrant: a second call finds nothing queued (the entry is closed) and only waits again, also for the
            // queued cancellations an earlier call started.
            _closed = true;
            queued = [.. _userQueue, .. _backgroundQueue, .. _idleQueue];
            _userQueue.Clear();
            _backgroundQueue.Clear();
            _idleQueue.Clear();
            running = [.. _running.Values];
        }

        foreach (var r in running)
        {
            await r.Cancellation.CancelAsync().ConfigureAwait(false);
        }

        // Each cancellation is a write; started on its own, so a busy writer delays neither this call nor its bound.
        var started = queued.Count > 0 ? Task.Run(() => CancelAllQueuedAsync(queued)) : null;
        lock (_gate)
        {
            if (started is not null)
            {
                _cancellingQueued = Task.WhenAll(_cancellingQueued, started);
            }

            cancellingQueued = _cancellingQueued;
        }

        var all = Task.WhenAll(running.Select(r => r.Completion).Append(cancellingQueued));
        var acknowledged = await Task.WhenAny(all, Task.Delay(wait)).ConfigureAwait(false) == all;
        if (!acknowledged)
        {
            LogStopTimedOut(_logger, running.Count(r => !r.Completion.IsCompleted) + (cancellingQueued.IsCompleted ? 0 : 1));
        }

        RaiseChanged();
        return acknowledged;
    }

    /// <summary>
    /// After an exit that could not finish (a save failed and the user went back): accept new work again. What the
    /// exit stopped or cancelled stays so; nothing is re-queued (architecture §12.3 step 5).
    /// </summary>
    public void Reopen()
    {
        lock (_gate)
        {
            if (Volatile.Read(ref _shutDown) != 0)
            {
                return;
            }

            _closed = false;
        }

        Pump();
        RaiseChanged();
    }

    /// <summary>Tries the terminal writes that failed earlier once more, now. True when none is left unsaved.</summary>
    public Task<bool> SaveUnsavedAsync() => _writes.FlushAsync(includeDefects: true);

    /// <summary>
    /// Final stop when the process ends: <see cref="StopForExitAsync"/> (bounded by <paramref name="wait"/>, unbounded
    /// when null), then stop the retry loop and try failed terminal writes one last time. Idempotent.
    /// </summary>
    public async Task ShutdownAsync(TimeSpan? wait = null)
    {
        if (Interlocked.Exchange(ref _shutDown, 1) != 0)
        {
            return;
        }

        await StopForExitAsync(wait ?? Timeout.InfiniteTimeSpan).ConfigureAwait(false);
        await _writes.FlushAsync(includeDefects: true).ConfigureAwait(false);
        RaiseChanged();
    }

    public async ValueTask DisposeAsync()
    {
        await ShutdownAsync().ConfigureAwait(false);
        _writes.Dispose();
    }

    /// <summary>Cancels work an exit took off the queues, one after another (each is one write).</summary>
    private async Task CancelAllQueuedAsync(List<GenerationWork> queued)
    {
        foreach (var work in queued)
        {
            await CancelQueuedAsync(work).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Cancels work taken off a queue before it started: a queued answer becomes cancelled; a title, summary or naming
    /// task's row becomes cancelled, then a title is reported abandoned (asked for again after the next answer) and anything
    /// else reported finished; a transient request's caller is told.
    /// </summary>
    private async Task CancelQueuedAsync(GenerationWork work)
    {
        switch (work)
        {
            case AnswerWork answer:
                await _answers.CancelQueuedAsync(answer).ConfigureAwait(false);
                ReleaseEnded(answer.Live);
                break;
            case TransientWork transient:
                // No row to finish: only its caller is told.
                transient.Output.TrySetCanceled();
                break;
            case SlotWork slot:
                slot.Done.TrySetCanceled();
                break;
            case TitleWork title:
                await _writes.SaveAsync(() => _requests.FinishTaskAsync(title.Task.Id, GenerationTaskState.Cancelled, null, null), retryOnFailure: true).ConfigureAwait(false);
                Notify.All(TitleAbandoned, this, title.Task.ConversationId, _logger);
                break;
            case TaskWork task:
                await _writes.SaveAsync(() => _requests.FinishTaskAsync(task.Task.Id, GenerationTaskState.Cancelled, null, null), retryOnFailure: true).ConfigureAwait(false);
                Notify.All(SummaryTaskFinished, this, task.Task, _logger);
                break;
            default:
                throw new InvalidOperationException($"No way to cancel queued work of type {work.GetType().Name}.");
        }
    }

    private GenerationWork? RemoveQueued(Func<GenerationWork, bool> match)
    {
        foreach (var queue in new[] { _userQueue, _backgroundQueue, _idleQueue })
        {
            for (var node = queue.First; node is not null; node = node.Next)
            {
                if (match(node.Value))
                {
                    queue.Remove(node);
                    return node.Value;
                }
            }
        }

        return null;
    }

    private LinkedList<GenerationWork> QueueFor(GenerationPriority priority) => priority switch
    {
        GenerationPriority.User => _userQueue,
        GenerationPriority.Background => _backgroundQueue,
        _ => _idleQueue,
    };

    private void Pump()
    {
        Running? yielding = null;
        lock (_gate)
        {
            // A run that waited for approval takes the first free slot (architecture §15.5: back at the head, at user priority).
            while (_resuming.First is { } resume && Occupied() < _options.Slots)
            {
                _resuming.RemoveFirst();
                resume.Value.Run.Parked = false;
                resume.Value.Slot.TrySetResult();
            }

            while (!_closed && Occupied() < _options.Slots && _resuming.Count == 0 && _health.TryAdmit())
            {
                var queue = _userQueue.Count > 0 ? _userQueue : _backgroundQueue.Count > 0 ? _backgroundQueue : _idleQueue.Count > 0 ? _idleQueue : null;
                if (queue is null)
                {
                    break;
                }

                var work = queue.First!.Value;
                queue.RemoveFirst();
                var running = new Running(work, new CancellationTokenSource());
                _running[work.Id] = running;

                // Assigned under the lock, so the run's own cleanup (which takes the lock) always sees it.
                running.Completion = Task.Run(() => RunAsync(running));
            }

            // Idle work never makes other work wait (2026-11-11): with every slot taken and user or background work
            // queued, a running idle request gives its slot up. It is told so, and may be asked again later. Idle work
            // that does not yield (recommendations, architecture §6) is left running.
            if (!_closed && _userQueue.Count + _backgroundQueue.Count + _resuming.Count > 0 && Occupied() >= _options.Slots)
            {
                yielding = _running.Values.FirstOrDefault(r => r.Work.Priority == GenerationPriority.Idle && r.Work is not TransientWork { Yields: false } && !r.Yielding);
                yielding?.Yield();
            }
        }

        // Cancelled outside the lock: the stream's cancellation callbacks run synchronously.
        if (yielding is not null)
        {
            (yielding.Work as TransientWork)?.Output.TrySetException(new GenerationPreemptedException());
            (yielding.Work as SlotWork)?.Done.TrySetException(new GenerationPreemptedException());
            yielding.Cancellation.Cancel();
        }
    }

    /// <summary>Slots in use: running work, except runs parked while they wait for the user's approval. Called under the lock.</summary>
    private int Occupied() => _running.Values.Count(r => !r.Parked);

    /// <inheritdoc />
    void IRunSlots.Release(GenerationTaskId task)
    {
        lock (_gate)
        {
            if (_running.TryGetValue(task, out var running))
            {
                running.Parked = true;
            }
        }

        Pump();
        RaiseChanged();
    }

    /// <inheritdoc />
    async Task IRunSlots.ReacquireAsync(GenerationTaskId task, CancellationToken cancellationToken)
    {
        TaskCompletionSource slot;
        LinkedListNode<(Running, TaskCompletionSource)>? node = null;
        Running? running;
        lock (_gate)
        {
            if (!_running.TryGetValue(task, out running) || !running.Parked)
            {
                return;
            }

            slot = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (Occupied() < _options.Slots && _resuming.Count == 0)
            {
                running.Parked = false;
                slot.TrySetResult();
            }
            else
            {
                node = _resuming.AddLast((running, slot));
            }
        }

        // A run going on after its approval is user work again: it waits for, or takes, a slot (architecture §15.5).
        CancelRoomRetriesFor(running.Work);
        try
        {
            await slot.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            lock (_gate)
            {
                if (node?.List is not null)
                {
                    _resuming.Remove(node);
                }
            }

            throw;
        }
        finally
        {
            RaiseChanged();
        }
    }

    /// <summary>
    /// The request <paramref name="task"/> sends again only for room (<see cref="GenerationRequests.RequestCompleteTextAsync"/>)
    /// to <paramref name="model"/>'s service: its own cancellation, which <paramref name="stop"/> cancels too, and which user
    /// work for that service cancels once it is queued or goes on; or none, and it is not sent, while such work runs or
    /// waits (V05 B iii, the owner's answer of 2026-12-11).
    /// </summary>
    internal CancellationToken? StartRoomRetry(GenerationTaskId task, Core.Models.ModelSnapshot model, CancellationToken stop)
    {
        lock (_gate)
        {
            // Checked and added under the lock that queues work, so user work queued meanwhile either finds it here and
            // cancels it, or is found by this check.
            if (_userQueue.Any(w => w.Id != task && OnService(w, model.BaseUrl))
                || _running.Values.Any(r => r.Work.Priority == GenerationPriority.User && !r.Parked && r.Work.Id != task && OnService(r.Work, model.BaseUrl))
                || _resuming.Any(r => OnService(r.Run.Work, model.BaseUrl)))
            {
                return null;
            }

            // Not disposed: user work may still cancel it after the request ended, as a run's own token source.
            var retry = CancellationTokenSource.CreateLinkedTokenSource(stop);
            _roomRetries.Add((task, model.BaseUrl, retry));
            return retry.Token;
        }
    }

    /// <summary>The request <see cref="StartRoomRetry"/> started with <paramref name="retry"/> has ended.</summary>
    internal void EndRoomRetry(GenerationTaskId task, CancellationToken retry)
    {
        lock (_gate)
        {
            _roomRetries.RemoveAll(r => r.Task == task && r.Cancellation.Token == retry);
        }
    }

    /// <summary>
    /// User work for <paramref name="work"/>'s service is queued or goes on: every request sent only for room to that service
    /// is cancelled (V05 B iii, the owner's answer of 2026-12-11). A local server that runs one request at a time would
    /// otherwise make the user wait behind one that may reason for minutes. Called after the work is queued, outside the lock.
    /// </summary>
    private void CancelRoomRetriesFor(GenerationWork work)
    {
        List<CancellationTokenSource> cancelled;
        lock (_gate)
        {
            cancelled = [.. _roomRetries.Where(r => r.Task != work.Id && OnService(work, r.BaseUrl)).Select(r => r.Cancellation)];
        }

        // Cancelled outside the lock: the stream's cancellation callbacks run synchronously.
        foreach (var retry in cancelled)
        {
            retry.Cancel();
        }
    }

    /// <summary>
    /// Whether <paramref name="work"/> sends to the service at <paramref name="baseUrl"/>: with its own model, or with the
    /// model for background work its task's compression and digests go to (architecture §7.5).
    /// </summary>
    private static bool OnService(GenerationWork work, string baseUrl) =>
        Models.ServiceAddress.SameService(work.Model.BaseUrl, baseUrl)
        || (work is TaskWork { Task.Background: { } background } && Models.ServiceAddress.SameService(background.BaseUrl, baseUrl));

    private async Task RunAsync(Running running)
    {
        try
        {
            switch (running.Work)
            {
                case AnswerWork answer:
                    // One language from the run's first request to its last: its instructions are built once, and a switch
                    // halfway must not mix in the other language (docs/design/bilingual-ui.md §13).
                    using (Languages.CurrentLanguage.Hold())
                    {
                        await _answers.RunAsync(answer, running.Cancellation.Token).ConfigureAwait(false);
                    }

                    break;
                case TitleWork title:
                    await _tasks.RunTitleAsync(title, running.Cancellation.Token).ConfigureAwait(false);
                    break;
                case SummaryWork summary:
                    await _tasks.RunSummaryAsync(summary, running.Cancellation.Token).ConfigureAwait(false);
                    break;
                case NamingWork naming:
                    await _tasks.RunNamingAsync(naming, running.Cancellation.Token).ConfigureAwait(false);
                    break;
                case TransientWork transient:
                    await _tasks.RunTransientAsync(transient, running.Cancellation.Token).ConfigureAwait(false);
                    break;
                case SlotWork slot:
                    await RunSlotAsync(slot, running.Cancellation.Token).ConfigureAwait(false);
                    break;
                default:
                    throw new InvalidOperationException($"No runner for work of type {running.Work.GetType().Name}.");
            }
        }
#pragma warning disable CA1031 // A failed run must never take down the scheduler; it is logged and its slot freed.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogRunCrashed(_logger, ex, running.Work.Id);
        }
        finally
        {
            // Never leaves a caller waiting, whatever ended the run (no-op when the runner already answered).
            (running.Work as TransientWork)?.Output.TrySetCanceled();
            (running.Work as SlotWork)?.Done.TrySetCanceled();
            bool closed;
            lock (_gate)
            {
                _running.Remove(running.Work.Id);
                closed = _closed;
            }

            if (running.Work is AnswerWork ended)
            {
                ReleaseEnded(ended.Live);
            }

            // A key replaced while this task ran may be free now (D2 §2.3). Not during an exit: the data is about to close,
            // and the next start cleans up.
            if (!closed)
            {
                _retired.CleanUpSoon();
            }

            // The token source is not disposed: a concurrent StopAsync may still cancel it after the run ends.
            Pump();
            RaiseChanged();
        }
    }

    /// <summary>Runs a slot's own request, unless storage paused meanwhile; its outcome goes to whoever waits for it.</summary>
    private async Task RunSlotAsync(SlotWork slot, CancellationToken stop)
    {
        if (!_health.TryAdmit())
        {
            slot.Done.TrySetException(new StorageAdmissionRefusedException());
            return;
        }

        try
        {
            await slot.Send(stop).ConfigureAwait(false);
            slot.Done.TrySetResult();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            slot.Done.TrySetCanceled(stop);
        }
#pragma warning disable CA1031 // Whatever ended the request is the caller's to handle; the slot must be freed either way.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            slot.Done.TrySetException(ex);
        }
    }

    private void RaiseChanged() => Notify.All(Changed, this, _logger);

    void IGenerationEvents.Changed() => RaiseChanged();

    void IGenerationEvents.AnswerEnded(AnswerOutcome outcome) => Notify.All(AnswerEnded, this, outcome, _logger);

    void IGenerationEvents.AnswerFinished(AnswerOutcome outcome) => Notify.All(AnswerFinished, this, outcome, _logger);

    void IGenerationEvents.TitleSaved(ConversationId conversation) => Notify.All(TitleSaved, this, conversation, _logger);

    void IGenerationEvents.TitleAbandoned(ConversationId conversation) => Notify.All(TitleAbandoned, this, conversation, _logger);

    void IGenerationEvents.SummaryTaskFinished(GenerationTaskRecord task) => Notify.All(SummaryTaskFinished, this, task, _logger);

    private sealed class Running(GenerationWork work, CancellationTokenSource cancellation)
    {
        public GenerationWork Work { get; } = work;

        public CancellationTokenSource Cancellation { get; } = cancellation;

        public Task Completion { get; set; } = Task.CompletedTask;

        /// <summary>Idle work giving its slot up (set under the coordinator's lock): it is stopped once only.</summary>
        public bool Yielding { get; private set; }

        public void Yield() => Yielding = true;

        /// <summary>A run waiting for the user's approval: it keeps its place but not its slot (set under the coordinator's lock).</summary>
        public bool Parked { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} stopped tasks did not finish within the exit wait; their last checkpoints stand")]
    private static partial void LogStopTimedOut(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Generation task {TaskId} crashed")]
    private static partial void LogRunCrashed(ILogger logger, Exception exception, GenerationTaskId taskId);
}
