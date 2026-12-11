using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recaps;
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
/// Above them, up to three questions left open of the workspace's recaps (requirements §10.10.3, R4): a click opens that
/// question's own conversation with it in the input, unsent.
/// </summary>
public sealed partial class NewConversationViewModel : PageViewModel, IDisposable, IAttachmentViewerHost, ICarriesViewState
{
    private readonly WorkspaceId _workspace;
    private readonly IMenuNavigator _menu;
    private readonly IRecommendations _recommendations;
    private readonly IUiDispatcher _dispatcher;
    private readonly Application.Preferences.IRecommendationSettings _settings;
    private readonly IRecaps _recaps;
    private readonly SerialRefresh _openLoad;
    private RecommendedQuestionViewModel? _source;
    private StartingRecommendation? _node;
    private int _loads;

    // Questions removed by 不感兴趣 whose ignoring is not stored yet: a load that read them before it was stays without them.
    private readonly HashSet<RecommendationId> _ignoring = [];
    private bool _autoPrepares = true;
    private bool _preparing;
    private bool _disposed;
    private readonly Application.Reading.IReadingState _reading;
    private bool _draftLoaded;

    public NewConversationViewModel(
        NewConversationRoute route,
        PageContext context,
        IConversations conversations,
        IRecommendations recommendations,
        IUiDispatcher dispatcher,
        Application.Preferences.IRecommendationSettings settings,
        Application.Reading.IReadingState reading,
        Application.Models.IModelSettings models,
        Application.Resources.IResources resources,
        IRecaps recaps,
        WebSearchSwitch webSearch)
        : base(route)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(context);
        var workspace = context.Workspace.Id;
        var content = context.Navigator;
        ModelNote = new ModelConnectionNote(models, conversations, dispatcher);
        _reading = reading;
        _workspace = workspace;
        _menu = context.Navigator;
        _recommendations = recommendations;
        _dispatcher = dispatcher;
        _settings = settings;
        _recaps = recaps;
        Hints = new HintRequest(
            new HintTexts(UiText.RecommendationProblemText, UiText.RecommendationsQuietFailure, UiText.RefreshingRecommendations, UiText.PreparingRecommendations, UiText.RetryRecommendationsName),
            () => RefreshCommand.ExecuteAsync(null),
            OpenSettings);
        Hints.PropertyChanged += OnHintsChanged;
        // The page's attachments are kept with its own draft, per workspace (architecture §15.2).
        var attachments = new ComposerAttachmentServices(resources, models, () => Application.Storage.DraftSlot.NewExploration(workspace));
        Composer = new Composer(
            async (Question question) =>
        {
            var source = _source;
            var node = _node;

            // Remembered by the conversation (requirements §10.3.5): its first summary is linked to the basis summary.
            var from = source is not null ? StartingRecommendation.From(source.Recommendation) : node;
            var outcome = await conversations.StartAsync(workspace, question with { From = from, Options = webSearch.Options }, CancellationToken.None);
            if (outcome.Accepted)
            {
                // Sent: the question is in the new conversation now (the page is replaced before its box is cleared).
                _reading.SetNewDraft(workspace, string.Empty);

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
            ModelPicker = new ModelPicker(models, dispatcher),
        };
        _ = PrepareAttachmentsAsync();
        _conversationsForModel = conversations;
        conversations.ModelChanged += OnModelChanged;

        // From a recommended node: its question waits in the input, unsent; no conversation exists until it is sent.
        if (route is { From: { } from, Question: { } question })
        {
            _node = new StartingRecommendation(from, RecommendationKind.Node, route.Basis);
            Composer.Text = question;
        }

        Composer.PropertyChanged += OnComposerChanged;

        // The unsent first question is kept per workspace (health check 2026-11-12, requirements-3): it survives going
        // back, opening the page again and a restart. A question brought from a recommended node replaces it.
        DraftLoaded = LoadDraftAsync(route is { Question: not null });
        recommendations.Changed += OnRecommendationsChanged;

        // The page stays in its section while the reader is elsewhere (设置 included): a changed choice applies to it.
        settings.Changed += OnSettingsChanged;
        Loaded = LoadAsync();

        // Questions left open: a recap written or a question ended, or a conversation archived, restored or deleted; and a
        // listed question's conversation answered or titled since (its recap may now be older, v0.66 §10.10.3).
        _openLoad = new SerialRefresh(LoadOpenQuestionsAsync);
        recaps.Changed += OnRecapsChanged;
        conversations.VisibilityChanged += OnVisibilityChanged;
        conversations.ConversationChanged += OnConversationChanged;
        OpenQuestionsLoaded = _openLoad.Request();

        // Opening 新探索 may prepare questions (a paid request). A page built in place of one a language switch
        // replaced was not opened again (review of merge 2, M4).
        if (!context.Replayed)
        {
            recommendations.NewExplorationOpened(workspace);
        }
    }

    public Composer Composer { get; }

    public AttachmentViewer AttachmentViewer => Composer.Viewer;

    /// <summary>Shown while no model is connected (2026-11-17); its action is <see cref="OpenSettingsCommand"/>.</summary>
    public ModelConnectionNote ModelNote { get; }

    public override string Title => UiText.NewExploration;

    /// <summary>The recommended questions shown under the input, in order; the first is also the placeholder.</summary>
    public ObservableCollection<RecommendedQuestionViewModel> Recommendations { get; } = [];

    /// <summary>Up to three questions left open, newest recap first, above the recommended questions (R4).</summary>
    public ObservableCollection<WaitingQuestionViewModel> OpenQuestions { get; } = [];

    public bool HasOpenQuestions => OpenQuestions.Count > 0;

    /// <summary>The latest load of the questions left open (tests).</summary>
    public Task OpenQuestionsLoaded { get; private set; }

    /// <summary>换一批 and the background request, with what they said.</summary>
    public HintRequest Hints { get; }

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
    public Task Loaded { get; }

    /// <summary>The latest reload after a change (tests).</summary>
    public Task Reloaded { get; private set; } = Task.CompletedTask;

    /// <summary>Marking the recommendation a sent question came from as used (tests).</summary>
    public Task Marking { get; private set; } = Task.CompletedTask;

    /// <summary>Recommended questions are on, and the workspace has titles or summaries to draw on.</summary>
    [ObservableProperty]
    public partial bool ShowsRecommendations { get; private set; }

    /// <summary>
    /// Nothing to show, nothing running, nothing to explain, and nothing will come by itself (自动准备推荐 off): how to get
    /// some. With it on, the background is about to look, and the line would only flash.
    /// </summary>
    public bool ShowsEmptyHint => Recommendations.Count == 0 && !Hints.IsRunning && !_preparing && !Hints.HasNote && !_autoPrepares;

    /// <summary>A question's row removed itself by 不感兴趣 at this index (the view moves the focus on).</summary>
    public event EventHandler<int>? Ignored;

    /// <summary>换一批: asks for new questions now; the old ones stay until new ones arrive.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() =>
        Hints.RunAsync(() => _recommendations.RefreshQuestionsAsync(_workspace, CancellationToken.None), ReloadAsync, () => _disposed);

    private bool CanRefresh() => !Hints.IsRunning;

    [RelayCommand]
    private void OpenSettings() => _menu.Navigate(new NavigationRequest(MainSection.Settings, SettingsHomeRoute.Instance));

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
        if (index < 0)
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
        Hints.PropertyChanged -= OnHintsChanged;
        _recaps.Changed -= OnRecapsChanged;
        _conversationsForModel.VisibilityChanged -= OnVisibilityChanged;
        _conversationsForModel.ConversationChanged -= OnConversationChanged;
        _conversationsForModel.ModelChanged -= OnModelChanged;
        ModelNote.Dispose();
        Composer.WebSearch?.Dispose();
        Composer.ModelPicker?.Dispose();
        Composer.PropertyChanged -= OnComposerChanged;
        _recommendations.Changed -= OnRecommendationsChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => OnRecommendationsChanged(sender, _workspace);

    private async Task MarkUsedAsync(Recommendation recommendation)
    {
        try
        {
            await _recommendations.MarkUsedAsync(recommendation, CancellationToken.None);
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
            await _recommendations.MarkUsedAsync(_workspace, id, CancellationToken.None);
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

        _dispatcher.Post(() => Reloaded = ReloadAsync());
    }

    /// <summary>
    /// The input says which recommendation a question would come from: one put there (or typed exactly), kept while it
    /// is edited, and forgotten once the input is empty again.
    /// </summary>
    private readonly IConversations _conversationsForModel;

    /// <summary>A changed model may see images or not: 图片 follows it. Raised on any thread.</summary>
    private void OnModelChanged(object? sender, EventArgs e)
    {
        _dispatcher.Post(() => _ = Composer.RefreshCapabilitiesAsync());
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
            _reading.SetNewDraft(_workspace, Composer.Text);
            return;
        }

        var stored = await _reading.GetNewDraftAsync(_workspace, CancellationToken.None);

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
            _reading.SetNewDraft(_workspace, Composer.Text);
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
            _reading.SetNewDraft(_workspace, Composer.Text);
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
        if (_disposed)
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
        _preparing = offer.IsPreparing;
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
            if (Recommendations.Count > 0)
            {
                Hints.Arrived();
            }
        }

        if (_source is not null && Recommendations.FirstOrDefault(r => r.Recommendation.Id == _source.Recommendation.Id) is { } same)
        {
            _source = same;
        }

        Hints.Background(offer.Failure is not null);
        SyncGhost();
        RaiseListChanged();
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
        Hints.IsPreparing = _preparing && Recommendations.Count == 0;
        OnPropertyChanged(nameof(ShowsEmptyHint));
    }

    private void OnHintsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HintRequest.IsRunning) or nameof(HintRequest.Note))
        {
            OnPropertyChanged(nameof(ShowsEmptyHint));
            RefreshCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>A question left open is clicked: its own conversation opens with it in the input, unsent (§10.10.3).</summary>
    internal void Ask(WaitingQuestionViewModel item) =>
        _menu.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(item.Question.Conversation, Ask: item.Question)));

    /// <summary>“不感兴趣” on a question left open: it leaves the list at once, and does not come back with a newer recap.</summary>
    internal async Task DismissAsync(WaitingQuestionViewModel item)
    {
        var index = OpenQuestions.IndexOf(item);
        if (index < 0)
        {
            return;
        }

        OpenQuestions.RemoveAt(index);
        OnPropertyChanged(nameof(HasOpenQuestions));
        try
        {
            await _recaps.EndQuestionAsync(_workspace, item.Question.Id, OpenQuestionState.Dismissed, CancellationToken.None);
        }
#pragma warning disable CA1031 // Not remembered this time: the next load shows it again.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }

        OpenQuestionsLoaded = _openLoad.Request();
    }

    private void OnRecapsChanged(object? sender, RecapChange change)
    {
        if (change.Workspace == _workspace && !_disposed)
        {
            _dispatcher.Post(() => OpenQuestionsLoaded = _openLoad.Request());
        }
    }

    private void OnVisibilityChanged(object? sender, IReadOnlyList<Mindweave.Core.Conversations.ConversationId> changed)
    {
        if (!_disposed)
        {
            _dispatcher.Post(() => OpenQuestionsLoaded = _openLoad.Request());
        }
    }

    /// <summary>Raised on worker threads, for any conversation: only one whose question is listed reloads the list.</summary>
    private void OnConversationChanged(object? sender, Mindweave.Core.Conversations.ConversationId changed)
    {
        if (!_disposed)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed && OpenQuestions.Any(q => q.Question.Conversation == changed))
                {
                    OpenQuestionsLoaded = _openLoad.Request();
                }
            });
        }
    }

    private async Task LoadOpenQuestionsAsync()
    {
        if (_disposed)
        {
            return;
        }

        IReadOnlyList<WaitingQuestion> waiting;
        try
        {
            waiting = await _recaps.OpenQuestionsAsync(_workspace, MaxOpenQuestions, CancellationToken.None);
        }
#pragma warning disable CA1031 // Unreadable recaps are none: the page works as before.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            return;
        }

        // Compared whole: the same questions with a new title, or now perhaps answered, are shown again.
        if (_disposed || waiting.SequenceEqual(OpenQuestions.Select(q => q.Waiting)))
        {
            return;
        }

        OpenQuestions.Clear();
        foreach (var item in waiting)
        {
            OpenQuestions.Add(new WaitingQuestionViewModel(this, item));
        }

        OnPropertyChanged(nameof(HasOpenQuestions));
    }

    /// <summary>As many as the recommended questions (the writer's call in return-and-review.md: each list keeps its limit of 3).</summary>
    internal const int MaxOpenQuestions = 3;
}

/// <summary>A question left open, above the recommended questions: it names its conversation (R4).</summary>
public sealed partial class WaitingQuestionViewModel(NewConversationViewModel page, WaitingQuestion waiting) : ViewModelBase
{
    public WaitingQuestion Waiting { get; } = waiting ?? throw new ArgumentNullException(nameof(waiting));

    public OpenQuestion Question => Waiting.Question;

    public string Text => Question.Text;

    /// <summary>"所在会话：…", with the conversation's title, or 新会话 while it has none.</summary>
    public string ConversationText { get; } = UiText.OpenQuestionFrom(waiting.ConversationTitle ?? UiText.NewConversation);

    /// <summary>Its recap is older than its conversation: the row says it may have been answered since (v0.66 §10.10.3).</summary>
    public bool MayBeAnswered => Question.MayBeAnswered;

    public string AskName => UiText.AskOpenQuestionName(Question.Text, MayBeAnswered);

    public string DismissName => UiText.IgnoreRecommendationName(Question.Text);

    [RelayCommand]
    private void Ask() => page.Ask(this);

    [RelayCommand]
    private Task DismissAsync() => page.DismissAsync(this);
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
