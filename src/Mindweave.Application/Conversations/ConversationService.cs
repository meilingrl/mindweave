using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Branches;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Conversations;

public enum SendRejection
{
    EmptyQuestion,
    QuestionTooLong,
    NotConfigured,
    AnswerInProgress,
    StorageUnavailable,
    NotRetryable,

    /// <summary>The question with its required source alone exceeds the model's context budget.</summary>
    QuestionTooLargeForModel,

    /// <summary>Even with older context summarized, the conversation does not fit the model's context budget.</summary>
    HistoryTooLongForModel,

    /// <summary>The conversation is archived or below an archived one; it is restored first (D-021).</summary>
    ConversationArchived,

    /// <summary>The conversation was deleted meanwhile.</summary>
    ConversationMissing,

    /// <summary>More than <see cref="Resources.ResourceLimits.MaxAttachmentsPerMessage"/> attachments.</summary>
    TooManyAttachments,

    /// <summary>More than <see cref="ConversationService.MaxQuotes"/> quotes, or a quote or note longer than its limit (requirements §10.11.1).</summary>
    TooManyQuotes,

    /// <summary>An image is attached and the active model does not declare image input (requirements §10.4.3).</summary>
    ImagesNotSupported,

    /// <summary>An attachment is no longer there (removed meanwhile); the composer reloads its draft.</summary>
    AttachmentMissing,
}

public sealed record SendOutcome(SendRejection? Rejection, ConversationId Conversation, MessageId? Answer)
{
    public bool Accepted => Rejection is null;

    internal static SendOutcome Reject(SendRejection rejection, ConversationId conversation = default) => new(rejection, conversation, null);
}

/// <param name="ReducedAttachments">
/// Answers whose request sent some attachment not as it is, and how (requirements §10.4.3). An answer shows only its own
/// question's; how earlier attachments go is in the context details (<see cref="ContextUsage.Attachments"/>).
/// </param>
/// <param name="Runs">Answers that were runs (requirements §10.4.4): their steps and the limit reached, for the activity line.</param>
public sealed record ConversationContent(
    Conversation Conversation,
    IReadOnlyList<Message> Messages,
    IReadOnlyDictionary<MessageId, IReadOnlyList<ResourceInput>>? ReducedAttachments = null,
    IReadOnlyDictionary<MessageId, RunRecord>? Runs = null);

public sealed record BranchOutcome(BranchRejection? Rejection, ConversationId Child)
{
    public bool Accepted => Rejection is null;
}

/// <summary>
/// An archive request: archived, refused because a conversation of the subtree still has an answer or summary queued
/// or running (<paramref name="Busy"/>), or <paramref name="Missing"/> when the conversation no longer exists.
/// </summary>
public sealed record ArchiveOutcome(IReadOnlyList<ConversationId> Busy, bool Missing = false)
{
    public bool Archived => !Missing && Busy.Count == 0;
}

/// <summary>
/// Conversation use cases. Every accepted request is durable (question, pending answer and task in one
/// transaction) before it reaches the generation queue, so a crash after "send" never loses the question
/// and never re-sends it.
/// </summary>
public sealed partial class ConversationService : IConversations
{
    public const int MaxQuestionLength = 100_000;

    /// <summary>The most quotes one question takes (requirements §10.11.1).</summary>
    public const int MaxQuotes = 20;

    private readonly IConversationStore _store;
    private readonly IBranchStore _branches;
    private readonly IContextSummaryStore _summaries;
    private readonly IConversationArchiveStore _archive;
    private readonly GenerationCoordinator _generation;
    private readonly ContextBudgets _budgets;
    private readonly StorageHealth _health;
    private readonly ModelSettingsService _models;
    private readonly IClock _clock;
    private readonly ConversationTitler _titler;
    private readonly ResourceContext _resources;
    private readonly IResourceStore _resourceStore;
    private readonly Tools.ToolRegistry _tools;
    private readonly IRunStore _runs;
    private readonly Preferences.IToolSettings _toolSettings;
    private readonly Preferences.IWebSearchSettings _webSearch;
    private readonly Preferences.IPersonalNote _personalNote;
    private readonly Summaries.MatchingSummaries _matching;
    private readonly Resources.ResourceService _quotePictures;

    public ConversationService(
        IConversationStore store,
        IBranchStore branches,
        GenerationCoordinator generation,
        ContextBudgets budgets,
        StorageHealth health,
        ModelSettingsService models,
        IClock clock,
        ILogger<ConversationService> logger,
        IContextSummaryStore summaries,
        IConversationArchiveStore archive,
        ResourceContext resources,
        IResourceStore resourceStore,
        Tools.ToolRegistry tools,
        Preferences.IToolSettings toolSettings,
        IRunStore runs,
        Preferences.IWebSearchSettings webSearch,
        Preferences.IPersonalNote personalNote,
        Summaries.MatchingSummaries matching,
        Resources.ResourceService quotePictures)
    {
        _quotePictures = quotePictures ?? throw new ArgumentNullException(nameof(quotePictures));
        ArgumentNullException.ThrowIfNull(personalNote);
        ArgumentNullException.ThrowIfNull(matching);
        _personalNote = personalNote;
        _matching = matching;
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(resourceStore);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(toolSettings);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(webSearch);
        _webSearch = webSearch;
        _runs = runs;
        _tools = tools;
        _toolSettings = toolSettings;
        _resources = resources;
        _resourceStore = resourceStore;
        _store = store;
        _branches = branches;
        _summaries = summaries;
        _archive = archive;
        _generation = generation;
        _budgets = budgets;
        _health = health;
        _models = models;
        _clock = clock;
        _logger = logger;
        _generation.AnswerFinished += OnAnswerFinished;
        _generation.TitleSaved += (_, id) =>
        {
            Notify.All(ConversationChanged, this, id, _logger);
            Notify.All(TitleSet, this, id, _logger);
        };
        _titler = new ConversationTitler(store, branches, generation, health, models, clock, logger);
        _models.Changed += (_, _) => Notify.All(ModelChanged, this, _logger);
    }

    /// <summary>The active model or its declared context capacity changed, so context budgets differ. Any thread.</summary>
    public event EventHandler? ModelChanged;

    /// <summary>A conversation's stored content or title changed. Raised on worker threads.</summary>
    public event EventHandler<ConversationId>? ConversationChanged;

    /// <summary>
    /// A conversation was given a title, automatic or manual, in any workspace (after it was stored). The workspace's names
    /// are prepared from these (2026-11-11). Raised on worker threads.
    /// </summary>
    public event EventHandler<ConversationId>? TitleSet;

    /// <summary>A core write failed and storage has not recovered: questions, retries, branches and archive commits are refused (§9.3).</summary>
    public bool IsStorageBlocked => _health.IsBlocked;

    /// <summary>
    /// Conversations were archived, restored, deleted or imported: what is hidden changed for these. Each of them also gets a
    /// <see cref="ConversationChanged"/>. Raised on worker threads.
    /// </summary>
    public event EventHandler<IReadOnlyList<ConversationId>>? VisibilityChanged;

    /// <summary>A conversation was deleted for good (raised before its <see cref="VisibilityChanged"/>). Raised on worker threads.</summary>
    public event EventHandler<ConversationId>? Deleted;

    public Task<IReadOnlyList<ConversationSummary>> ListAsync(WorkspaceId workspace, CancellationToken cancellationToken) =>
        _store.ListAsync(workspace, cancellationToken);

    public async Task<WorkspaceId?> WorkspaceOfAsync(ConversationId id, CancellationToken cancellationToken) =>
        (await _store.GetAsync(id, cancellationToken).ConfigureAwait(false))?.WorkspaceId;

    public async Task<ConversationContent?> LoadAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var conversation = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (conversation is null)
        {
            return null;
        }

        var messages = await _store.GetMessagesAsync(id, cancellationToken).ConfigureAwait(false);
        var reduced = await _resourceStore.ReducedInputsAsync(id, cancellationToken).ConfigureAwait(false);
        var runs = await _runs.RunsAsync(id, cancellationToken).ConfigureAwait(false);
        return new ConversationContent(conversation, messages, reduced, runs);
    }

    public LiveAnswer? Observe(MessageId answer) => _generation.Observe(answer);

    /// <summary>An answer of the conversation is queued or still being generated.</summary>
    public bool HasUnfinishedAnswer(ConversationId conversation) => _generation.HasUnfinishedAnswer(conversation);

    /// <summary>What is queued or running changed (an answer started or finished). Raised on worker threads.</summary>
    public event EventHandler? ActivityChanged
    {
        add => _generation.Changed += value;
        remove => _generation.Changed -= value;
    }

    /// <summary>The context the conversation would send now with the active model, or null when no model is configured.</summary>
    public async Task<ContextUsage?> GetContextUsageAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var model = await _models.GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return model is null
            ? null
            : await ContextUsageAsync(
                id, await _store.GetAsync(id, cancellationToken).ConfigureAwait(false), await _store.GetMessagesAsync(id, cancellationToken).ConfigureAwait(false), model, cancellationToken)
                .ConfigureAwait(false);
    }

    /// <summary>
    /// The same for content a page has just read (<see cref="LoadAsync"/>): its messages are not read again (health check
    /// 2026-11-12, performance-5).
    /// </summary>
    public async Task<ContextUsage?> GetContextUsageAsync(ConversationContent content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var model = await _models.GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return model is null ? null : await ContextUsageAsync(content.Conversation.Id, content.Conversation, content.Messages, model, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ContextUsage?> ContextUsageAsync(ConversationId id, Conversation? conversation, IReadOnlyList<Message> history, ModelSnapshot model, CancellationToken cancellationToken)
    {
        var budget = await _budgets.BudgetForAsync(model, cancellationToken).ConfigureAwait(false);
        var ancestors = await _branches.GetAncestorContextAsync(id, cancellationToken).ConfigureAwait(false);
        var source = ancestors.Count == 0 ? null : await _branches.GetSourceAsync(id, cancellationToken).ConfigureAwait(false);
        var own = new ContextSegment(id, source?.Quote, [.. history.Where(m => m.IsFinished)]);
        if ((own.Messages.Count == 0 && ancestors.Count == 0) || conversation is null)
        {
            return new ContextUsage(0, 0, budget.AvailableTokens, false, false);
        }

        // Shown in billed tokens: the estimate through what this model was seen to bill. With tools, what the next question
        // sends is planned with room for the run, and the run's instructions and tool definitions go with it.
        var (planned, inputs, known) = await PlanAsync(conversation, own.Messages, budget, model, cancellationToken, ancestors, forQuestion: false).ConfigureAwait(false);
        var run = await RunPlanAsync(conversation, inputs, model, null, string.Empty, cancellationToken).ConfigureAwait(false);
        var system = AnswerPrompt.WithRun(inputs.Instructions, run is null ? string.Empty : RunPrompt.For(run.Tools));
        var instructions = TokenEstimator.PerRequest + (system.Length == 0 ? 0 : TokenEstimator.Message(system))
            + (inputs.Note.Length == 0 ? 0 : TokenEstimator.Message(RequestNote.Of(inputs.Note)));
        var tools = run?.Tools.Select(Tools.ToolRegistry.Definition).Sum(ChatTurns.Estimate) ?? 0;
        var items = BranchContext.Assemble(ancestors, own, ModelPhrases.Current);
        var raw = items.Sum(i => TokenEstimator.Message(i.Text));
        var attachments = inputs.Resources.Sum(r => r.WholeTokens);
        var full = budget.Predict(instructions + tools + raw + attachments);
        if (planned.Plan is not { } whole)
        {
            return new ContextUsage(full, full, budget.AvailableTokens, true, true)
            {
                Parts = ContextUsage.Share(PartsOf(items, [], attachments), full),
            };
        }

        var (plan, _) = WithRoomForRun(whole, budget, inputs, known, run);
        var summaries = plan.Summaries.Sum(c => ContextPlanner.TokensOf(c, key => known.TryGetValue(key, out var size) ? size : null, ModelPhrases.Current));
        var sentRaw = plan.RawItems.Sum(i => TokenEstimator.Message(i.Text));
        var estimate = plan.EstimatedTokens - TokenEstimator.PerRequest + instructions + tools;
        var sent = budget.Predict(estimate);
        return new ContextUsage(sent, full, budget.AvailableTokens, plan.IsCompressed, false)
        {
            Parts = ContextUsage.Share(PartsOf([.. plan.RawItems], [(ContextUsageKind.ContextSummaries, summaries)], plan.EstimatedTokens - TokenEstimator.PerRequest - sentRaw - summaries), sent),
            Attachments = [.. ResourceContext.InputsOf(plan).Where(r => r.Form is not (ResourceForm.Whole or ResourceForm.Image))],
        };

        List<(ContextUsageKind Kind, int Estimate)> PartsOf(IReadOnlyList<ContextItem> sentItems, IReadOnlyList<(ContextUsageKind Kind, int Estimate)> others, int attached) =>
        [
            (ContextUsageKind.Conversation, sentItems.Where(i => i.Message.ConversationId == id).Sum(i => TokenEstimator.Message(i.Text))),
            (ContextUsageKind.Ancestors, sentItems.Where(i => i.Message.ConversationId != id).Sum(i => TokenEstimator.Message(i.Text))),
            .. others,
            (ContextUsageKind.Attachments, attached),
            (ContextUsageKind.Instructions, instructions),
            (ContextUsageKind.Tools, tools),
        ];
    }

    /// <summary>Creates a conversation from its first question and starts answering it.</summary>
    public Task<SendOutcome> StartAsync(WorkspaceId workspace, string question, CancellationToken cancellationToken) =>
        StartAsync(workspace, question, null, cancellationToken);

    public Task<SendOutcome> StartAsync(WorkspaceId workspace, string question, Recommendations.StartingRecommendation? from, CancellationToken cancellationToken) =>
        StartAsync(workspace, question, [], from, cancellationToken);

    public Task<SendOutcome> StartAsync(
        WorkspaceId workspace, string question, IReadOnlyList<ResourceId> attachments, Recommendations.StartingRecommendation? from, CancellationToken cancellationToken) =>
        StartAsync(workspace, question, attachments, from, null, cancellationToken);

    /// <summary>The same, with the composer's choices for this question (the web search switch, requirements §10.4.5).</summary>
    public Task<SendOutcome> StartAsync(
        WorkspaceId workspace, string question, IReadOnlyList<ResourceId> attachments, Recommendations.StartingRecommendation? from, SendOptions? options, CancellationToken cancellationToken) =>
        StartAsync(workspace, new Question(question) { Attachments = attachments, From = from, Options = options }, cancellationToken);

    /// <summary>Creates a conversation from its first question (its attachments, quotes and choices) and starts answering it.</summary>
    public Task<SendOutcome> StartAsync(WorkspaceId workspace, Question question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        return StartAsync(workspace, null, question, cancellationToken);
    }

    /// <summary>
    /// A conversation stored with its first question: a root, or (<paramref name="parent"/>) the user's own conversation that
    /// continues a received one (decision I4): a branch that left from its last message, with all of it as its context. Of an
    /// empty one it is a branch with no source and no context.
    /// </summary>
    private async Task<SendOutcome> StartAsync(WorkspaceId workspace, ConversationId? parent, Question question, CancellationToken cancellationToken)
    {
        var id = ConversationId.New();
        var ready = await CheckAsync(question, id, cancellationToken).ConfigureAwait(false);
        if (ready is not { Model: { } model })
        {
            return ready.Rejected!;
        }

        var (blocks, refused) = await AttachmentBlocksAsync(question.Attachments, model, cancellationToken, parent).ConfigureAwait(false);
        if (refused is { } attachmentRejection)
        {
            return SendOutcome.Reject(attachmentRejection, id);
        }

        (question, refused) = await WithPicturesAsync(question, workspace, id, model, cancellationToken).ConfigureAwait(false);
        if (refused is { } pictureRejection)
        {
            return SendOutcome.Reject(pictureRejection, id);
        }

        // What the received conversation holds now is what the question was asked about, whatever a file adds meanwhile.
        var chain = parent is { } left ? await ContinuedAsync(left, cancellationToken).ConfigureAwait(false) : [];

        var now = _clock.UtcNow;
        var conversation = new Conversation(id, workspace, null, TitleSource.None, now, now);
        var user = QuestionMessage(id, question, blocks, now);
        var answer = NewMessage(id, 1, MessageRole.Assistant, string.Empty, MessageState.Pending, null, now);
        var (prepared, rejection) = await PrepareAsync(conversation, [user], answer, model, question.Options, question.Text, cancellationToken, chain).ConfigureAwait(false);
        if (prepared is null)
        {
            return SendOutcome.Reject(rejection!.Value, id);
        }

        return await AcceptAsync(
            prepared,
            async () =>
            {
                await (parent is { } received
                    ? _store.CreateBranchAsync(received, chain, conversation, user, answer, prepared.Task, cancellationToken)
                    : _store.CreateAsync(conversation, user, answer, prepared.Task, question.From, cancellationToken)).ConfigureAwait(false);
                return answer;
            },
            SendRejection.AnswerInProgress,
            parent).ConfigureAwait(false);
    }

    /// <summary>The context of a conversation that continues a received one: what that one may use, and then all of it. Empty for an empty one.</summary>
    private async Task<IReadOnlyList<ContextSegment>> ContinuedAsync(ConversationId received, CancellationToken cancellationToken)
    {
        var messages = await _store.GetMessagesAsync(received, cancellationToken).ConfigureAwait(false);
        if (messages.Count == 0)
        {
            return [];
        }

        var above = await _branches.GetAncestorContextAsync(received, cancellationToken).ConfigureAwait(false);
        var source = await _branches.GetSourceAsync(received, cancellationToken).ConfigureAwait(false);
        return [.. above, new ContextSegment(received, source?.Quote, messages) { IsReceived = true }];
    }

    public Task<SendOutcome> AskAsync(ConversationId id, string question, CancellationToken cancellationToken) =>
        AskAsync(id, question, [], cancellationToken);

    public Task<SendOutcome> AskAsync(ConversationId id, string question, IReadOnlyList<ResourceId> attachments, CancellationToken cancellationToken) =>
        AskAsync(id, question, attachments, null, cancellationToken);

    /// <summary>The same, with the composer's choices for this question (the web search switch, requirements §10.4.5).</summary>
    public Task<SendOutcome> AskAsync(ConversationId id, string question, IReadOnlyList<ResourceId> attachments, SendOptions? options, CancellationToken cancellationToken) =>
        AskAsync(id, new Question(question) { Attachments = attachments, Options = options }, cancellationToken);

    /// <summary>Asks a question (its attachments, quotes and choices) in a conversation.</summary>
    public async Task<SendOutcome> AskAsync(ConversationId id, Question question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);

        // The conversation row is read once for the whole question (health check C2-2). A received conversation takes no
        // message: the question continues it in a conversation of the user's own (decision I4).
        var conversation = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (conversation is { IsImported: true } received)
        {
            return await StartAsync(received.WorkspaceId, id, question with { From = null }, cancellationToken).ConfigureAwait(false);
        }

        var ready = await CheckAsync(question, id, cancellationToken).ConfigureAwait(false);
        if (ready is not { Model: { } model })
        {
            return ready.Rejected!;
        }

        if (conversation is null)
        {
            return SendOutcome.Reject(SendRejection.ConversationMissing, id);
        }

        var history = await _store.GetMessagesAsync(id, cancellationToken).ConfigureAwait(false);
        if (ConversationRules.HasUnfinishedAnswer(history))
        {
            return SendOutcome.Reject(SendRejection.AnswerInProgress, id);
        }

        var (blocks, refused) = await AttachmentBlocksAsync(question.Attachments, model, cancellationToken).ConfigureAwait(false);
        if (refused is { } attachmentRejection)
        {
            return SendOutcome.Reject(attachmentRejection, id);
        }

        (question, refused) = await WithPicturesAsync(question, conversation.WorkspaceId, id, model, cancellationToken).ConfigureAwait(false);
        if (refused is { } pictureRejection)
        {
            return SendOutcome.Reject(pictureRejection, id);
        }

        var now = _clock.UtcNow;
        var user = QuestionMessage(id, question, blocks, now);
        var answer = NewMessage(id, 0, MessageRole.Assistant, string.Empty, MessageState.Pending, null, now);
        var (prepared, rejection) = await PrepareAsync(conversation, [.. history, user], answer, model, question.Options, question.Text, cancellationToken).ConfigureAwait(false);
        if (prepared is null)
        {
            return SendOutcome.Reject(rejection!.Value, id);
        }

        return await AcceptAsync(
            prepared,
            async () => (await _store.AppendQuestionAsync(user, answer, prepared.Task, cancellationToken).ConfigureAwait(false)).Answer,
            SendRejection.AnswerInProgress).ConfigureAwait(false);
    }

    /// <summary>Retry (failed/stopped/interrupted) or regenerate (complete) — only the last answer (U1, U4).</summary>
    public Task<SendOutcome> RetryAsync(ConversationId id, MessageId answerToReplace, CancellationToken cancellationToken) =>
        RetryAsync(id, answerToReplace, null, cancellationToken);

    /// <summary>The same, with the composer's choices at the moment of the retry (decision W3).</summary>
    public async Task<SendOutcome> RetryAsync(ConversationId id, MessageId answerToReplace, SendOptions? options, CancellationToken cancellationToken)
    {
        var ready = await CheckReadyAsync(id, cancellationToken).ConfigureAwait(false);
        if (ready is not { Model: { } model })
        {
            return ready.Rejected!;
        }

        // A received answer is never retried (decision I4).
        var history = await _store.GetMessagesAsync(id, cancellationToken).ConfigureAwait(false);
        if (!ConversationRules.CanRetry(history, answerToReplace) || await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { IsImported: false } conversation)
        {
            return SendOutcome.Reject(SendRejection.NotRetryable, id);
        }

        // The answer is regenerated for the last question, from the history before that question.
        var question = history.Last(m => m.Role == MessageRole.User);
        var answer = NewMessage(id, 0, MessageRole.Assistant, string.Empty, MessageState.Pending, answerToReplace, _clock.UtcNow);
        var (prepared, rejection) = await PrepareAsync(
            conversation, [.. history.Where(m => m.Seq <= question.Seq)], answer, model, options, ContentBlocks.TypedTextOf(question.Blocks), cancellationToken).ConfigureAwait(false);
        if (prepared is null)
        {
            return SendOutcome.Reject(rejection!.Value, id);
        }

        return await AcceptAsync(prepared, () => _store.AddRetryAsync(answer, prepared.Task, cancellationToken), SendRejection.NotRetryable).ConfigureAwait(false);
    }

    /// <summary>
    /// Takes the last question back to edit and send again (requirements v0.50 §6.2, D-061): it is marked, never edited, and
    /// with its attempts it leaves what later questions send. Its attachments return to <paramref name="draft"/>, the
    /// conversation's input box, in the same write; its text and quotes are the caller's to put back, from the question
    /// returned. Null when it may not be taken back (any more): not the last question, an answer that completed or is still
    /// running, or a conversation hidden by an archive or deleted. A received conversation never offers it.
    /// </summary>
    public async Task<Message?> TakeBackAsync(ConversationId id, MessageId question, DraftSlot? draft, CancellationToken cancellationToken)
    {
        _health.ThrowIfBlocked();
        Message marked;
        try
        {
            marked = await _store.TakeBackAsync(id, question, _clock.UtcNow, draft, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AnswerInProgressException or ConversationArchivedException or ConversationMissingException)
        {
            return null;
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            throw;
        }

        Notify.All(ConversationChanged, this, id, _logger);
        return marked;
    }

    /// <summary>
    /// What an accepted question sends, decided before anything is stored: the answer's task with the frozen model, the context
    /// plan and budget (with room for a run), the inputs and the run plan.
    /// </summary>
    private sealed record PreparedAnswer(
        Message Answer, GenerationTaskRecord Task, ModelSnapshot Model, ContextPlan Plan, ContextBudget Budget, ContextBudget Whole, ContextInputs Inputs, RunPlan? Run);

    /// <summary>
    /// Plans the answer to the last question of <paramref name="own"/> (start, ask and retry alike, health check C2-2): the
    /// context in the model's budget, whether it is a run and the room left for it, and the task with the model for
    /// background work, frozen now (architecture §7.5). <paramref name="conversation"/> is the row read once by the caller,
    /// or the new one not stored yet; <paramref name="chain"/> is the ancestor chain when the caller has it already.
    /// </summary>
    private async Task<(PreparedAnswer? Prepared, SendRejection? Rejection)> PrepareAsync(
        Conversation conversation, IReadOnlyList<Message> own, Message answer, ModelSnapshot model, SendOptions? options, string question, CancellationToken cancellationToken,
        IReadOnlyList<ContextSegment>? chain = null)
    {
        var id = conversation.Id;
        var budget = await _budgets.BudgetForAsync(model, cancellationToken).ConfigureAwait(false);
        var (planned, inputs, known) = await PlanAsync(conversation, own, budget, model, cancellationToken, chain).ConfigureAwait(false);
        if (planned.Plan is not { } plan)
        {
            return (null, Rejection(planned.Rejection!.Value));
        }

        var run = await RunPlanAsync(conversation, inputs, model, options, question, cancellationToken).ConfigureAwait(false);
        var whole = budget;
        (plan, budget) = WithRoomForRun(plan, budget, inputs, known, run);
        var task = NewTask(GenerationTaskKind.Answer, id, answer.Id, model, [.. plan.RawItems.Select(c => c.Message.Id)], answer.CreatedAt, run) with
        {
            Background = await _models.GetSnapshotAsync(Models.ModelRole.Background, cancellationToken).ConfigureAwait(false),
        };
        return (new PreparedAnswer(answer, task, model, plan, budget, whole, inputs, run), null);
    }

    /// <summary>
    /// Stores a prepared question with <paramref name="store"/>, which returns the answer as stored, then queues the answer and
    /// says the conversation changed (and <paramref name="alsoChanged"/>, the received conversation a new one continues). The
    /// one place the store's refusals become rejections: an answer already running is <paramref name="inProgress"/>.
    /// </summary>
    private async Task<SendOutcome> AcceptAsync(PreparedAnswer prepared, Func<Task<Message>> store, SendRejection inProgress, ConversationId? alsoChanged = null)
    {
        var id = prepared.Answer.ConversationId;
        Message stored;
        try
        {
            stored = await store().ConfigureAwait(false);
        }
        catch (AnswerInProgressException)
        {
            return SendOutcome.Reject(inProgress, id);
        }
        catch (StorageWriteException ex)
        {
            return StorageRefused(ex, id);
        }
        catch (ConversationArchivedException)
        {
            return SendOutcome.Reject(SendRejection.ConversationArchived, id);
        }
        catch (ConversationMissingException)
        {
            return SendOutcome.Reject(SendRejection.ConversationMissing, id);
        }

        var request = new ChatRequest(prepared.Model, ContextCompressor.Unsummarized(prepared.Plan).Turns);
        await _generation.EnqueueOrCancelAsync(new AnswerWork(
            prepared.Task, request, new LiveAnswer(stored.Id, stored.ConversationId, _logger), prepared.Plan, prepared.Budget, prepared.Inputs, prepared.Run)
        { RunBudget = prepared.Whole });
        if (alsoChanged is { } continued)
        {
            Notify.All(ConversationChanged, this, continued, _logger);
        }

        Notify.All(ConversationChanged, this, id, _logger);
        return new SendOutcome(null, id, stored.Id);
    }

    /// <summary>
    /// Creates a branch conversation from a passage of a finished answer (§6.2). The child, its source and its
    /// frozen ancestor ranges are stored together; nothing is asked yet.
    /// </summary>
    public Task<BranchOutcome> CreateBranchAsync(ConversationId parent, BranchSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var child = ConversationId.New();
        return BranchRules.CheckSelection(selection) is { } invalid
            ? Task.FromResult(new BranchOutcome(invalid, child))
            : StoreBranchAsync(parent, child, () => _branches.CreateAsync(parent, child, selection, _clock.UtcNow, cancellationToken));
    }

    /// <summary>
    /// Creates a branch that continues the conversation from its end, with no sentence to start from: it may use all of the
    /// conversation as it is now, and nothing added to it later. Nothing is asked yet.
    /// </summary>
    public Task<BranchOutcome> ContinueInBranchAsync(ConversationId parent, CancellationToken cancellationToken)
    {
        var child = ConversationId.New();
        return StoreBranchAsync(parent, child, () => _branches.ContinueAsync(parent, child, _clock.UtcNow, cancellationToken));
    }

    private async Task<BranchOutcome> StoreBranchAsync(ConversationId parent, ConversationId child, Func<Task> store)
    {
        if (_health.IsBlocked)
        {
            return new BranchOutcome(BranchRejection.StorageUnavailable, child);
        }

        try
        {
            await store().ConfigureAwait(false);
        }
        catch (BranchRejectedException ex)
        {
            return new BranchOutcome(ex.Reason, child);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            return new BranchOutcome(BranchRejection.StorageUnavailable, child);
        }

        Notify.All(ConversationChanged, this, parent, _logger);
        Notify.All(ConversationChanged, this, child, _logger);
        return new BranchOutcome(null, child);
    }

    public Task<BranchSource?> GetSourceAsync(ConversationId child, CancellationToken cancellationToken) =>
        _branches.GetSourceAsync(child, cancellationToken);

    public Task<IReadOnlyList<BranchSource>> ListBranchesAsync(ConversationId parent, CancellationToken cancellationToken) =>
        _branches.ListChildrenAsync(parent, cancellationToken);

    public Task<IReadOnlyList<LineageEntry>> GetLineageAsync(ConversationId conversation, CancellationToken cancellationToken) =>
        _branches.GetLineageAsync(conversation, cancellationToken);

    public Task StopAsync(MessageId answer) => _generation.StopAsync(answer);

    /// <summary>
    /// Archives a conversation and so hides its subtree (requirements §9.5). Titles and naming in the subtree never
    /// block it (MW-C14): the queued ones are cancelled in the archive's own commit and the running ones stopped right
    /// after it. Answers and summaries are not stopped for it: while one runs, archiving is refused and nothing in
    /// the background is touched.
    /// </summary>
    public async Task<ArchiveOutcome> ArchiveAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var archive = _archive;
        _health.ThrowIfBlocked();
        ArchiveResult result;
        try
        {
            result = await archive.ArchiveAsync(id, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }
        catch (ConversationMissingException)
        {
            return new ArchiveOutcome([], Missing: true);
        }
        catch (StorageWriteException ex)
        {
            _health.Report(ex);
            throw;
        }

        if (result.Archived)
        {
            // A running title that finishes before it stops writes nothing to a hidden conversation (the store refuses).
            // Its "requested" marks go too: a title cancelled by the commit never reports itself, and the next answer
            // after a restore asks again.
            await _generation.CancelBackgroundAsync(result.Subtree.ToHashSet()).ConfigureAwait(false);
            _titler.Forget(result.Subtree);

            NotifyVisibility(result.Subtree);
        }

        return new ArchiveOutcome(result.Busy);
    }

    /// <summary>What restoring would clear and bring back; the page asks first when archived ancestors are cleared too (D-021).</summary>
    public Task<RestorePlan> PlanRestoreAsync(ConversationId id, CancellationToken cancellationToken) =>
        _archive.PlanRestoreAsync(id, cancellationToken);

    /// <summary>Restores the conversation and the archived ancestors on its path; archives off the path stay (D-021).</summary>
    public async Task<IReadOnlyList<ConversationId>> RestoreAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var shown = await CommitAsync(() => _archive.RestoreAsync(id, cancellationToken)).ConfigureAwait(false);
        NotifyVisibility(shown);
        return shown;
    }

    /// <summary>
    /// A delete committed by <see cref="ConversationDeletionService"/>: every member of the scope is forgotten here (its
    /// title request mark), each gets <see cref="Deleted"/>, the parents the roots were branched from get
    /// <see cref="ConversationChanged"/> (their branch lists changed), and <see cref="VisibilityChanged"/> covers all.
    /// </summary>
    internal void NotifyDeleted(ConversationDeleteScope scope)
    {
        foreach (var id in scope.Conversations)
        {
            _titler.Forget([id]);
            Notify.All(Deleted, this, id, _logger);
        }

        foreach (var parent in scope.ParentOf.Values.Distinct())
        {
            Notify.All(ConversationChanged, this, parent, _logger);
        }

        NotifyVisibility(scope.Conversations);
    }

    /// <summary>
    /// A workspace delete committed by <see cref="Workspaces.WorkspaceDeletionService"/>: its conversations are forgotten as
    /// a conversation delete's are (gap-lifecycle-5), each gets <see cref="Deleted"/>, and <see cref="VisibilityChanged"/>
    /// covers all. No parent outside the workspace needs telling: a branch never crosses workspaces.
    /// </summary>
    internal void NotifyWorkspaceDeleted(IReadOnlyList<ConversationId> conversations)
    {
        foreach (var id in conversations)
        {
            _titler.Forget([id]);
            Notify.All(Deleted, this, id, _logger);
        }

        NotifyVisibility(conversations);
    }

    /// <summary>
    /// Conversations arrived by import. The first stands for all that are new (a list is read whole, and no page shows any of
    /// them yet); each that was here and gained a branch, messages or a source is named. <see cref="VisibilityChanged"/> covers
    /// all: an identity that was deleted before may be back, in another workspace than it was in.
    /// </summary>
    internal void NotifyImported(Import.ImportResult result)
    {
        foreach (var id in result.Created.Take(1).Concat(result.Parents).Concat(result.Gained).Distinct())
        {
            Notify.All(ConversationChanged, this, id, _logger);
        }

        Notify.All(VisibilityChanged, this, [.. result.Created, .. result.Gained], _logger);
    }

    /// <summary>Those of <paramref name="conversations"/> the user archived (markers on branch entries).</summary>
    public async Task<IReadOnlySet<ConversationId>> ArchivedAmongAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        return conversations.Count == 0
            ? new HashSet<ConversationId>()
            : await _archive.ArchivedAmongAsync(conversations, cancellationToken).ConfigureAwait(false);
    }

    private void NotifyVisibility(IReadOnlyList<ConversationId> conversations)
    {
        foreach (var id in conversations)
        {
            Notify.All(ConversationChanged, this, id, _logger);
        }

        if (conversations.Count > 0)
        {
            Notify.All(VisibilityChanged, this, conversations, _logger);
        }
    }

    /// <summary>Manual title; protected from automatic titling from now on. Blank input is ignored.</summary>
    public async Task RenameAsync(ConversationId id, string title, CancellationToken cancellationToken)
    {
        var clean = ConversationRules.Shorten(title ?? string.Empty, ConversationRules.TitleLimit);
        if (clean.Length == 0)
        {
            return;
        }

        await CommitAsync(async () =>
        {
            await _store.SetManualTitleAsync(id, clean, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);
        Notify.All(ConversationChanged, this, id, _logger);
        Notify.All(TitleSet, this, id, _logger);
    }

    /// <summary>
    /// A commit that depends on storage (§9.3, D1): refused while storage is blocked, and its own storage failure blocks
    /// it. Either way a <see cref="StorageWriteException"/> reaches the caller and nothing was stored.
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

    /// <summary>The question was not stored (nothing of it was): it stays in the input, and storage-dependent work pauses.</summary>
    private SendOutcome StorageRefused(StorageWriteException exception, ConversationId id)
    {
        _health.Report(exception);
        return SendOutcome.Reject(SendRejection.StorageUnavailable, id);
    }

    /// <summary>A send that may go on with the active model it read (<see cref="Model"/>), or why not (<see cref="Rejected"/>).</summary>
    private readonly record struct Ready(SendOutcome? Rejected, ModelSnapshot? Model)
    {
        public static implicit operator Ready(SendOutcome rejected) => new(rejected, null);
    }

    private async Task<Ready> CheckAsync(Question question, ConversationId id, CancellationToken cancellationToken)
    {
        var trimmed = (question.Text ?? string.Empty).Trim();
        var attachments = question.Attachments ?? [];
        var quotes = question.Quotes ?? [];

        // A question may be its attachments or quotes alone (requirements §10.4.3, §10.11.1).
        if (trimmed.Length == 0 && attachments.Count == 0 && !quotes.Any(q => q.HasContent))
        {
            return SendOutcome.Reject(SendRejection.EmptyQuestion, id);
        }

        if (attachments.Count > Resources.ResourceLimits.MaxAttachmentsPerMessage)
        {
            return SendOutcome.Reject(SendRejection.TooManyAttachments, id);
        }

        if (quotes.Count > MaxQuotes || quotes.Any(q => q.Text.Length > QuoteBlock.MaxText || q.Note?.Length > QuoteBlock.MaxNote))
        {
            return SendOutcome.Reject(SendRejection.TooManyQuotes, id);
        }

        if (trimmed.Length > MaxQuestionLength)
        {
            return SendOutcome.Reject(SendRejection.QuestionTooLong, id);
        }

        return await CheckReadyAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a send may go on now; the active model it read is the one the answer uses, so it is never read again in between
    /// (health check C2-2).
    /// </summary>
    private async Task<Ready> CheckReadyAsync(ConversationId id, CancellationToken cancellationToken)
    {
        if (_health.IsBlocked)
        {
            return SendOutcome.Reject(SendRejection.StorageUnavailable, id);
        }

        if (await _models.GetActiveSnapshotAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return SendOutcome.Reject(SendRejection.NotConfigured, id);
        }

        if (_generation.HasUnfinishedAnswer(id))
        {
            return SendOutcome.Reject(SendRejection.AnswerInProgress, id);
        }

        // The last answer may have ended on screen with its terminal write still landing: wait for it (normally
        // milliseconds), so the history is read whole and the store does not see an answer still streaming. Bounded:
        // past the bound the store decides, as before.
        try
        {
            await _generation.AnswerWritesSettledAsync(id).WaitAsync(EndingAnswerWait, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }

        return new Ready(null, model);
    }

    /// <summary>How long a send waits for the previous answer's terminal write (<see cref="CheckReadyAsync"/>).</summary>
    internal static readonly TimeSpan EndingAnswerWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// What is sent for <paramref name="own"/>: the frozen ancestor chain, then the conversation itself, fitted to
    /// the model's budget (S3). Stored summaries count with their real size; missing ones are written later, in the
    /// answer task's own slot. <paramref name="conversation"/> is the row the caller read, or one not stored yet;
    /// <paramref name="chain"/> is the ancestor chain when the caller has it already: that of a conversation that is not
    /// stored yet, or one just read. <paramref name="forQuestion"/>: the last user message is the question to answer, so the workspace's
    /// summaries are searched for it (requirements §10.9); false when only the size of what is sent is wanted.
    /// </summary>
    private async Task<(PlanOutcome Outcome, ContextInputs Inputs, IReadOnlyDictionary<SummaryKey, int> Known)> PlanAsync(
        Conversation conversation, IReadOnlyList<Message> own, ContextBudget budget, ModelSnapshot model, CancellationToken cancellationToken, IReadOnlyList<ContextSegment>? chain = null,
        bool forQuestion = true)
    {
        var id = conversation.Id;
        var ancestors = chain ?? await _branches.GetAncestorContextAsync(id, cancellationToken).ConfigureAwait(false);
        var source = ancestors.Count == 0 ? null : await _branches.GetSourceAsync(id, cancellationToken).ConfigureAwait(false);
        var stored = await _summaries.ListAsync([.. ancestors.Select(a => a.Conversation), id], cancellationToken).ConfigureAwait(false);
        var phrases = ModelPhrases.Current;
        var known = stored.ToDictionary(s => s.Key, s => ContextPlanner.SummaryTokens(s.Key, s.Text, phrases));
        var segment = new ContextSegment(id, source?.Quote, own);

        // The attachments of every message in the chain, planned as their own layer (architecture §15.4); their chunks are
        // ranked by the question the user typed.
        var question = own.LastOrDefault(m => m.Role == MessageRole.User) is { } last ? ContentBlocks.TypedTextOf(last.Blocks) : string.Empty;
        var candidates = await _resources.CandidatesAsync(BranchContext.Assemble(ancestors, segment, phrases), question, model, cancellationToken).ConfigureAwait(false);
        // The answer instructions open every answer request and count in its budget (architecture §15.5), with the personal
        // note; a branch from a selected passage gets its own part, and the titles of matching summaries and the key points
        // of matching recaps go with the question (requirements §10.9, §10.10.7).
        var branch = !string.IsNullOrWhiteSpace(segment.Quote);
        var matches = forQuestion ? await MatchingAsync(conversation, ancestors, segment, question, cancellationToken).ConfigureAwait(false) : [];
        var inputs = new ContextInputs(ancestors, segment, candidates)
        {
            Instructions = AnswerPrompt.Opening(await PersonalNoteAsync(cancellationToken).ConfigureAwait(false)),
            Note = AnswerPrompt.RequestPart(branch, matches),
        };
        var outcome = Plan(inputs);

        // Short of room, the matches are left out before anything is compressed or cut (requirements §10.9, §9.6).
        if (matches.Count > 0 && (outcome.Plan is not { } full || full.IsCompressed || full.IsResourceReduced))
        {
            var without = inputs with { Note = AnswerPrompt.BranchPart(branch) };
            if (Plan(without) is { Plan: not null } fits)
            {
                (inputs, outcome) = (without, fits);
            }
        }

        return (outcome, inputs, known);

        PlanOutcome Plan(ContextInputs planned) => planned.Plan(budget, key => known.TryGetValue(key, out var tokens) ? tokens : null);
    }

    /// <summary>The personal note (requirements §10.9); one that cannot be read is left out, and the answer goes on.</summary>
    private async Task<string> PersonalNoteAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _personalNote.GetAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPersonalNoteUnread(_logger, ex);
            return string.Empty;
        }
    }

    /// <summary>
    /// The workspace's summaries and recaps that match the question (requirements §10.9, §10.10.7), searched by the
    /// follow-up rule (L9, <see cref="Tools.WebRun.SummaryQuery"/>). Those of this conversation and its ancestors are left
    /// out: their text is in the request already. A search that fails leaves the matches out, with no error shown.
    /// </summary>
    private async Task<IReadOnlyList<Summaries.KnownMatch>> MatchingAsync(
        Conversation conversation, IReadOnlyList<ContextSegment> ancestors, ContextSegment own, string question, CancellationToken cancellationToken)
    {
        try
        {
            var query = Tools.WebRun.SummaryQuery(question, conversation.Title, own.Quote, PreviousQuestion(own));
            return await _matching.MatchesAsync(conversation.WorkspaceId, query, [.. ancestors.Select(a => a.Conversation), conversation.Id], cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSummarySearchFailed(_logger, ex, conversation.Id);
            return [];
        }
    }

    /// <summary>
    /// The question before the one asked, as the follow-up rule reads it (L9): of the questions that stand, so one taken back
    /// never goes into a search (requirements §6.2). Null when the one asked is the first.
    /// </summary>
    private static string? PreviousQuestion(ContextSegment own)
    {
        var questions = ConversationRules.Standing(own.Messages).Where(m => m.Role == MessageRole.User).ToList();
        return questions.Count > 1 ? ContentBlocks.TypedTextOf(questions[^2].Blocks) : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The personal note could not be read; the request goes without it")]
    private static partial void LogPersonalNoteUnread(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The search for matching summaries and recaps failed for conversation {ConversationId}; the answer goes without them")]
    private static partial void LogSummarySearchFailed(ILogger logger, Exception exception, ConversationId conversationId);

    /// <summary>Share of the input space a run's context plan leaves for tool results and later rounds (L8).</summary>
    internal const int RunRoomPercent = 25;

    /// <summary>
    /// The plan and budget of an answer (docs/design/agent-loop.md L8, architecture §15.4): a run's context is planned with
    /// <see cref="RunRoomPercent"/> of the space left for the run, unless the required items alone do not fit that, when the
    /// whole space is used as before; an answer without tools keeps <paramref name="plan"/>.
    /// </summary>
    private static (ContextPlan Plan, ContextBudget Budget) WithRoomForRun(ContextPlan plan, ContextBudget budget, ContextInputs inputs, IReadOnlyDictionary<SummaryKey, int> known, RunPlan? run)
    {
        if (run is null)
        {
            return (plan, budget);
        }

        var room = budget.LeavingRoom(RunRoomPercent);
        return inputs.Plan(room, key => known.TryGetValue(key, out var tokens) ? tokens : null).Plan is { } reserved
            ? (reserved, room)
            : (plan, budget);
    }

    /// <summary>
    /// The blocks of the attachments, in order, or why they cannot be sent: one is gone, or is an image the model cannot see.
    /// Each must be in the conversation's workspace; the store checks that when it is sent.
    /// </summary>
    private async Task<(IReadOnlyList<ContentBlock> Blocks, SendRejection? Rejection)> AttachmentBlocksAsync(
        IReadOnlyList<ResourceId> attachments, ModelSnapshot model, CancellationToken cancellationToken, ConversationId? received = null)
    {
        var blocks = new List<ContentBlock>();
        foreach (var resource in attachments.Distinct())
        {
            if (await _resourceStore.GetAsync(resource, cancellationToken).ConfigureAwait(false) is not { } stored)
            {
                return ([], SendRejection.AttachmentMissing);
            }

            // Asked in a received conversation, whose draft it is on: one that already went with a question is another conversation's now.
            if (received is not null && stored.Resource.ConversationId is { } owner && owner != received)
            {
                return ([], SendRejection.AttachmentMissing);
            }

            if (stored.Resource.IsImage && !model.Capabilities.Has(ModelCapability.ImageInput))
            {
                return ([], SendRejection.ImagesNotSupported);
            }

            blocks.Add(Resources.ResourceService.BlockFor(stored));
        }

        return (blocks, null);
    }

    /// <summary>
    /// The question with each picture quoted from the screen (requirements §10.11.1) made one it can keep: the same picture when it
    /// waits in <paramref name="workspace"/> or is already this conversation's, otherwise a copy in that workspace. A picture
    /// that is gone cannot be sent; nor can one with no recognized text to a model that cannot see images (one with text goes
    /// as that text, with a note that the picture could not be shown).
    /// </summary>
    private async Task<(Question Question, SendRejection? Rejection)> WithPicturesAsync(
        Question question, WorkspaceId workspace, ConversationId conversation, ModelSnapshot model, CancellationToken cancellationToken)
    {
        var quotes = question.Quotes ?? [];
        if (!quotes.Any(q => q.Picture is not null))
        {
            return (question, null);
        }

        var seesImages = model.Capabilities.Has(ModelCapability.ImageInput);
        var kept = new List<QuoteBlock>(quotes.Count);
        foreach (var quote in quotes)
        {
            if (quote.Picture is not { } picture)
            {
                kept.Add(quote);
                continue;
            }

            if (!seesImages && string.IsNullOrWhiteSpace(quote.Text))
            {
                return (question, SendRejection.ImagesNotSupported);
            }

            var sent = await _quotePictures.ForSendingAsync(picture, workspace, conversation, cancellationToken).ConfigureAwait(false);
            if (sent is null)
            {
                return (question, SendRejection.AttachmentMissing);
            }

            kept.Add(quote with { Picture = sent });
        }

        return (question with { Quotes = kept }, null);
    }

    /// <summary>
    /// A question: its quotes first, numbered [1]…[k] in the composer's order (requirements §10.11.1), then its attachments (both
    /// shown above its text), then the text the user typed, if any.
    /// </summary>
    private static Message QuestionMessage(ConversationId conversation, Question question, IReadOnlyList<ContentBlock> attachments, DateTimeOffset at)
    {
        var text = (question.Text ?? string.Empty).Trim();
        var quotes = (question.Quotes ?? []).Where(q => q.HasContent)
            .Select((q, i) => q with { Number = i + 1, Text = q.Text.Trim(), Note = string.IsNullOrWhiteSpace(q.Note) ? null : q.Note.Trim() });
        IReadOnlyList<ContentBlock> blocks = [.. quotes, .. attachments, .. text.Length == 0 ? Array.Empty<ContentBlock>() : [new TextBlock(text)]];
        return new(MessageId.New(), conversation, 0, MessageRole.User, blocks, MessageState.Complete, 0, null, null, null, at, at);
    }

    private static SendRejection Rejection(ContextRejection rejection) => rejection switch
    {
        ContextRejection.QuestionTooLarge => SendRejection.QuestionTooLargeForModel,
        _ => SendRejection.HistoryTooLongForModel,
    };

    /// <summary>
    /// Whether this answer is a run (requirements §10.4.4): the model declares tool calls, 使用工具 is on, and some tool has
    /// something to find (decision R5). The tools may reach the resources the frozen chain refers to: attachments with text
    /// and earlier tool results, of the messages that stand (§6.2). Null: a single request, exactly as before.
    /// </summary>
    private async Task<RunPlan?> RunPlanAsync(
        Conversation conversation, ContextInputs inputs, ModelSnapshot model, SendOptions? options, string question, CancellationToken cancellationToken)
    {
        if (!model.Capabilities.Has(ModelCapability.ToolCalls)
            || !await _toolSettings.GetEnabledAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var resources = BranchContext.Standing(inputs.Ancestors, inputs.Own)
            .SelectMany(segment => segment.Messages)
            .SelectMany(m => m.Blocks)
            .Select(b => b switch
            {
                AttachmentBlock { Text: not null } a => a.Resource,
                ToolResultBlock { Resource: { } r } => r,
                _ => (ResourceId?)null,
            })
            .OfType<ResourceId>();
        var mode = options?.WebSearch ?? await _webSearch.GetDefaultModeAsync(cancellationToken).ConfigureAwait(false);
        // The question's quotes are [1]…[k]; the run's sources are numbered after them (D-054).
        var first = (inputs.Own.Messages.LastOrDefault(m => m.Role == MessageRole.User) is { } asked ? ContentBlocks.QuotesOf(asked.Blocks).Count : 0) + 1;
        var scope = new Tools.ToolScope(conversation.WorkspaceId, conversation.Id, resources)
        {
            FirstSource = first,
            Web = await WebRunAsync(conversation, inputs, options, question, first, cancellationToken).ConfigureAwait(false),
            NetworkAllowed = mode != WebSearchMode.Off, // Decision M8: third-party network reads follow the switch.
        };
        var offered = await _tools.OfferAsync(scope, cancellationToken).ConfigureAwait(false);
        if (offered.Count == 0)
        {
            return null;
        }

        return new RunPlan(offered, await _toolSettings.GetLimitsAsync(cancellationToken).ConfigureAwait(false), scope)
        {
            Reader = offered.Any(t => t.Name == Tools.SearchAttachmentsTool.ToolName) ? null : _tools.Find(Tools.SearchAttachmentsTool.ToolName),
        };
    }

    /// <summary>
    /// The run's web state when web search applies to this question (requirements §10.4.5): the switch is not 关 (the page's
    /// choice, or the default when a caller gives none) and a search key is set. The addresses in the user's questions and
    /// attachments along the frozen chain may be read without asking (Q10, decision W9), and so may those in the citation
    /// lists of earlier answers, which the model sees as text and which came from search results and pages (v0.59); never
    /// in what arrived by import, which someone else wrote (decision I3), nor in a question taken back (§6.2). Null: no web tools.
    /// </summary>
    private async Task<Tools.WebRun?> WebRunAsync(Conversation conversation, ContextInputs inputs, SendOptions? options, string question, int firstSource, CancellationToken cancellationToken)
    {
        var mode = options?.WebSearch ?? await _webSearch.GetDefaultModeAsync(cancellationToken).ConfigureAwait(false);
        if (mode == WebSearchMode.Off || !await _webSearch.HasKeyAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var own = BranchContext.Standing(inputs.Ancestors, inputs.Own)
            .Where(segment => !segment.Segment.IsReceived)
            .SelectMany(segment => segment.Messages)
            .ToList();
        var texts = own
            .Where(m => m.Role == MessageRole.User)
            .SelectMany(m => m.Blocks.Select(b => b switch
            {
                TextBlock t => t.Markdown,
                AttachmentBlock a => a.Text,
                _ => null,
            }))
            .Concat(own
                .Where(m => m.Role == MessageRole.Assistant)
                .SelectMany(m => m.Blocks.OfType<CitationBlock>())
                .Select(c => c.Url?.AbsoluteUri))
            .Append(question);
        // L9: a short question, or one that points back, searches with what it is about; the 开 search uses it, and so does
        // the matching of a long page's paragraphs in any setting (Q8).
        var title = conversation.Title;
        var preSearch = Tools.WebRun.PreSearchQuery(question ?? string.Empty, title, inputs.Own.Quote, PreviousQuestion(inputs.Own));
        return new Tools.WebRun(mode, question ?? string.Empty, texts) { PreSearch = preSearch, FirstSource = firstSource };
    }

    /// <summary>The user allowed or refused a call waiting for approval in a running answer (Q10). False when it no longer waits.</summary>
    public bool DecideApproval(MessageId answer, string callId, bool allow) =>
        _generation.Observe(answer)?.Decide(callId, allow) ?? false;

    private readonly ILogger<ConversationService> _logger;

    /// <summary>
    /// Raised on the generation worker. A throwing ConversationChanged subscriber is logged by <see cref="Notify"/> (low findings
    /// concurrency-6, errors-7): it used to escape an async void handler on a worker thread, ending the process, and the
    /// title was never asked for. The titler handles its own failures.
    /// </summary>
    private void OnAnswerFinished(object? sender, AnswerOutcome e)
    {
        Notify.All(ConversationChanged, this, e.ConversationId, _logger);
        if (e.State == MessageState.Complete)
        {
            _ = _titler.OnAnswerCompletedAsync(e);
        }
    }

    private static Message NewMessage(ConversationId conversation, int seq, MessageRole role, string body, MessageState state, MessageId? supersedes, DateTimeOffset at) =>
        new(MessageId.New(), conversation, seq, role, ContentBlocks.FromText(body), state, 0, supersedes, null, null, at, state == MessageState.Complete ? at : null);

    private static GenerationTaskRecord NewTask(GenerationTaskKind kind, ConversationId conversation, MessageId? target, ModelSnapshot model, IReadOnlyList<MessageId> input, DateTimeOffset at, RunPlan? run = null) =>
        new(GenerationTaskId.New(), kind, conversation, target, model, input, at, Tools: run?.Tools.Select(Tools.ToolRegistry.Frozen).ToList(), Limits: run?.Limits);
}
