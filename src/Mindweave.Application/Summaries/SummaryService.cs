using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Preferences;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Core.Branches;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Summaries;

public enum SummarizeRejection
{
    NotConfigured,
    StorageUnavailable,

    /// <summary>The conversation has no finished answer yet.</summary>
    NothingToSummarize,

    /// <summary>An answer of this conversation is queued or being generated; finish or stop it first (§6.4).</summary>
    AnswerInProgress,

    SummaryInProgress,

    /// <summary>A candidate waits; adopt or discard it before generating another (§8.1).</summary>
    HasCandidate,

    /// <summary>Even with older context summarized, the conversation does not fit the model.</summary>
    TooLongForModel,

    /// <summary>The conversation is archived or below an archived one; it is restored first (D-021).</summary>
    ConversationArchived,

    /// <summary>The conversation was deleted meanwhile.</summary>
    ConversationMissing,

    /// <summary>A summary with branches was asked for, and the conversation has no branch that is not archived (§10.10.6).</summary>
    NoBranches,

    /// <summary>An answer in a branch it would cover is queued or being generated; finish or stop it first (§10.10.6).</summary>
    BranchAnswerInProgress,

    /// <summary>
    /// The conversation with its branches does not fit the model, even with every branch that has a summary or a recap given
    /// as that text (§10.10.6); <see cref="SummarizeOutcome.BranchesWithoutShortText"/> says how many have neither.
    /// </summary>
    BranchesTooLong,
}

public sealed record SummarizeOutcome(SummarizeRejection? Rejection, GenerationTaskId? Task)
{
    public bool Accepted => Rejection is null;

    /// <summary>For <see cref="SummarizeRejection.BranchesTooLong"/>: the covered branches with neither a summary nor a recap.</summary>
    public int BranchesWithoutShortText { get; init; }
}

/// <summary>Whether adopting a candidate replaces a current version the candidate was not generated from (§8.2).</summary>
public sealed record AdoptCheck(bool BaselineChanged, SummaryVersion Current, SummaryVersion Candidate);

/// <summary>
/// Summary use cases (S4): accepting a summary (frozen coverage, one unfinished task and one candidate per
/// conversation), saving it only on success, version operations, reading state, and two-level naming.
/// </summary>
public sealed partial class SummaryService : ISummaries
{
    /// <summary>Output cap for a summary; reasoning models spend hidden reasoning against it (D-015).</summary>
    public const int SummaryOutputTokens = 16_384;

    /// <summary>
    /// The least output a summary asks for when a long conversation needs the room: about twice the most reasoning D-015
    /// measured, beside a summary of a few thousand tokens. A small model keeps at least half its context for the conversation.
    /// </summary>
    public const int MinimumSummaryOutputTokens = 8_192;

    /// <summary>
    /// The version of the summary prompt (the "summary" prompt files), for evaluation reports; raise it whenever the text
    /// changes. Version 2 (reply quality, Q9): a gist first, the body by concept, key terms.
    /// </summary>
    public const int PromptVersion = 2;

    private const int SourceExcerpt = 3_000;

    /// <summary>The last "question" of a summary request; never stored.</summary>
    private static string Request => T("Summarize the conversation above as instructed.", "请按要求总结以上对话。");

    private readonly ISummaryStore _summaries;
    private readonly Preferences.IPersonalNote _personalNote;
    private readonly IConversationStore _conversations;
    private readonly IBranchStore _branches;
    private readonly IContextSummaryStore _contextSummaries;
    private readonly SummaryLinks.SummaryLinkService _links;
    private readonly GenerationCoordinator _generation;
    private readonly ILogger<SummaryService> _logger;
    private readonly ContextBudgets _budgets;
    private readonly StorageHealth _health;
    private readonly SummaryDrafts _drafts;
    private readonly ModelSettingsService _models;
    private readonly IClock _clock;
    private readonly SummaryNaming _naming;
    private readonly IRecapStore _recaps;

    public SummaryService(
        ISummaryStore summaries,
        IConversationStore conversations,
        IBranchStore branches,
        GenerationCoordinator generation,
        ContextBudgets budgets,
        StorageHealth health,
        SummaryDrafts drafts,
        ModelSettingsService models,
        IClock clock,
        ILogger<SummaryService> logger,
        IContextSummaryStore contextSummaries,
        SummaryLinks.SummaryLinkService links,
        IResourceStore resources,
        Preferences.IPersonalNote personalNote,
        IRecapStore recaps)
    {
        ArgumentNullException.ThrowIfNull(recaps);
        _recaps = recaps;
        ArgumentNullException.ThrowIfNull(personalNote);
        _personalNote = personalNote;
        ArgumentNullException.ThrowIfNull(contextSummaries);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(resources);
        _resources = resources;
        _links = links;
        _summaries = summaries;
        _conversations = conversations;
        _branches = branches;
        _contextSummaries = contextSummaries;
        _generation = generation;
        _budgets = budgets;
        _health = health;
        _drafts = drafts;
        _models = models;
        _clock = clock;
        _logger = logger;
        _naming = new SummaryNaming(summaries, conversations, generation, health, models, clock, logger, id => Notify.All(Changed, this, id, _logger));
        _generation.SummaryTaskFinished += (_, task) =>
        {
            _naming.OnTaskFinished(task);
            Notify.All(Changed, this, task.ConversationId, _logger);
        };
    }

    /// <summary>A conversation's summary node, versions, names or summary task changed. Raised on worker threads.</summary>
    public event EventHandler<ConversationId>? Changed;

    /// <summary>An import brought summaries for these conversations, already stored.</summary>
    internal void NotifyImported(IReadOnlyList<ConversationId> conversations)
    {
        foreach (var id in conversations)
        {
            Notify.All(Changed, this, id, _logger);
        }
    }

    public Task<IReadOnlyList<SummaryEntry>> ListAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        _summaries.ListAsync(workspace, cancellationToken);

    public Task<SummaryEntry?> ForConversationAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        _summaries.ForConversationAsync(conversation, cancellationToken);

    public Task<SummaryDetail?> GetAsync(SummaryNodeId node, CancellationToken cancellationToken) =>
        _summaries.GetAsync(node, cancellationToken);

    public Task<SummaryTaskStatus?> LatestTaskAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        _summaries.LatestTaskAsync(conversation, cancellationToken);

    /// <summary>
    /// Accepts "summarize this conversation": freezes the coverage (everything finished so far), stores the task,
    /// then queues it. Nothing is written for the summary itself until it succeeds.
    /// </summary>
    public Task<SummarizeOutcome> SummarizeAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        SummarizeAsync(conversation, SummaryScope.Conversation, cancellationToken);

    /// <summary>
    /// Accepts “总结” for <paramref name="scope"/>. With branches (requirements §10.10.6) the coverage of every branch that is not
    /// archived is frozen too, and they go to the model after the conversation; when the whole does not fit, the branches
    /// that have a summary or a recap go as that text, the one that saves most first, and when it still does not fit the
    /// request is refused. The conversation itself is never read as context summaries then.
    /// </summary>
    public async Task<SummarizeOutcome> SummarizeAsync(ConversationId conversation, SummaryScope scope, CancellationToken cancellationToken)
    {
        if (_health.IsBlocked)
        {
            return Reject(SummarizeRejection.StorageUnavailable);
        }

        if (await _models.GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false) is not { } active)
        {
            return Reject(SummarizeRejection.NotConfigured);
        }

        var messages = await _conversations.GetMessagesAsync(conversation, cancellationToken).ConfigureAwait(false);
        if (ConversationRules.HasUnfinishedAnswer(messages) || _generation.HasUnfinishedAnswer(conversation))
        {
            return Reject(SummarizeRejection.AnswerInProgress);
        }

        if (!messages.Any(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }))
        {
            return Reject(SummarizeRejection.NothingToSummarize);
        }

        var existing = await _summaries.ForConversationAsync(conversation, cancellationToken).ConfigureAwait(false);
        if (existing?.Node.Pending is not null)
        {
            return Reject(SummarizeRejection.HasCandidate);
        }

        // The stored task state decides: its row is written before the task is queued, and it turns terminal when the
        // version is saved, a moment before the task's slot is released.
        if (await _summaries.LatestTaskAsync(conversation, cancellationToken).ConfigureAwait(false) is { State: GenerationTaskState.Queued or GenerationTaskState.Running })
        {
            return Reject(SummarizeRejection.SummaryInProgress);
        }

        var toSeq = messages.Where(m => m.IsFinished).Max(m => m.Seq);
        var covered = messages.Where(m => m.Seq <= toSeq).ToList();
        // The personal note goes with every summary request too, marked as the user's own preferences (requirements §10.9);
        // one that cannot be read is left out, as for an answer.
        var note = Conversations.AnswerPrompt.NotePart(await _personalNote.ReadOrEmptyAsync(_logger, cancellationToken).ConfigureAwait(false));
        var system = new List<ChatTurn> { new(ChatRole.System, note.Length == 0 ? PromptLibrary.Get("summary") : PromptLibrary.Get("summary") + "\n\n" + note) };
        if (await BackgroundAsync(conversation, cancellationToken).ConfigureAwait(false) is { } background)
        {
            system.Add(new ChatTurn(ChatRole.System, background));
        }

        // The request is the last "question", so the planner keeps it and the recent turns, and summarizes older
        // context in this task's own slot when the conversation does not fit (S3). It is never stored.
        var now = _clock.UtcNow;
        Message RequestMessage(string text) =>
            new(MessageId.New(), conversation, toSeq + 1, MessageRole.User, ContentBlocks.FromText(text), MessageState.Complete, 0, null, null, null, now, now);

        // The conversation is planned beside the least output (health check P5-1): the full 16,384 came out of the input
        // space, so a conversation an answer still sends whole was summarized from context summaries, and a small model
        // refused every summary. What the input leaves goes to the output, up to the full cap.
        var systemTokens = system.Sum(t => TokenEstimator.Message(t.Content));
        var budget = await _budgets.BudgetForAsync(active with { MaxOutputTokens = OutputFloor(active) }, cancellationToken).ConfigureAwait(false);
        var (own, known) = await PlanInputAsync(conversation, covered, cancellationToken).ConfigureAwait(false);
        var request = RequestMessage(Request);
        IReadOnlyList<SummaryCoveredBranch> branches = [];
        PlanOutcome planned;
        if (scope == SummaryScope.WithBranches)
        {
            var (material, refused) = await BranchMaterialAsync(conversation, cancellationToken).ConfigureAwait(false);
            if (refused is { } refusal)
            {
                return Reject(refusal);
            }

            // Shortened one by one until the whole goes as it is; the conversation itself is never compressed here.
            var shortened = new HashSet<ConversationId>();
            var order = BranchedSummary.ShorteningOrder(material);
            while (true)
            {
                request = RequestMessage(BranchedSummary.Request(material, shortened));
                planned = Plan(conversation, own, request, budget.Available - systemTokens, known);
                if (planned.Plan is { IsCompressed: false })
                {
                    break;
                }

                if (shortened.Count == order.Count)
                {
                    return Reject(SummarizeRejection.BranchesTooLong) with { BranchesWithoutShortText = material.Count(b => b.ShortText is null) };
                }

                shortened.Add(order[shortened.Count]);
            }

            branches = BranchedSummary.Coverage(material, shortened);
        }
        else
        {
            planned = Plan(conversation, own, request, budget.Available - systemTokens, known);
        }

        if (planned.Plan is not { } plan)
        {
            return Reject(SummarizeRejection.TooLongForModel);
        }

        var model = active with { MaxOutputTokens = OutputFor(budget, plan, systemTokens) };

        var task = new GenerationTaskRecord(
            GenerationTaskId.New(), GenerationTaskKind.Summary, conversation, null, model, [.. plan.RawItems.Select(i => i.Message.Id).Where(id => id != request.Id)], now,
            toSeq, existing?.Node.Current.Value)
        {
            // The summary is the current model's; compressing older content is background work (architecture §7.5).
            Background = await _models.GetSnapshotAsync(Models.ModelRole.Background, cancellationToken).ConfigureAwait(false),
        };
        try
        {
            // Checked inside the write: a hidden conversation never gets a summary task, whatever the page showed.
            await _conversations.AddTaskAsync(task, cancellationToken).ConfigureAwait(false);
        }
        catch (ConversationArchivedException)
        {
            return Reject(SummarizeRejection.ConversationArchived);
        }
        catch (ConversationMissingException)
        {
            return Reject(SummarizeRejection.ConversationMissing);
        }
        catch (SummaryRefusedException ex) when (ex.Reason is SummaryRefusal.TaskRunning or SummaryRefusal.HasCandidate)
        {
            // Another request got its task in between the checks above and this write (requirements-7).
            return Reject(ex.Reason == SummaryRefusal.HasCandidate ? SummarizeRejection.HasCandidate : SummarizeRejection.SummaryInProgress);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            return Reject(SummarizeRejection.StorageUnavailable);
        }

        var turns = new ChatRequest(model, [.. system, .. ContextCompressor.Unsummarized(plan).Turns]);
        await _generation.EnqueueOrCancelAsync(new SummaryWork(task, turns, plan, budget, output => SaveAsync(task, branches, output))).ConfigureAwait(false);
        Notify.All(Changed, this, conversation, _logger);
        return new SummarizeOutcome(null, task.Id);
    }

    public Task StopAsync(GenerationTaskId task) => _generation.StopTaskAsync(task);

    /// <summary>
    /// The output a summary keeps however long the conversation: <see cref="MinimumSummaryOutputTokens"/>, or less on a small
    /// model so that at least half the context is left for input (never less than a quarter of the context).
    /// </summary>
    internal static int OutputFloor(ModelSnapshot model)
    {
        var budget = ContextBudget.For(model with { MaxOutputTokens = null });
        var halfForInput = budget.Capacity - budget.Margin - (budget.Capacity / 2);
        return Math.Min(MinimumSummaryOutputTokens, Math.Max(budget.Capacity / 4, halfForInput));
    }

    /// <summary>
    /// The output a summary asks for: all the room its input leaves, up to <see cref="SummaryOutputTokens"/>. A plan with
    /// context summaries keeps the floor it was planned with, since those summaries are only estimated until written.
    /// </summary>
    internal static int OutputFor(ContextBudget budget, ContextPlan plan, int systemTokens) =>
        plan.IsCompressed
            ? budget.OutputReserve
            : Math.Clamp(budget.Capacity - budget.Margin - budget.Predict(plan.EstimatedTokens + systemTokens), budget.OutputReserve, SummaryOutputTokens);

    public async Task<AdoptCheck?> CheckAdoptAsync(SummaryNodeId node, CancellationToken cancellationToken)
    {
        var detail = await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false);
        if (detail?.Pending is not { } candidate)
        {
            return null;
        }

        return new AdoptCheck(candidate.Baseline != detail.Node.Current, detail.Current, candidate);
    }

    public Task AdoptAsync(SummaryNodeId node, SummaryVersionId candidate, CancellationToken cancellationToken) =>
        CommitAsync(() => AfterCurrentChangeAsync(node, () => _drafts.RunVersionOperationAsync(node, () => Done(_summaries.AdoptAsync(node, candidate, _clock.UtcNow, cancellationToken))), cancellationToken));

    public Task DiscardAsync(SummaryNodeId node, SummaryVersionId candidate, CancellationToken cancellationToken) =>
        CommitAsync(() => NotifyAsync(node, () => _summaries.DiscardAsync(node, candidate, _clock.UtcNow, cancellationToken), cancellationToken));

    public Task SetCurrentAsync(SummaryNodeId node, SummaryVersionId version, CancellationToken cancellationToken) =>
        CommitAsync(() => AfterCurrentChangeAsync(node, () => _drafts.RunVersionOperationAsync(node, () => Done(_summaries.SetCurrentAsync(node, version, _clock.UtcNow, cancellationToken))), cancellationToken));

    /// <summary>Deletes versions; returns the new current version, or null when the node was deleted with its last version.</summary>
    public async Task<SummaryVersionId?> DeleteVersionsAsync(SummaryNodeId node, IReadOnlySet<SummaryVersionId> versions, CancellationToken cancellationToken)
    {
        var detail = await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false);
        var result = await CommitAsync(() => _drafts.RunVersionOperationAsync(node, () => _summaries.DeleteVersionsAsync(node, versions, _clock.UtcNow, cancellationToken))).ConfigureAwait(false);
        if (detail is not null)
        {
            if (result.NewCurrent is { } current && current != detail.Node.Current)
            {
                await CheckNameAfterCommitAsync(node, cancellationToken).ConfigureAwait(false);
            }

            Notify.All(Changed, this, detail.Node.Conversation, _logger);
        }

        return result.NewCurrent;
    }

    public Task<bool> FlushDraftsAsync() => _drafts.FlushAsync();

    public async Task<IReadOnlyList<string>> UnsaveableDraftsAsync(CancellationToken cancellationToken)
    {
        var names = new List<string>();
        foreach (var node in _drafts.Unsaveable())
        {
            if (await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false) is { } detail)
            {
                names.Add(detail.Node.DisplayName);
            }
        }

        return names;
    }

    /// <summary>Opens an edit of the node's current version, continuing its newest draft (memory first, then stored).</summary>
    public Task<DraftRead> OpenDraftAsync(SummaryNodeId node, SummaryVersionId current, CancellationToken cancellationToken) =>
        _drafts.OpenAsync(node, current, cancellationToken);

    /// <summary>
    /// The newest input of an edit session, autosaved shortly after. Allowed while storage is blocked: it persists input
    /// already given. Null when the session is stale (saved or discarded elsewhere since it opened).
    /// </summary>
    public long? SetDraft(SummaryNodeId node, long generation, SummaryVersionId baseline, string title, string body) =>
        _drafts.Set(node, generation, baseline, title, body);

    /// <summary>Discards the session's draft; refused (<see cref="SummaryRefusal.Changed"/>) for a stale session.</summary>
    public async Task DiscardDraftAsync(SummaryNodeId node, long generation, long revision, CancellationToken cancellationToken)
    {
        var before = await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false);
        await _drafts.DiscardAsync(node, generation, revision).ConfigureAwait(false);
        if (before is not null)
        {
            Notify.All(Changed, this, before.Node.Conversation, _logger);
        }
    }

    /// <summary>Saves an edit as a new current version without a page's edit session (it opens one itself).</summary>
    public async Task<SummaryVersionId?> SaveEditAsync(SummaryNodeId node, SummaryVersionId baseline, string title, string body, CancellationToken cancellationToken)
    {
        var session = await _drafts.OpenAsync(node, baseline, cancellationToken).ConfigureAwait(false);
        return await SaveEditAsync(node, baseline, title, body, session.Generation, session.Revision, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves the session's edit of <paramref name="baseline"/> as a new current version; null when nothing changed (no
    /// version is added). Refused for a stale session, or when <paramref name="baseline"/> is no longer current.
    /// </summary>
    public Task<SummaryVersionId?> SaveEditAsync(
        SummaryNodeId node, SummaryVersionId baseline, string title, string body, long generation, long revision, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body)
        ? Task.FromException<SummaryVersionId?>(new SummaryRefusedException(SummaryRefusal.Empty))
        : CommitAsync(async () =>
        {
            var before = await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false);
            var saved = await _drafts.CommitAsync(
                node, generation, revision, () => _summaries.SaveEditAsync(node, baseline, title.Trim(), body.Trim(), _clock.UtcNow, cancellationToken)).ConfigureAwait(false);

            // After the draft's gate is released: naming may write and schedule work of its own.
            await CheckNameAfterCommitAsync(node, cancellationToken).ConfigureAwait(false);
            if (before is not null)
            {
                Notify.All(Changed, this, before.Node.Conversation, _logger);
            }

            return saved;
        });

    public Task SetReadAsync(SummaryNodeId node, SummaryVersionId version, bool read, CancellationToken cancellationToken) =>
        NotifyAsync(node, () => _summaries.SetReadAsync(version, read ? ReadSource.Manual : null, _clock.UtcNow, cancellationToken), cancellationToken);

    /// <summary>
    /// Records how far a version has been read. It becomes read once progress passes the threshold and it has been
    /// visible long enough in this opening (U2, MW-C30); opening alone never marks it.
    /// </summary>
    public async Task<bool> RecordProgressAsync(SummaryNodeId node, SummaryVersionId version, double progress, string? locator, TimeSpan visible, CancellationToken cancellationToken)
    {
        var markRead = progress >= SummaryRules.ReadThreshold && visible >= SummaryRules.MinimumReadTime;
        await _summaries.RecordProgressAsync(version, progress, locator, markRead, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (markRead)
        {
            await NotifyAsync(node, () => Task.CompletedTask, cancellationToken).ConfigureAwait(false);
        }

        return markRead;
    }

    public Task RenameAsync(SummaryNodeId node, string displayName, CancellationToken cancellationToken) =>
        CommitAsync(() => NotifyAsync(node, () => _summaries.RenameAsync(node, displayName.Trim(), _clock.UtcNow, cancellationToken), cancellationToken));

    /// <summary>
    /// A summary commit (§9.3, D1): refused while storage is blocked, and its own storage failure blocks new work. Either
    /// way a <see cref="StorageWriteException"/> reaches the caller and nothing was stored.
    /// </summary>
    private async Task<T> CommitAsync<T>(Func<Task<T>> commit)
    {
        _health.ThrowIfBlocked();
        try
        {
            return await commit().ConfigureAwait(false);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            throw;
        }
    }

    private async Task CommitAsync(Func<Task> commit)
    {
        _health.ThrowIfBlocked();
        try
        {
            await commit().ConfigureAwait(false);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            throw;
        }
    }

    private async Task<SummarySaveResult> SaveAsync(GenerationTaskRecord task, IReadOnlyList<SummaryCoveredBranch> branches, string output)
    {
        if (SummaryRules.ParseGenerated(output) is not { } parsed)
        {
            return SummarySaveResult.Unusable;
        }

        var saved = await _summaries.SaveGeneratedAsync(
            task.Id, task.ConversationId, parsed, task.SummaryToSeq!.Value, branches,
            task.SummaryBaseline is { } baseline ? new SummaryVersionId(baseline) : null, task.Model.Model, _clock.UtcNow, CancellationToken.None).ConfigureAwait(false);
        if (saved is null)
        {
            return SummarySaveResult.NotRunning;
        }

        if (saved.RecommendedLink is { } link)
        {
            // Linked to the recommendation's basis in the same commit (requirements §10.3.5): the network and details show it.
            _links.RaiseChanged(link.Workspace);
        }

        if (!saved.IsCandidate)
        {
            await _naming.ScheduleNamingSafelyAsync(saved.Node).ConfigureAwait(false);
        }

        return SummarySaveResult.Saved;
    }

    /// <summary>
    /// For a branch that left from a sentence: the quote and the source answer, as background that is not to be summarized. A
    /// branch above with nothing standing hands its quote on to the first question after it (<see cref="BranchContext.Carry"/>),
    /// so a 新建分支 continuation of it has that quote and its answer, as the branch would.
    /// </summary>
    private async Task<string?> BackgroundAsync(ConversationId conversation, CancellationToken cancellationToken)
    {
        var source = await _branches.GetSourceAsync(conversation, cancellationToken).ConfigureAwait(false);
        if (source is { Quote: null })
        {
            var ancestors = await _branches.GetAncestorContextAsync(conversation, cancellationToken).ConfigureAwait(false);
            if (BranchContext.Carry(ancestors, new ContextSegment(conversation, null, [])).Own.Quote is null)
            {
                return null;
            }

            // It came down through the levels above that have no quote of their own, from the nearest that has one.
            while (source is { Quote: null })
            {
                source = await _branches.GetSourceAsync(source.Parent, cancellationToken).ConfigureAwait(false);
            }
        }

        if (source is not { Quote: { } quote })
        {
            return null;
        }

        var parent = await _conversations.GetMessagesAsync(source.Parent, cancellationToken).ConfigureAwait(false);
        var answer = parent.FirstOrDefault(m => m.Id == source.SourceMessage)?.Text ?? string.Empty;
        var excerpt = answer.Length > SourceExcerpt ? answer[..SourceExcerpt] + "…" : answer;
        return PromptLibrary.Get("summary-branch-background", ("quote", quote), ("excerpt", excerpt));
    }

    private readonly IResourceStore _resources;

    /// <summary>Characters of an attachment's text that stand for it in a summary's input when it has no summary yet.</summary>
    internal const int AttachmentExcerpt = 300;

    /// <summary>
    /// A summary's input names each attachment with its summary, or the opening of its text when it has none (requirements
    /// §10.4.3): never the whole attachment, which would turn the conversation's summary into one of the material.
    /// </summary>
    private async Task<IReadOnlyList<Message>> WithAttachmentNotesAsync(IReadOnlyList<Message> own, CancellationToken cancellationToken)
    {
        var attached = own.SelectMany(m => ContentBlocks.AttachmentsOf(m.Blocks)).Where(a => a.Text is not null).Select(a => a.Resource).Distinct().ToList();
        if (attached.Count == 0)
        {
            return own;
        }

        var summaries = await _resources.GetDerivativesAsync(attached, Core.Resources.DerivativeKind.Summary, Conversations.ResourceContext.SummaryPromptVersion, cancellationToken).ConfigureAwait(false);
        var phrases = ModelPhrases.Current;
        return [.. own.Select(m => m with
        {
            Blocks = [.. m.Blocks.Select(b => b is AttachmentBlock { Text: { } text } a
                ? new TextBlock(summaries.TryGetValue(a.Resource, out var summary)
                    ? ContentBlocks.BriefOf(a, phrases) + T(" (digest)\n", "（摘要）\n") + summary.Derivative.Text
                    : ContentBlocks.BriefOf(a, phrases) + T(" (beginning)\n", "（开头）\n") + (text.Length > AttachmentExcerpt ? text[..AttachmentExcerpt] + "…" : text))
                : b)],
        })];
    }

    /// <summary>The conversation's messages as a summary reads them, and the sizes of the context summaries already made for it.</summary>
    private async Task<(IReadOnlyList<Message> Own, Func<SummaryKey, int?> Known)> PlanInputAsync(ConversationId conversation, IReadOnlyList<Message> covered, CancellationToken cancellationToken)
    {
        var own = await WithAttachmentNotesAsync(covered, cancellationToken).ConfigureAwait(false);
        var stored = await _contextSummaries.ListAsync([conversation], cancellationToken).ConfigureAwait(false);
        var phrases = ModelPhrases.Current;
        var known = stored.ToDictionary(s => s.Key, s => ContextPlanner.SummaryTokens(s.Key, s.Text, phrases));
        return (own, key => known.TryGetValue(key, out var tokens) ? tokens : null);
    }

    /// <summary>Only this conversation is planned as turns; its branch background travels as a separate note, and its branches in the request.</summary>
    private static PlanOutcome Plan(ConversationId conversation, IReadOnlyList<Message> own, Message request, int budget, Func<SummaryKey, int?> known) =>
        ContextPlanner.Plan([], new ContextSegment(conversation, null, [.. own, request]), budget, known, ModelPhrases.Current);

    /// <summary>
    /// The branches a summary with branches covers (requirements §10.10.6): every one under the conversation that is not
    /// archived, at any depth, each with its range fixed now and its summary or recap. Refused when there is none, or when one
    /// has an answer queued or being generated.
    /// </summary>
    private async Task<(IReadOnlyList<BranchMaterial> Material, SummarizeRejection? Refused)> BranchMaterialAsync(ConversationId conversation, CancellationToken cancellationToken)
    {
        var branches = await _branches.ListVisibleDescendantsAsync(conversation, cancellationToken).ConfigureAwait(false);
        if (branches.Count == 0)
        {
            return ([], SummarizeRejection.NoBranches);
        }

        var numbers = branches.Select((b, i) => (b.Id, Number: i + 1)).ToDictionary(p => p.Id, p => p.Number);
        var recaps = await _recaps.GetManyAsync([.. branches.Select(b => b.Id)], cancellationToken).ConfigureAwait(false);
        var material = new List<BranchMaterial>(branches.Count);
        foreach (var branch in branches)
        {
            var messages = await _conversations.GetMessagesAsync(branch.Id, cancellationToken).ConfigureAwait(false);
            if (ConversationRules.HasUnfinishedAnswer(messages) || _generation.HasUnfinishedAnswer(branch.Id))
            {
                return ([], SummarizeRejection.BranchAnswerInProgress);
            }

            var toSeq = messages.Where(m => m.IsFinished).Select(m => (int?)m.Seq).Max();
            string? shortText = null;
            var shortCovers = -1;
            if (await _summaries.ForConversationAsync(branch.Id, cancellationToken).ConfigureAwait(false) is { } entry
                && await _summaries.GetAsync(entry.Node.Id, cancellationToken).ConfigureAwait(false) is { } detail)
            {
                shortText = detail.Current.Title + "\n" + detail.Current.Body;
                shortCovers = detail.Current.ToSeq;
            }
            else if (recaps.TryGetValue(branch.Id, out var recap) && recap.KeyPoints.Count > 0)
            {
                shortText = string.Join('\n', recap.KeyPoints.Select(p => "- " + p));
                shortCovers = recap.CoversSeq;
            }

            // Its attachments as the conversation's own: named, with the digest or the opening (requirements §10.4.3).
            var covered = await WithAttachmentNotesAsync(BranchedSummary.Covered(messages, toSeq), cancellationToken).ConfigureAwait(false);
            material.Add(new BranchMaterial(
                branch, numbers[branch.Id], numbers.TryGetValue(branch.Parent, out var parent) ? parent : null, covered, toSeq, shortText, shortCovers));
        }

        return (material, null);
    }

    private async Task NotifyAsync(SummaryNodeId node, Func<Task> operation, CancellationToken cancellationToken)
    {
        var before = await _summaries.GetAsync(node, cancellationToken).ConfigureAwait(false);
        await operation().ConfigureAwait(false);
        if (before is not null)
        {
            Notify.All(Changed, this, before.Node.Conversation, _logger);
        }
    }

    /// <summary>
    /// A change of the current version, then (outside any draft gate the operation took) the name check and
    /// notification.
    /// </summary>
    private Task AfterCurrentChangeAsync(SummaryNodeId node, Func<Task> operation, CancellationToken cancellationToken) =>
        NotifyAsync(
            node,
            async () =>
            {
                await operation().ConfigureAwait(false);
                await CheckNameAfterCommitAsync(node, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    /// <summary>
    /// The name check after a change of the current version has committed: best effort (gap-summary-6). The user's
    /// operation is stored whatever happens here, so a failure must not report it as not stored, nor keep the change from
    /// being announced. A storage failure is reported to storage health; the name follows at the next change.
    /// </summary>
    private async Task CheckNameAfterCommitAsync(SummaryNodeId node, CancellationToken cancellationToken)
    {
        try
        {
            await _naming.CheckNameAsync(node, cancellationToken).ConfigureAwait(false);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            LogNameCheckFailed(_logger, ex, node);
        }
#pragma warning disable CA1031 // Best effort after the commit: the user's change is stored; a failure is logged.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogNameCheckFailed(_logger, ex, node);
        }
    }

    private static async Task<bool> Done(Task operation)
    {
        await operation.ConfigureAwait(false);
        return true;
    }

    private static SummarizeOutcome Reject(SummarizeRejection rejection) => new(rejection, null);

    [LoggerMessage(Level = LogLevel.Error, Message = "The name check of summary node {Node} failed after its change was stored")]
    private static partial void LogNameCheckFailed(ILogger logger, Exception exception, SummaryNodeId node);
}
