using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.SummaryNetwork;

namespace Mindweave.Desktop.ViewModels.Pages;

// AI-suggested links the user confirms (requirements §10.3.4, 2026-11-16): the toolbar's 建议关联, the dash-dotted lines,
// and the review list in the details (nothing selected) and in the list view.
public sealed partial class SummaryNetworkHomeViewModel
{
    private readonly ILinkSuggestions _suggestions;
    private ConversationId? _selectedWhenAsked;
    private bool _asked;

    /// <summary>The workspace's pending suggestions with 建议关联, 接受, 忽略 and 全部忽略.</summary>
    public LinkSuggestionsPanel Suggestions { get; }

    /// <summary>The latest reload of the suggestions after a change (tests).</summary>
    internal Task SuggestionsReloaded { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The pending suggestions drawn (requirements §10.3.4): light dash-dot lines between summaries. They follow 显示关联: empty while 隐藏关联 is on. Never part of the layout.
    /// </summary>
    public IReadOnlyList<SuggestionEdgeView> SuggestionEdges { get; private set; } = [];

    /// <summary>The suggestion whose line was clicked: its row in the details stands out.</summary>
    public LinkSuggestionId? HighlightedSuggestion => _selection.SuggestionOrNull;

    /// <summary>The legend explains the dash-dot line only while one is drawn.</summary>
    public bool ShowsSuggestionLegend => SuggestionEdges.Count > 0 && !IsListView;

    /// <summary>The details (nothing selected) list the suggestions; the list view has its own section instead.</summary>
    public bool ShowsSuggestionsInDetails => Suggestions.HasItems && !IsListView;

    /// <summary>The list view lists the suggestions under the summaries.</summary>
    public bool ShowsSuggestionsInList => Suggestions.HasItems;

    /// <summary>A click on a suggestion's words: nothing is selected, and its row in the details stands out with 接受 and 忽略.</summary>
    public void SelectSuggestion(LinkSuggestionId id) => Choose(new NetworkSelection.Suggestion(id));

    /// <summary>The panel of <see cref="Suggestions"/>, followed by this page (from the constructor).</summary>
    private LinkSuggestionsPanel AttachSuggestions(ILinkSuggestions suggestions)
    {
        var panel = new LinkSuggestionsPanel(suggestions, Workspace.Id, JumpFromSuggestion, () => _navigator.Navigate(new Navigation.NavigationRequest(Navigation.MainSection.Settings, Navigation.SettingsHomeRoute.Instance)));
        panel.Items.CollectionChanged += OnSuggestionItemsChanged;
        panel.PropertyChanged += OnSuggestionsPanelChanged;
        panel.Suggested += OnSuggested;
        suggestions.Changed += OnSuggestionsChanged;
        return panel;
    }

    private void DetachSuggestions()
    {
        _suggestions.Changed -= OnSuggestionsChanged;
        Suggestions.Items.CollectionChanged -= OnSuggestionItemsChanged;
        Suggestions.PropertyChanged -= OnSuggestionsPanelChanged;
        Suggestions.Suggested -= OnSuggested;
    }

    /// <summary>A request the user started here stored suggestions: the details show them, unless another summary was picked meanwhile.</summary>
    private void OnSuggested(object? sender, EventArgs e)
    {
        // They were asked for here and can only be read in the details.
        Details.Collapse(false);
        if (Selected?.Conversation == _selectedWhenAsked && Selected is not null)
        {
            Select(null);
        }

        _asked = false;
    }

    /// <summary>Reads the suggestions again and redraws them (on the UI thread).</summary>
    private Task ReloadSuggestionsAsync()
    {
        SuggestionsReloaded = ReloadAndBuildAsync(Suggestions);
        return SuggestionsReloaded;
    }

    private async Task ReloadAndBuildAsync(LinkSuggestionsPanel panel)
    {
        await panel.ReloadAsync();
        if (!_disposed)
        {
            BuildSuggestionViews();
            ViewChanged?.Invoke(this, false);
        }
    }

    private void OnSuggestionsChanged(object? sender, WorkspaceId workspace)
    {
        if (workspace != Workspace.Id || _disposed)
        {
            return;
        }

        _dispatcher.Post(() => _ = ReloadSuggestionsAsync());
    }

    private void OnSuggestionItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // An accepted or ignored suggestion is no longer selected; the details fold back if they were folded.
        if (HighlightedSuggestion is { } id && Suggestions.Items.All(i => i.Id != id))
        {
            Choose(NetworkSelection.None, redraw: false);
        }

        BuildSuggestionViews();
        OnPropertyChanged(nameof(ShowsSuggestionsInList));
        ViewChanged?.Invoke(this, false);
    }

    private void OnSuggestionsPanelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // The selection when 建议关联 started: if it is unchanged when the suggestions arrive, the details show them instead.
        if (e.PropertyName == nameof(LinkSuggestionsPanel.IsRunning) && Suggestions.IsRunning && !_asked)
        {
            _asked = true;
            _selectedWhenAsked = Selected?.Conversation;
        }

        if (e.PropertyName is nameof(LinkSuggestionsPanel.HasContent) or nameof(LinkSuggestionsPanel.HasItems))
        {
            OnPropertyChanged(nameof(ShowsSuggestionsInDetails));
            OnPropertyChanged(nameof(ShowsSuggestionsInList));
        }
    }

    /// <summary>A summary of a suggestion: selected and brought to the centre (from the list view, the network shows again).</summary>
    private void JumpFromSuggestion(SummaryNodeId node)
    {
        IsListView = false;
        JumpTo(node);
    }

    /// <summary>The suggestion lines between drawn summaries, by their dots, at their positions in memory; none while links are hidden.</summary>
    private void BuildSuggestionViews()
    {
        var nodes = Nodes.ToDictionary(n => n.Id);
        SuggestionEdges = _linksHidden
            ? []
            : [.. Suggestions.Items.Select(i => i.Suggestion)
                .Select(s => (Suggestion: s, A: DrawnDotOf(s.NodeA, nodes), B: DrawnDotOf(s.NodeB, nodes)))
                .Where(e => e.A is not null && e.B is not null)
                .Select(e => new SuggestionEdgeView(e.Suggestion.Id, e.A!.Id, e.B!.Id, e.A.X, e.A.Y, e.B.X, e.B.Y, e.Suggestion.Note))];
        OnPropertyChanged(nameof(SuggestionEdges));
        OnPropertyChanged(nameof(ShowsSuggestionLegend));
    }
}
