using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Recaps;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>A question left open, as the details list it, with “不感兴趣” (not interested).</summary>
public sealed record RecapQuestionItem(OpenQuestionId Id, string Text)
{
    public string DismissName => UiText.IgnoreRecommendationName(Text);
}

/// <summary>
/// A selected dot's recap in the details (requirements v0.33 §10.10.4): its key points, and its questions left open said in
/// words, so the dashed ring is never the only sign. <paramref name="IsOlder"/>: the conversation went on after it.
/// </summary>
public sealed record RecapDetail(ConversationId Conversation, IReadOnlyList<string> KeyPoints, IReadOnlyList<RecapQuestionItem> Questions, bool IsOlder)
{
    public bool HasQuestions => Questions.Count > 0;

    public string QuestionsHeading => UiText.RecapOpenQuestions(Questions.Count);

    /// <summary>Everything in one line for a screen reader.</summary>
    public string Spoken => string.Join(" ", HasQuestions
        ? [UiText.RecapHeading, .. KeyPoints, QuestionsHeading, .. Questions.Select(q => q.Text)]
        : (string[])[UiText.RecapHeading, .. KeyPoints]);
}

// Recaps (requirements v0.33 §10.10.4): the selected dot's recap in the details, and the dashed rings, which follow every
// recap written and every question ended.
public sealed partial class SummaryNetworkHomeViewModel
{
    private readonly IRecaps _recaps;
    private readonly SerialRefresh _recapLoad;

    /// <summary>The selected dot's recap; null when nothing or a dot without a recap is selected.</summary>
    [ObservableProperty]
    public partial RecapDetail? Recap { get; private set; }

    /// <summary>The latest load of the selected dot's recap (tests).</summary>
    internal Task RecapLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>The legend's line for the dashed ring, only while one is drawn.</summary>
    [ObservableProperty]
    public partial bool ShowsOpenRingLegend { get; private set; }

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

        Recap = recap is null ? null : new RecapDetail(
            conversation,
            recap.KeyPoints,
            [.. recap.Questions.Select(q => new RecapQuestionItem(q.Id, q.Text))],
            recap.IsOlder);
    }

    private void OnRecapsChanged(object? sender, RecapChange change)
    {
        if (change.Workspace != Workspace.Id || _disposed)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            // The ring may come or go: the page reads the network again; the details follow if the dot is selected.
            _reload.Request();
            if (_selection.DotOrNull == change.Conversation)
            {
                LoadRecap();
            }
        });
    }
}
