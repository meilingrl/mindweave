using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Recommendations;

// “延伸” (Extend, requirements §10.10.5; return-and-review.md R7): recommended nodes asked for on one dot. They are recommended
// nodes in every respect of §10.3.2 but one: they hold no slot of the automatic number. The request is the user's, made on a
// click, and waits behind the workspace's other recommendation requests like 换一批推荐.
public sealed partial class RecommendationService
{
    /// <summary>A 延伸 runs for this dot (tests, and the page that comes back to it).</summary>
    public bool IsExtending(WorkspaceId workspace, ConversationId dot)
    {
        lock (_gate)
        {
            return _extending.ContainsKey((workspace, dot));
        }
    }

    public async Task<RecommendationOutcome> ExtendAsync(WorkspaceId workspace, ConversationId dot, CancellationToken cancellationToken)
    {
        if (!await _settings.GetNodesAsync(cancellationToken).ConfigureAwait(false))
        {
            return RecommendationOutcome.Refused(RecommendationProblem.Disabled);
        }

        Task<RecommendationOutcome> asked;
        Func<Task>? start = null;
        lock (_gate)
        {
            if (_disposed)
            {
                return RecommendationOutcome.Refused(RecommendationProblem.Cancelled);
            }

            if (_extending.TryGetValue((workspace, dot), out var existing))
            {
                asked = existing.Task;
            }
            else
            {
                var previous = _tails.GetValueOrDefault(workspace) ?? Task.CompletedTask;
                var stop = CancellationTokenSource.CreateLinkedTokenSource(_work.Token);
                var started = new TaskCompletionSource<RecommendationOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
                var run = new Run(started.Task, stop);
                _extending[(workspace, dot)] = run;
                _tails[workspace] = run.Task;
                asked = run.Task;
                start = () => ExtendAfterAsync(previous, workspace, dot, run, started);
            }
        }

        if (start is not null)
        {
            _work.Track(Task.Run(start, CancellationToken.None));
        }

        Notify.All(Changed, this, workspace, _logger);
        return await asked.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ExtendAfterAsync(Task previous, WorkspaceId workspace, ConversationId dot, Run run, TaskCompletionSource<RecommendationOutcome> result)
    {
        RecommendationOutcome outcome;
        try
        {
            try
            {
                await previous.ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The other request's outcome is its own; this one runs after it either way.
            catch (Exception)
#pragma warning restore CA1031
            {
            }

            outcome = await ExtendNowAsync(workspace, dot, run.Stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            outcome = RecommendationOutcome.Refused(RecommendationProblem.Cancelled);
        }
#pragma warning disable CA1031 // A failed write or read is a failed request: logged, said beside the action, retried by the user.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCrashed(_logger, ex);
            outcome = RecommendationOutcome.Refused(RecommendationProblem.Failed);
        }

        lock (_gate)
        {
            if (_extending.TryGetValue((workspace, dot), out var current) && ReferenceEquals(current, run))
            {
                _extending.Remove((workspace, dot));
            }

            if (_tails.TryGetValue(workspace, out var tail) && ReferenceEquals(tail, run.Task))
            {
                _tails.Remove(workspace);
            }

            // A failure fixed only in the settings (a refused key, a model not found) hides what is stored until a request gets
            // through again or the model is saved.
            if (outcome.Problem == RecommendationProblem.Credentials)
            {
                _credentialsRefused = true;
            }
            else if (!outcome.NothingSent)
            {
                _credentialsRefused = false;
            }
        }

        if (outcome.Problem is RecommendationProblem.Failed or RecommendationProblem.Credentials)
        {
            LogFailed(_logger, RecommendationKind.Node, outcome.Problem.Value, outcome.Error);
        }

        result.TrySetResult(outcome);
        Notify.All(Changed, this, workspace, _logger);
    }

    private async Task<RecommendationOutcome> ExtendNowAsync(WorkspaceId workspace, ConversationId dot, CancellationToken stop)
    {
        var model = await _models.GetSnapshotAsync(Models.ModelRole.Background, stop).ConfigureAwait(false);
        if (model is null)
        {
            return RecommendationOutcome.Refused(RecommendationProblem.NotConfigured);
        }

        var listed = await _conversations.ListAsync(workspace, stop).ConfigureAwait(false);
        if (listed.FirstOrDefault(c => c.Conversation.Id == dot) is not { } own)
        {
            // Deleted meanwhile, or never this workspace's: nothing to show.
            return RecommendationOutcome.Refused(RecommendationProblem.Cancelled);
        }

        // The basis is the dot's summary; without one, its conversation with its recap; with neither there is nothing to extend.
        var summary = await _store.SummaryOfAsync(dot, RecommendationPrompt.BodyChars, stop).ConfigureAwait(false);
        var recap = await _recaps.GetAsync(dot, stop).ConfigureAwait(false);
        if (summary is null && recap is null)
        {
            return RecommendationOutcome.Refused(RecommendationProblem.NoContent);
        }

        var open = recap?.Questions.Select(q => ExtendPrompt.Line(q.Text)).ToList() ?? [];
        var name = ExtendPrompt.NameOf(own.Conversation.Title, own.FirstQuestion);
        var focus = summary is not null
            ? new ExtendFocus(name, ConversationRules.Shorten(summary.Title, RecommendationPrompt.TitleLength), RecommendationPrompt.Excerpt(summary.BodyStart, summary.Title), [], open)
            : new ExtendFocus(name, null, null, [.. recap!.KeyPoints.Select(ExtendPrompt.Line)], open);

        // The dot's shown nodes first (a second 延伸 means different ones), then every other node, used and ignored ones too.
        var rows = await _store.ListAsync(workspace, RecommendationKind.Node, stop).ConfigureAwait(false);
        var ordered = rows.OrderBy(r => r.ExtendsDot == dot && r.State == RecommendationState.Pending ? 0 : 1).Select(r => r.Question);
        var input = RecommendationPrompt.SelectInput(listed, [], 0, ordered);

        if (_health.IsBlocked)
        {
            return RecommendationOutcome.Refused(RecommendationProblem.StoragePaused);
        }

        Interlocked.Increment(ref _sent);
        var result = await _generation.TryRequestTransientAsync(
            ExtendPrompt.Request(model, input, focus),
            stop,
            GenerationPriority.Idle,
            new RequestAttribution(workspace, RequestAttribution.RecommendNodes),
            yields: false).ConfigureAwait(false);
        if (result is not TransientResult.Done { Text: var output })
        {
            return Refusal(result);
        }

        // Not repeated: an existing conversation's title or first question, a node shown, used or ignored before, or a
        // question the dot left open (that one continues inside its conversation).
        var avoid = new HashSet<string>(StringComparer.Ordinal);
        foreach (var conversation in listed)
        {
            foreach (var text in new[] { conversation.Conversation.Title, conversation.FirstQuestion })
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    avoid.Add(RecommendationText.Normalize(text));
                }
            }
        }

        foreach (var text in rows.Select(r => r.Question).Concat(recap?.Questions.Select(q => q.Text) ?? []))
        {
            avoid.Add(RecommendationText.Normalize(text));
        }

        var items = ExtendPrompt.Parse(output, input, avoid);
        if (items.Count == 0)
        {
            return RecommendationOutcome.Refused(RecommendationProblem.Empty);
        }

        stop.ThrowIfCancellationRequested();
        var stored = await _store.AddExtensionAsync(
            workspace,
            dot,
            summary?.Node,
            new RecommendationBatch(Guid.CreateVersion7(), _clock.UtcNow, items),
            CancellationToken.None).ConfigureAwait(false);
        return stored switch
        {
            null => RecommendationOutcome.Refused(RecommendationProblem.Cancelled),
            0 => RecommendationOutcome.Refused(RecommendationProblem.Empty),
            { } added => new RecommendationOutcome(added),
        };
    }
}
