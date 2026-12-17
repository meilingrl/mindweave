using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Reading;
using Mindweave.Application.Recaps;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Core.Branches;
using Mindweave.Core.Conversations;
using Mindweave.Core.Reading;
using Mindweave.Core.Runs;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>An ancestor shown above a branch, so the reader always sees where they are and how they got there; the first has no separator before it.</summary>
public sealed record LineageItem(ConversationId Id, string Title, bool IsFirst = false);

/// <summary>
/// One conversation: its messages (finished ones from storage, unfinished ones live from the coordinator), the
/// branches made from its answers, and — for a branch — its ancestors and source. Reading position and draft are
/// kept per viewer slot by <see cref="ReadingStateService"/>; the view converts geometry to positions and back.
/// An archived conversation (or one below an archived ancestor) opens read-only and offers "restore and continue"
/// (D-021); archiving and deleting start here too. Opened with a question left open of its recap (requirements §10.10.3),
/// the page puts it in the input unsent; once sent, edited or not, it counts as asked. A branch's entry carries the
/// branch's recap (R3).
/// </summary>
public sealed partial class ConversationViewModel : PageViewModel, IDisposable, IAttachmentViewerHost, ICarriesViewState
{
    private readonly IConversations _conversations;
    private readonly Application.Resources.IResources _resources;
    private readonly IReadingState _reading;
    private readonly IStorageStatus _storage;
    private readonly ISummaries _summaries;
    private readonly IWorkbenchNavigator _navigator;
    private readonly Application.Diagnostics.IFailureDetailsSource _failures;
    private readonly Application.Models.IModelSettings _models;
    private readonly IUiDispatcher _dispatcher;
    private readonly IRecaps _recaps;
    private readonly TimeProvider _time;
    private readonly ViewerSlotKey _slot;
    private readonly SerialRefresh _load;
    private readonly UiThrottle _reload;
    private BranchSource? _source;
    private Core.Workspaces.WorkspaceId _workspace;
    private IReadOnlySet<ConversationId> _related = new HashSet<ConversationId>();
    private bool _disposed;
    private bool _isShown;

    // Known to be off screen: a view showed it and then left it, or it was replayed into a stack (performance-5). A page no
    // view has reported on counts as on screen, as before views report.
    private bool _offScreen;

    // Something changed while off screen: read again when shown.
    private bool _stale;
    private int _loads;
    private bool _draftLoaded;
    private ITimer? _tick;

    // The question left open the input's text came from: kept while it is edited, forgotten once the input is empty.
    private OpenQuestion? _asking;

    public ConversationViewModel(
        ConversationRoute route,
        PageContext context,
        IConversations conversations,
        IReadingState reading,
        IUiDispatcher dispatcher,
        IStorageStatus storage,
        ISummaries summaries,
        TimeProvider time,
        IConversationDeletion deletion,
        ConversationDeletionRequests deletionPrompt,
        Application.Resources.IResources resources,
        Application.Models.IModelSettings models,
        WebSearchSwitch webSearch,
        TextWidth textWidth,
        Application.Diagnostics.IFailureDetailsSource failures,
        Application.Quotes.IPendingQuotes pendingQuotes,
        IRecaps recaps)
        : base(route)
    {
        _failures = failures;
        _models = models;
        TextWidth = textWidth;
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(context);
        Id = route.Id;
        _slot = context.Slot;
        _conversations = conversations;
        _resources = resources;
        _reading = reading;
        _storage = storage;
        _navigator = context.Navigator;
        _dispatcher = dispatcher;
        _recaps = recaps;
        _time = time;
        _load = new SerialRefresh(LoadAsync);
        _offScreen = context.Replayed;
        _reload = new UiThrottle(dispatcher, TimeSpan.FromMilliseconds(30), () => _ = _load.Request());
        // Stop sits where send is while an answer runs; the page shows the storage pause once, at the top.
        // Attachments belong to this conversation's draft in this viewer slot (architecture §15.2), known once the workspace is.
        var attachments = new ComposerAttachmentServices(resources, models, () => _workspace == default ? null : new DraftSlot(_workspace, Id, _slot.Value));
        Composer = new Composer(AskAsync, attachments)
        {
            StopCommand = StopCommand,
            HostShowsStoragePause = true,
            WebSearch = webSearch,
            ModelPicker = new ModelPicker(models, dispatcher),
        };
        Composer.Waiting = new Quotes.WaitingQuotesOffer(pendingQuotes, dispatcher, Composer);
        // Before the first storage state is taken: a page opened while storage is paused tells the summary part at once.
        Summary = new ConversationSummaryPanel(Id, summaries, _navigator, () => IsStorageBlocked, () => _disposed, failures);
        _conversations.ConversationChanged += OnConversationChanged;
        _conversations.VisibilityChanged += OnVisibilityChanged;
        _conversations.ModelChanged += OnModelChanged;
        _storage.Changed += OnStorageStateChanged;
        IsStorageBlocked = _storage.IsBlocked;
        Composer.IsStoragePaused = IsStorageBlocked;
        Lifecycle = new ConversationLifecycleActions(Id, conversations, deletion, deletionPrompt, _navigator, () => _workspace, () => _load.Request(), Summary.SummarizeAsync);
        _summaries = summaries;
        _summaries.Changed += OnSummaryChanged;
        _recaps.Changed += OnRecapsChanged;

        _passageFocus = route.Passage is { Message: not null } passage ? passage : null;
        Loaded = LoadFirstAsync(route.SourceOf, route.Ask is { } ask && ask.Conversation == Id ? ask : null);
    }

    public ConversationId Id { get; }

    /// <summary>How wide the text may be, shared by every conversation page.</summary>
    public TextWidth TextWidth { get; }

    public Composer Composer { get; }

    public AttachmentViewer AttachmentViewer => Composer.Viewer;

    /// <summary>The entry to this conversation's summary, and summarizing it.</summary>
    public ConversationSummaryPanel Summary { get; }

    /// <summary>Archiving, restoring and deleting this conversation, with the questions asked first.</summary>
    public ConversationLifecycleActions Lifecycle { get; }

    public ObservableCollection<MessageItemViewModel> Messages { get; } = [];

    /// <summary>Ancestors from the root to the direct parent; empty for a root conversation.</summary>
    public ObservableCollection<LineageItem> Lineage { get; } = [];

    /// <summary>Completes when the first load finished, including reading position and draft; the view and tests await it.</summary>
    internal Task Loaded { get; }

    /// <summary>Marking the question left open a sent question came from as asked (tests).</summary>
    internal Task Marking { get; private set; } = Task.CompletedTask;

    private BranchSource? _sourceFocus;

    private PassageFocus? _passageFocus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string DisplayTitle { get; private set; } = UiText.NewConversation;

    public override string Title => DisplayTitle;

    [ObservableProperty]
    public partial bool IsMissing { get; private set; }

    /// <summary>The sentence a branch left from; null for a root, and for a branch that left from none.</summary>
    [ObservableProperty]
    public partial string? SourceQuote { get; private set; }

    /// <summary>
    /// The header says where this branch sits, for an empty received branch too (the owner, 2026-12-08). An empty received
    /// root shows its input box and nothing else.
    /// </summary>
    [ObservableProperty]
    public partial bool IsBranch { get; private set; }

    /// <summary>There is an answer to go back to; a branch of an empty received conversation left from none.</summary>
    [ObservableProperty]
    public partial bool CanReturnToSource { get; private set; }

    [ObservableProperty]
    public partial bool CanPreviewSource { get; private set; }

    /// <summary>Read the source only while the preview is open. This leaves both conversations' reading positions alone.</summary>
    internal async Task<(BranchSource Source, string Markdown)?> ReadSourceAsync(CancellationToken cancellationToken)
    {
        if (!CanPreviewSource || _source is not { SourceMessage: { } id } source)
        {
            return null;
        }

        var parent = await _conversations.LoadAsync(source.Parent, cancellationToken);
        if (_disposed || _source != source || parent?.Conversation.WorkspaceId != _workspace)
        {
            return null;
        }

        var answer = parent.Messages.FirstOrDefault(m => m.Id == id && m.Role == MessageRole.Assistant);
        return answer is null ? null : (source, answer.Text);
    }

    /// <summary>The tip of the way back: to the passage, or to the end of what this continues.</summary>
    [ObservableProperty]
    public partial string ReturnHint { get; private set; } = UiText.ReturnToSourceHint;

    /// <summary>It came from a shared file, so it is read-only: a question asked here continues in a conversation of the user's own (decision I4).</summary>
    [ObservableProperty]
    public partial bool IsReceived { get; private set; }

    /// <summary>It came from a shared file and nothing was said in it: asking starts a conversation of the user's own (decision I4).</summary>
    [ObservableProperty]
    public partial bool IsUnexplored { get; private set; }

    /// <summary>
    /// Shown when the source passage could not be located exactly (MW-C13); never replaced by a text search. It stays until
    /// the reader closes it (gap-branch-anchor-3).
    /// </summary>
    [ObservableProperty]
    public partial string? SourceNotice { get; set; }

    [RelayCommand]
    private void CloseSourceNotice() => SourceNotice = null;

    /// <summary>Why creating a branch was refused, if it was.</summary>
    [ObservableProperty]
    public partial string? BranchNotice { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    public partial MessageItemViewModel? RunningAnswer { get; private set; }

    /// <summary>How much of the model's context this conversation takes (null when no model is configured).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContextUsageText), nameof(ContextIsTight), nameof(ShowsContextLine))]
    public partial ContextUsage? ContextUsage { get; private set; }

    /// <summary>
    /// The context sentence stays as a line under the input only when the conversation no longer fits, since it says what
    /// to do; otherwise the ring beside send carries it on hover (2026-11-17).
    /// </summary>
    public bool ShowsContextLine => ContextUsage is { TooLong: true };

    partial void OnContextUsageChanged(ContextUsage? value) => Composer.ContextUsage = value;

    public string? ContextUsageText => ContextUsage is { } usage ? UiText.ContextUsage(usage) : null;

    /// <summary>Near the limit, compressed, or over it: shown with emphasis rather than as a quiet note.</summary>
    public bool ContextIsTight => ContextUsage is { } usage
        && (usage.TooLong || usage.Compressed || usage.Fraction >= 0.8 || usage.Attachments.Any(a => a.Form is Core.Context.ResourceForm.Summary or Core.Context.ResourceForm.ImageOmitted));

    /// <summary>
    /// Core storage is failing (requirements §9.3): asking, retrying, branching and summarizing are disabled with the
    /// reason; everything shown stays readable and selectable. Lifts by itself once storage takes writes again.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StorageNotice))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    public partial bool IsStorageBlocked { get; private set; }

    public string? StorageNotice => IsStorageBlocked ? UiText.StoragePaused : null;

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    /// <summary>Hidden by an archive (its own or an ancestor's): readable only; new work waits for a restore.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(ShowArchiveInToolbar))]
    public partial bool IsArchived { get; private set; }

    /// <summary>Neither missing nor archived: asking, retrying, branching and summarizing are offered.</summary>
    public bool IsOpen => !IsArchived && !IsMissing;

    /// <summary>The read-only note of an archived page: archived itself, or which ancestors hide it.</summary>
    [ObservableProperty]
    public partial string? ArchiveText { get; private set; }

    /// <summary>The toolbar's archive entry (a delete that takes branches along offers archiving in its own dialog).</summary>
    public bool ShowArchiveInToolbar => IsOpen;

    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>
    /// Whether any answer on this page has branches. Known from the stored data before layout, so the message list's
    /// room for marks in the margin is right on the first layout and does not reflow after the reading position is restored.
    /// </summary>
    [ObservableProperty]
    public partial bool HasBranches { get; private set; }

    /// <summary>Interval of the running answer's live counter.</summary>
    internal static readonly TimeSpan ElapsedTick = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Set by the view while this page is on screen. The running answer's live counter ticks (on the app's clock) only
    /// while the page is shown and something on it is generating; otherwise no timer exists. What changed while the page
    /// was off screen is read when it is shown again.
    /// </summary>
    public bool IsShown
    {
        get => _isShown;
        set
        {
            if (_isShown != value)
            {
                _isShown = value;
                _offScreen = !value;
                UpdateTicking();
                if (value && _stale)
                {
                    _stale = false;
                    _ = _load.Request();
                }

                if (value && _draftLoaded)
                {
                    _ = FollowDraftAsync();
                }
            }
        }
    }

    /// <summary>Whether the live counter's timer is running now; tests check that an idle page has none.</summary>
    internal bool IsTicking => _tick is not null;

    /// <summary>Changed while off screen and not read again yet; tests check that a hidden page waits.</summary>
    internal bool IsStale => _stale;

    /// <summary>How often the page has read its content.</summary>
    internal int Loads => _loads;

    /// <summary>The view reports where the reader is; kept in memory at once, stored shortly after.</summary>
    public void ReportPosition(ReadingPosition position) => _reading.SetPosition(Id, _slot, position);

    /// <summary>Where the reader last was in this slot (newest in-memory value first), for a view to restore.</summary>
    public Task<ReadingPosition?> CurrentPositionAsync() => _reading.GetPositionAsync(Id, _slot, CancellationToken.None);

    /// <summary>
    /// The branch whose source this page was opened to show (return to source). Taken once: a view built later
    /// for this page (after back) restores the reading position instead.
    /// </summary>
    public BranchSource? TakeSourceFocus() => Interlocked.Exchange(ref _sourceFocus, null);

    /// <summary>
    /// The passage a search found that this page was opened to show (requirements §10.11.3, item 6). Taken once, as
    /// <see cref="TakeSourceFocus"/> is.
    /// </summary>
    public PassageFocus? TakePassageFocus() => Interlocked.Exchange(ref _passageFocus, null);

    /// <summary>
    /// Creates a branch from a selection the view captured, then opens it unless the reader went elsewhere meanwhile. While
    /// the write runs the page says so (<see cref="IsCreatingBranch"/>) and a second request is ignored. True when created.
    /// </summary>
    public async Task<bool> CreateBranchAsync(BranchSelection selection)
    {
        if (IsCreatingBranch)
        {
            return false;
        }

        IsCreatingBranch = true;
        BranchNotice = null;
        BranchOutcome outcome;
        try
        {
            outcome = await _conversations.CreateBranchAsync(Id, selection, CancellationToken.None);
        }
        finally
        {
            IsCreatingBranch = false;
        }

        BranchNotice = outcome.Rejection is { } rejection ? UiText.BranchRejected(rejection) : null;
        if (outcome.Accepted)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(outcome.Child)) { From = this });
        }

        return outcome.Accepted;
    }

    /// <summary>A branch from a selection is being written; the selection's card says so until the outcome is known.</summary>
    [ObservableProperty]
    public partial bool IsCreatingBranch { get; private set; }

    /// <summary>The view could not turn the selection into a branch request: said on the page instead of the click doing nothing.</summary>
    public void ReportSelectionNotCaptured() => BranchNotice = UiText.SelectionCannotBranch;

    /// <summary>新建分支: a branch that continues from the end of this conversation; it opens unless the reader went elsewhere meanwhile.</summary>
    [RelayCommand]
    private async Task ContinueInBranchAsync()
    {
        var outcome = await _conversations.ContinueInBranchAsync(Id, CancellationToken.None);
        BranchNotice = outcome.Rejection is { } rejection ? UiText.BranchRejected(rejection) : null;
        if (outcome.Accepted)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(outcome.Child)) { From = this });
        }
    }

    /// <summary>The view shows a quote of a question, or the passage a quote came from (requirements §10.11.1).</summary>
    public event EventHandler<QuoteReveal>? RevealRequested;

    /// <summary>
    /// 引用: the selected passage joins the composer's quotes as the next number (requirements §10.11.1); it keeps where it
    /// is, so the sent question leads back to it.
    /// </summary>
    public bool Quote(BranchSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return Composer.AddQuote(new QuoteBlock(0, selection.Quote, null)
        {
            Passage = new QuotedPassage(selection.SourceMessage, selection.SourceBlock, selection.AnchorJson, selection.AnchorFormatVersion, selection.RenderProfile),
        });
    }

    /// <summary>A question in a received conversation starts the user's own (decision I4), which opens unless the reader went elsewhere meanwhile.</summary>
    private async Task<SendOutcome> AskAsync(Question question)
    {
        var asking = _asking;
        var outcome = await _conversations.AskAsync(Id, question with { Options = Composer.Options }, CancellationToken.None);
        if (outcome.Accepted && asking is not null)
        {
            // Sent, edited or not: it leaves every list of questions left open.
            _asking = null;
            Marking = MarkAskedAsync(asking);
        }

        if (outcome.Accepted && outcome.Conversation != Id)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(outcome.Conversation)) { From = this });
        }

        return outcome;
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync() => RunningAnswer is { } answer ? _conversations.StopAsync(answer.Id) : Task.CompletedTask;

    private bool CanStop() => RunningAnswer is not null;

    private bool CanRetryNow(MessageItemViewModel? answer) => !IsStorageBlocked;

    partial void OnIsStorageBlockedChanged(bool value)
    {
        Composer.IsStoragePaused = value;
        foreach (var message in Messages)
        {
            message.IsBranchPaused = value;
        }

        // Refusals given because of the pause that just ended no longer apply.
        Summary.OnStoragePauseChanged(value);
        if (!value && BranchNotice == UiText.BranchRejected(BranchRejection.StorageUnavailable))
        {
            BranchNotice = null;
        }
    }

    private void OnStorageStateChanged(object? sender, EventArgs e) =>
        _dispatcher.Post(() =>
        {
            if (!_disposed)
            {
                IsStorageBlocked = _storage.IsBlocked;
            }
        });

    [RelayCommand(CanExecute = nameof(CanRetryNow))]
    private async Task RetryAsync(MessageItemViewModel answer)
    {
        var outcome = await _conversations.RetryAsync(Id, answer.Id, Composer.Options, CancellationToken.None);
        Composer.Show(outcome.Rejection);
    }

    /// <summary>
    /// 撤回并编辑 (requirements v0.50 §6.2, D-061): the question goes back into the input box, its text, attachments and
    /// quotes, and folds with its attempts. A draft already in the input box is replaced only after the user confirms.
    /// </summary>
    [RelayCommand]
    private Task TakeBackAsync(MessageItemViewModel question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!string.IsNullOrWhiteSpace(Composer.Text) || Composer.HasAttachments || Composer.HasQuotes)
        {
            Lifecycle.Ask(new PendingConfirmation(UiText.TakeBackReplaceConfirm, () => TakeBackNowAsync(question.Id, replace: true)));
            return Task.CompletedTask;
        }

        return TakeBackNowAsync(question.Id, replace: false);
    }

    private async Task TakeBackNowAsync(MessageId question, bool replace)
    {
        if (replace)
        {
            Composer.ClearAttachments();
        }

        var draft = _workspace == default ? null : new DraftSlot(_workspace, Id, _slot.Value);
        Message? taken;
        try
        {
            taken = await _conversations.TakeBackAsync(Id, question, draft, CancellationToken.None);
        }
        catch (StorageWriteException)
        {
            Composer.Show(SendRejection.StorageUnavailable);
            return;
        }

        if (taken is null || _disposed)
        {
            return;
        }

        Composer.LoadQuotes(ContentBlocks.QuotesOf(taken.Blocks));
        _reading.SetDraftQuotes(Id, _slot, Composer.QuoteBlocks);
        Composer.Fill(ContentBlocks.TypedTextOf(taken.Blocks));
        await Composer.LoadDraftAttachmentsAsync();
    }

    /// <summary>Back to the passage this branch was created from; follows the branch relation, not the back history.</summary>
    [RelayCommand]
    private void ReturnToSource()
    {
        if (_source is { SourceMessage: not null } source)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(source.Parent, SourceOf: Id), NavigationIntent.ReturnToSource));
        }
    }

    /// <summary>Re-entering a branch or an ancestor is plain navigation: it restores that conversation's own place.</summary>
    [RelayCommand]
    private void OpenConversation(ConversationId id) =>
        _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(id)));

    [RelayCommand]
    private void BeginRename()
    {
        RenameText = DisplayTitle;
        IsRenaming = true;
    }

    [RelayCommand]
    private async Task CommitRenameAsync()
    {
        IsRenaming = false;
        try
        {
            await _conversations.RenameAsync(Id, RenameText, CancellationToken.None);
        }
        catch (StorageWriteException)
        {
            // Nothing was stored (health check 2026-11-12): the typed name stays in the box; the page already says storage is paused.
            IsRenaming = true;
        }
    }

    [RelayCommand]
    private void CancelRename() => IsRenaming = false;

    /// <summary>A tool's stored result, in the attachment viewer (requirements §10.4.4: 可以打开工具结果查看).</summary>
    private void OpenToolResult(Core.Resources.ResourceId result, string title) => Composer.Open(AttachmentChip.ForToolResult(result, title, Composer.Open));

    /// <summary>A summary a tool found: navigation, like opening it from the network.</summary>
    /// <summary>
    /// A 出处 opens the viewer at its passage (requirements §10.4.5); a summary's opens the summary, as from the network (L11);
    /// a passage of another conversation opens that conversation at it.
    /// </summary>
    private void OpenCitation(Core.Conversations.CitationBlock citation)
    {
        if (citation.Kind == Core.Conversations.CitationKind.Summary && Guid.TryParseExact(citation.Target, "D", out var node))
        {
            OpenSummary(new Core.Summaries.SummaryNodeId(node));
            return;
        }

        // A passage found in another conversation opens that conversation at it, highlighted, as from the user's search.
        if (citation.Kind == Core.Conversations.CitationKind.Material && Core.Conversations.MessagePlace.Parse(citation.Target) is { } place)
        {
            OpenPlace(place);
            return;
        }

        _ = Composer.Viewer.OpenCitationAsync(citation);
    }

    /// <summary>A passage of another conversation, from a 出处 or a step: that conversation, at the passage, highlighted.</summary>
    private void OpenPlace(Core.Conversations.MessagePlace place) =>
        _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(place.Conversation, Passage: new PassageFocus(place.Message, place.Start, place.End))));

    private void OpenSummary(Core.Summaries.SummaryNodeId node) =>
        _navigator.Navigate(new NavigationRequest(MainSection.SummaryNetwork, new SummaryRoute(node)));

    [RelayCommand]
    private void OpenSettings() => _navigator.Navigate(new NavigationRequest(MainSection.Settings, SettingsHomeRoute.Instance));

    /// <summary>The page left every stack; tests check pages of deleted content were released.</summary>
    internal bool IsDisposed => _disposed;

    /// <summary>
    /// What lives only in this page and is carried over a language switch: the web search position chosen beside the
    /// composer (review of merge 2, M3), and the question left open the input came from. The draft and the reading
    /// position are with their service.
    /// </summary>
    public object? CaptureViewState() =>
        Composer.WebSearch?.Chosen is null && _asking is null ? null : new CarriedState(Composer.WebSearch?.Chosen, _asking);

    public void RestoreViewState(object state)
    {
        if (state is not CarriedState carried)
        {
            return;
        }

        if (carried.WebSearch is { } mode)
        {
            Composer.WebSearch?.Restore(mode);
        }

        _asking = carried.Asking;
    }

    private sealed record CarriedState(WebSearchMode? WebSearch, OpenQuestion? Asking);

    public void Dispose()
    {
        _disposed = true;
        UpdateTicking();
        _conversations.ConversationChanged -= OnConversationChanged;
        _conversations.VisibilityChanged -= OnVisibilityChanged;
        _conversations.ModelChanged -= OnModelChanged;
        Composer.WebSearch?.Dispose();
        Composer.ModelPicker?.Dispose();
        Composer.Waiting?.Dispose();
        _storage.Changed -= OnStorageStateChanged;
        _summaries.Changed -= OnSummaryChanged;
        _recaps.Changed -= OnRecapsChanged;

        Composer.PropertyChanged -= OnComposerChanged;
        Composer.QuotesChanged -= OnQuotesChanged;
        foreach (var message in Messages)
        {
            message.Dispose();
        }
    }

    private async Task LoadFirstAsync(ConversationId? sourceOf, OpenQuestion? ask)
    {
        // Page state first, so the draft is in place before the reader can type.
        Composer.Text = await _reading.GetDraftAsync(Id, _slot, CancellationToken.None);
        Composer.LoadQuotes(await _reading.GetDraftQuotesAsync(Id, _slot, CancellationToken.None));
        Composer.PropertyChanged += OnComposerChanged;
        Composer.QuotesChanged += OnQuotesChanged;
        _draftLoaded = true;
        if (ask is not null && !_disposed)
        {
            // A question left open, clicked where it was listed: it replaces the draft, unsent, and becomes the draft.
            Composer.Fill(ask.Text);
            _asking = ask;
        }

        if (sourceOf is { } child)
        {
            _sourceFocus = await _conversations.GetSourceAsync(child, CancellationToken.None);
        }

        await _load.Request();
    }

    /// <summary>
    /// Shown again (health check 2026-11-12, item 9): another page of this conversation further up the back stack may
    /// have changed the shared draft meanwhile — typed into it, or sent it. The box takes the stored draft, so going back
    /// never hides a newer draft (to be overwritten by the next keystroke) or offers a sent question again. A draft set in
    /// this run is held in memory, so this then completes at once; text typed before a slower read returns is kept.
    /// </summary>
    private async Task FollowDraftAsync()
    {
        var shown = Composer.Text;
        var shownQuotes = Composer.QuoteBlocks;
        var stored = await _reading.GetDraftAsync(Id, _slot, CancellationToken.None);
        var storedQuotes = await _reading.GetDraftQuotesAsync(Id, _slot, CancellationToken.None);

        // The quotes follow the same way: taken from the draft unless they changed here while it was read.
        if (!_disposed && !storedQuotes.SequenceEqual(Composer.QuoteBlocks) && Composer.QuoteBlocks.SequenceEqual(shownQuotes))
        {
            Composer.LoadQuotes(storedQuotes);
        }

        // Typed meanwhile (the read went to the database): what was typed is the draft now, and it is not replaced.
        if (_disposed || stored == Composer.Text || Composer.Text != shown)
        {
            return;
        }

        Composer.PropertyChanged -= OnComposerChanged;
        Composer.Text = stored;
        Composer.PropertyChanged += OnComposerChanged;
    }

    private void OnQuotesChanged(object? sender, EventArgs e) => _reading.SetDraftQuotes(Id, _slot, Composer.QuoteBlocks);

    private void OnComposerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Composer.Text))
        {
            _reading.SetDraft(Id, _slot, Composer.Text);
            if (string.IsNullOrEmpty(Composer.Text))
            {
                _asking = null;
            }
        }
    }

    private async Task MarkAskedAsync(OpenQuestion question)
    {
        try
        {
            await _recaps.EndQuestionAsync(_workspace, question.Id, OpenQuestionState.Asked, CancellationToken.None);
        }
#pragma warning disable CA1031 // A hint: if it cannot be marked, it is listed again; the question was sent either way.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    /// <summary>A branch's recap was written or one of its questions ended: its entry under the answer shows it (R3).</summary>
    private void OnRecapsChanged(object? sender, RecapChange change)
    {
        if (!_disposed && Volatile.Read(ref _related).Contains(change.Conversation))
        {
            _reload.Request();
        }
    }

    /// <summary>The recaps of the branches made here; none when they cannot be read, and the entries show their sentences as before.</summary>
    private async Task<IReadOnlyDictionary<ConversationId, ConversationRecap>> BranchRecapsAsync(IReadOnlyList<BranchSource> branches)
    {
        try
        {
            return await _recaps.GetManyAsync([.. branches.Select(b => b.Child)], CancellationToken.None);
        }
#pragma warning disable CA1031 // A recap is a hint: the page reads without it.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            return new Dictionary<ConversationId, ConversationRecap>();
        }
    }

    private void OnModelChanged(object? sender, EventArgs e)
    {
        if (!_disposed)
        {
            _reload.Request();

            // Off screen, the reload when shown refreshes them.
            _dispatcher.Post(() =>
            {
                if (!_offScreen)
                {
                    _ = RefreshAttachmentCapabilitiesAsync();
                }
            });
        }
    }

    /// <summary>A sent attachment whose original file is gone shows 原件缺失 (requirements §10.4.3); its text still opens.</summary>
    private async Task MarkMissingOriginalsAsync()
    {
        foreach (var chip in Messages.SelectMany(m => m.Attachments).Where(c => !c.OriginalChecked && c.Resource is not null).ToList())
        {
            chip.OriginalChecked = true;
            if (await _resources.GetAsync(chip.Resource!.Value, CancellationToken.None) is { } stored)
            {
                chip.MarkOriginal(await _resources.HasOriginalAsync(stored.Resource));
            }
        }
    }

    /// <summary>Whether 图片 is offered, and whether images already in the conversation go as a line of text instead.</summary>
    private async Task RefreshAttachmentCapabilitiesAsync()
    {
        await Composer.RefreshCapabilitiesAsync();
        Composer.HistoryImagesUnseen = Composer.CanAttach && !Composer.CanAttachImages && Messages.Any(m => m.Attachments.Any(a => a.IsImage));
    }

    private void OnConversationChanged(object? sender, ConversationId changed)
    {
        // Raised on worker threads; the throttle marshals the reload to the UI thread. Ancestors (titles shown
        // above) and branches (entries under answers) count as this page's content, and so do the branches its summary
        // covers at any depth: their new content or new branches can turn on the summary's “有后续” (§10.10.6).
        if (!_disposed && (changed == Id || Volatile.Read(ref _related).Contains(changed) || Summary.CoveredBranches.Contains(changed)))
        {
            _reload.Request();
        }
    }

    /// <summary>
    /// Archived, restored, deleted or imported. A branch under one the summary covers may have come or gone without a change
    /// to any conversation this page follows, and the summary counts it (§10.10.6); rare enough to reload for any.
    /// </summary>
    private void OnVisibilityChanged(object? sender, IReadOnlyList<ConversationId> changed)
    {
        if (!_disposed && Summary.CoveredBranches.Count > 0)
        {
            _reload.Request();
        }
    }

    private void OnSummaryChanged(object? sender, ConversationId changed)
    {
        if (!_disposed && changed == Id)
        {
            _reload.Request();
        }
    }

    private async Task LoadAsync()
    {
        // After its first read, a page off screen (in the back stack, in a minimised window) reads nothing until it is
        // shown again (health check 2026-11-12, performance-5).
        if (_offScreen && _loads > 0)
        {
            _stale = true;
            return;
        }

        _loads++;
        var content = await _conversations.LoadAsync(Id, CancellationToken.None);
        if (_disposed)
        {
            return;
        }

        if (content is null)
        {
            IsMissing = true;
            OnPropertyChanged(nameof(IsOpen));
            OnPropertyChanged(nameof(ShowArchiveInToolbar));
            DisplayTitle = UiText.ConversationMissing;
            return;
        }

        var firstLoad = _workspace == default;
        _workspace = content.Conversation.WorkspaceId;
        var lineage = await _conversations.GetLineageAsync(Id, CancellationToken.None);
        var branches = await _conversations.ListBranchesAsync(Id, CancellationToken.None);
        var archivedBranches = await _conversations.ArchivedAmongAsync([.. branches.Select(b => b.Child)], CancellationToken.None);
        var archive = await _conversations.PlanRestoreAsync(Id, CancellationToken.None);
        var continuations = await ContinuationTitlesAsync(branches);
        var recaps = await BranchRecapsAsync(branches);
        if (_disposed)
        {
            return;
        }

        _source = lineage.Count > 0 ? lineage[^1].Source : null;
        SourceQuote = _source?.Quote;
        IsReceived = content.Conversation.IsImported;
        if (Composer.Waiting is { } waiting)
        {
            // A question in a received conversation starts a branch, which quotes from outside never do.
            waiting.IsOffered = !IsReceived;
        }

        IsUnexplored = IsReceived && content.Messages.Count == 0;
        IsBranch = _source is not null;
        CanReturnToSource = _source?.SourceMessage is not null;
        CanPreviewSource = _source is { SourceMessage: not null, Quote.Length: > 0, AnchorJson: not null, RenderProfile: not null };
        ReturnHint = _source is { IsContinuation: true } ? UiText.ReturnToEndHint : UiText.ReturnToSourceHint;
        Composer.Placeholder = IsUnexplored ? UiText.AskInReceivedPlaceholder : IsReceived ? UiText.ContinueReceivedPlaceholder : UiText.AskPlaceholder;
        // Named by the first question that stands, by one taken back only while none does, as the sidebar names it.
        var naming = content.Messages.Where(m => m.Role == MessageRole.User).OrderBy(m => m.IsTakenBack).FirstOrDefault();
        DisplayTitle = UiText.ConversationTitle(content.Conversation, naming is not null ? ContentBlocks.BriefOf(naming.Blocks, ModelPhrases.Current) : null, _source?.Quote);
        Lineage.Clear();
        foreach (var ancestor in lineage.Take(Math.Max(0, lineage.Count - 1)))
        {
            Lineage.Add(new LineageItem(ancestor.Conversation.Id, UiText.ConversationTitle(ancestor.Conversation, null, ancestor.Source?.Quote), Lineage.Count == 0));
        }

        IsArchived = archive.IsHidden;
        ArchiveText = !archive.IsHidden ? null
            : archive.ArchivedAncestors.Count == 0 ? UiText.ArchivedReadOnly
            : UiText.HiddenByAncestors([.. archive.ArchivedAncestors.Select(a => Lineage.FirstOrDefault(l => l.Id == a)?.Title ?? UiText.NewConversation)]);
        MessageListReconciler.Reconcile(Messages, content, branches, archivedBranches, IsArchived, NewItem, continuations, IsReceived, recaps);
        HasBranches = Messages.Any(m => m.IsAnswer && m.Branches.Count > 0);
        Summary.HasBranchesToCover = branches.Any(b => !archivedBranches.Contains(b.Child));
        Volatile.Write(ref _related, lineage.Select(l => l.Conversation.Id).Concat(branches.Select(b => b.Child)).ToHashSet());
        UpdateRunning();

        // After the page's state is whole: a read of its own, which must not hold back what the answers show.
        await ShowAnsweringModelsAsync();
        ContextUsage = await _conversations.GetContextUsageAsync(content, CancellationToken.None);
        if (firstLoad)
        {
            // The draft's attachments come back with the draft (they survive a restart, §10.4.3).
            await Composer.LoadDraftAttachmentsAsync();
        }

        await RefreshAttachmentCapabilitiesAsync();
        await MarkMissingOriginalsAsync();
        await Summary.LoadAsync();
    }

    /// <summary>Names the model under each answer that does not show one yet (requirements §10.11.2, item 7).</summary>
    private async Task ShowAnsweringModelsAsync()
    {
        var unnamed = Messages.Where(m => m.IsAnswer && m.AnsweredBy is null && !IsReceived).ToList();
        if (unnamed.Count == 0)
        {
            return;
        }

        try
        {
            var found = await _models.AnsweredByAsync([.. unnamed.Select(m => m.Id)], CancellationToken.None);
            foreach (var item in unnamed)
            {
                item.AnsweredBy = found.GetValueOrDefault(item.Id);
            }
        }
#pragma warning disable CA1031 // A quiet detail: the answer reads without it.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    /// <summary>A branch that left from no sentence is listed by its own title.</summary>
    private async Task<IReadOnlyDictionary<ConversationId, string>> ContinuationTitlesAsync(IReadOnlyList<BranchSource> branches)
    {
        var ids = branches.Where(b => b.IsContinuation).Select(b => b.Child).ToHashSet();
        return ids.Count == 0
            ? new Dictionary<ConversationId, string>()
            : (await _conversations.ListAsync(_workspace, CancellationToken.None)).Where(r => ids.Contains(r.Conversation.Id))
                .ToDictionary(r => r.Conversation.Id, r => UiText.ConversationTitle(r.Conversation, r.FirstQuestion, r.Quote));
    }

    private MessageItemViewModel NewItem(Message message)
    {
        var item = new MessageItemViewModel(message, _conversations.Observe(message.Id), _dispatcher, _time, Composer.Open, OpenToolResult, OpenSummary, OpenCitation, _conversations.DecideApproval, OpenPlace)
        {
            OpenPassage = passage => RevealRequested?.Invoke(this, new QuoteReveal(message.Id, null, passage)),
            RevealQuote = (question, number) => RevealRequested?.Invoke(this, new QuoteReveal(question, number, null)),
            IsBranchPaused = IsStorageBlocked,
            IsReceived = IsReceived,

            // D2 §2.1: a failed answer's details come from its request record; an imported answer has none here.
            FailureRecord = IsReceived ? null : _failures.ForAnswerAsync,
            OpenSettings = _navigator.OpenSettings,
            OpenRequestList = IsReceived ? null : _navigator.OpenRequestList,
        };
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MessageItemViewModel.State))
            {
                UpdateRunning();
            }
        };
        return item;
    }

    private void UpdateRunning()
    {
        RunningAnswer = Messages.LastOrDefault(m => m.IsAnswer && m.IsInProgress);
        Composer.IsBlocked = RunningAnswer is not null || IsArchived;
        Composer.IsAnswerRunning = RunningAnswer is not null;
        var last = Messages.LastOrDefault();
        if (last is { IsAnswer: true })
        {
            last.CanRetry = !last.IsInProgress && !last.IsTakenBack && !IsArchived && !IsReceived;
        }

        UpdateTicking();
    }

    /// <summary>Starts the one-second tick when a shown page has a running answer, and ends it as soon as either stops.</summary>
    private void UpdateTicking()
    {
        var wanted = _isShown && !_disposed && RunningAnswer is not null;
        if (wanted && _tick is null)
        {
            RefreshElapsed();
            _tick = _time.CreateTimer(_ => _dispatcher.Post(RefreshElapsed), null, ElapsedTick, ElapsedTick);
        }
        else if (!wanted && _tick is not null)
        {
            _tick.Dispose();
            _tick = null;
        }
    }

    private void RefreshElapsed()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var message in Messages)
        {
            message.RefreshElapsed();
        }
    }
}

/// <summary>
/// What the conversation view is asked to show: quote <paramref name="Number"/> of the question <paramref name="Question"/>,
/// or, when <paramref name="Passage"/> is given, the passage of an answer that question quoted.
/// </summary>
public sealed record QuoteReveal(MessageId Question, int? Number, QuotedPassage? Passage);
