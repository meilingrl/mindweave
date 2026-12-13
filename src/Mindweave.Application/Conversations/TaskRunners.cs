using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Languages;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Conversations;

/// <summary>
/// Runs the non-answer tasks in their slots: automatic titles, conversation summaries and summary-node naming. Holds no
/// scheduler state.
/// </summary>
internal sealed partial class TaskRunners(
    IConversationStore store,
    GenerationRequests requests,
    TerminalWrites writes,
    StorageHealth health,
    IClock clock,
    IGenerationEvents events,
    ILogger logger)
{
    private readonly IConversationStore _store = store;
    private readonly GenerationRequests _requests = requests;
    private readonly TerminalWrites _writes = writes;
    private readonly StorageHealth _health = health;
    private readonly IClock _clock = clock;
    private readonly IGenerationEvents _events = events;
    private readonly ILogger _logger = logger;

    public Task RunTitleAsync(TitleWork work, CancellationToken stop) => RunTaskAsync(
        work,
        async secret =>
        {
            // Like summaries and naming, a title is used only from a normal, non-empty finish; a cut-off one is not.
            var task = work.Task;
            var (output, problem) = await _requests.RequestCompleteTextAsync(task.Id, work.Request, secret, stop).ConfigureAwait(false);
            var title = output is null ? null : ConversationRules.CleanGeneratedTitle(output);
            if (title is null)
            {
                return new Ending(GenerationTaskState.Failed, GenerationErrorKind.InvalidResponse, problem);
            }

            if (await _writes.SaveAsync(() => _store.SetAutoTitleAsync(task.ConversationId, title, _clock.UtcNow, CancellationToken.None)).ConfigureAwait(false) == SaveResult.Applied)
            {
                _events.TitleSaved(task.ConversationId);
            }

            return new Ending(GenerationTaskState.Completed, null, null);
        },
        stopped: () => _events.TitleAbandoned(work.Task.ConversationId),
        ended: null,
        stop);

    public Task RunSummaryAsync(SummaryWork work, CancellationToken stop) => RunTaskAsync(
        work,
        async secret =>
        {
            var task = work.Task;
            var request = work.Request;
            if (work.Plan is { IsCompressed: true } plan)
            {
                var prepared = await _requests.PrepareCompressedAsync(task, plan, work.Budget, secret, stop).ConfigureAwait(false);
                request = request with { Turns = [.. request.Turns.TakeWhile(t => t.Role == ChatRole.System), .. prepared.Turns] };
                await _requests.RecordCompressedInputAsync(task.Id, prepared.SummaryIds).ConfigureAwait(false);
            }

            var (output, problem) = await _requests.RequestCompleteTextAsync(task.Id, request, secret, stop).ConfigureAwait(false);
            if (output is null)
            {
                return new Ending(GenerationTaskState.Failed, GenerationErrorKind.InvalidResponse, problem);
            }

            SummarySaveResult saved;
            try
            {
                saved = await work.Save(output).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The version could not be stored: the task fails visibly and keeps nothing.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSummaryNotSaved(_logger, ex, task.Id);

                // Only storage refusing writes pauses requests; any other error is a defect that fails this task (the
                // version was not stored) without pausing everything else.
                if (ex is StorageWriteException storage)
                {
                    _health.Report(storage);
                }

                return new Ending(GenerationTaskState.Failed, GenerationErrorKind.StorageUnavailable, ex.Message);
            }

            // A saved version completed its task in the same commit; one no longer running was finished by its stop.
            return saved == SummarySaveResult.Unusable
                ? new Ending(GenerationTaskState.Failed, GenerationErrorKind.InvalidResponse, Bilingual.T("The summary has no title or body.", "总结缺少标题或正文。"))
                : null;
        },
        stopped: null,
        ended: () => _events.SummaryTaskFinished(work.Task),
        stop);

    public Task RunNamingAsync(NamingWork work, CancellationToken stop) => RunTaskAsync(
        work,
        async secret =>
        {
            // Names are best effort: a failure keeps the current names and is never retried automatically.
            var (output, problem) = await _requests.RequestCompleteTextAsync(work.Task.Id, work.Request, secret, stop).ConfigureAwait(false);
            if (output is null)
            {
                return new Ending(GenerationTaskState.Failed, GenerationErrorKind.InvalidResponse, problem);
            }

            await work.Apply(output).ConfigureAwait(false);
            return new Ending(GenerationTaskState.Completed, null, null);
        },
        stopped: null,
        ended: () => _events.SummaryTaskFinished(work.Task),
        stop);

    /// <summary>
    /// The one life of a task with a row (health check C4-4): mark it running, read its key, run its body, and write its final
    /// state whatever happens. <paramref name="body"/> returns the final state, or null when it already wrote one.
    /// <paramref name="stopped"/> is told when the task was stopped; <paramref name="ended"/> whenever it ends, stopped or not.
    /// Titles, summaries and naming are best effort: a failure is written to the row and never retried automatically.
    /// </summary>
    private async Task RunTaskAsync(TaskWork work, Func<string, Task<Ending?>> body, Action? stopped, Action? ended, CancellationToken stop)
    {
        var task = work.Task;
        try
        {
            if (await MarkRunningAsync(task).ConfigureAwait(false) is not true)
            {
                return;
            }

            var key = await _requests.ReadKeyAsync(task, stop).ConfigureAwait(false);
            if (key.Error is { } keyError)
            {
                await FinishAsync(task, new Ending(GenerationTaskState.Failed, keyError, key.Detail)).ConfigureAwait(false);
                return;
            }

            if (await body(key.Secret!).ConfigureAwait(false) is { } ending)
            {
                await FinishAsync(task, ending).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            await FinishAsync(task, new Ending(GenerationTaskState.Stopped, null, null)).ConfigureAwait(false);
            stopped?.Invoke();
        }
        catch (ContextCompressionException ex)
        {
            await FinishAsync(task, new Ending(GenerationTaskState.Failed, GenerationErrorKind.CompressionFailed, ex.Message)).ConfigureAwait(false);
        }
        catch (ChatClientException ex)
        {
            await FinishAsync(task, new Ending(GenerationTaskState.Failed, ex.Kind, ex.Message)).ConfigureAwait(false);
        }
        catch (StorageAdmissionRefusedException ex)
        {
            await FinishAsync(task, new Ending(GenerationTaskState.Failed, GenerationErrorKind.StorageUnavailable, ex.Message)).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Health check 2026-11-12: whatever ends the run, its task row ends too instead of staying running.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogUnexpectedFailure(_logger, ex, task.Id);
            await FinishAsync(task, new Ending(GenerationTaskState.Failed, GenerationErrorKind.InvalidResponse, AnswerRunner.UnexpectedDetail(ex))).ConfigureAwait(false);
        }
        finally
        {
            ended?.Invoke();
        }
    }

    /// <summary>The task's final write, kept until storage takes it.</summary>
    private Task<SaveResult> FinishAsync(GenerationTaskRecord task, Ending ending) =>
        _writes.SaveAsync(() => _requests.FinishTaskAsync(task.Id, ending.State, ending.Error, ending.Detail), retryOnFailure: true);

    /// <summary>
    /// A request whose output is only shown (<see cref="TransientWork"/>): no task row is marked or finished; the request
    /// is recorded for the work's attribution, if any (2026-11-11). The outcome goes to the waiting caller, a cut-off or
    /// empty output as a failed response. Work sent because a setting is on reads it again here, once it has its slot, and
    /// again once its key is read, just before it is sent: the key store can wait on the user (a keychain prompt). Turned
    /// off meanwhile, nothing is sent (health check P8-1, as the index for search by meaning does). A reasoning model's
    /// cut-off reply is asked again with more room only while the setting is still on; otherwise it ends as that failure.
    /// </summary>
    public async Task RunTransientAsync(TransientWork work, CancellationToken stop)
    {
        try
        {
            if (!await StillWantedAsync(work, stop).ConfigureAwait(false))
            {
                return;
            }

            var key = await _requests.ReadKeyAsync(work.Model, stop).ConfigureAwait(false);
            if (key.Error is { } keyError)
            {
                work.Output.TrySetException(new ChatClientException(keyError, key.Detail ?? keyError.ToString()));
                return;
            }

            if (!await StillWantedAsync(work, stop).ConfigureAwait(false))
            {
                return;
            }

            var (output, problem) = await _requests.RequestCompleteTextAsync(work.Id, work.Request, key.Secret!, stop, record: false, attribution: work.Attribution, stillWanted: work.StillWanted).ConfigureAwait(false);
            if (output is null)
            {
                work.Output.TrySetException(new ChatClientException(GenerationErrorKind.InvalidResponse, problem ?? Bilingual.T("The service returned nothing.", "服务返回了空内容。")));
            }
            else
            {
                work.Output.TrySetResult(output);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            work.Output.TrySetCanceled(stop);
        }
#pragma warning disable CA1031 // Whatever ended the request is the caller's to show; the slot must be freed either way.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            work.Output.TrySetException(ex);
        }
    }

    /// <summary>False, and the work ends with nothing sent, when the setting that sends it was turned off.</summary>
    private static async Task<bool> StillWantedAsync(TransientWork work, CancellationToken stop)
    {
        if (work.StillWanted is null || await work.StillWanted(stop).ConfigureAwait(false))
        {
            return true;
        }

        work.Output.TrySetResult(null);
        return false;
    }

    /// <summary>
    /// Marks the task running; false when it was cancelled meanwhile, or when storage refused the mark, in which case it
    /// is finished as failed with that final write kept until storage takes it (health check 2026-11-12,
    /// gap-lifecycle-1): a row left queued or running locks its conversation until a restart.
    /// </summary>
    private async Task<bool> MarkRunningAsync(GenerationTaskRecord task)
    {
        var marked = await _writes.SaveAsync(() => _store.MarkRunningAsync(task.Id, null, _clock.UtcNow, CancellationToken.None)).ConfigureAwait(false);
        if (marked == SaveResult.Failed)
        {
            await _writes.SaveAsync(() => _requests.FinishTaskAsync(task.Id, GenerationTaskState.Failed, GenerationErrorKind.StorageUnavailable, null), retryOnFailure: true).ConfigureAwait(false);
        }

        return marked == SaveResult.Applied;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Task {TaskId} failed unexpectedly")]
    private static partial void LogUnexpectedFailure(ILogger logger, Exception exception, GenerationTaskId taskId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Summary of task {TaskId} could not be stored")]
    private static partial void LogSummaryNotSaved(ILogger logger, Exception exception, GenerationTaskId taskId);

    /// <summary>A task's final state, error kind and detail.</summary>
    private sealed record Ending(GenerationTaskState State, GenerationErrorKind? Error, string? Detail);
}
