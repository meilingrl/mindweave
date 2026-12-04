using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Preferences;
using Mindweave.Application.SummaryNetwork;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Summaries;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.SummaryNetwork;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// The summary network of the current workspace (requirement §7.3–7.4, architecture §11): every conversation as a dot
/// with real lineage, its two views, selection with details, search, show all and zoom. State lives in the workspace's
/// <see cref="SummaryNetworkSession"/>, so the viewport and selection survive reading a summary and coming back. A list
/// of the same conversations stays available for keyboard and screen-reader use.
/// </summary>
public sealed partial class SummaryNetworkHomeViewModel : PageViewModel, IDisposable
{
    private readonly ISummaries _summaries;
    private readonly IConversations _conversations;
    private readonly IWorkbenchNavigator _navigator;
    private readonly SerialRefresh _load;
    private readonly UiThrottle _reload;
    private readonly IRecommendations _recommendations;
    private readonly Application.Preferences.IRecommendationSettings _recommendationSettings;
    private readonly IUiDispatcher _dispatcher;
    private readonly SerialRefresh _recommendationLoad;
    private Dictionary<ConversationId, string> _titles = [];
    private NodeOffer _offer = NodeOffer.Off;
    private NetworkSelection _selection;
    private readonly ISummaryLinks _links;
    private readonly ShareRequests _share;
    private readonly SerialRefresh _linkLoad;
    private IReadOnlyList<SummaryLink> _workspaceLinks = [];
    private bool _linksHidden;
    private bool _linking;
    private bool _linkToolsShown;
    private bool _disposed;

    // Built in place of a page a language switch replaced: its first load is not an opening (review of merge 2, M4).
    private bool _replayed;

    public SummaryNetworkHomeViewModel(
        PageContext context,
        SummaryNetworkSessions sessions,
        ISummaries summaries,
        IConversations conversations,
        IUiDispatcher dispatcher,
        SummaryNetworkDetails details,
        IRecommendations recommendations,
        Application.Preferences.IRecommendationSettings recommendationSettings,
        ISummaryLinks links,
        ILinkSuggestions suggestions,
        ShareRequests share,
        Application.Recaps.IRecaps recaps,
        Application.Preferences.IRecapSettings recapSettings)
        : base(SummaryNetworkHomeRoute.Instance)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(sessions);
        _replayed = context.Replayed;
        _share = share;
        ArgumentNullException.ThrowIfNull(details);
        Details = details;
        Details.PropertyChanged += OnDetailsChanged;
        Workspace = context.Workspace;
        Session = sessions.Get(Workspace.Id);
        _selection = NetworkSelection.Of(Session.Selected);
        _summaries = summaries;
        _conversations = conversations;
        _navigator = context.Navigator;
        _dispatcher = dispatcher;
        _recommendations = recommendations;
        _recommendationSettings = recommendationSettings;
        _load = new SerialRefresh(LoadAsync);
        _recommendationLoad = new SerialRefresh(ReloadRecommendationsAsync);
        _links = links;
        _linkLoad = new SerialRefresh(ReloadLinksAsync);
        Links = new SummaryLinksPanel(links, JumpTo, opens: false);
        Links.PropertyChanged += OnLinksPanelChanged;
        _links.Changed += OnLinksChanged;
        _suggestions = suggestions;
        Suggestions = AttachSuggestions(suggestions);
        _reload = new UiThrottle(dispatcher, TimeSpan.FromMilliseconds(30), () => _ = _load.Request());
        _recaps = recaps;
        _recapLoad = new SerialRefresh(LoadRecapAsync);
        _recaps.Changed += OnRecapsChanged;
        _recapSettings = recapSettings;
        _recapSettings.Changed += OnRecapSettingsChanged;
        _summaries.Changed += OnConversationChanged;
        _conversations.VisibilityChanged += OnVisibilityChanged;

        // Every conversation is a dot: a new one, a new question (its weight) or a new title shows. Only this workspace's
        // conversations reload the page (design session-network §15.3).
        _conversations.ConversationChanged += OnConversationChanged;
        _recommendations.Changed += OnRecommendationsChanged;
        _recommendationSettings.Changed += OnRecommendationSettingsChanged;

        Loaded = _load.Request();
    }

    public Workspace Workspace { get; }

    public SummaryNetworkSession Session { get; }

    /// <summary>"Mindweave" (requirements §4.2).</summary>
    public override string Title => UiText.SummaryNetworkTitle;

    /// <summary>The network shows the world-line timeline (时间线) rather than the spatial view (空间).</summary>
    public bool IsTimeline => Session.IsTimeline;

    internal Task Loaded { get; }

    public ObservableCollection<SummaryListItem> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;

    public IReadOnlyList<NodeView> Nodes { get; private set; } = [];

    public IReadOnlyList<EdgeView> Edges { get; private set; } = [];

    public IReadOnlyList<GroupCaption> Captions { get; private set; } = [];

    /// <summary>
    /// The content links drawn (requirements §10.3.3): quiet dashes between two summaries. Empty while 隐藏关联 is on. Never
    /// part of the layout.
    /// </summary>
    public IReadOnlyList<LinkEdgeView> LinkEdges { get; private set; } = [];

    /// <summary>The selected summary's links with jump, note editing, delete and the "关联到…" picker.</summary>
    public SummaryLinksPanel Links { get; }

    /// <summary>The latest reload of the links after a change (tests).</summary>
    internal Task LinksReloaded { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The workspace has links, or hides them: the toolbar offers 显示关联 / 隐藏关联. It appears as "关联到…" starts waiting
    /// for a click and then stays for this page, so the toolbar never gains a row (moving the canvas) under the pointer
    /// right after the click that makes the first link.
    /// </summary>
    public bool ShowsLinkTools => (_linkToolsShown = _linkToolsShown || _workspaceLinks.Count > 0 || _linksHidden || IsPicking);

    /// <summary>隐藏关联 is on for this workspace (remembered across restarts).</summary>
    public bool LinksHidden => _linksHidden;

    public string ToggleLinksLabel => _linksHidden ? UiText.ShowLinks : UiText.HideLinks;

    /// <summary>The legend explains the link line only while one is drawn.</summary>
    public bool ShowsLinkLegend => LinkEdges.Count > 0 && !IsListView;

    /// <summary>"关联到…" is waiting for a click on another summary (Esc or 取消 leaves it).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickHint), nameof(ShowsLinkTools))]
    [NotifyCanExecuteChangedFor(nameof(CancelPickCommand))]
    public partial bool IsPicking { get; private set; }

    /// <summary>The line above the canvas while picking: what to do, or why the last click did not link.</summary>
    public string PickHint => PickRefusal ?? UiText.LinkPickHint(Selected?.DisplayName ?? string.Empty);

    /// <summary>Why the last click in pick mode made no link (itself, a recommended node, a conversation without a summary, already linked, a refusal).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickHint), nameof(HasPickRefusal))]
    public partial string? PickRefusal { get; private set; }

    public bool HasPickRefusal => PickRefusal is not null;

    /// <summary>The details show the selected summary (not the keyboard picker, which takes their place while open).</summary>
    public bool ShowsDetail => Selected is not null && !Links.IsPickerOpen;

    /// <summary>The keyboard picker of "关联到…" is open in the details' place.</summary>
    public bool ShowsLinkPicker => Selected is not null && Links.IsPickerOpen;

    /// <summary>The details beside the canvas: their width and whether they are folded away (remembered).</summary>
    public SummaryNetworkDetails Details { get; }

    /// <summary>
    /// Folded away they stay hidden, except for what can be done nowhere else and was just asked for: the keyboard picker,
    /// a recommended node clicked, a link suggestion clicked.
    /// </summary>
    public bool ShowsDetails => !IsEmpty && (!Details.IsCollapsed || ShowsLinkPicker || SelectedRecommendation is not null || HighlightedSuggestion is not null);

    /// <summary>Folded away: a button at the canvas's corner brings the details back.</summary>
    public bool ShowsDetailsButton => !IsEmpty && !ShowsDetails;

    /// <summary>The network is drawn (not empty, not the list): its legend and the wheel option are offered.</summary>
    public bool ShowsCanvas => !IsEmpty && !IsListView;

    [RelayCommand]
    private void CollapseDetails() => Details.Collapse(true);

    [RelayCommand]
    private void ExpandDetails() => Details.Collapse(false);

    private void OnDetailsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SummaryNetworkDetails.IsCollapsed))
        {
            OnPropertyChanged(nameof(ShowsDetails));
            OnPropertyChanged(nameof(ShowsDetailsButton));
        }
    }

    /// <summary>
    /// The recommended nodes drawn (requirements §10.3.2): placed beside their basis summaries on every rebuild, never in
    /// the layout. Empty while 隐藏推荐 is on or recommended nodes are turned off.
    /// </summary>
    public IReadOnlyList<RecommendedNodeView> RecommendedNodes { get; private set; } = [];

    /// <summary>The latest reload of the recommended nodes after a change (tests).</summary>
    internal Task RecommendationsReloaded { get; private set; } = Task.CompletedTask;

    /// <summary>The selected recommended node, shown in the details instead of a summary; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowsDetails), nameof(ShowsDetailsButton))]
    public partial RecommendedNodeView? SelectedRecommendation { get; private set; }

    /// <summary>A summary or a recommended node is selected (the hint in the details panel goes).</summary>
    public bool HasSelection => Selected is not null || SelectedRecommendation is not null;

    /// <summary>Recommended nodes are on and the workspace has a summary they could extend: the toolbar offers them.</summary>
    public bool ShowsRecommendationTools => _offer.Enabled && _offer.SummaryCount > 0;

    /// <summary>隐藏推荐 is on for this workspace (remembered).</summary>
    public bool RecommendationsHidden => _offer.Hidden;

    public string ToggleRecommendationsLabel => _offer.Hidden ? UiText.ShowRecommendedNodes : UiText.HideRecommendedNodes;

    /// <summary>The toolbar button's shorter words for <see cref="ToggleRecommendationsLabel"/> (its accessible name).</summary>
    public string ToggleRecommendationsText => _offer.Hidden ? UiText.ShowRecommendedNodesButton : UiText.HideRecommendedNodesButton;

    /// <summary>The legend explains the dashed ring and the dotted line only while some are drawn.</summary>
    public bool ShowsRecommendationLegend => RecommendedNodes.Count > 0 && !IsListView;

    /// <summary>换一批推荐 (or 重试) runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRecommendationBusy), nameof(RecommendationBusyText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshRecommendationsCommand))]
    public partial bool IsRefreshingRecommendations { get; private set; }

    /// <summary>The spinner line: 换一批推荐 runs, or the background prepares while none is drawn yet.</summary>
    public bool ShowsRecommendationBusy => IsRefreshingRecommendations || (_offer.IsPreparing && !_offer.Hidden && RecommendedNodes.Count == 0);

    public string RecommendationBusyText => IsRefreshingRecommendations ? UiText.RefreshingRecommendedNodes : UiText.PreparingRecommendedNodes;

    /// <summary>Why nothing new came: a manual request explains; a background failure says so quietly.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecommendationNote))]
    public partial string? RecommendationNote { get; private set; }

    [ObservableProperty]
    public partial bool RecommendationNoteCanRetry { get; private set; }

    [ObservableProperty]
    public partial bool RecommendationNoteNeedsSettings { get; private set; }

    public bool HasRecommendationNote => RecommendationNote is not null;

    /// <summary>The selected dot and every source up to its exploration's root; empty without a selection.</summary>
    public IReadOnlySet<ConversationId> Trail { get; private set; } = new HashSet<ConversationId>();

    /// <summary>Dots whose short or full name contains the search text, updated as it is typed.</summary>
    public IReadOnlySet<ConversationId> Matches { get; private set; } = new HashSet<ConversationId>();

    // The one map from a summary to its dot (health check C3-4): everything drawn is keyed by conversation, while links,
    // suggestions and recommendations name summaries. Built with the views from the projection.
    private Dictionary<SummaryNodeId, ConversationId> _dotOf = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCanvas))]
    public partial bool IsListView { get; set; }

    [ObservableProperty]
    public partial bool WheelZooms { get; set; } = true;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowsDetail), nameof(ShowsLinkPicker), nameof(PickHint), nameof(ShowsLinksSection), nameof(ShowsDetails), nameof(ShowsDetailsButton))]
    public partial NodeDetail? Selected { get; private set; }

    /// <summary>The details offer links and "关联到…", but not for a dot without a summary.</summary>
    public bool ShowsLinksSection => Selected is not { HasSummary: false };

    /// <summary>The canvas redraws; <c>true</c> when the viewport was reset and should fit everything again.</summary>
    public event EventHandler<bool>? ViewChanged;

    /// <summary>The canvas zooms around its centre by this factor (the + / − buttons).</summary>
    public event EventHandler<double>? ZoomRequested;

    /// <summary>Single click: select and show details. Not reading: the summary's read state does not change.</summary>
    public void Select(ConversationId? node) => Choose(NetworkSelection.Of(node));

    /// <summary>
    /// The one place the selection changes (health check C3-6): what is shown of it, the session's dot, the suggestion's
    /// highlight and whether the details show all follow from <paramref name="value"/>. Any change ends "关联到…", whose
    /// source was the dot selected before. <paramref name="redraw"/> is false when the caller redraws anyway.
    /// </summary>
    private void Choose(NetworkSelection value, bool redraw = true)
    {
        var before = _selection;
        _selection = value;
        IsPicking = false;
        PickRefusal = null;
        Session.Selected = value.DotOrNull;
        Selected = value.DotOrNull is { } id ? Detail(id) : null;
        Trail = TrailOf(value.DotOrNull);
        SelectedRecommendation = value.RecommendationOrNull is { } recommendation ? RecommendedNodes.FirstOrDefault(n => n.Id == recommendation) : null;
        Suggestions.Highlight(value.SuggestionOrNull);
        OnPropertyChanged(nameof(HighlightedSuggestion));
        OnPropertyChanged(nameof(ShowsDetails));
        OnPropertyChanged(nameof(ShowsDetailsButton));
        if (value is NetworkSelection.Dot || before is NetworkSelection.Dot)
        {
            ShowLinksOfSelected();
            if (value.DotOrNull != before.DotOrNull)
            {
                Recap = null;
                LoadRecap();
            }
        }

        if (redraw)
        {
            ViewChanged?.Invoke(this, false);
        }
    }

    /// <summary>"关联到…" on the network: the next click on another summary links it to the selected one (D-018: the hint also offers the keyboard picker).</summary>
    [RelayCommand]
    private void BeginLink()
    {
        if (Selected is null)
        {
            return;
        }

        Links.ClosePicker();
        Links.Notice = null;
        PickRefusal = null;
        IsPicking = true;
    }

    [RelayCommand(CanExecute = nameof(IsPicking))]
    private void CancelPick()
    {
        IsPicking = false;
        PickRefusal = null;
        Links.ReturnFocus();
    }

    /// <summary>从列表选择…: leaves pick mode for the searchable list in the details.</summary>
    [RelayCommand]
    private Task PickFromListAsync()
    {
        IsPicking = false;
        PickRefusal = null;
        return Links.OpenPickerCommand.ExecuteAsync(null);
    }

    /// <summary>A click on a dot in pick mode: links its summary, or says why not (the same summary, none, an already linked one).</summary>
    public async Task PickNodeAsync(ConversationId node)
    {
        if (!IsPicking || _linking || Selected is not { Summary: { } source } selected)
        {
            return;
        }

        var dot = Session.Projection.Nodes.FirstOrDefault(n => n.Conversation == node);
        var name = dot?.DisplayName ?? string.Empty;
        if (node == selected.Conversation)
        {
            PickRefusal = UiText.LinkPickRefusedSelf;
            return;
        }

        // A dot without a summary is a conversation only: there is nothing to link yet.
        if (dot?.Summary is not { } summary)
        {
            PickRefusal = UiText.LinkPickRefusedNoSummary(name);
            return;
        }

        if (_workspaceLinks.Any(l => l.Touches(summary) && l.Touches(source)))
        {
            PickRefusal = UiText.LinkPickRefusedLinked(name);
            return;
        }

        // One link at a time: a second click while this one is written would only be refused as a duplicate.
        _linking = true;
        try
        {
            if (await Links.LinkToAsync(summary, name))
            {
                IsPicking = false;
                PickRefusal = null;
            }
            else
            {
                PickRefusal = Links.Notice;
            }
        }
        finally
        {
            _linking = false;
        }
    }

    /// <summary>A click on a recommended node in pick mode: it is not a summary yet, so it cannot be linked.</summary>
    public void RefusePickOfRecommendation() => PickRefusal = UiText.LinkPickRefusedRecommended;

    /// <summary>显示关联 / 隐藏关联: display only, remembered for the workspace.</summary>
    [RelayCommand]
    private async Task ToggleLinksAsync()
    {
        _linksHidden = !_linksHidden;
        BuildLinkViews();
        BuildSuggestionViews();
        RaiseLinkState();
        ViewChanged?.Invoke(this, false);
        try
        {
            await _links.SetHiddenAsync(Workspace.Id, _linksHidden, CancellationToken.None);
        }
#pragma warning disable CA1031 // Applied for this run already; not remembered this time.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    /// <summary>Jump from a link in the details: the other summary's dot is selected and brought to the centre.</summary>
    private void JumpTo(SummaryNodeId summary)
    {
        if (_dotOf.TryGetValue(summary, out var dot) && Nodes.FirstOrDefault(n => n.Id == dot) is { } target)
        {
            Session.Viewport = new Viewport(target.X, target.Y, Session.Viewport?.Zoom ?? 1);
            Select(target.Id);
        }
    }

    private void ShowLinksOfSelected()
    {
        if (Selected is null)
        {
            IsPicking = false;
            PickRefusal = null;
        }

        LinksReloaded = Links.ShowAsync(Selected?.Summary, Selected?.DisplayName ?? string.Empty);
    }

    private void OnLinksPanelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SummaryLinksPanel.IsPickerOpen))
        {
            OnPropertyChanged(nameof(ShowsDetail));
            OnPropertyChanged(nameof(ShowsLinkPicker));
            OnPropertyChanged(nameof(ShowsDetails));
            OnPropertyChanged(nameof(ShowsDetailsButton));
        }
    }

    private void OnLinksChanged(object? sender, WorkspaceId workspace)
    {
        if (workspace != Workspace.Id || _disposed)
        {
            return;
        }

        _dispatcher.Post(() => LinksReloaded = _linkLoad.Request());
    }

    /// <summary>Reads the workspace's links and whether they are hidden; the views are rebuilt by the caller.</summary>
    private async Task ReadLinksAsync()
    {
        try
        {
            _workspaceLinks = await _links.ListAsync(Workspace.Id, CancellationToken.None);
            _linksHidden = await _links.AreHiddenAsync(Workspace.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // Unreadable links are none: the network works as before.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            _workspaceLinks = [];
        }
    }

    private async Task ReloadLinksAsync()
    {
        await ReadLinksAsync();
        if (_disposed)
        {
            return;
        }

        BuildLinkViews();
        BuildSuggestionViews();
        RefreshListLinks();
        RaiseLinkState();
        await Links.ReloadAsync();
        ViewChanged?.Invoke(this, false);
    }

    private void RaiseLinkState()
    {
        OnPropertyChanged(nameof(ShowsLinkTools));
        OnPropertyChanged(nameof(LinksHidden));
        OnPropertyChanged(nameof(ToggleLinksLabel));
        OnPropertyChanged(nameof(ShowsLinkLegend));
    }

    /// <summary>The link edges between summaries, by their dots, at the dots' positions in the view shown.</summary>
    private void BuildLinkViews()
    {
        var nodes = Nodes.ToDictionary(n => n.Id);
        LinkEdges = _linksHidden
            ? []
            : [.. _workspaceLinks
                .Select(l => (Link: l, A: DrawnDotOf(l.NodeA, nodes), B: DrawnDotOf(l.NodeB, nodes)))
                .Where(e => e.A is not null && e.B is not null)
                .Select(e => new LinkEdgeView(e.Link.Id, e.A!.Id, e.B!.Id, e.A.X, e.A.Y, e.B.X, e.B.Y, e.Link.Note))];
        OnPropertyChanged(nameof(LinkEdges));
        OnPropertyChanged(nameof(ShowsLinkLegend));
    }

    /// <summary>The drawn dot of a summary, or null when it is not drawn.</summary>
    private NodeView? DrawnDotOf(SummaryNodeId summary, Dictionary<ConversationId, NodeView> drawn) =>
        _dotOf.TryGetValue(summary, out var dot) && drawn.TryGetValue(dot, out var view) ? view : null;

    /// <summary>The summary names of the projection, for the list view's "关联：…" lines.</summary>
    private Dictionary<SummaryNodeId, string> SummaryNames() =>
        Session.Projection.Nodes.Where(n => n.Summary is not null).ToDictionary(n => n.Summary!.Value, n => n.DisplayName);

    /// <summary>The list view's "关联：…" line of a dot's summary; empty without a summary or links.</summary>
    private string LinksLineOf(SummaryNodeId? summary, IReadOnlyDictionary<SummaryNodeId, string> names)
    {
        if (summary is not { } node)
        {
            return string.Empty;
        }

        var links = _workspaceLinks.Where(l => l.Touches(node)).Select(l => (names.GetValueOrDefault(l.Other(node)) ?? string.Empty, l.Note, l.Origin == SummaryLinkOrigin.Confirmed)).ToList();
        return links.Count == 0 ? string.Empty : UiText.LinksLine(links);
    }

    private void RefreshListLinks()
    {
        var names = SummaryNames();
        var summaries = Session.Projection.Nodes.ToDictionary(n => n.Conversation, n => n.Summary);
        for (var i = 0; i < Items.Count; i++)
        {
            var line = LinksLineOf(summaries.GetValueOrDefault(Items[i].Node), names);
            if (line != Items[i].Links)
            {
                Items[i] = Items[i] with { Links = line };
            }
        }
    }

    /// <summary>
    /// Single click on a recommended node (or its row in the list view): its question, reason and basis in the details,
    /// with 开始探索 and 忽略. No summary is selected meanwhile; nothing is read.
    /// </summary>
    [RelayCommand]
    public void SelectRecommendation(RecommendedNodeView? node) =>
        Choose(node is null ? NetworkSelection.None : new NetworkSelection.Recommended(node.Id));

    /// <summary>
    /// 开始探索: 新探索 opens with the question in the input, not sent. The root conversation is made only by the first send,
    /// which also uses this recommendation up; no branch source is recorded (a recommendation is not a selection). The
    /// conversation remembers the recommendation, so its first summary is linked to the basis (requirements §10.3.5).
    /// </summary>
    [RelayCommand]
    private void StartExploration()
    {
        if (SelectedRecommendation is { } node)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new NewConversationRoute(node.Id, node.Question, node.Recommendation.Basis)));
        }
    }

    /// <summary>忽略: removed and remembered; its slot stays empty until 换一批推荐 or a higher tier (§10.3.2).</summary>
    [RelayCommand]
    private async Task IgnoreRecommendationAsync()
    {
        if (SelectedRecommendation is not { } node)
        {
            return;
        }

        Choose(NetworkSelection.None);
        _offer = _offer with { Items = [.. _offer.Items.Where(r => r.Id != node.Id)] };
        BuildRecommendationViews();
        ViewChanged?.Invoke(this, false);
        try
        {
            await _recommendations.IgnoreAsync(node.Recommendation, CancellationToken.None);
        }
#pragma warning disable CA1031 // Not remembered this time: the next load shows it again.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }

        await _recommendationLoad.Request();
    }

    /// <summary>换一批推荐: as many new nodes as the tier allows replace the shown ones; the old ones stay until they arrive.</summary>
    [RelayCommand(CanExecute = nameof(CanRefreshRecommendations))]
    private async Task RefreshRecommendationsAsync()
    {
        IsRefreshingRecommendations = true;
        ClearRecommendationNote();
        RecommendationOutcome outcome;
        try
        {
            outcome = await _recommendations.RefreshNodesAsync(Workspace.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // A recommendation is a hint: any failure is said beside it and can be retried.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            outcome = RecommendationOutcome.Refused(RecommendationProblem.Failed);
        }

        if (_disposed)
        {
            IsRefreshingRecommendations = false;
            return;
        }

        await _recommendationLoad.Request();
        IsRefreshingRecommendations = false;
        if (outcome.Problem is { } problem and not RecommendationProblem.Cancelled and not RecommendationProblem.Disabled)
        {
            RecommendationNote = UiText.RecommendedNodesProblemText(problem, outcome.Error);
            RecommendationNoteCanRetry = problem is RecommendationProblem.Failed or RecommendationProblem.Empty or RecommendationProblem.StoragePaused;
            RecommendationNoteNeedsSettings = problem is RecommendationProblem.NotConfigured or RecommendationProblem.Credentials;
        }
    }

    private bool CanRefreshRecommendations() => !IsRefreshingRecommendations && !_offer.Hidden;

    /// <summary>隐藏推荐 / 显示推荐: display only, remembered for the workspace.</summary>
    [RelayCommand]
    private async Task ToggleRecommendationsAsync()
    {
        var hidden = !_offer.Hidden;
        _offer = _offer with { Hidden = hidden };
        if (hidden && _selection is NetworkSelection.Recommended)
        {
            Choose(NetworkSelection.None);
        }

        BuildRecommendationViews();
        RaiseRecommendationState();
        ViewChanged?.Invoke(this, false);
        try
        {
            await _recommendations.SetNodesHiddenAsync(Workspace.Id, hidden, CancellationToken.None);
        }
#pragma warning disable CA1031 // Applied for this run already; not remembered this time.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    [RelayCommand]
    private void OpenSettings() => _navigator.Navigate(new NavigationRequest(MainSection.Settings));

    /// <summary>Double click or "open summary"; a dot without a summary opens its conversation.</summary>
    [RelayCommand]
    private void Open(ConversationId node)
    {
        if (Session.Projection.Nodes.FirstOrDefault(n => n.Conversation == node) is { Summary: { } summary })
        {
            _navigator.Navigate(new NavigationRequest(MainSection.SummaryNetwork, new SummaryRoute(summary)));
            return;
        }

        _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(node)));
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (Selected is { } detail)
        {
            Open(detail.Conversation);
        }
    }

    [RelayCommand]
    private void ReturnToConversation()
    {
        if (Selected is { } detail)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(detail.Conversation)));
        }
    }

    /// <summary>Title search: selects the first match, by the name it shows before any other title, and brings it to the centre.</summary>
    /// <summary>"Share…" on the selected dot: the dialog opens with its exploration ticked (docs/design/sharing.md S1).</summary>
    [RelayCommand]
    private void ShareSelected()
    {
        if (Selected is { } detail)
        {
            _share.Open(Workspace.Id, detail.Conversation);
        }
    }

    [RelayCommand]
    private void Find()
    {
        var text = SearchText.Trim();
        var found = FindMatches();
        if ((Nodes.FirstOrDefault(n => found.Contains(n.Id) && Holds(n.ShortTitle, text)) ?? Nodes.FirstOrDefault(n => found.Contains(n.Id))) is not { } match)
        {
            return;
        }

        Session.Viewport = new Viewport(match.X, match.Y, Session.Viewport?.Zoom ?? 1);
        Select(match.Id);
    }

    /// <summary>Only the viewport changes; no node moves.</summary>
    [RelayCommand]
    private void ShowAll()
    {
        Session.Viewport = null;
        Session.FitAllRequested = true;
        ViewChanged?.Invoke(this, true);
    }

    [RelayCommand]
    private void ZoomIn() => ZoomRequested?.Invoke(this, 1.25);

    [RelayCommand]
    private void ZoomOut() => ZoomRequested?.Invoke(this, 0.8);

    /// <summary>
    /// 空间 | 时间线: the session recomputes every position, the page rebuilds what it draws and fits it into view. The view
    /// already shown is left alone, so clicking its segment again keeps the reader's pan and zoom.
    /// </summary>
    [RelayCommand]
    private void SetViewMode(SummaryNetworkViewMode mode)
    {
        if (mode == Session.ViewMode)
        {
            return;
        }

        Session.SetViewMode(mode);
        BuildViews();
        OnPropertyChanged(nameof(IsTimeline));
        ViewChanged?.Invoke(this, true);
    }

    /// <summary>Puts a dot somewhere until the next layout (tests).</summary>
    internal void PutDotForTests(ConversationId node, double x, double y)
    {
        Session.PutForTests(node, new Application.Storage.NodePosition(x, y));
        BuildViews();
        ViewChanged?.Invoke(this, false);
    }

    partial void OnIsListViewChanged(bool value)
    {
        // The list has no nodes to click: "关联到…" waiting for one ends (the details still offer it, and its keyboard list).
        if (value)
        {
            IsPicking = false;
            PickRefusal = null;
        }

        OnPropertyChanged(nameof(ShowsRecommendationLegend));
        OnPropertyChanged(nameof(ShowsLinkLegend));
        OnPropertyChanged(nameof(ShowsSuggestionLegend));
        OnPropertyChanged(nameof(ShowsSuggestionsInDetails));
    }

    partial void OnSearchTextChanged(string value)
    {
        Matches = FindMatches();
        ViewChanged?.Invoke(this, false);
    }

    private static bool IsMatch(SummaryNetworkNode node, string text) =>
        Holds(node.ShortTitle, text) || Holds(node.DisplayName, text) || node.OtherTitles.Any(title => Holds(title, text));

    private static bool Holds(string title, string text) => title.Contains(text, StringComparison.CurrentCultureIgnoreCase);

    private HashSet<ConversationId> FindMatches()
    {
        var text = SearchText.Trim();
        return text.Length == 0 ? [] : [.. Session.Projection.Nodes.Where(n => Session.Positions.ContainsKey(n.Conversation) && IsMatch(n, text)).Select(n => n.Conversation)];
    }

    /// <summary>The selected dot and its sources, following each dot's parent edge to the top.</summary>
    private HashSet<ConversationId> TrailOf(ConversationId? node)
    {
        var trail = new HashSet<ConversationId>();
        var parents = Nodes.ToDictionary(n => n.Id, n => n.Parent);
        for (var at = node; at is { } id && parents.ContainsKey(id) && trail.Add(id); at = parents[id])
        {
        }

        return trail;
    }

    public void Dispose()
    {
        _disposed = true;
        _summaries.Changed -= OnConversationChanged;
        _conversations.VisibilityChanged -= OnVisibilityChanged;
        _conversations.ConversationChanged -= OnConversationChanged;
        Details.PropertyChanged -= OnDetailsChanged;
        _recommendations.Changed -= OnRecommendationsChanged;
        _recommendationSettings.Changed -= OnRecommendationSettingsChanged;
        _links.Changed -= OnLinksChanged;
        Links.PropertyChanged -= OnLinksPanelChanged;
        _recaps.Changed -= OnRecapsChanged;
        _recapSettings.Changed -= OnRecapSettingsChanged;

        DetachSuggestions();
    }

    /// <summary>Mindweave 推荐节点 or 自动准备推荐 changed in 设置 › 通知与建议 while this page stays open: shown or hidden now, prepared if due.</summary>
    private void OnRecommendationSettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            RecommendationsReloaded = _recommendationLoad.Request();
            _recommendations.SummaryNetworkOpened(Workspace.Id);
        });
    }

    private void OnRecommendationsChanged(object? sender, WorkspaceId workspace)
    {
        if (workspace != Workspace.Id || _disposed)
        {
            return;
        }

        _dispatcher.Post(() => RecommendationsReloaded = _recommendationLoad.Request());
    }

    /// <summary>Reads what the network shows of its recommended nodes; the views are rebuilt by the caller.</summary>
    private async Task ReadOfferAsync()
    {
        try
        {
            _offer = await _recommendations.GetNodesAsync(Workspace.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // Unreadable recommendations are none: the network works as before.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            _offer = NodeOffer.Off;
        }
    }

    private async Task ReloadRecommendationsAsync()
    {
        var before = _offer.Items.Select(r => r.Id).ToList();
        await ReadOfferAsync();
        if (_disposed)
        {
            return;
        }

        // New nodes answer whatever was said before.
        if (_offer.Items.Count > 0 && !IsRefreshingRecommendations && !_offer.Items.Select(r => r.Id).SequenceEqual(before))
        {
            ClearRecommendationNote();
        }

        BuildRecommendationViews();
        RaiseRecommendationState();
        ViewChanged?.Invoke(this, false);
    }

    private void RaiseRecommendationState()
    {
        // A background failure is mentioned quietly, unless the user's own request already said something.
        if (_offer.Failure is not null && !_offer.Hidden && ShowsRecommendationTools)
        {
            if (RecommendationNote is null && !IsRefreshingRecommendations)
            {
                RecommendationNote = UiText.RecommendedNodesQuietFailure;
                RecommendationNoteCanRetry = true;
                RecommendationNoteNeedsSettings = false;
            }
        }
        else if (RecommendationNote == UiText.RecommendedNodesQuietFailure || !ShowsRecommendationTools)
        {
            // Turned off (or nothing left to extend): nothing about recommendations is said any more.
            ClearRecommendationNote();
        }

        OnPropertyChanged(nameof(ShowsRecommendationTools));
        OnPropertyChanged(nameof(RecommendationsHidden));
        OnPropertyChanged(nameof(ToggleRecommendationsLabel));
        OnPropertyChanged(nameof(ToggleRecommendationsText));
        OnPropertyChanged(nameof(ShowsRecommendationLegend));
        OnPropertyChanged(nameof(ShowsRecommendationBusy));
        OnPropertyChanged(nameof(RecommendationBusyText));
        RefreshRecommendationsCommand.NotifyCanExecuteChanged();
    }

    private void ClearRecommendationNote()
    {
        RecommendationNote = null;
        RecommendationNoteCanRetry = false;
        RecommendationNoteNeedsSettings = false;
    }

    /// <summary>
    /// The recommended nodes beside their basis summaries in the view shown, clear of every dot, caption and each other.
    /// Recomputed, never stored.
    /// </summary>
    private void BuildRecommendationViews()
    {
        var nodes = Nodes.ToDictionary(n => n.Id);
        var items = _offer.Hidden ? [] : _offer.Items
            .Select(r => (Recommendation: r, Basis: r.Basis is { } b ? DrawnDotOf(b, nodes) : null))
            .Where(r => r.Basis is not null)
            .ToList();
        var obstacles = SummaryNetworkObstacles.Of(Nodes, Captions, IsTimeline);

        var labels = items.Select(r => RecommendedLabel(r.Recommendation.Question)).ToList();
        var widths = labels.Select(RecommendedLabelWidth).ToList();
        var places = RecommendationPlacement.Place(obstacles, [.. items.Select((r, i) => (r.Basis!.X, r.Basis.Y, widths[i]))]);
        List<RecommendedNodeView> built = [.. items.Select((r, i) =>
            new RecommendedNodeView(r.Recommendation, r.Basis!.Id, r.Recommendation.BasisName ?? r.Basis.DisplayName, places[i].X, places[i].Y, r.Basis.X, r.Basis.Y, labels[i], widths[i]))];

        // Unchanged (a reload for another reason): the same list stays, so the list view keeps its rows and their focus.
        if (!built.SequenceEqual(RecommendedNodes))
        {
            RecommendedNodes = built;
            OnPropertyChanged(nameof(RecommendedNodes));
            OnPropertyChanged(nameof(ShowsRecommendationLegend));
        }

        if (_selection.RecommendationOrNull is { } selected)
        {
            // The kept view follows the rebuilt node; a node gone from the offer is no longer selected.
            if (RecommendedNodes.FirstOrDefault(n => n.Id == selected) is { } again)
            {
                SelectedRecommendation = again;
            }
            else
            {
                Choose(NetworkSelection.None, redraw: false);
            }
        }
    }

    /// <summary>The question as drawn beside the node: its first <see cref="UiText.RecommendedNodeLabelLength"/> characters.</summary>
    internal static string RecommendedLabel(string question) => ConversationRules.Shorten(question, UiText.RecommendedNodeLabelLength);

    /// <summary>The room the label needs: the "推荐" tag (with its frame) and the question after it.</summary>
    internal static double RecommendedLabelWidth(string label) => SummaryNetworkLayout.LabelWidth(UiText.RecommendedTag) + RecommendedTagExtra + SummaryNetworkLayout.LabelWidth(label);

    /// <summary>The tag's frame and the gap after it, in canvas units.</summary>
    internal const double RecommendedTagExtra = 14;

    /// <summary>
    /// Whether a conversation belongs to this page's workspace, as far as known: every conversation listed at the last load,
    /// and each other one once it has been looked up. A conversation never moves to another workspace; only import can bring a deleted one back in another.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ConversationId, bool> _ours = new();

    /// <summary>
    /// A conversation or its summary changed: reload only for one of this workspace's (any other workspace's page stays as
    /// it is). A conversation the page has not seen is looked up once.
    /// </summary>
    private void OnConversationChanged(object? sender, ConversationId e)
    {
        if (_disposed)
        {
            return;
        }

        if (_ours.TryGetValue(e, out var ours))
        {
            if (ours)
            {
                _reload.Request();
            }

            return;
        }

        if (_looking.TryAdd(e, 0))
        {
            _ = LearnWorkspaceAsync(e);
        }
    }

    /// <summary>Conversations being looked up, so a burst of changes to one starts one lookup.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ConversationId, byte> _looking = new();

    /// <summary>
    /// Looks up the workspace of a conversation the page has not seen (a new one, or another workspace's) and reloads if
    /// it is this one. One that no longer exists counts as another workspace's: its deletion reloads through visibility.
    /// </summary>
    private async Task LearnWorkspaceAsync(ConversationId conversation)
    {
        try
        {
            var workspace = await _conversations.WorkspaceOfAsync(conversation, CancellationToken.None);
            var ours = workspace == Workspace.Id;
            _ours[conversation] = ours;
            if (ours && !_disposed)
            {
                _reload.Request();
            }
        }
#pragma warning disable CA1031 // Fire-and-forget from an event handler: on failure the page just reloads, as it did before the filter.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            if (!_disposed)
            {
                _reload.Request();
            }
        }
        finally
        {
            _looking.TryRemove(conversation, out _);
        }
    }

    /// <summary>A source was archived, restored or deleted: its node's "source archived" marker may have changed.</summary>
    private void OnVisibilityChanged(object? sender, IReadOnlyList<ConversationId> e)
    {
        if (_disposed)
        {
            return;
        }

        // Only when one of them may be this workspace's: all known to be another's leaves the page as it is.
        if (e.Count == 0 || e.Any(id => !_ours.TryGetValue(id, out var ours) || ours))
        {
            _reload.Request();
            return;
        }

        // Another workspace's when they were last looked up. One deleted there can be back in this one by import: it is
        // looked up again (one stands for all, which are of one workspace), and the page stays as it is if it is not.
        foreach (var id in e)
        {
            _ours.TryRemove(id, out _);
        }

        if (_looking.TryAdd(e[0], 0))
        {
            _ = LearnWorkspaceAsync(e[0]);
        }
    }

    /// <summary>Loads so far (tests: a change in another workspace must not reload this page).</summary>
    internal int Loads => Volatile.Read(ref _loads);

    private int _loads;

    /// <summary>Whether the page has settled which workspace a conversation belongs to (tests).</summary>
    internal bool Knows(ConversationId conversation) => _ours.ContainsKey(conversation);

    private async Task LoadAsync()
    {
        Interlocked.Increment(ref _loads);
        await Session.LoadAsync(CancellationToken.None);
        var conversations = await _conversations.ListAsync(Workspace.Id, CancellationToken.None);
        if (_disposed)
        {
            return;
        }

        _titles = conversations.ToDictionary(c => c.Conversation.Id, c => UiText.ConversationTitle(c.Conversation, c.FirstQuestion, c.Quote));
        foreach (var listed in conversations)
        {
            _ours[listed.Conversation.Id] = true;
        }

        await ReadLinksAsync();
        await ReadOfferAsync();
        if (_disposed)
        {
            return;
        }

        // Only summaries count: most dots are conversations without one.
        Suggestions.SetSummaryCount(Session.Projection.Nodes.Count(n => n.HasSummary));
        await Suggestions.ReloadAsync();
        if (_disposed)
        {
            return;
        }

        BuildViews();
        Session.ReopenIfStillOpening();
        RaiseRecommendationState();
        RaiseLinkState();
        Items.Clear();
        var names = SummaryNames();
        foreach (var node in Session.Projection.Nodes)
        {
            // A dot without a summary has no markers: it is a conversation, never read or unread.
            if (!node.HasSummary)
            {
                Items.Add(new SummaryListItem(node.Conversation, false, node.DisplayName, string.Empty, false, Other: node.IsUnexplored ? UiText.NotExplored : string.Empty));
                continue;
            }

            var markers = string.Join(" · ", new[] { UiText.Markers(node.Markers), node.SourceArchived ? UiText.SourceArchived : string.Empty }.Where(m => m.Length > 0));
            var other = string.Join(" · ", new[] { node.Markers.HasLaterContent ? UiText.MarkerLater : string.Empty, node.SourceArchived ? UiText.SourceArchived : string.Empty }.Where(m => m.Length > 0));
            Items.Add(new SummaryListItem(node.Conversation, true, node.DisplayName, markers, markers.Length > 0, node.Markers.Unread, node.Markers.HasCandidate, other) { Links = LinksLineOf(node.Summary, names) });
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowsDetails));
        OnPropertyChanged(nameof(ShowsDetailsButton));
        OnPropertyChanged(nameof(ShowsCanvas));
        OnPropertyChanged(nameof(IsTimeline));
        Selected = _selection.DotOrNull is { } selected ? Detail(selected) : null;
        Trail = TrailOf(Selected?.Conversation);
        ShowLinksOfSelected();
        LoadRecap();
        Matches = FindMatches();
        ViewChanged?.Invoke(this, Session.Viewport is null);

        // Opened, or its conversations changed: the recommendations look whether §10.3.2 asks for new ones. A page that
        // replaces one after a language switch was not opened; its first load tells nothing.
        if (_replayed)
        {
            _replayed = false;
            return;
        }

        _recommendations.SummaryNetworkOpened(Workspace.Id);
    }

    /// <summary>The legend's line for hollow dots, only while there are any.</summary>
    [ObservableProperty]
    public partial bool ShowsUnexploredLegend { get; private set; }

    private void BuildViews()
    {
        var positions = Session.Positions;
        _dotOf = Session.Projection.Nodes.Where(n => n.Summary is not null).ToDictionary(n => n.Summary!.Value, n => n.Conversation);

        // A node hangs from its branch parent; the time thread between explorations is not a source.
        var parents = SummaryNetworkSession.BranchParents(Session.Projection);
        var timeline = Session.IsTimeline;

        // In the spatial view the layout also placed each label and wrapped it.
        var placed = Session.SpatialLabels;
        var dated = placed.Count > 0 ? Session.DayStarts.ToHashSet() : [];
        Nodes = [.. Session.Projection.Nodes.Where(n => positions.ContainsKey(n.Conversation)).Select(n => new NodeView(
            n.Conversation, n.ShortTitle, n.DisplayName, positions[n.Conversation].X, positions[n.Conversation].Y, n.Markers.Unread, n.Markers.HasCandidate, SummaryNetworkLayout.LabelWidth(SummaryNetworkLayout.Label(n.ShortTitle, n.Markers.HasCandidate)),
            n.HasSummary, parents.TryGetValue(n.Conversation, out var parent) && positions.ContainsKey(parent) ? parent : null, n.Conversation == n.Root, n.Weight, n.CreatedAt,
            placed.GetValueOrDefault(n.Conversation), dated.Contains(n.Conversation)) { Unexplored = n.IsUnexplored, HasOpenQuestions = n.HasOpenQuestions, OpenMark = n.HasOpenQuestions ? Session.OpenMark : OpenQuestionMark.None })];
        ShowsUnexploredLegend = Nodes.Any(n => n.Unexplored);
        ShowsOpenQuestionsLegend = Nodes.Any(n => n.HasOpenQuestions);
        OpenMark = Session.OpenMark;
        Edges = [.. Session.Projection.Edges.Where(e => positions.ContainsKey(e.From) && positions.ContainsKey(e.To)).Select(e => new EdgeView(
            e.From, e.To, positions[e.From].X, positions[e.From].Y, positions[e.To].X, positions[e.To].Y, e.Kind,
            timeline && e.Kind == SummaryNetworkEdgeKind.Branch && positions[e.From].Y != positions[e.To].Y))];
        // The root that starts a new day is dated, on the timeline above it and in the spatial view beside it.
        Captions = DayCaptions();
        Trail = TrailOf(Session.Selected);
        BuildLinkViews();
        BuildSuggestionViews();
        BuildRecommendationViews();
    }

    /// <summary>The captions: the local day over the first exploration of each day ("11月20日").</summary>
    private List<GroupCaption> DayCaptions()
    {
        var today = SummaryNetworkSession.LocalDay(DateTimeOffset.Now);
        var nodes = Session.Projection.Nodes.ToDictionary(n => n.Conversation);
        return [.. Session.DayStarts.Where(id => Session.Positions.ContainsKey(id) && nodes.ContainsKey(id)).Select(id =>
            new GroupCaption(UiText.DayLabel(SummaryNetworkSession.LocalDay(nodes[id].CreatedAt), today), id, [id]))];
    }

    private NodeDetail? Detail(ConversationId id)
    {
        if (Session.Projection.Nodes.FirstOrDefault(n => n.Conversation == id) is not { } node)
        {
            return null;
        }

        var steps = PathOf(node);

        // A dot without a summary is headed by its conversation's name (as in the sidebar), never its question; a summary keeps its own.
        return new NodeDetail(
            node.Conversation,
            node.Summary,
            node.DisplayName,
            node.ShortTitle,
            node.HasSummary ? UiText.Markers(node.Markers) : string.Empty,
            UiText.NodeSource(_titles.GetValueOrDefault(node.Conversation) ?? UiText.NewConversation, node.SourceArchived),
            UiText.ConversationStarted(node.CreatedAt),
            node.Markers.Unread,
            node.Markers.HasCandidate,
            node.SourceArchived,
            UiText.SourcePath([.. steps.Select(step => step.Text)]),
            steps,
            node.FirstQuestion,
            node.Markers.HasLaterContent)
        {
            Unexplored = node.IsUnexplored,
            Received = node.Import is { } import ? UiText.ReceivedFrom(import.Title, import.At) : null,
        };
    }

    /// <summary>
    /// Every conversation from the exploration's root to this node, root first: summarized ones by short name, the
    /// unsummarized ones by title and marked, also when no summarized ancestor exists at all.
    /// </summary>
    private List<PathStep> PathOf(SummaryNetworkNode node)
    {
        // Every conversation is a dot; only those with a summary count as summarized here.
        var summarized = Session.Projection.Nodes.Where(n => n.HasSummary).ToDictionary(n => n.Conversation, n => n.ShortTitle);
        var chain = node.Ancestors.Append(node.Conversation).ToList();
        return [.. chain.Select((conversation, i) => summarized.TryGetValue(conversation, out var shortTitle)
            ? new PathStep(shortTitle, true, i == 0)
            : new PathStep(_titles.GetValueOrDefault(conversation) ?? UiText.NewConversation, false, i == 0))];
    }
}
