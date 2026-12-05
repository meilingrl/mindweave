using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Preferences;
using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>A question left open, as the details list it: a click asks it in its conversation; “不感兴趣” (not interested) ends it.</summary>
public sealed record RecapQuestionItem(OpenQuestionId Id, ConversationId Conversation, string Text)
{
    public string DismissName => UiText.IgnoreRecommendationName(Text);

    public string AskName => UiText.AskOpenQuestionName(Text);

    public OpenQuestion Question => new(Id, Conversation, Text, OpenQuestionState.Open);
}

/// <summary>
/// A selected dot's recap in the details (requirements v0.46 §10.10.4): its key points, and its questions left open said in
/// words, so the mark on the network, whichever the user chose, is never the only sign. <paramref name="Why"/>: why it was
/// written (D-060), under the key points. <paramref name="IsOlder"/>: the conversation went on after it.
/// </summary>
public sealed record RecapDetail(ConversationId Conversation, IReadOnlyList<string> KeyPoints, string Why, IReadOnlyList<RecapQuestionItem> Questions, bool IsOlder)
{
    public bool HasQuestions => Questions.Count > 0;

    public string QuestionsHeading => UiText.RecapOpenQuestions(Questions.Count);

    /// <summary>
    /// Says the same as <paramref name="other"/>. A page load that finds the recap unchanged keeps the one shown, so its
    /// buttons are not replaced under the pointer (a second “不感兴趣” pressed just as the page reloaded did nothing).
    /// </summary>
    public bool SameAs(RecapDetail other) =>
        other is not null && Conversation == other.Conversation && IsOlder == other.IsOlder && Why == other.Why
        && KeyPoints.SequenceEqual(other.KeyPoints, StringComparer.Ordinal) && Questions.SequenceEqual(other.Questions);

    /// <summary>Everything in one line for a screen reader.</summary>
    public string Spoken => string.Join(" ", HasQuestions
        ? [UiText.RecapHeading, .. KeyPoints, Why, QuestionsHeading, .. Questions.Select(q => q.Text)]
        : (string[])[UiText.RecapHeading, .. KeyPoints, Why]);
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
            UiText.RecapWhy(recap.Reason),
            [.. recap.Questions.Select(q => new RecapQuestionItem(q.Id, conversation, q.Text))],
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
