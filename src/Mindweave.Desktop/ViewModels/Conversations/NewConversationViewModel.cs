using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recommendations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// Composing the first question. No conversation exists until it is sent, so abandoned drafts never leave
/// empty conversations behind. Under the input, up to three recommended questions (requirements §10.3.1, 2026-11-12):
/// the first also as a placeholder in the empty input; clicking one, or Tab on the placeholder, only fills the input.
/// A question sent after being filled in from one (edited or not) uses it up. Branch conversations never come here.
/// </summary>
public sealed partial class NewConversationViewModel : PageViewModel, IDisposable, IAttachmentViewerHost, ICarriesViewState
{
    private readonly WorkspaceId _workspace;
    private readonly IMenuNavigator _menu;
    private readonly IRecommendations? _recommendations;
    private readonly IUiDispatcher? _dispatcher;
    private readonly Application.Preferences.IRecommendationSettings? _settings;
    private RecommendedQuestionViewModel? _source;
    private StartingRecommendation? _node;
    private int _loads;

    // Questions removed by 不感兴趣 whose ignoring is not stored yet: a load that read them before it was stays without them.
    private readonly HashSet<RecommendationId> _ignoring = [];
    private bool _autoPrepares = true;
    private bool _disposed;
    private readonly Application.Reading.IReadingState? _reading;
    private bool _draftLoaded;

    public NewConversationViewModel(
        WorkspaceId workspace,
        IConversations conversations,
        IContentNavigator content,
        IMenuNavigator menu,
        IRecommendations? recommendations = null,
        IUiDispatcher? dispatcher = null,
        NewConversationRoute? route = null,
        Application.Preferences.IRecommendationSettings? settings = null,
        Application.Reading.IReadingState? reading = null,
        Application.Models.IModelSettings? models = null,
        Application.Resources.IResources? resources = null,
        WebSearchSwitch? webSearch = null,
        bool replayed = false)
        : base(route ?? NewConversationRoute.Instance)
    {
        ModelNote = models is null ? null : new ModelConnectionNote(models, conversations, dispatcher);
        _reading = reading;
        _workspace = workspace;
        _menu = menu;
        _recommendations = recommendations;
        _dispatcher = dispatcher;
        // The page's attachments are kept with its own draft, per workspace (architecture §15.2).
        var attachments = resources is null || models is null
            ? null
            : new ComposerAttachmentServices(resources, models, () => Application.Storage.DraftSlot.NewExploration(workspace));
        Composer = new Composer(
            async (text, attached) =>
        {
            var source = _source;
            var node = _node;

            // Remembered by the conversation (requirements §10.3.5): its first summary is linked to the basis summary.
            var from = source is not null ? StartingRecommendation.From(source.Recommendation) : node;
            var outcome = await conversations.StartAsync(workspace, text, attached, from, webSearch?.Options, CancellationToken.None);
            if (outcome.Accepted)
            {
                // Sent: the question is in the new conversation now (the page is replaced before its box is cleared).
                _reading?.SetNewDraft(workspace, string.Empty);

                if (source is not null)
                {
                    Marking = MarkUsedAsync(source.Recommendation);
                }
                else if (node is not null)
                {
                    // Explored from a recommended node: it leaves the network now (§10.3.2); no branch source is made.
                    Marking = MarkNodeUsedAsync(node.Recommendation);
                }

                content.Replace(this, new ConversationRoute(outcome.Conversation));
            }

            return outcome;
        },
            attachments)
        {
            WebSearch = webSearch,
            ModelPicker = models is null ? null : new ModelPicker(models, dispatcher),
        };
        if (attachments is not null)
        {
            _ = PrepareAttachmentsAsync();
            _conversationsForModel = conversations;
            conversations.ModelChanged += OnModelChanged;
        }

        // From a recommended node: its question waits in the input, unsent; no conversation exists until it is sent.
        if (route is { From: { } from, Question: { } question })
        {
            _node = new StartingRecommendation(from, RecommendationKind.Node, route.Basis);
            Composer.Text = question;
        }

        Composer.PropertyChanged += OnComposerChanged;

        // The unsent first question is kept per workspace (health check 2026-11-12, requirements-3): it survives going
        // back, opening the page again and a restart. A question brought from a recommended node replaces it.
        DraftLoaded = reading is null ? Task.CompletedTask : LoadDraftAsync(route is { Question: not null });
        if (recommendations is not null)
        {
            recommendations.Changed += OnRecommendationsChanged;

            // The page stays in its section while the reader is elsewhere (设置 included): a changed choice applies to it.
            _settings = settings;
            if (settings is not null)
            {
                settings.Changed += OnSettingsChanged;
            }

            Loaded = LoadAsync();

            // Opening 新探索 may prepare questions (a paid request). A page built in place of one a language switch
            // replaced was not opened again (review of merge 2, M4).
            if (!replayed)
            {
                recommendations.NewExplorationOpened(workspace);
            }
        }
    }

    public Composer Composer { get; }

    public AttachmentViewer AttachmentViewer => Composer.Viewer;

    /// <summary>Shown while no model is connected (2026-11-17); its action is <see cref="OpenSettingsCommand"/>.</summary>
    public ModelConnectionNote? ModelNote { get; }

    public override string Title => UiText.NewConversation;

    /// <summary>The recommended questions shown under the input, in order; the first is also the placeholder.</summary>
    public ObservableCollection<RecommendedQuestionViewModel> Recommendations { get; } = [];

    /// <summary>The stored draft is in the box (tests).</summary>
    public Task DraftLoaded { get; }

    /// <summary>
    /// Opened from a recommended node, the page puts the node's question in the input when it is built, over the draft;
    /// what the reader made of it since is carried over a language switch. Otherwise the draft is with its service. The
    /// web search position chosen beside the composer is carried too (review of merge 2, M3).
    /// </summary>
    public object? CaptureViewState()
    {
        var text = Route is NewConversationRoute { Question: not null } ? Composer.Text : null;
        var webSearch = Composer.WebSearch?.Chosen;
        return text is null && webSearch is null ? null : new CarriedState(text, webSearch);
    }

    public void RestoreViewState(object state)
    {
        if (state is not CarriedState carried)
        {
            return;
        }

        if (carried.Text is { } text)
        {
            Composer.Text = text;
        }

        if (carried.WebSearch is { } mode)
        {
            Composer.WebSearch?.Restore(mode);
        }
    }

    private sealed record CarriedState(string? Text, Mindweave.Core.Runs.WebSearchMode? WebSearch);

    /// <summary>The first load of the recommendations (tests).</summary>
    public Task Loaded { get; } = Task.CompletedTask;

    /// <summary>The latest reload after a change (tests).</summary>
    public Task Reloaded { get; private set; } = Task.CompletedTask;

    /// <summary>Marking the recommendation a sent question came from as used (tests).</summary>
    public Task Marking { get; private set; } = Task.CompletedTask;

    /// <summary>Recommended questions are on, and the workspace has titles or summaries to draw on.</summary>
    [ObservableProperty]
    public partial bool ShowsRecommendations { get; private set; }

    /// <summary>A background request for them runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBusyLine), nameof(BusyText), nameof(ShowsEmptyHint))]
    public partial bool IsPreparing { get; private set; }

    /// <summary>换一批 (or 重试) runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBusyLine), nameof(BusyText), nameof(ShowsEmptyHint))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; private set; }

    /// <summary>Why nothing new came: a manual request explains; a background failure says so quietly.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(ShowsEmptyHint))]
    public partial string? Note { get; private set; }

    [ObservableProperty]
    public partial bool NoteCanRetry { get; private set; }

    [ObservableProperty]
    public partial bool NoteNeedsSettings { get; private set; }

    public bool HasNote => Note is not null;

    /// <summary>The spinner line: 换一批 runs, or the background prepares while nothing is shown yet.</summary>
    public bool ShowsBusyLine => IsRefreshing || (IsPreparing && Recommendations.Count == 0);

    public string BusyText => IsRefreshing ? UiText.RefreshingRecommendations : UiText.PreparingRecommendations;

    /// <summary>
    /// Nothing to show, nothing running, nothing to explain, and nothing will come by itself (自动准备推荐 off): how to get
    /// some. With it on, the background is about to look, and the line would only flash.
    /// </summary>
    public bool ShowsEmptyHint => Recommendations.Count == 0 && !IsRefreshing && !IsPreparing && Note is null && !_autoPrepares;

    /// <summary>A question's row removed itself by 不感兴趣 at this index (the view moves the focus on).</summary>
    public event EventHandler<int>? Ignored;

    /// <summary>换一批: asks for new questions now; the old ones stay until new ones arrive.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (_recommendations is null)
        {
            return;
        }

        IsRefreshing = true;
        ClearNote();
        RecommendationOutcome outcome;
        try
        {
            outcome = await _recommendations.RefreshQuestionsAsync(_workspace, CancellationToken.None);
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
            IsRefreshing = false;
            return;
        }

        // The new ones are shown before the line saying they are coming goes, so the old ones never show alone in between.
        await ReloadAsync();
        IsRefreshing = false;
        if (outcome.Problem is { } problem and not RecommendationProblem.Cancelled and not RecommendationProblem.Disabled)
        {
            Note = UiText.RecommendationProblemText(problem, outcome.Error);
            NoteCanRetry = problem is RecommendationProblem.Failed or RecommendationProblem.Empty or RecommendationProblem.StoragePaused;
            NoteNeedsSettings = problem is RecommendationProblem.NotConfigured or RecommendationProblem.Credentials;
        }
    }

    private bool CanRefresh() => !IsRefreshing;

    [RelayCommand]
    private void OpenSettings() => _menu.Navigate(new NavigationRequest(MainSection.Settings));

    /// <summary>Click or Enter on a question: it goes into the input, not sent.</summary>
    internal void Fill(RecommendedQuestionViewModel item)
    {
        _source = item;
        _node = null;
        Composer.Fill(item.Question);
    }

    internal async Task IgnoreAsync(RecommendedQuestionViewModel item)
    {
        var index = Recommendations.IndexOf(item);
        if (index < 0 || _recommendations is null)
        {
            return;
        }

        _ignoring.Add(item.Recommendation.Id);
        Recommendations.RemoveAt(index);
        if (ReferenceEquals(_source, item))
        {
            _source = null;
        }

        SyncGhost();
        RaiseListChanged();
        Ignored?.Invoke(this, index);
        try
        {
            await _recommendations.IgnoreAsync(item.Recommendation, CancellationToken.None);
        }
#pragma warning disable CA1031 // Not remembered this time: the next load shows it again.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }

        // Stored (or not, and then shown again): from here on a load reads it as it is.
        _ignoring.Remove(item.Recommendation.Id);
        await ReloadAsync();
    }

    public void Dispose()
    {
        _disposed = true;
        if (_conversationsForModel is not null)
        {
            _conversationsForModel.ModelChanged -= OnModelChanged;
        }

        ModelNote?.Dispose();
        Composer.WebSearch?.Dispose();
        Composer.ModelPicker?.Dispose();
        Composer.PropertyChanged -= OnComposerChanged;
        if (_recommendations is not null)
        {
            _recommendations.Changed -= OnRecommendationsChanged;
        }

        if (_settings is not null)
        {
            _settings.Changed -= OnSettingsChanged;
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => OnRecommendationsChanged(sender, _workspace);

    private async Task MarkUsedAsync(Recommendation recommendation)
    {
        try
        {
            await _recommendations!.MarkUsedAsync(recommendation, CancellationToken.None);
        }
#pragma warning disable CA1031 // A hint: if it cannot be marked, it is offered again; the question was sent either way.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    private async Task MarkNodeUsedAsync(RecommendationId id)
    {
        try
        {
            await _recommendations!.MarkUsedAsync(_workspace, id, CancellationToken.None);
        }
#pragma warning disable CA1031 // A hint: if it cannot be marked, it stays in the network; the question was sent either way.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }

    private void OnRecommendationsChanged(object? sender, WorkspaceId workspace)
    {
        if (workspace != _workspace || _disposed)
        {
            return;
        }

        if (_dispatcher is null)
        {
            Reloaded = ReloadAsync();
        }
        else
        {
            _dispatcher.Post(() => Reloaded = ReloadAsync());
        }
    }

    /// <summary>
    /// The input says which recommendation a question would come from: one put there (or typed exactly), kept while it
    /// is edited, and forgotten once the input is empty again.
    /// </summary>
    private readonly IConversations? _conversationsForModel;

    /// <summary>A changed model may see images or not: 图片 follows it. Raised on any thread.</summary>
    private void OnModelChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null)
        {
            _ = Composer.RefreshCapabilitiesAsync();
        }
        else
        {
            _dispatcher.Post(() => _ = Composer.RefreshCapabilitiesAsync());
        }
    }

    /// <summary>Whether 图片 is offered, and the attachments of the page's draft (they survive a restart).</summary>
    private async Task PrepareAttachmentsAsync()
    {
        await Composer.RefreshCapabilitiesAsync();
        await Composer.LoadDraftAttachmentsAsync();
    }

    private async Task LoadDraftAsync(bool fromNode)
    {
        if (fromNode)
        {
            _draftLoaded = true;
            _reading!.SetNewDraft(_workspace, Composer.Text);
            return;
        }

        var stored = await _reading!.GetNewDraftAsync(_workspace, CancellationToken.None);

        _draftLoaded = true;
        if (_disposed)
        {
            return;
        }

        // Typed meanwhile: what was typed is the draft, and is stored as such (review 2026-11-13).
        if (Composer.Text.Length == 0)
        {
            Composer.Text = stored;
        }
        else if (Composer.Text != stored)
        {
            _reading!.SetNewDraft(_workspace, Composer.Text);
        }
    }

    private void OnComposerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Composer.Text))
        {
            return;
        }

        if (_draftLoaded && !_disposed)
        {
            _reading?.SetNewDraft(_workspace, Composer.Text);
        }

        var text = Composer.Text;
        if (string.IsNullOrEmpty(text))
        {
            _source = null;
            _node = null;
        }
        else if (Recommendations.FirstOrDefault(r => r.Question == text) is { } match)
        {
            _source = match;
        }
    }

    private Task LoadAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        if (_recommendations is null || _disposed)
        {
            return;
        }

        var load = ++_loads;
        QuestionOffer offer;
        try
        {
            offer = await _recommendations.GetQuestionsAsync(_workspace, CancellationToken.None);
        }
#pragma warning disable CA1031 // Unreadable recommendations are none: the page works as before.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            return;
        }

        // Only the newest load applies (a slower earlier one must not bring back what was removed meanwhile).
        if (load != _loads || _disposed)
        {
            return;
        }

        ShowsRecommendations = offer.Enabled && offer.HasContent;
        _autoPrepares = offer.AutoPrepares;
        IsPreparing = offer.IsPreparing;
        if (!offer.Enabled)
        {
            Recommendations.Clear();
        }
        else if (offer.Items.Where(i => !_ignoring.Contains(i.Id)).ToList() is var items
            && !items.Select(i => i.Id).SequenceEqual(Recommendations.Select(r => r.Recommendation.Id)))
        {
            // A load that read a question before its 不感兴趣 was stored must not bring it back (nor rebuild the rows,
            // which takes the keyboard focus the removal just moved to the next one).
            Recommendations.Clear();
            foreach (var item in items)
            {
                Recommendations.Add(new RecommendedQuestionViewModel(this, item));
            }

            // New questions answer whatever was said before.
            if (Recommendations.Count > 0 && !IsRefreshing)
            {
                ClearNote();
            }
        }

        if (_source is not null && Recommendations.FirstOrDefault(r => r.Recommendation.Id == _source.Recommendation.Id) is { } same)
        {
            _source = same;
        }

        // A background failure is mentioned quietly, unless the user's own request already said something.
        if (offer.Failure is not null)
        {
            if (Note is null && !IsRefreshing)
            {
                Note = UiText.RecommendationsQuietFailure;
                NoteCanRetry = true;
                NoteNeedsSettings = false;
            }
        }
        else if (Note == UiText.RecommendationsQuietFailure)
        {
            ClearNote();
        }

        SyncGhost();
        RaiseListChanged();
    }

    private void ClearNote()
    {
        Note = null;
        NoteCanRetry = false;
        NoteNeedsSettings = false;
    }

    /// <summary>The first question still shown is the placeholder.</summary>
    private void SyncGhost()
    {
        var first = Recommendations.Count > 0 ? Recommendations[0].Question : null;
        if (Composer.GhostSuggestions is not [var current] || current != first)
        {
            Composer.GhostSuggestions = first is null ? null : [first];
        }
    }

    private void RaiseListChanged()
    {
        OnPropertyChanged(nameof(ShowsBusyLine));
        OnPropertyChanged(nameof(ShowsEmptyHint));
    }
}

/// <summary>One recommended question under the input.</summary>
public sealed partial class RecommendedQuestionViewModel(NewConversationViewModel page, Recommendation recommendation) : ViewModelBase
{
    public Recommendation Recommendation { get; } = recommendation ?? throw new ArgumentNullException(nameof(recommendation));

    public string Question => Recommendation.Question;

    /// <summary>"延伸自：…" when the question extends a summary; null otherwise.</summary>
    public string? BasisText => Recommendation.BasisName is { } name ? UiText.ExtendsFrom(name) : null;

    public bool HasBasis => BasisText is not null;

    /// <summary>The reason the model gave, as a tooltip.</summary>
    public string? Reason => Recommendation.Reason;

    public string AutomationName => UiText.RecommendedQuestionName(Question, Recommendation.BasisName);

    public string IgnoreName => UiText.IgnoreRecommendationName(Question);

    [RelayCommand]
    private void Fill() => page.Fill(this);

    [RelayCommand]
    private Task IgnoreAsync() => page.IgnoreAsync(this);
}
