using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.ViewModels.Pages;

// “延伸” (Extend, requirements §10.10.5; return-and-review.md R7): the details of a selected dot that has a summary or a recap
// offer it; one click asks for up to 3 recommended nodes beside the dot. A dot with neither does not offer it (the design's
// default); 写回顾 above it is the way to one. A second click while the dot has nodes beside it asks for a new batch for
// it, which replaces them once it arrives (§10.3's 换一批); while a request runs for the dot, the action waits.
public sealed partial class SummaryNetworkHomeViewModel
{
    /// <summary>The dot 延伸 was last asked on: the request's lines belong to it, and go when another dot is chosen.</summary>
    private ConversationId? _extendAsked;

    /// <summary>“延伸” as the shared request helper says it (C3-6): a busy line while it runs, then why nothing came.</summary>
    public HintRequest ExtendHints { get; private set; } = null!;

    /// <summary>The action is offered: a dot with a summary or a recap is selected and recommended nodes are on.</summary>
    [ObservableProperty]
    public partial bool ShowsExtend { get; private set; }

    /// <summary>It can be pressed now: no request runs for the dot.</summary>
    [ObservableProperty]
    public partial bool CanExtend { get; private set; }

    /// <summary>The request's lines show: they are about the selected dot.</summary>
    [ObservableProperty]
    public partial bool ShowsExtendHints { get; private set; }

    /// <summary>The action's tip: what a first, or a second, 延伸 does.</summary>
    [ObservableProperty]
    public partial string ExtendTip { get; private set; } = UiText.ExtendTip;

    /// <summary>The line under the action while nodes asked for on this dot are beside it; null otherwise.</summary>
    [ObservableProperty]
    public partial string? ExtendStatus { get; private set; }

    /// <summary>The latest 延伸 asked (tests).</summary>
    internal Task ExtendRequested { get; private set; } = Task.CompletedTask;

    private HintRequest CreateExtendHints()
    {
        var hints = new HintRequest(
            new HintTexts(UiText.ExtendProblemText, UiText.RecommendedNodesQuietFailure, UiText.Extending, UiText.Extending, UiText.ExtendAgainName),
            () => ExtendAgainAsync(),
            OpenSettings);
        hints.PropertyChanged += OnExtendHintsChanged;
        return hints;
    }

    /// <summary>“延伸” on the selected dot. Hidden recommendations are shown again: the user just asked for some.</summary>
    [RelayCommand]
    private Task ExtendAsync()
    {
        if (_selection.DotOrNull is not { } dot || !CanExtend)
        {
            return Task.CompletedTask;
        }

        ExtendRequested = ExtendOfAsync(dot);
        return ExtendRequested;
    }

    /// <summary>重试 under a failed request: the same dot asked again.</summary>
    private Task ExtendAgainAsync()
    {
        if (_extendAsked is not { } dot || _selection.DotOrNull != dot || ExtendHints.IsRunning)
        {
            return Task.CompletedTask;
        }

        ExtendRequested = ExtendOfAsync(dot);
        return ExtendRequested;
    }

    private async Task ExtendOfAsync(ConversationId dot)
    {
        _extendAsked = dot;
        if (_offer.Hidden)
        {
            _offer = _offer with { Hidden = false };
            BuildRecommendationViews();
            RaiseRecommendationState();
            ViewChanged?.Invoke(this, false);
            try
            {
                await _recommendations.SetNodesHiddenAsync(Workspace.Id, false, CancellationToken.None);
            }
#pragma warning disable CA1031 // Shown for this run already; not remembered this time.
            catch (Exception swallowed)
#pragma warning restore CA1031
            {
                DesktopLog.Swallowed(swallowed);
            }
        }

        await ExtendHints.RunAsync(
            () => _recommendations.ExtendAsync(Workspace.Id, dot, CancellationToken.None),
            () => RecommendationsReloaded = _recommendationLoad.Request(),
            () => _disposed);
    }

    private void OnExtendHintsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RefreshExtend();

    /// <summary>After a selection, a recap or the offer changed: whether and how 延伸 is offered for the selected dot.</summary>
    private void RefreshExtend()
    {
        if (ExtendHints is null)
        {
            return;
        }

        var dot = _selection.DotOrNull;
        if (_extendAsked is { } asked && asked != dot && !ExtendHints.IsRunning)
        {
            // Another dot was chosen: what was said about the last one no longer applies.
            _extendAsked = null;
            ExtendHints.Clear();
        }

        var detail = dot is { } id && Selected is { } selected && selected.Conversation == id ? selected : null;
        var hasRecap = detail is not null && (Recap?.Conversation == detail.Conversation || Nodes.Any(n => n.Id == detail.Conversation && n.HasRecap));
        var shows = detail is not null && _offer.Enabled && (detail.HasSummary || hasRecap);
        var elsewhere = dot is { } d && _offer.Extending.Contains(d) && !(ExtendHints.IsRunning && _extendAsked == d);
        var beside = dot is { } e ? _offer.Extensions.Count(r => r.ExtendsDot == e) : 0;

        // A request for this dot started elsewhere (before the page was opened again) is said with the same busy line.
        ExtendHints.IsPreparing = shows && elsewhere;
        ShowsExtend = shows;
        ShowsExtendHints = shows && (ExtendHints.ShowsAny && (_extendAsked == dot || elsewhere));
        CanExtend = shows && !ExtendHints.IsRunning && !elsewhere;
        ExtendTip = beside > 0 ? UiText.ExtendAgainTip : UiText.ExtendTip;
        ExtendStatus = shows && beside > 0 && !ShowsExtendHints && !_offer.Hidden ? UiText.ExtendedBeside(beside) : null;
    }
}
