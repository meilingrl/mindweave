using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Quotes;
using Mindweave.Application.Reading;
using Mindweave.Application.Storage;
using Mindweave.Application.Workspaces;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.SummaryNetwork;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels;

/// <summary>
/// Asks for a workspace to be deleted: pages hold this, not the dialog, so the page factory has no cycle. It hands the
/// request to the dialog that is listening (the window's one).
/// </summary>
public sealed class WorkspaceDeletionRequests
{
    public event EventHandler<Workspace>? Requested;

    public void Open(Workspace workspace) => Requested?.Invoke(this, workspace);
}

/// <summary>
/// The delete-a-workspace dialog (S7 round 4; the user chose whole deletion on 2026-11-02, departing from requirements
/// §5.1). It names what goes and asks for the workspace's name to be typed; "删除" stays disabled until it matches and
/// "取消" is the default. Running work, a paused storage or a failed backup are said in the dialog and nothing is
/// deleted. Afterwards the workbench moves to the most recently used workspace, or to the first-workspace flow.
/// </summary>
public sealed partial class WorkspaceDeletionViewModel : ViewModelBase, IWindowDialog, IDisposable
{
    private readonly IWorkspaceDeletion _deletion;
    private readonly IConversations _conversations;
    private readonly IPendingQuotes _pending;
    private readonly IReadingState _reading;
    private readonly Workbench _workbench;
    private readonly SummaryNetworkSessions _summaryNetworks;
    private readonly WorkspaceDeletionRequests _requests;
    private readonly UiThrottle _recheck;
    private readonly SerialRefresh _rechecks;
    private volatile bool _watching;

    public WorkspaceDeletionViewModel(IWorkspaceDeletion deletion, IConversations conversations, IPendingQuotes pending, IReadingState reading, Workbench workbench, SummaryNetworkSessions summaryNetworks, WorkspaceDeletionRequests requests, IUiDispatcher dispatcher, BackupProgressViewModel backupProgress)
    {
        BackupProgress = backupProgress;
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(pending);
        _deletion = deletion;
        _conversations = conversations;
        _pending = pending;
        _reading = reading;
        _workbench = workbench;
        _summaryNetworks = summaryNetworks;
        _requests = requests;
        requests.Requested += OnRequested;
        _rechecks = new SerialRefresh(RecheckAsync);
        _recheck = new UiThrottle(dispatcher, TimeSpan.FromMilliseconds(100), () => Loading = _rechecks.Request());
        conversations.ActivityChanged += OnScopeMayHaveChanged;
        pending.Changed += OnScopeMayHaveChanged;
    }

    /// <summary>Stops listening to the services; the view it belongs to is being replaced.</summary>
    public void Dispose()
    {
        _requests.Requested -= OnRequested;
        _conversations.ActivityChanged -= OnScopeMayHaveChanged;
        _pending.Changed -= OnScopeMayHaveChanged;
    }

    private void OnRequested(object? sender, Workspace workspace) => Open(workspace);

    /// <summary>
    /// While the dialog is open, an answer or summary starting or finishing re-checks what runs (round 4 review): the
    /// refusal goes as soon as the work is done, and comes up when work starts with the dialog open. The waiting quotes
    /// changing counts again too: the hotkey and the quote panel can keep a picture in the workspace while the dialog is open.
    /// </summary>
    private void OnScopeMayHaveChanged(object? sender, EventArgs e)
    {
        if (_watching)
        {
            _recheck.Request();
        }
    }

    /// <summary>No workspace is left after a delete: the first-workspace flow takes over.</summary>
    public event EventHandler? NoWorkspaceLeft;

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    bool IWindowDialog.IsBusy => IsDeleting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(TypeNamePrompt), nameof(CanDelete))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial Workspace? Target { get; private set; }

    public string Title => Target is { } w ? UiText.DeleteWorkspaceTitle(w.Name.Value) : string.Empty;

    public string TypeNamePrompt => Target is { } w ? UiText.DeleteWorkspaceTypeName(w.Name.Value) : string.Empty;

    /// <summary>"N 个会话（含分支与已归档）、M 个总结将被永久删除……"; null until counted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string? Contents { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial string TypedName { get; set; } = string.Empty;

    /// <summary>Why nothing was (or would now be) deleted: running work, paused storage, a failed backup or an unreadable count.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    /// <summary>An answer or summary in the workspace is queued or running, as last checked; <see cref="Problem"/> names them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial bool HasRunningWork { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(CancelCommand))]
    public partial bool IsDeleting { get; private set; }

    /// <summary>The backup the delete makes first, shown once it has taken a second (performance-7).</summary>
    public BackupProgressViewModel BackupProgress { get; }

    /// <summary>The typed name is the workspace's name exactly (as stored, normalized the same way), nothing in it runs and nothing is in progress.</summary>
    public bool CanDelete =>
        Target is { } w && Contents is not null && !IsDeleting && !HasRunningWork
        && string.Equals(TypedName.Normalize(NormalizationForm.FormC), w.Name.Value, StringComparison.Ordinal);

    /// <summary>The count and the running-work check of the last <see cref="Open"/> or re-check; tests await it.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The last delete; tests await it.</summary>
    internal Task Deleting { get; private set; } = Task.CompletedTask;

    public void Open(Workspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (IsDeleting)
        {
            return;
        }

        Target = workspace;
        TypedName = string.Empty;
        Contents = null;
        Problem = null;
        HasRunningWork = false;
        IsOpen = true;
        _watching = true;
        Loading = LoadAsync(workspace, initial: true);
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => Close();

    private void Close()
    {
        _watching = false;
        IsOpen = false;
        Target = null;
    }

    private Task RecheckAsync() =>
        IsOpen && !IsDeleting && Target is { } workspace ? LoadAsync(workspace, initial: false) : Task.CompletedTask;

    private bool CanCancel() => !IsDeleting;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private Task DeleteAsync()
    {
        Deleting = RunAsync();
        return Deleting;
    }

    private async Task RunAsync()
    {
        if (Target is not { } workspace)
        {
            return;
        }

        IsDeleting = true;
        Problem = null;
        WorkspaceDeleteOutcome outcome;
        try
        {
            outcome = await BackupProgress.WatchAsync(() => _deletion.DeleteAsync(workspace.Id, CancellationToken.None));
        }
        catch (StorageWriteException)
        {
            Problem = UiText.StorageRefused;
            return;
        }
        finally
        {
            IsDeleting = false;
        }

        switch (outcome.Status)
        {
            case WorkspaceDeleteStatus.Busy:
                Problem = await BusyTextAsync(workspace, outcome.Busy);
                HasRunningWork = true;
                break;
            case WorkspaceDeleteStatus.BackupFailed:
                Problem = UiText.WorkspaceDeleteBackupFailed;
                break;
            default:
                Close();
                Leave(workspace.Id, outcome.Next);
                break;
        }
    }

    /// <summary>
    /// Counts what would go and checks what runs: on <see cref="Open"/> (<paramref name="initial"/>) and again whenever
    /// activity changes while the dialog is open. Only the running-work notice is replaced or cleared here; a backup
    /// or storage notice from the last press stays until the next one.
    /// </summary>
    private async Task LoadAsync(Workspace workspace, bool initial)
    {
        WorkspaceContents contents;
        try
        {
            // A picture quoted in a question being written elsewhere is counted from the stored drafts, so what was added a
            // moment ago is written first. A draft that cannot be written now stays pending and goes uncounted.
            await _reading.FlushAsync();
            contents = await _deletion.InspectAsync(workspace.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // An unreadable count leaves the delete disabled and says so; cancelling still works.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            if (initial && Target?.Id == workspace.Id)
            {
                Problem = UiText.WorkspaceDeleteCountFailed;
            }

            return;
        }

        if (Target?.Id != workspace.Id || IsDeleting)
        {
            return;
        }

        if (!contents.Exists)
        {
            Close();
            Leave(workspace.Id, next: null);
            return;
        }

        Contents = UiText.DeleteWorkspaceContents(contents.Conversations, contents.Summaries, contents.Links, contents.Attachments, contents.WaitingPictures);
        if (contents.Busy.Count > 0)
        {
            var text = await BusyTextAsync(workspace, contents.Busy);
            if (Target?.Id == workspace.Id && !IsDeleting)
            {
                Problem = text;
                HasRunningWork = true;
            }
        }
        else if (HasRunningWork || Problem == UiText.WorkspaceDeleteCountFailed)
        {
            Problem = null;
            HasRunningWork = false;
        }
    }

    /// <summary>
    /// The pages of the deleted workspace leave every stack (disposed, so nothing they hold is saved into it), then its
    /// network session goes. Then the most recently used workspace, or onboarding.
    /// </summary>
    private void Leave(WorkspaceId deleted, WorkspaceId? next)
    {
        _workbench.RemoveWorkspace(deleted, next);
        _summaryNetworks.Remove(deleted);
        if (_workbench.Workspaces.Count == 0)
        {
            NoWorkspaceLeft?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task<string> BusyTextAsync(Workspace workspace, IReadOnlyList<BusyConversation> busy)
    {
        var rows = (await _conversations.ListAsync(workspace.Id, CancellationToken.None)).ToDictionary(r => r.Conversation.Id);
        return UiText.DeleteWorkspaceBusy([.. busy.Select(b => (
            rows.TryGetValue(b.Conversation, out var row) ? UiText.ConversationTitle(row.Conversation, row.FirstQuestion, row.Quote) : UiText.NewConversation,
            b.Answer,
            b.Summary))]);
    }
}
