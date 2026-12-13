using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Recommendations;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels;

/// <summary>
/// What a page says about one kind of hint: its problem text, the quiet line for a background failure, the two busy lines
/// and the retry button's name. <paramref name="Problem"/> is for recommendations; a request with an outcome of its own
/// (写回顾) says it through <see cref="HintRequest.RunAsync{TOutcome}"/> and leaves it null.
/// </summary>
public sealed record HintTexts(
    Func<RecommendationProblem, GenerationErrorKind?, string>? Problem,
    string QuietFailure,
    string Running,
    string Preparing,
    string RetryName);

/// <summary>Why a request brought nothing new, and whether 重试 or the way to 设置 follows it.</summary>
public sealed record HintNote(string Text, bool CanRetry, bool NeedsSettings)
{
    /// <summary>
    /// A request that was sent and failed with <paramref name="error"/> (null: it threw before the service said why): the way
    /// to 设置 when that is where it is fixed (<see cref="TransientResult.FixedInSettings"/>), 重试 otherwise. Every page
    /// with hints decides it here: recommendations, link suggestions, recaps and workspace names (health check C4-3).
    /// </summary>
    public static HintNote Failed(string text, GenerationErrorKind? error)
    {
        var settings = error is { } kind && TransientResult.FixedInSettings(kind);
        return new HintNote(text, CanRetry: !settings, NeedsSettings: settings);
    }
}

/// <summary>
/// A request for hints asked of the model, as a page shows it (requirements §10.3 common rules; health review C3-6): a
/// line while it runs or while the background prepares and nothing is shown yet, then, when nothing new came, why, with
/// 重试 or the way to 设置. A background failure is said quietly, and only while the user's own request said nothing.
/// The new exploration page, the network's recommended nodes and its 写回顾 each hold one; <see cref="Views.HintRequestView"/> draws it.
/// </summary>
public sealed partial class HintRequest : ViewModelBase
{
    private readonly HintTexts _texts;
    private readonly Func<Task> _retry;
    private readonly Action _openSettings;

    /// <param name="retry">What 重试 does: the page's own 换一批.</param>
    /// <param name="openSettings">What the way to 设置 does.</param>
    public HintRequest(HintTexts texts, Func<Task> retry, Action openSettings)
    {
        _texts = texts ?? throw new ArgumentNullException(nameof(texts));
        _retry = retry ?? throw new ArgumentNullException(nameof(retry));
        _openSettings = openSettings ?? throw new ArgumentNullException(nameof(openSettings));
    }

    /// <summary>The user's request (换一批, 重试) runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBusy), nameof(BusyText), nameof(ShowsAny))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>The background prepares while the page has none to show; set by the page from its offer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBusy), nameof(BusyText), nameof(ShowsAny))]
    public partial bool IsPreparing { get; set; }

    /// <summary>Why nothing new came: a manual request explains; a background failure says so quietly.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(ShowsAny))]
    public partial string? Note { get; private set; }

    [ObservableProperty]
    public partial bool CanRetry { get; private set; }

    [ObservableProperty]
    public partial bool NeedsSettings { get; private set; }

    public bool HasNote => Note is not null;

    /// <summary>The spinner line: the user's request runs, or the background prepares while nothing is shown yet.</summary>
    public bool ShowsBusy => IsRunning || IsPreparing;

    /// <summary>Either line shows: the page keeps no room for the view otherwise.</summary>
    public bool ShowsAny => ShowsBusy || HasNote;

    public string BusyText => IsRunning ? _texts.Running : _texts.Preparing;

    public string RetryName => _texts.RetryName;

    /// <summary>
    /// The user asks: <paramref name="ask"/> runs, any failure becoming a problem; then, unless the page is
    /// <paramref name="gone"/>, <paramref name="reload"/> shows what came before the running line goes, so the old hints
    /// never show alone in between, and a problem is said.
    /// </summary>
    public Task RunAsync(Func<Task<RecommendationOutcome>> ask, Func<Task> reload, Func<bool> gone) =>
        RunAsync(ask, static () => RecommendationOutcome.Refused(RecommendationProblem.Failed), NoteOf, reload, gone);

    /// <summary>
    /// As the recommendations' request, for a request with an outcome of its own: <paramref name="failed"/> stands for a
    /// request that threw, and <paramref name="note"/> says an outcome, or null when there is nothing to say.
    /// </summary>
    public async Task RunAsync<TOutcome>(
        Func<Task<TOutcome>> ask, Func<TOutcome> failed, Func<TOutcome, HintNote?> note, Func<Task> reload, Func<bool> gone)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(failed);
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(reload);
        ArgumentNullException.ThrowIfNull(gone);
        IsRunning = true;
        Clear();
        TOutcome outcome;
        try
        {
            outcome = await ask();
        }
#pragma warning disable CA1031 // A hint: any failure is said beside it and can be retried.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            outcome = failed();
        }

        if (gone())
        {
            IsRunning = false;
            return;
        }

        await reload();
        IsRunning = false;
        if (note(outcome) is { } said)
        {
            Note = said.Text;
            CanRetry = said.CanRetry;
            NeedsSettings = said.NeedsSettings;
        }
    }

    private HintNote? NoteOf(RecommendationOutcome outcome)
    {
        if (outcome.Problem is not { } problem || problem is RecommendationProblem.Cancelled or RecommendationProblem.Disabled)
        {
            return null;
        }

        var text = _texts.Problem ?? throw new InvalidOperationException("A recommendation request needs its problem text.");
        var said = text(problem, outcome.Error);
        return problem is RecommendationProblem.Failed or RecommendationProblem.Credentials
            ? HintNote.Failed(said, outcome.Error)
            : new HintNote(
                said,
                CanRetry: problem is RecommendationProblem.Empty or RecommendationProblem.StoragePaused,
                NeedsSettings: problem is RecommendationProblem.NotConfigured);
    }

    /// <summary>
    /// What the background did, read with the page's offer: a failure is said quietly unless the user's own request already
    /// said something; once it no longer fails, the quiet line goes.
    /// </summary>
    public void Background(bool failed)
    {
        if (failed)
        {
            if (Note is null && !IsRunning)
            {
                Note = _texts.QuietFailure;
                CanRetry = true;
                NeedsSettings = false;
            }
        }
        else if (Note == _texts.QuietFailure)
        {
            Clear();
        }
    }

    /// <summary>New hints arrived: they answer whatever was said before, unless the user's request is still running.</summary>
    public void Arrived()
    {
        if (!IsRunning)
        {
            Clear();
        }
    }

    /// <summary>Nothing is said any more (the hints were turned off, or the page has nothing to offer them on).</summary>
    public void Clear()
    {
        Note = null;
        CanRetry = false;
        NeedsSettings = false;
    }

    [RelayCommand(CanExecute = nameof(CanRetryNow))]
    private Task RetryAsync() => _retry();

    private bool CanRetryNow() => !IsRunning;

    [RelayCommand]
    private void OpenSettings() => _openSettings();
}
