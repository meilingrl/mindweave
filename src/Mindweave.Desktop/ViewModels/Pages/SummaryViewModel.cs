using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// A summary node's page (S4): the shown version (current by default), its read state and markers, the candidate
/// with adopt and discard, editing the current version with an autosaved draft, the history with "set current" and
/// deletion, renaming, exporting the shown saved version as Markdown, and the way back to the source conversation. Reading progress comes from the view; a version
/// becomes read past the threshold after enough visible time in this opening (U2, MW-C30).
/// </summary>
public sealed partial class SummaryViewModel : PageViewModel, IDisposable, ICarriesViewState
{
    private readonly ISummaries _summaries;
    private readonly ISummaryExport _exports;
    private readonly ISystemShell _shell;
    private readonly IWorkbenchNavigator _navigator;
    private readonly TimeProvider _time;
    private readonly IUiDispatcher _dispatcher;
    private readonly SerialRefresh _load;
    private readonly UiThrottle _reload;
    private readonly ISummaryLinks _links;
    private readonly IConversations _conversations;
    private SummaryDetail? _detail;

    /// <summary>
    /// The conversations whose new content can change the later-content mark or note: the source and the branches any
    /// version covers, since the note is about the version on screen (requirements §10.10.6). Null until the first load,
    /// when any change reloads.
    /// </summary>
    private IReadOnlySet<ConversationId>? _watched;
    private SummaryVersionId? _shownId;

    /// <summary>
    /// The version to show after the next reload (adopted, set current, or left after a delete). Kept apart from the
    /// shown one so the reload sees a change and starts that version's own reading time and progress (health check
    /// 2026-11-12, gap-summary-2): it was not read just because another version was.
    /// </summary>
    private SummaryVersionId? _showNext;

    /// <summary>Marked unread by the reader in this opening: progress no longer marks it read until another version is shown (requirements-2).</summary>
    private bool _keptUnread;
    private long _shownSince;
    private long _comparisonSince;
    private double _reportedProgress;
    private bool _readCheckScheduled;
    private bool _loadingEdit;
    private bool _disposed;

    // The edit session (see SummaryDrafts): the draft generation it opened under, the revision it last set, and the
    // version its text is based on. The newest text itself is owned by SummaryDrafts, not by this page.
    private long _draftGeneration;
    private long _draftRevision;
    private SummaryVersionId _draftBaseline;

    public SummaryViewModel(
        SummaryRoute route, PageContext context, ISummaries summaries, IConversations conversations, IUiDispatcher dispatcher, TimeProvider time, ISummaryExport exports, ISystemShell shell, ISummaryLinks links, TextWidth textWidth)
        : base(route)
    {
        TextWidth = textWidth;
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(context);
        Node = route.Node;
        _passageFocus = route.Passage;
        _summaries = summaries;
        _exports = exports;
        _shell = shell;
        _navigator = context.Navigator;
        _time = time;
        _dispatcher = dispatcher;
        _load = new SerialRefresh(LoadAsync);
        _reload = new UiThrottle(dispatcher, TimeSpan.FromMilliseconds(30), () => _ = _load.Request());
        _summaries.Changed += OnChanged;

        // A finished answer or a new branch is stored content, not a summary change: the page kept for its route follows it
        // too, so its later-content mark is not the one it had when it was made.
        _conversations = conversations;
        _conversations.ConversationChanged += OnConversationChanged;
        _conversations.VisibilityChanged += OnVisibilityChanged;
        _links = links;

        // Jumping from a link opens the other summary, in the network section like every summary page.
        Links = new SummaryLinksPanel(links, other => _navigator.Navigate(new NavigationRequest(MainSection.SummaryNetwork, new SummaryRoute(other))), opens: true);
        links.Changed += OnLinksChanged;

        Loaded = _load.Request();
    }

    public SummaryNodeId Node { get; }

    /// <summary>How wide the text may be, shared with the conversation pages.</summary>
    public TextWidth TextWidth { get; }

    /// <summary>
    /// This summary's content links (requirements §10.3.3): "关联到…" in the action bar opens the keyboard picker; the list shows
    /// only when there are links, each with open, 改说明 and 删除关联.
    /// </summary>
    public SummaryLinksPanel Links { get; }

    internal Task Loaded { get; }

    public ObservableCollection<SummaryVersionItem> History { get; } = [];

    /// <summary>The history's header with the number of versions listed.</summary>
    [ObservableProperty]
    public partial string HistoryHeader { get; private set; } = UiText.HistoryHeading;

    /// <summary>Whether any version is ticked for deletion; the delete button is enabled only then.</summary>
    [ObservableProperty]
    public partial bool HasSelectedVersions { get; private set; }

    /// <summary>The heading above the editor, naming the version the edit starts from.</summary>
    [ObservableProperty]
    public partial string EditingHeading { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string DisplayName { get; private set; } = string.Empty;

    public override string Title => DisplayName;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsMissing { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial SummaryVersion? Shown { get; private set; }

    private PassageFocus? _passageFocus;

    /// <summary>
    /// The passage of the current version a search found that this page was opened to show (requirements §10.11.3, item 6).
    /// Taken once, by the view that first renders the current version.
    /// </summary>
    public PassageFocus? TakePassageFocus() => Shown is not null && ShownIsCurrent ? Interlocked.Exchange(ref _passageFocus, null) : null;

    [ObservableProperty]
    public partial string ShownLabel { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShownIsCurrent { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExportHint))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool ShownIsCandidate { get; private set; }

    [ObservableProperty]
    public partial bool ShownIsRead { get; private set; }

    [ObservableProperty]
    public partial string MarkersText { get; private set; } = string.Empty;

    /// <summary>The read tag under the title: for the version on screen, worded so it says which version it is about.</summary>
    [ObservableProperty]
    public partial string ShownReadMarker { get; private set; } = string.Empty;

    /// <summary>The tags under the title in one line for screen readers (version read state, candidate, later content).</summary>
    [ObservableProperty]
    public partial string ShownMarkersText { get; private set; } = string.Empty;

    /// <summary>The node's mark (requirements §7.1): the current version misses later content. The badge beside the candidate's.</summary>
    [ObservableProperty]
    public partial bool HasLaterContent { get; private set; }

    /// <summary>The version on screen, the candidate or one from the history included, misses later content: the note shows (P9-4).</summary>
    [ObservableProperty]
    public partial bool ShownHasLaterContent { get; private set; }

    /// <summary>What the later-content note says: the version on screen covers branches, so the newer content may be in one (§10.10.6).</summary>
    [ObservableProperty]
    public partial string LaterContentNote { get; private set; } = UiText.LaterContentNote;

    [ObservableProperty]
    public partial bool HasCandidate { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparing), nameof(ComparisonLabel), nameof(SameText), nameof(CandidateHeading), nameof(CandidateNote))]
    public partial IReadOnlyList<SummaryChange>? Changes { get; private set; }

    public bool IsComparing => Changes is not null;

    public bool SameText => Changes is { Count: 0 };

    public string ComparisonLabel => IsComparing ? UiText.CloseComparison : UiText.CompareCandidate;

    public string CandidateHeading => IsComparing ? UiText.ComparingVersions : UiText.CandidateHeading;

    public string CandidateNote => IsComparing ? UiText.ComparisonHint : UiText.CandidateNote;

    [RelayCommand]
    private void ToggleComparison()
    {
        if (IsComparing)
        {
            CloseComparison();
        }
        else if (!IsEditing && !IsRenaming && _detail is { Current: { } current, Pending: { } candidate })
        {
            _comparisonSince = _time.GetTimestamp();
            Changes = SummaryComparison.Between(current.Title, candidate.Title, current.Body, candidate.Body);
        }
    }

    internal void CloseComparison()
    {
        if (IsComparing)
        {
            // Elapsed time in the comparison is not time spent reading either complete version.
            _shownSince += _time.GetTimestamp() - _comparisonSince;
            Changes = null;
        }
    }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>Notices are problems unless they report a finished export.</summary>
    [ObservableProperty]
    public partial bool NoticeIsError { get; private set; } = true;

    /// <summary>Export the version without the source-note quote.</summary>
    [ObservableProperty]
    public partial bool ExportOmitSource { get; set; }

    /// <summary>Why export is unavailable for the shown version, or null.</summary>
    public string? ExportHint => ShownIsCandidate ? UiText.ExportCandidateHint : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmationIsDestructive))]
    public partial PendingConfirmation? Confirmation { get; private set; }

    /// <summary>Whether the open question confirms a step that removes something; its confirm button is then a danger one.</summary>
    public bool ConfirmationIsDestructive => Confirmation is { IsDestructive: true };

    [ObservableProperty]
    public partial bool IsEditing { get; private set; }

    [ObservableProperty]
    public partial string EditTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditBody { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>The shown version's saved reading position, for the view to restore once per version.</summary>
    public string? ShownLocator { get; private set; }

    /// <summary>
    /// The view reports how far the shown version's body has been in view (0–1) and where the reader is. Opening
    /// alone never marks it read: progress must pass the threshold and the version must have been shown long enough.
    /// </summary>
    public async Task ReportProgressAsync(double progress, string? locator)
    {
        if (Shown is not { } version || _disposed || IsComparing)
        {
            return;
        }

        _reportedProgress = Math.Max(_reportedProgress, progress);
        if (ShownIsRead || _keptUnread || _reportedProgress < SummaryRules.ReadThreshold)
        {
            await _summaries.RecordProgressAsync(Node, version.Id, progress, locator, TimeSpan.Zero, CancellationToken.None);
            return;
        }

        var visible = _time.GetElapsedTime(_shownSince);
        if (await _summaries.RecordProgressAsync(Node, version.Id, _reportedProgress, locator, visible, CancellationToken.None))
        {
            ShownIsRead = true;
        }
        else if (!_readCheckScheduled)
        {
            // Past the threshold but not yet long enough: check again once the minimum time has passed.
            _readCheckScheduled = true;
            var shownId = version.Id;
            _ = Task.Delay(SummaryRules.MinimumReadTime - visible + TimeSpan.FromMilliseconds(50), _time).ContinueWith(
                _ => _dispatcher.Post(() =>
                {
                    _readCheckScheduled = false;
                    if (_shownId == shownId)
                    {
                        _ = ReportProgressAsync(_reportedProgress, null);
                    }
                }),
                TaskScheduler.Default);
        }
    }

    [RelayCommand]
    private void ReturnToConversation()
    {
        if (_detail is { } detail)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(detail.Node.Conversation)));
        }
    }

    [RelayCommand]
    private Task ToggleReadAsync()
    {
        if (Shown is not { } version)
        {
            return Task.CompletedTask;
        }

        var read = !ShownIsRead;
        _keptUnread = !read;
        return RunAsync(() => _summaries.SetReadAsync(Node, version.Id, read, CancellationToken.None));
    }

    [RelayCommand]
    private void ShowVersion(SummaryVersionId version)
    {
        CloseComparison();
        Show(version);
    }

    [RelayCommand]
    private void ShowCurrent()
    {
        CloseComparison();
        if (_detail is { } detail)
        {
            Show(detail.Node.Current);
        }
    }

    [RelayCommand]
    private void ShowCandidate()
    {
        CloseComparison();
        if (_detail?.Node.Pending is { } pending)
        {
            Show(pending);
        }
    }

    [RelayCommand]
    private async Task AdoptAsync()
    {
        if (_detail?.Node.Pending is not { } candidate)
        {
            return;
        }

        var check = await _summaries.CheckAdoptAsync(Node, CancellationToken.None);
        Task Adopt() => RunAsync(async () =>
        {
            await _summaries.AdoptAsync(Node, candidate, CancellationToken.None);
            _showNext = candidate;
        });

        if (check is { BaselineChanged: true })
        {
            Confirmation = new PendingConfirmation(UiText.AdoptReplaces(check.Current), Adopt);
        }
        else
        {
            await Adopt();
        }
    }

    [RelayCommand]
    private void Discard()
    {
        if (_detail?.Node.Pending is { } candidate)
        {
            Confirmation = new PendingConfirmation(UiText.DiscardCandidateConfirm, () => RunAsync(async () =>
            {
                await _summaries.DiscardAsync(Node, candidate, CancellationToken.None);
                _shownId = null;
            }), IsDestructive: true);
        }
    }

    [RelayCommand]
    private Task SetCurrentAsync(SummaryVersionId version) =>
        RunAsync(async () =>
        {
            await _summaries.SetCurrentAsync(Node, version, CancellationToken.None);
            _showNext = version;
        });

    [RelayCommand]
    private void DeleteSelected()
    {
        if (_detail is not { } detail)
        {
            return;
        }

        var selected = History.Where(h => h.IsSelected && h.CanSelect).Select(h => h.Id).ToHashSet();
        if (selected.Count == 0)
        {
            return;
        }

        var next = SummaryRules.NextCurrent(detail.Saved, detail.Node.Current, selected);
        var nextVersion = next is { } id ? detail.Versions.Single(v => v.Id == id) : null;

        // The last version takes the summary and its content links along: the question says how many (§8.2).
        var links = nextVersion is null ? Links.Items.Count : 0;
        Confirmation = new PendingConfirmation(UiText.DeleteVersionsConfirm(selected.Count, nextVersion, links), () => RunAsync(async () =>
        {
            var current = await _summaries.DeleteVersionsAsync(Node, selected, CancellationToken.None);
            if (current is null)
            {
                // The last version went and the node with it; the source conversation remains.
                _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(detail.Node.Conversation)) { From = this });
            }
            else if (_shownId is { } shown && selected.Contains(shown))
            {
                _showNext = current;
            }
        }), IsDestructive: true);
    }

    private bool CanExport() => Shown is not null && !ShownIsCandidate && !IsMissing;

    /// <summary>
    /// Exports the shown saved version (§8.3). The save dialog's own overwrite question is the only one; the version is
    /// read again by ID when written, so one deleted meanwhile is refused and nothing is written. Not a reading.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (Shown is not { } version || ShownIsCandidate)
        {
            return;
        }

        Notice = null;
        try
        {
            var name = await _exports.SuggestFileNameAsync(Node, version.Id, CancellationToken.None);
            if (await _shell.PickExportFileAsync(name + ".md", CancellationToken.None) is not { } destination)
            {
                return;
            }

            await _exports.ExportAsync(Node, version.Id, ExportOmitSource ? null : SourceName, destination, CancellationToken.None);
            Notice = UiText.Exported(destination.DisplayName);
            NoticeIsError = false;
        }
        catch (ExportRefusedException ex)
        {
            Notice = UiText.ExportRefused(ex.Reason);
            await _load.Request();
        }
        catch (ExportWriteException ex)
        {
            Notice = UiText.ExportFailed(ex.Failure, ex.Detail);
        }
#pragma warning disable CA1031 // Anything else (a failing save dialog, a store already closed by exit) is reported, never thrown at the UI thread.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            Notice = UiText.ExportFailedUnexpectedly;
        }
    }

    private static string SourceName(ConversationSummary row) => UiText.ConversationTitle(row.Conversation, row.FirstQuestion, row.Quote);

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (Confirmation is { } pending)
        {
            Confirmation = null;
            await pending.Proceed();
        }
    }

    [RelayCommand]
    private void CancelConfirmation() => Confirmation = null;

    [RelayCommand]
    private async Task BeginEditAsync()
    {
        if (IsEditing)
        {
            return;
        }

        // Read afresh: the autosaved draft may be newer than what this page loaded.
        await _load.Request();
        if (_detail is not { } detail)
        {
            return;
        }

        // Only the current version is edited; its newest draft (even one whose save failed on a page since left) is
        // picked up where it was left. A draft based on an older version is shown as such, never moved onto this one.
        var read = await _summaries.OpenDraftAsync(Node, detail.Node.Current, CancellationToken.None);
        _loadingEdit = true;
        (_draftBaseline, EditTitle, EditBody) = read switch
        {
            DraftRead.Draft draft => (draft.Baseline, draft.Title, draft.Body),
            DraftRead.Conflict conflict => (conflict.Baseline, conflict.Title, conflict.Body),
            _ => (detail.Node.Current, detail.Current.Title, detail.Current.Body),
        };
        _loadingEdit = false;
        _draftGeneration = read.Generation;
        _draftRevision = read.Revision;
        if (read is DraftRead.Conflict)
        {
            Notice = UiText.DraftConflict;
        }

        CloseComparison();
        Show(detail.Node.Current);
        EditingHeading = UiText.EditingVersion(detail.Current.Seq);
        IsEditing = true;
    }

    [RelayCommand]
    private Task SaveEditAsync() =>
        _detail is { } detail
            ? RunAsync(async () =>
            {
                var saved = await _summaries.SaveEditAsync(Node, _draftBaseline, EditTitle, EditBody, _draftGeneration, _draftRevision, CancellationToken.None);
                IsEditing = false;
                _shownId = saved ?? detail.Node.Current;
            })
            : Task.CompletedTask;

    [RelayCommand]
    private Task DiscardEditAsync() =>
        RunAsync(async () =>
        {
            await _summaries.DiscardDraftAsync(Node, _draftGeneration, _draftRevision, CancellationToken.None);
            IsEditing = false;
        });

    [RelayCommand]
    private void BeginRename()
    {
        CloseComparison();
        RenameText = DisplayName;
        IsRenaming = true;
    }

    [RelayCommand]
    private Task CommitRenameAsync()
    {
        IsRenaming = false;
        return string.IsNullOrWhiteSpace(RenameText) || RenameText.Trim() == DisplayName
            ? Task.CompletedTask
            : RunAsync(() => _summaries.RenameAsync(Node, RenameText, CancellationToken.None));
    }

    [RelayCommand]
    private void CancelRename() => IsRenaming = false;

    partial void OnNoticeChanged(string? value) => NoticeIsError = true;

    /// <summary>Edit mode and a rename in progress, carried over a language switch (bilingual-ui.md §6.4).</summary>
    private sealed record CarriedState(bool Editing, string? Renaming);

    /// <summary>
    /// Whether the page is in edit mode, and a rename's text. The edited text itself is not carried: it is with the
    /// summary drafts, and the new page's edit mode opens on it.
    /// </summary>
    public object? CaptureViewState() =>
        IsEditing || IsRenaming ? new CarriedState(IsEditing, IsRenaming ? RenameText : null) : null;

    public void RestoreViewState(object state)
    {
        if (state is not CarriedState carried)
        {
            return;
        }

        if (carried.Renaming is { } text)
        {
            RenameText = text;
            IsRenaming = true;
        }

        if (carried.Editing)
        {
            Resumed = BeginEditAsync();
        }
    }

    /// <summary>Edit mode coming back after a language switch (tests).</summary>
    internal Task Resumed { get; private set; } = Task.CompletedTask;

    partial void OnEditTitleChanged(string value) => RequestDraftSave();

    partial void OnEditBodyChanged(string value) => RequestDraftSave();

    public void Dispose()
    {
        _disposed = true;
        _summaries.Changed -= OnChanged;
        _conversations.ConversationChanged -= OnConversationChanged;
        _conversations.VisibilityChanged -= OnVisibilityChanged;
        _links.Changed -= OnLinksChanged;
    }

    /// <summary>A link changed somewhere (this page, the network): the list follows.</summary>
    private void OnLinksChanged(object? sender, Core.Workspaces.WorkspaceId workspace)
    {
        if (!_disposed)
        {
            _dispatcher.Post(() => _ = Links.ReloadAsync());
        }
    }

    /// <summary>Hands every change to the draft owner, which autosaves it; the page keeps nothing of its own to save.</summary>
    private void RequestDraftSave()
    {
        if (!IsEditing || _loadingEdit)
        {
            return;
        }

        if (_summaries.SetDraft(Node, _draftGeneration, _draftBaseline, EditTitle, EditBody) is { } revision)
        {
            _draftRevision = revision;
        }
        else
        {
            // Saved or discarded on another page since this one opened: this text is not written over that.
            Notice = UiText.DraftStale;
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        try
        {
            Notice = null;
            await operation();
        }
        catch (SummaryRefusedException ex)
        {
            Notice = UiText.SummaryRefused(ex.Reason);
        }
        catch (StorageWriteException)
        {
            // Nothing was stored; what the user typed or chose stays on the page (§9.3).
            Notice = UiText.StoragePaused;
        }

        await _load.Request();
    }

    private void OnChanged(object? sender, ConversationId conversation)
    {
        if (!_disposed && (_detail is null || _detail.Node.Conversation == conversation))
        {
            _reload.Request();
        }
    }

    /// <summary>An answer finished, a question was asked or a branch was made in the source or a covered branch.</summary>
    private void OnConversationChanged(object? sender, ConversationId conversation)
    {
        if (!_disposed && (Volatile.Read(ref _watched) is not { } watched || watched.Contains(conversation)))
        {
            _reload.Request();
        }
    }

    /// <summary>
    /// Archived, restored, deleted or imported: a branch under the source or a covered branch may have come or gone, which a
    /// version with branches counts (§10.10.6). Rare enough to reload for any such version.
    /// </summary>
    private void OnVisibilityChanged(object? sender, IReadOnlyList<ConversationId> conversations)
    {
        // More than the source watched: a version covers branches.
        if (!_disposed && (Volatile.Read(ref _watched) is not { } watched || watched.Count > 1 || conversations.Any(watched.Contains)))
        {
            _reload.Request();
        }
    }

    private async Task LoadAsync()
    {
        var detail = await _summaries.GetAsync(Node, CancellationToken.None);
        if (_disposed)
        {
            return;
        }

        if (_detail?.Node.Current != detail?.Node.Current || _detail?.Node.Pending != detail?.Node.Pending)
        {
            CloseComparison();
        }

        _detail = detail;
        Volatile.Write(ref _watched, detail is null ? [] : detail.Versions.SelectMany(v => v.Branches).Select(b => b.Conversation).Prepend(detail.Node.Conversation).ToHashSet());
        if (detail is null)
        {
            Links.ClosePicker();
            IsMissing = true;
            DisplayName = UiText.SummaryMissing;
            Shown = null;
            History.Clear();
            return;
        }

        DisplayName = detail.Node.DisplayName;
        await Links.ShowAsync(Node, detail.Node.DisplayName);

        var markers = detail.Markers;
        MarkersText = UiText.Markers(markers);
        HasLaterContent = markers.HasLaterContent;
        HasCandidate = detail.Node.Pending is not null;
        // A reload (a read mark, a rename, a naming result) keeps the user's ticks on versions that still exist and can
        // still be ticked (low finding gap-summary-4: they used to vanish a few seconds after opening).
        var ticked = History.Where(h => h.IsSelected).Select(h => h.Id).ToHashSet();
        History.Clear();
        foreach (var version in detail.Versions.OrderByDescending(v => v.Seq))
        {
            var item = new SummaryVersionItem(version, version.Id == detail.Node.Current, version.Id == detail.Node.Pending, detail.ReadState(version.Id).IsRead);
            item.IsSelected = item.CanSelect && ticked.Contains(version.Id);
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SummaryVersionItem.IsSelected))
                {
                    UpdateHasSelectedVersions();
                }
            };
            History.Add(item);
        }

        HistoryHeader = UiText.HistoryHeadingCount(History.Count);
        UpdateHasSelectedVersions();
        var wanted = _showNext ?? _shownId;
        _showNext = null;
        Show(wanted is { } id && detail.Versions.Any(v => v.Id == id) ? id : detail.Node.Current);
    }

    partial void OnShownIsReadChanged(bool value) => UpdateShownMarkers();

    private void UpdateHasSelectedVersions() => HasSelectedVersions = History.Any(h => h.IsSelected && h.CanSelect);

    private void UpdateShownMarkers()
    {
        ShownReadMarker = UiText.ShownReadMarker(ShownIsRead, ShownIsCurrent);
        ShownMarkersText = UiText.ShownMarkers(ShownIsRead, ShownIsCurrent, HasCandidate, HasLaterContent);
    }

    private void Show(SummaryVersionId id)
    {
        if (_detail is not { } detail)
        {
            return;
        }

        var version = detail.Versions.Single(v => v.Id == id);
        if (_shownId != id)
        {
            // A different version starts its own visible time and progress; each version's read state is its own.
            _shownId = id;
            _shownSince = _time.GetTimestamp();
            _reportedProgress = 0;
            _readCheckScheduled = false;
            _keptUnread = false;
            ShownLocator = detail.ReadState(id).Locator;
        }

        ShownIsCurrent = id == detail.Node.Current;
        ShownIsCandidate = id == detail.Node.Pending;
        ShownIsRead = detail.ReadState(id).IsRead;
        UpdateShownMarkers();
        ShownHasLaterContent = detail.HasLaterContent(id);
        LaterContentNote = version.CoversBranches ? UiText.LaterContentNoteWithBranches : UiText.LaterContentNote;
        ShownLabel = UiText.VersionLabel(version, ShownIsCurrent, ShownIsCandidate);
        foreach (var item in History)
        {
            item.IsShown = item.Id == id;
        }

        Shown = version;
    }
}
