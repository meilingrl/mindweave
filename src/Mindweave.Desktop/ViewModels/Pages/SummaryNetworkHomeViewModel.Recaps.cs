using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// A question left open, as the details list it: a click asks it in its conversation; “不感兴趣” (not interested) ends it.
/// <paramref name="MayBeAnswered"/>: its recap is older than the conversation (v0.66 §10.10.3).
/// </summary>
public sealed record RecapQuestionItem(OpenQuestionId Id, ConversationId Conversation, string Text, bool MayBeAnswered = false)
{
    public string DismissName => UiText.IgnoreRecommendationName(Text);

    public string AskName => UiText.AskOpenQuestionName(Text, MayBeAnswered);

    public OpenQuestion Question => new(Id, Conversation, Text, OpenQuestionState.Open);
}

/// <summary>
/// A selected dot's recap in the details (requirements v0.46 §10.10.4): its key points, and its questions left open said in
/// words, so the mark on the network, whichever the user chose, is never the only sign. <paramref name="IsOlder"/>: the
/// conversation went on after it.
/// </summary>
public sealed record RecapDetail(ConversationId Conversation, IReadOnlyList<string> KeyPoints, IReadOnlyList<RecapQuestionItem> Questions, bool IsOlder)
{
    public bool HasQuestions => Questions.Count > 0;

    public string QuestionsHeading => UiText.RecapOpenQuestions(Questions.Count);

    /// <summary>The recap is older than the conversation: its questions stay listed, said to be perhaps answered since (v0.66 §10.10.3).</summary>
    public bool MayBeAnswered => Questions.Any(q => q.MayBeAnswered);

    /// <summary>
    /// Says the same as <paramref name="other"/>. A page load that finds the recap unchanged keeps the one shown, so its
    /// buttons are not replaced under the pointer (a second “不感兴趣” pressed just as the page reloaded did nothing).
    /// </summary>
    public bool SameAs(RecapDetail other) =>
        other is not null && Conversation == other.Conversation && IsOlder == other.IsOlder
        && KeyPoints.SequenceEqual(other.KeyPoints, StringComparer.Ordinal) && Questions.SequenceEqual(other.Questions);

    /// <summary>Everything in one line for a screen reader.</summary>
    public string Spoken => string.Join(" ", HasQuestions
        ? [UiText.RecapHeading, .. KeyPoints, QuestionsHeading, .. Questions.Select(q => q.Text), .. MayBeAnswered ? [UiText.MayBeAnsweredSinceNote] : (string[])[]]
        : (string[])[UiText.RecapHeading, .. KeyPoints]);
}

// Recaps (requirements v0.46 §10.10.4): the selected dot's recap in the details, and the marks of questions left open,
// which follow every recap written, every question ended and the mark the user chooses in the legend (D-056).
public sealed partial class SummaryNetworkHomeViewModel
{
    private readonly IRecaps _recaps;
    private readonly IRecapSettings _recapSettings;
    private readonly SerialRefresh _recapLoad;

    /// <summary>The selected dot's recap; null when nothing or a dot without a recap is selected.</summary>
    [ObservableProperty]
    public partial RecapDetail? Recap { get; private set; }

    private HashSet<ConversationId> _withRecap = [];

    /// <summary>
    /// The 有回顾 filter (requirements §10.10.4, return-and-review.md R2): while it is on, the dots without a recap and their
    /// lines fade as the rest does around a selected dot with links, and a search finds only dots with a recap. Nothing
    /// moves. It is off each time the page opens.
    /// </summary>
    [ObservableProperty]
    public partial bool IsRecapFilterOn { get; set; }

    /// <summary>How many dots have a recap: what the filter keeps, said on it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRecapFilter), nameof(RecapFilterText))]
    public partial int RecapCount { get; private set; }

    /// <summary>The filter shows while any dot has a recap, beside the search; the list has no dots to fade.</summary>
    public bool ShowsRecapFilter => RecapCount > 0 && !IsListView;

    public string RecapFilterText => UiText.RecapFilter(RecapCount);

    /// <summary>The dots the filter keeps while it is on; null while it is off.</summary>
    public IReadOnlySet<ConversationId>? Kept => IsRecapFilterOn ? _withRecap : null;

    partial void OnIsRecapFilterOnChanged(bool value)
    {
        Matches = FindMatches();
        ViewChanged?.Invoke(this, false);
    }

    /// <summary>After each build: the dots with a recap. When none is left the filter has nothing to keep, and goes off.</summary>
    private void CountRecaps()
    {
        _withRecap = [.. Nodes.Where(n => n.HasRecap).Select(n => n.Id)];
        RecapCount = _withRecap.Count;
        if (RecapCount == 0)
        {
            IsRecapFilterOn = false;
        }
    }

    /// <summary>The dot “写回顾” was last asked on: the request's lines belong to it, and go when another dot is chosen.</summary>
    private ConversationId? _recapAsked;

    /// <summary>
    /// “写回顾” as the shared request helper says it (C3-6): a busy line while it runs, then why it wrote nothing, with 重试 or
    /// the way to 设置.
    /// </summary>
    public HintRequest RecapHints { get; }

    private HintRequest CreateRecapHints()
    {
        var hints = new HintRequest(
            new HintTexts(null, UiText.RecapNotWrittenAtAll, UiText.RecapWriting, UiText.RecapWriting, UiText.WriteRecapAgainName),
            () => WriteRecapAgainAsync(),
            OpenSettings);
        hints.PropertyChanged += OnRecapHintsChanged;
        return hints;
    }

    /// <summary>“写回顾” (requirements §10.10.8): offered in the details of a dot whose conversation is not archived.</summary>
    [ObservableProperty]
    public partial bool ShowsRecapRequest { get; private set; }

    /// <summary>
    /// The action is offered: no request runs, nothing is said about the dot's last request, and its recap does not cover
    /// its last answer already.
    /// </summary>
    [ObservableProperty]
    public partial bool CanWriteRecap { get; private set; }

    /// <summary>The request's lines show: they are about the selected dot.</summary>
    [ObservableProperty]
    public partial bool ShowsRecapHints { get; private set; }

    /// <summary>The line under the action when the dot's recap already covers its last answer: 回顾已是最新.</summary>
    [ObservableProperty]
    public partial string? RecapRequestStatus { get; private set; }

    /// <summary>The latest request for a recap (tests).</summary>
    internal Task RecapRequested { get; private set; } = Task.CompletedTask;

    /// <summary>“写回顾” on the selected dot: written now, at a summary's priority; it shows when it is saved.</summary>
    [RelayCommand]
    private Task WriteRecapAsync()
    {
        if (_selection.DotOrNull is not { } conversation || !CanWriteRecap)
        {
            return Task.CompletedTask;
        }

        RecapRequested = WriteRecapOfAsync(conversation);
        return RecapRequested;
    }

    /// <summary>重试 under a failed request: the same dot asked again.</summary>
    private Task WriteRecapAgainAsync()
    {
        if (_recapAsked is not { } conversation || _selection.DotOrNull != conversation || RecapHints.IsRunning)
        {
            return Task.CompletedTask;
        }

        RecapRequested = WriteRecapOfAsync(conversation);
        return RecapRequested;
    }

    private Task WriteRecapOfAsync(ConversationId conversation)
    {
        _recapAsked = conversation;
        return RecapHints.RunAsync(
            () => _recaps.WriteNowAsync(Workspace.Id, conversation, CancellationToken.None),
            static () => RecapRequestOutcome.Refused(RecapRequestProblem.Failed),
            RecapNote,
            () =>
            {
                if (_selection.DotOrNull != conversation)
                {
                    return Task.CompletedTask;
                }

                LoadRecap();
                return RecapLoaded;
            },
            () => _disposed);
    }

    /// <summary>What the details say when a recap asked for was not written; up to date is said by the line under the action.</summary>
    private static HintNote? RecapNote(RecapRequestOutcome outcome) => outcome.Problem switch
    {
        null or RecapRequestProblem.UpToDate => null,
        RecapRequestProblem.NothingToRecap => new HintNote(UiText.RecapNotWritten(outcome), CanRetry: false, NeedsSettings: false),
        RecapRequestProblem.NotConfigured => new HintNote(UiText.RecapNotWritten(outcome), CanRetry: false, NeedsSettings: true),
        RecapRequestProblem.Failed => HintNote.Failed(UiText.RecapNotWritten(outcome), outcome.Error),
        _ => new HintNote(UiText.RecapNotWritten(outcome), CanRetry: true, NeedsSettings: false),
    };

    private void OnRecapHintsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RefreshRecapRequest();

    partial void OnSelectedChanged(NodeDetail? value)
    {
        RefreshRecapRequest();
        RefreshExtend();
    }

    partial void OnRecapChanged(RecapDetail? value)
    {
        RefreshRecapRequest();
        RefreshExtend();
    }

    private void RefreshRecapRequest()
    {
        var dot = _selection.DotOrNull;
        var upToDate = Recap is { IsOlder: false } recap && recap.Conversation == dot;
        if (_recapAsked is { } asked && !RecapHints.IsRunning && (asked != dot || (upToDate && RecapHints.HasNote)))
        {
            // Another dot was chosen, or a recap came for this one after all: what was said no longer applies.
            _recapAsked = null;
            RecapHints.Clear();
        }

        var shows = dot is { } id && Selected is { SourceArchived: false } detail && detail.Conversation == id;
        var mine = shows && _recapAsked == dot && RecapHints.ShowsAny;
        ShowsRecapRequest = shows;
        ShowsRecapHints = mine;
        CanWriteRecap = shows && !upToDate && !RecapHints.IsRunning && !mine;
        RecapRequestStatus = shows && upToDate && !mine ? UiText.RecapUpToDate : null;
    }

    /// <summary>The latest load of the selected dot's recap (tests).</summary>
    internal Task RecapLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The legend's line for questions left open, while any dot has some, whatever its mark: the line is where the mark is
    /// chosen, so it stays when the choice is to show none.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsOpenQuestionsLegend { get; private set; }

    /// <summary>The mark of questions left open the user chose (D-056), as the network is drawn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpenMarkLegend), nameof(IsDashedRingMark), nameof(IsSmallCircleMark), nameof(IsNoMark))]
    public partial OpenQuestionMark OpenMark { get; private set; } = OpenQuestionMark.DashedRing;

    /// <summary>The legend line's words: the mark, then what it means.</summary>
    public string OpenMarkLegend => UiText.LegendOpenMark(OpenMark);

    public bool IsDashedRingMark => OpenMark == OpenQuestionMark.DashedRing;

    public bool IsSmallCircleMark => OpenMark == OpenQuestionMark.SmallCircle;

    public bool IsNoMark => OpenMark == OpenQuestionMark.None;

    /// <summary>The latest choice of mark, until it is stored (tests).</summary>
    internal Task MarkSaved { get; private set; } = Task.CompletedTask;

    /// <summary>The user picks the mark in the legend: it shows at once, is kept, and every open network page follows.</summary>
    [RelayCommand]
    private void ChooseOpenMark(OpenQuestionMark mark)
    {
        OpenMark = mark;
        MarkSaved = _recapSettings.SetMarkAsync(mark, CancellationToken.None);
    }

    /// <summary>
    /// A question left open is clicked: its conversation opens with the question in the input, unsent (requirements
    /// §10.10.3). It counts as asked only once it is sent.
    /// </summary>
    [RelayCommand]
    private void AskQuestion(RecapQuestionItem? question)
    {
        if (question is not null)
        {
            _navigator.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(question.Conversation, Ask: question.Question)));
        }
    }

    /// <summary>A question left open is marked “不感兴趣”: it ends, and does not come back with a newer recap.</summary>
    [RelayCommand]
    private async Task DismissQuestionAsync(RecapQuestionItem? question)
    {
        if (question is null)
        {
            return;
        }

        await _recaps.EndQuestionAsync(Workspace.Id, question.Id, OpenQuestionState.Dismissed, CancellationToken.None);
    }

    private void LoadRecap() => RecapLoaded = _recapLoad.Request();

    private async Task LoadRecapAsync()
    {
        if (_selection.DotOrNull is not { } conversation)
        {
            Recap = null;
            return;
        }

        var recap = await _recaps.GetAsync(conversation, CancellationToken.None);
        if (_disposed || _selection.DotOrNull != conversation)
        {
            return;
        }

        var next = recap is null ? null : new RecapDetail(
            conversation,
            recap.KeyPoints,
            [.. recap.Questions.Select(q => new RecapQuestionItem(q.Id, conversation, q.Text, q.MayBeAnswered))],
            recap.IsOlder);
        if (next is null || Recap is not { } shown || !shown.SameAs(next))
        {
            Recap = next;
        }
    }

    /// <summary>The mark changed (here, or on another page): the network is laid out again, as the dashed ring takes room.</summary>
    private void OnRecapSettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        _dispatcher.Post(() => _reload.Request());
    }

    private void OnRecapsChanged(object? sender, RecapChange change)
    {
        if (change.Workspace != Workspace.Id || _disposed)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            // The mark may come or go: the page reads the network again; the details follow if the dot is selected.
            _reload.Request();
            if (_selection.DotOrNull == change.Conversation)
            {
                LoadRecap();
            }
        });
    }
}
