using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Mindweave.Application.Conversations;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// An entry under an answer leading to a branch made from it; re-entering is navigation, not a new branch. An archived
/// branch keeps its entry, marked (D-021).
/// </summary>
/// <param name="Text">The sentence it left from; the title of a continuation, which left from none.</param>
/// <param name="Recap">The branch's recap once it has one (R3): its key points, then its questions left open.</param>
/// <param name="Source">The original anchor, if present, for placing a margin note beside the selected text.</param>
public sealed record BranchEntry(ConversationId Child, string Text, bool Archived = false, bool IsContinuation = false, BranchRecap? Recap = null, BranchSource? Source = null)
{
    /// <summary>A sentence in quotation marks, a title without.</summary>
    public string Named => IsContinuation ? Text : UiText.Quoted(Text);

    public bool HasRecap => Recap is not null;

    public string Label => Named + (Archived ? " · " + UiText.ArchivedMarker : string.Empty) + (Recap is { } recap ? " · " + recap.Spoken : string.Empty);
}

/// <summary>
/// A branch's recap as its entry in the parent shows it (requirements §10.10, return-and-review.md R3): the key points one
/// per line, then the questions left open in one line, said to be perhaps answered since when the recap is older than the
/// branch (v0.66 §10.10.3). Plain text, so an entry compares by value and a reload that
/// finds the same recap keeps the row.
/// </summary>
public sealed record BranchRecap(string KeyPoints, string? Questions)
{
    public bool HasQuestions => Questions is not null;

    public string Spoken => Questions is null ? KeyPoints.Replace('\n', ' ') : KeyPoints.Replace('\n', ' ') + " " + Questions;

    public static BranchRecap? Of(Application.Recaps.ConversationRecap? recap) =>
        recap is null || recap.KeyPoints.Count == 0 && recap.Questions.Count == 0 ? null : new BranchRecap(
            string.Join('\n', recap.KeyPoints.Select(UiText.RecapPoint)),
            recap.Questions.Count == 0 ? null : UiText.BranchOpenQuestions(recap.Questions.Select(q => q.Text), recap.Questions.Any(q => q.MayBeAnswered)));
}

/// <summary>
/// One message in a conversation page. A finished message shows its stored text; an unfinished answer is
/// bound to the coordinator's live answer, so it never shows text older than what has already arrived.
/// </summary>
/// <summary>
/// One row of the 出处 list under an answer (requirements §10.4.5): number, title, real address, when fetched; for the app's
/// own material (L11) 附件《…》、材料《…》、会话《…》 or 总结《…》 and where it is, without an address or a time.
/// </summary>
public sealed record CitationItem(CitationBlock Block, CommunityToolkit.Mvvm.Input.IRelayCommand Open)
{
    public string Number => $"[{Block.Number}]";

    public string Title => InConversation ? UiText.ConversationCitationLabel(Block.Title) : UiText.CitationLabel(Block.Kind, Block.Title);

    /// <summary>The real address; for local material, where it is (the row's tooltip either way).</summary>
    public string Address => Block.Url?.AbsoluteUri ?? Meta;

    public string Meta => Block.Url is { } url ? UiText.CitationMeta(url, Block.FetchedAt) : Block.Resource is null && Block.Title.Length == 0 ? UiText.NotIncluded
        : InConversation ? UiText.AnotherConversationPlace : UiText.CitationPlace(Block.Kind);

    /// <summary>A passage the model found in another conversation (检索会话): its target is the message's place.</summary>
    private bool InConversation => Block.Kind == CitationKind.Material && MessagePlace.Parse(Block.Target) is not null;

    /// <summary>A received citation of the sharer's own material is plain text (docs/design/sharing-import.md §3).</summary>
    public bool CanOpen => Block.CanBeOpened;

    /// <summary>A web source: its address line and host with the time; local material shows only where it is.</summary>
    public bool HasAddress => Block.Url is not null;
}

public sealed partial class MessageItemViewModel : ViewModelBase, IDisposable
{
    private readonly LiveAnswer? _live;
    private readonly UiThrottle? _throttle;
    private readonly TimeProvider _time;
    private readonly Action<Core.Resources.ResourceId, string>? _openToolResult;
    private readonly Action<AttachmentChip>? _openAttachment;
    private readonly Action<Core.Summaries.SummaryNodeId>? _openSummary;
    private readonly Action<CitationBlock>? _openCitation;
    private readonly Action<MessagePlace>? _openPlace;
    private readonly Func<MessageId, string, bool, bool>? _decide;
    private readonly ActivityCountBlock? _received;
    private readonly IReadOnlyList<QuoteBlock> _quoteBlocks;
    private IReadOnlyList<SentQuote>? _quotes;

    public MessageItemViewModel(
        Message message,
        LiveAnswer? live,
        IUiDispatcher dispatcher,
        TimeProvider? time = null,
        Action<AttachmentChip>? openAttachment = null,
        Action<Core.Resources.ResourceId, string>? openToolResult = null,
        Action<Core.Summaries.SummaryNodeId>? openSummary = null,
        Action<CitationBlock>? openCitation = null,
        Func<MessageId, string, bool, bool>? decide = null,
        Action<MessagePlace>? openPlace = null)
    {
        _openCitation = openCitation;
        _openPlace = openPlace;
        _openAttachment = openAttachment;
        _decide = decide;
        CitationBlocks = ContentBlocks.CitationsOf(message.Blocks);
        _openToolResult = openToolResult;
        _openSummary = openSummary;
        ToolBlocks = [.. ContentBlocks.ToolBlocksOf(message.Blocks)];
        _received = message.Blocks.OfType<ActivityCountBlock>().FirstOrDefault();
        ArgumentNullException.ThrowIfNull(message);
        _quoteBlocks = message.Role == MessageRole.User ? ContentBlocks.QuotesOf(message.Blocks) : [];
        _time = time ?? TimeProvider.System;
        Id = message.Id;
        Role = message.Role;
        SentAt = message.Role == MessageRole.Assistant ? message.CompletedAt ?? message.CreatedAt : message.CreatedAt;
        StartedAt = message.CreatedAt;
        CompletedAt = message.CompletedAt;
        IsRetryAttempt = message.Supersedes is not null;

        // A question shows its attachments as chips above the text it was typed with (requirements §10.4.3).
        Attachments = [.. message.Blocks.Select(b => b switch
        {
            AttachmentBlock attachment => AttachmentChip.ForBlock(attachment, openAttachment),
            AbsentAttachmentBlock absent => AttachmentChip.ForAbsent(absent),
            _ => null,
        }).OfType<AttachmentChip>()];
        Body = message.Role == MessageRole.User ? ContentBlocks.TypedTextOf(message.Blocks) : message.Text;
        State = message.State;
        ErrorKind = message.ErrorKind;
        ErrorDetail = message.ErrorDetail;

        if (live is not null && !message.IsFinished)
        {
            _live = live;
            _throttle = new UiThrottle(dispatcher, TimeSpan.FromMilliseconds(50), ApplyLive);
            _live.Changed += OnLiveChanged;
            ApplyLive();
        }
    }

    /// <summary>It arrived by import: someone else's model wrote it, and neither which one nor how long it took is known.</summary>
    public bool IsReceived { get; init; }

    public bool IsReceivedAnswer => IsReceived && IsAnswer;

    public MessageId Id { get; }

    public MessageRole Role { get; }

    public bool IsUser => Role == MessageRole.User;

    public bool IsAnswer => Role == MessageRole.Assistant;

    public bool IsRetryAttempt { get; }

    /// <summary>A question's quotes, numbered, shown above its words and its attachments (requirements §10.11.1); empty for an answer.</summary>
    public IReadOnlyList<SentQuote> Quotes => _quotes ??= [.. _quoteBlocks.Select(q => new SentQuote(q, OpenPassage, _openAttachment))];

    public bool HasQuotes => _quoteBlocks.Count > 0;

    /// <summary>Goes to the passage a quote of this question came from; set by the page.</summary>
    public Action<QuotedPassage>? OpenPassage { get; init; }

    /// <summary>Shows quote [n] of a question (its id and n); set by the page, used by an answer's [n].</summary>
    public Action<MessageId, int>? RevealQuote { get; init; }

    /// <summary>
    /// For an answer, its question and the numbers of that question's quotes (D-054): its [n] up to them lead to the quote,
    /// whether or not the answer searched. The list reconciler sets it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CitationNumbers))]
    public partial (MessageId Question, IReadOnlySet<int> Numbers)? QuestionQuotes { get; set; }

    /// <summary>A question's attachments, shown above its text; empty for an answer.</summary>
    public IReadOnlyList<AttachmentChip> Attachments { get; }

    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>How this answer's request sent attachments it did not send whole (the reconciler sets it); null when all went whole.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAttachmentNote), nameof(AttachmentNote), nameof(AttachmentNoteDetails))]
    public partial IReadOnlyList<Application.Storage.ResourceInput>? AttachmentInputs { get; set; }

    public bool HasAttachmentNote => AttachmentInputs is { Count: > 0 };

    /// <summary>The light note under the answer: only parts, or only a summary, of an attachment went out.</summary>
    public string? AttachmentNote => AttachmentInputs is { Count: > 0 } inputs ? UiText.AttachmentNoteOf(inputs) : null;

    /// <summary>What went out of each attachment, one line each, shown when the note is expanded.</summary>
    public string? AttachmentNoteDetails => AttachmentInputs is { Count: > 0 } inputs ? string.Join("\n", inputs.Select(UiText.AttachmentInputLine)) : null;

    [ObservableProperty]
    public partial bool IsAttachmentNoteExpanded { get; set; }

    /// <summary>The run's tool calls and results (stored, or live while it runs), in step order.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActivity), nameof(ActivityText), nameof(ActivitySteps), nameof(StatusText))]
    public partial IReadOnlyList<ContentBlock> ToolBlocks { get; private set; }

    /// <summary>The tool running now, while the run is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActivitySteps), nameof(HasActivity), nameof(StatusText))]
    public partial string? ActiveTool { get; private set; }

    /// <summary>The call of <see cref="ActiveTool"/>: the status line names its search terms or page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? ActiveCallId { get; private set; }

    /// <summary>The stored run of this answer (the reconciler sets it): step times and states, the limit reached.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActivitySteps), nameof(LimitNote), nameof(HasLimitNote))]
    public partial Application.Storage.RunRecord? Run { get; set; }

    /// <summary>The limit the live run reached (before the run is read back from storage).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LimitNote), nameof(HasLimitNote))]
    public partial Core.Runs.RunLimit? LiveLimit { get; private set; }

    /// <summary>A received answer used tools: the same line, with no steps behind it (docs/design/sharing-import.md §3).</summary>
    public bool HasActivityCount => IsAnswer && _received is not null;

    public string ActivityCountText => _received is { } counts ? UiText.ActivityCount(counts) : string.Empty;

    /// <summary>The answer called tools (or is calling one): the quiet activity line shows above its text.</summary>
    public bool HasActivity => IsAnswer && (ToolBlocks.Count > 0 || ActiveTool is not null);

    /// <summary>
    /// The steps taken, "检索了 2 次附件 · 检索了 1 次总结", the running one included; what the run is doing now is said only
    /// in the status line (<see cref="StatusText"/>, requirements §10.4.4 v0.21).
    /// </summary>
    public string ActivityText => UiText.RunActivity(ToolBlocks.OfType<ToolCallBlock>().Select(c => (c.Tool, (string?)RunStepItem.Shown(c.Summary))));

    /// <summary>A call waiting for the user's approval (requirements §10.4.5, Q10): the card in the answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasApproval), nameof(StatusText), nameof(IsThirdPartyApproval), nameof(ApprovalTitle), nameof(ApprovalArguments))]
    [NotifyCanExecuteChangedFor(nameof(AllowCommand), nameof(DenyCommand))]
    public partial PendingApproval? PendingApproval { get; private set; }

    public bool HasApproval => PendingApproval is not null;

    /// <summary>The card asks about a third-party tool (phase 4): it shows the server, the tool and the arguments.</summary>
    public bool IsThirdPartyApproval => PendingApproval?.IsThirdParty == true;

    public string ApprovalTitle => IsThirdPartyApproval ? UiText.McpApprovalTitle : UiText.ApprovalTitle;

    /// <summary>A third-party call's arguments as the card shows them: cut when long, the note in the language on screen.</summary>
    public string? ApprovalArguments => PendingApproval is { IsThirdParty: true } card ? ApprovalCard.Arguments(card.Target) : null;

    [CommunityToolkit.Mvvm.Input.RelayCommand(CanExecute = nameof(HasApproval))]
    private void Allow() => Decide(true);

    [CommunityToolkit.Mvvm.Input.RelayCommand(CanExecute = nameof(HasApproval))]
    private void Deny() => Decide(false);

    private void Decide(bool allow)
    {
        if (PendingApproval is { } waiting)
        {
            _decide?.Invoke(Id, waiting.CallId, allow);
            PendingApproval = null;
        }
    }

    /// <summary>The answer's 出处 (stored, or live once it ended), in number order.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCitations), nameof(Citations), nameof(CitationNumbers), nameof(CitationsText))]
    public partial IReadOnlyList<CitationBlock> CitationBlocks { get; private set; }

    public bool HasCitations => IsAnswer && CitationBlocks.Count > 0;

    /// <summary>The 出处 list under the answer.</summary>
    public IReadOnlyList<CitationItem> Citations => [.. CitationBlocks.Select(c => new CitationItem(c, new CommunityToolkit.Mvvm.Input.RelayCommand(() => _openCitation?.Invoke(c))))];

    /// <summary>The line that opens the list: "出处 · 3".</summary>
    public string CitationsText => UiText.CitationsCount(CitationBlocks.Count);

    /// <summary>Closed at first: the list is there when it is wanted, and the numbers in the text open their source either way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CitationsToggleLabel))]
    public partial bool IsCitationsExpanded { get; set; }

    public string CitationsToggleLabel => IsCitationsExpanded ? UiText.CitationsCollapse : UiText.CitationsExpand;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ToggleCitations() => IsCitationsExpanded = !IsCitationsExpanded;

    /// <summary>The numbers the text may show as links: only those with a 出处 that opens (a number naming nothing stays text).</summary>
    public IReadOnlySet<int> CitationNumbers =>
        CitationBlocks.Where(c => c.CanBeOpened).Select(c => c.Number).Concat(QuestionQuotes?.Numbers ?? new HashSet<int>()).ToHashSet();

    /// <summary>Opens the viewer at 出处 <paramref name="number"/>; false when the answer has none of that number.</summary>
    public bool OpenCitation(int number)
    {
        var citation = CitationBlocks.FirstOrDefault(c => c.Number == number);
        if (citation is null && QuestionQuotes is { } quoted && quoted.Numbers.Contains(number) && RevealQuote is { } reveal)
        {
            // [1]…[k] of an answer are its question's quotes (D-054).
            reveal(quoted.Question, number);
            return true;
        }

        if (citation is not { CanBeOpened: true } || _openCitation is null)
        {
            return false;
        }

        _openCitation(citation);
        return true;
    }

    public IReadOnlyList<RunStepItem> ActivitySteps => RunStepItem.From(ToolBlocks, Run, ActiveTool, _openToolResult, _openSummary, _openPlace);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActivityToggleLabel))]
    public partial bool IsActivityExpanded { get; set; }

    public string ActivityToggleLabel => IsActivityExpanded ? UiText.RunStepsCollapse : UiText.RunStepsExpand;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ToggleActivity() => IsActivityExpanded = !IsActivityExpanded;

    public bool HasLimitNote => LimitNote is not null;

    /// <summary>The note under an answer whose run reached a limit and answered from what it had.</summary>
    public string? LimitNote => (Run?.LimitReached ?? LiveLimit) is { } limit ? UiText.RunLimitNote(limit) : null;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ToggleAttachmentNote() => IsAttachmentNoteExpanded = !IsAttachmentNoteExpanded;

    /// <summary>A question's bubble shows when it has typed text; a question of attachments only shows just its chips.</summary>
    public bool ShowsQuestionBubble => IsUser && !string.IsNullOrEmpty(Body);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBody), nameof(ShowsQuestionBubble), nameof(CanBranch), nameof(IsWaiting), nameof(IsStreaming), nameof(CanCopy))]
    public partial string Body { get; private set; }

    /// <summary>The stage the status line says (docs/design/reasoning-and-status.md); its motion follows from it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial AnswerStage Stage { get; private set; }

    /// <summary>The reasoning received so far while the answer runs (requirements §10.4.4 v0.21); empty otherwise. Never stored.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReasoning))]
    public partial string Reasoning { get; private set; } = string.Empty;

    /// <summary>The fold at the top of a running answer shows once reasoning has arrived; it goes when the answer ends.</summary>
    public bool HasReasoning => IsAnswer && IsInProgress && Reasoning.Length > 0;

    /// <summary>Closed at first; opened only for as long as this answer runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReasoningToggleLabel))]
    public partial bool IsReasoningExpanded { get; set; }

    public string ReasoningToggleLabel => IsReasoningExpanded ? UiText.ReasoningCollapse : UiText.ReasoningExpand;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ToggleReasoning() => IsReasoningExpanded = !IsReasoningExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel), nameof(IsInProgress), nameof(IsProblem), nameof(CanBranch), nameof(IsWaiting), nameof(IsStreaming), nameof(HasReasoning))]
    [NotifyPropertyChangedFor(nameof(ShowsQuietState), nameof(CanRetryQuietly), nameof(CanRetryInNotice), nameof(HasActions), nameof(TimestampText))]
    [NotifyPropertyChangedFor(nameof(ElapsedText), nameof(DurationText))]
    public partial MessageState State { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel), nameof(ShowsQuietState), nameof(HasActions))]
    public partial GenerationErrorKind? ErrorKind { get; private set; }

    [ObservableProperty]
    public partial string? ErrorDetail { get; private set; }

    /// <summary>Reads the request record of a failed answer (D2 §2.1); null where there is none to read (an import).</summary>
    public Func<MessageId, CancellationToken, Task<Application.Diagnostics.FailureDetails?>>? FailureRecord { get; init; }

    /// <summary>Opens the part of 设置 that fixes a failure.</summary>
    public Action<Navigation.SettingsSection>? OpenSettings { get; init; }

    /// <summary>Opens 诊断 at this answer's request (D2 §2.1); null where it has no record there (an import).</summary>
    public Action<MessageId>? OpenRequestList { get; init; }

    /// <summary>
    /// The failure block under a failed or interrupted answer (D2 §2.1): the state as before, what to do, and details. Made
    /// when first asked for and again when the state or the error changes.
    /// </summary>
    public FailureViewModel? Failure
    {
        get
        {
            if (!IsProblem)
            {
                return _failure = null;
            }

            return _failure ??= NewFailure();
        }
    }

    private FailureViewModel? _failure;

    partial void OnStateChanged(MessageState value) => ResetFailure();

    partial void OnErrorKindChanged(GenerationErrorKind? value) => ResetFailure();

    partial void OnErrorDetailChanged(string? value) => ResetFailure();

    private void ResetFailure()
    {
        _failure = null;
        OnPropertyChanged(nameof(Failure));
    }

    private FailureViewModel NewFailure()
    {
        var kind = ErrorKind;
        var fixable = kind is { } k && UiText.FixedInModelConnection(k) && OpenSettings is not null;
        var record = FailureRecord;
        return new FailureViewModel(
            StateLabel ?? string.Empty,
            State == MessageState.Failed && kind is { } advised ? UiText.FailureAdvice(advised) : null,
            UiText.OpenModelConnection,
            fixable ? () => OpenSettings!(Navigation.SettingsSection.ModelConnection) : null,
            Application.Diagnostics.FailureDetails.Kept(CompletedAt, null, ErrorDetail),
            record is null ? null : ct => record(Id, ct),
            showInList: OpenRequestList is { } list ? () => list(Id) : null);
    }

    /// <summary>Set by the page: whether this is the conversation's last answer and may be retried.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetryLabel), nameof(CanRetryQuietly), nameof(CanRetryInNotice), nameof(HasActions))]
    public partial bool CanRetry { get; set; }

    /// <summary>Set by the page while core storage is failing: a branch cannot be created now (§9.3).</summary>
    [ObservableProperty]
    public partial bool IsBranchPaused { get; set; }

    /// <summary>Set by the page: the conversation is hidden by an archive, so nothing new starts from this message.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBranch))]
    public partial bool IsArchived { get; set; }

    /// <summary>An older attempt that a later retry replaced; still readable, no longer sent as context.</summary>
    [ObservableProperty]
    public partial bool IsSuperseded { get; set; }

    /// <summary>
    /// The turn taken back that this question or answer belongs to (D-061), or null. Folded, only the question shows the
    /// line 「已撤回的提问」; opened, the turn shows dimmed under it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTakenBack), nameof(IsTakenBackLine), nameof(ShowsContent), nameof(CanBranch))]
    public partial TakenBackTurn? TakenBack { get; set; }

    public bool IsTakenBack => TakenBack is not null;

    /// <summary>The last question, whose answer did not complete, may be taken back to edit and send again (D-061).</summary>
    [ObservableProperty]
    public partial bool CanTakeBack { get; set; }

    /// <summary>
    /// The newest answer still standing keeps its actions and time in view; every other message shows them only while
    /// the pointer is over it or focus is within it (the owner, 2026-12-05).
    /// </summary>
    [ObservableProperty]
    public partial bool KeepsActionsShown { get; set; }

    /// <summary>This item draws the turn's folded line: it is the question taken back.</summary>
    public bool IsTakenBackLine => TakenBack is not null && IsUser;

    /// <summary>The message itself shows: always, except in a turn taken back that is folded.</summary>
    public bool ShowsContent => TakenBack is not { IsOpen: false };

    partial void OnTakenBackChanged(TakenBackTurn? oldValue, TakenBackTurn? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnTakenBackOpened;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnTakenBackOpened;
        }
    }

    private void OnTakenBackOpened(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TakenBackTurn.IsOpen))
        {
            OnPropertyChanged(nameof(ShowsContent));
        }
    }

    public bool HasBody => Body.Length > 0;

    /// <summary>Bound to the coordinator's live answer rather than to stored text.</summary>
    internal bool IsLive => _live is not null;

    /// <summary>Branches made from this answer, oldest first.</summary>
    public ObservableCollection<BranchEntry> Branches { get; } = [];

    /// <summary>
    /// Only a finished answer whose text is saved can be branched from (§6.2). A live answer reaches a terminal
    /// state in memory slightly before storage; the page reloads from storage on finish, so this item is replaced.
    /// </summary>
    public bool CanBranch => IsAnswer && !IsArchived && TakenBack is null && _live is null && !IsInProgress && Body.Trim().Length > 0;

    public bool IsInProgress => State is MessageState.Pending or MessageState.Streaming;

    /// <summary>
    /// Running but no text yet. Only then is a waiting indicator shown: once text streams in, the growing text is the
    /// progress, and an indicator under every new paragraph only distracts.
    /// </summary>
    public bool IsWaiting => IsInProgress && !HasBody;

    /// <summary>One sentence for the current stage beside the weaving dots, from sending until the answer ends.</summary>
    public string StatusText => UiText.AnswerStatus(
        Stage, ActiveTool, ActiveCallId is { } running ? ToolBlocks.OfType<ToolCallBlock>().LastOrDefault(c => c.CallId == running)?.Summary : null, PendingApproval);

    public bool IsProblem => State is MessageState.Failed or MessageState.Interrupted;

    public string? StateLabel => IsAnswer ? UiText.AnswerState(State, ErrorKind) : null;

    /// <summary>Text is arriving: a small in-answer mark says it is still being written (not a bar under each paragraph).</summary>
    public bool IsStreaming => IsInProgress && HasBody;

    /// <summary>A plain state (stopped, cancelled) shown quietly in the row under the answer; failures get a notice.</summary>
    public bool ShowsQuietState => StateLabel is not null && !IsProblem && !IsInProgress;

    /// <summary>Retry or regenerate in the quiet row under the answer.</summary>
    public bool CanRetryQuietly => CanRetry && !IsProblem;

    /// <summary>Retry next to the error, inside the failure notice.</summary>
    public bool CanRetryInNotice => CanRetry && IsProblem;

    /// <summary>
    /// The quiet row under a finished answer (copy, retry or regenerate, its state, its time). Hidden while it is
    /// still being written: the text is not final yet and the composer offers stop.
    /// </summary>
    public bool HasActions => IsAnswer && !IsInProgress;

    /// <summary>When the question was sent, or when the answer ended (its start while no end was recorded).</summary>
    public DateTimeOffset SentAt { get; }

    /// <summary>A quiet time beside the message: the clock today, the full date otherwise; none while an answer runs.</summary>
    public string? TimestampText => IsInProgress ? null : UiText.MessageTime(SentAt, _time.GetUtcNow());

    /// <summary>When the message was created: for an answer, the moment its question was sent.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>When the answer ended, as stored; null while it runs and for data written before this was recorded.</summary>
    public DateTimeOffset? CompletedAt { get; }

    /// <summary>
    /// A quiet live counter while an answer is pending or streaming ("12 秒"), counted from <see cref="StartedAt"/>.
    /// The page refreshes it once a second while it is shown (<see cref="RefreshElapsed"/>); null otherwise.
    /// </summary>
    public string? ElapsedText => IsAnswer && IsInProgress ? UiText.Elapsed(_time.GetUtcNow() - StartedAt) : null;

    /// <summary>
    /// A finished answer's total time ("用时 14 秒"), beside its time in the quiet row. Only for an answer that completed
    /// or was stopped and whose end is recorded; failed, interrupted and older answers show none.
    /// </summary>
    public string? DurationText => !IsReceived && IsAnswer && State is MessageState.Complete or MessageState.Stopped && CompletedAt is { } end
        ? UiText.AnswerDuration(end - StartedAt)
        : null;

    /// <summary>
    /// The model that wrote this answer, as recorded when it was accepted (requirements §10.11.2, item 7); null for a question,
    /// an imported answer and until the page has read it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnsweredByText), nameof(AnsweredByTip))]
    public partial Application.Storage.AnsweringModel? AnsweredBy { get; set; }

    /// <summary>The model's name in the quiet row under the answer.</summary>
    public string? AnsweredByText => AnsweredBy?.Model;

    /// <summary>The model and its connection (or that the connection was removed), on hover.</summary>
    public string? AnsweredByTip => AnsweredBy is { } by ? UiText.AnsweredByTip(by.Model, by.ConnectionName, by.Host) : null;

    /// <summary>Re-reads the clock for <see cref="ElapsedText"/>; the page calls it on its one-second tick.</summary>
    public void RefreshElapsed()
    {
        if (IsInProgress)
        {
            OnPropertyChanged(nameof(ElapsedText));
        }
    }

    /// <summary>The message's Markdown source can be copied once there is any; a failed or stopped partial answer included.</summary>
    public bool CanCopy => HasBody;

    public string RetryLabel => State == MessageState.Complete ? UiText.Regenerate : UiText.Retry;

    public void Dispose()
    {
        if (_live is not null)
        {
            _live.Changed -= OnLiveChanged;
        }
    }

    private void OnLiveChanged(object? sender, EventArgs e) => _throttle!.Request();

    private void ApplyLive()
    {
        var snapshot = _live!.Snapshot();
        Body = snapshot.Text;
        Stage = snapshot.Stage;
        Reasoning = snapshot.Reasoning;
        State = snapshot.State;
        ErrorKind = snapshot.ErrorKind;
        ErrorDetail = snapshot.ErrorDetail;
        if (!ToolBlocks.SequenceEqual(snapshot.ToolBlocks))
        {
            ToolBlocks = snapshot.ToolBlocks;
        }

        ActiveTool = snapshot.ActiveTool;
        ActiveCallId = snapshot.ActiveCallId;
        LiveLimit = snapshot.LimitReached;
        PendingApproval = snapshot.PendingApproval;
        if (!CitationBlocks.SequenceEqual(snapshot.Citations))
        {
            CitationBlocks = snapshot.Citations;
        }
    }
}
