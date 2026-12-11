using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Startup;
using Mindweave.Application.Storage;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels;

/// <summary>Where the erase dialog is.</summary>
public enum EraseStage
{
    /// <summary>Looking for the copies that still hold deleted content.</summary>
    Checking,

    /// <summary>What it found and what it will do; waiting for the user's yes.</summary>
    Confirm,

    Erasing,

    /// <summary>It ran; the result says what was done and what was left.</summary>
    Done,
}

/// <summary>
/// Erasing deleted content for good (requirements §10.8, design diagnostics-and-upkeep.md §2.4), opened from 设置 › 数据与存储:
/// it names the backups and replaced data that still hold deleted content, the three steps, what it does not reach and
/// that it cannot be undone; 取消 is the default. Running answers and summaries are named and stopped only after the yes
/// (design §2.6); new work is accepted again afterwards. Too little space refuses before anything changes.
/// </summary>
public sealed partial class EraseViewModel : ViewModelBase, IWindowDialog, IDisposable
{
    private readonly IErasure _erasure;
    private readonly IGenerationExit _generation;
    private readonly BackupRequests _requests;
    private readonly ExitOptions _options;
    private UnfinishedUserWork _named = new(0, 0);

    public EraseViewModel(IErasure erasure, IGenerationExit generation, BackupRequests requests, ExitOptions options)
    {
        ArgumentNullException.ThrowIfNull(requests);
        _erasure = erasure;
        _generation = generation;
        _requests = requests;
        _options = options;
        requests.EraseRequested += OnEraseRequested;
    }

    public void Dispose() => _requests.EraseRequested -= OnEraseRequested;

    private void OnEraseRequested(object? sender, EventArgs e) => Open();

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    bool IWindowDialog.IsBusy => IsErasing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChecking), nameof(IsConfirming), nameof(IsErasing), nameof(IsDone), nameof(ShowsPlan), nameof(CanEraseAgain))]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand), nameof(CancelCommand))]
    public partial EraseStage Stage { get; private set; }

    public bool IsChecking => Stage == EraseStage.Checking;

    public bool IsConfirming => Stage == EraseStage.Confirm;

    public bool IsErasing => Stage == EraseStage.Erasing;

    public bool IsDone => Stage == EraseStage.Done;

    /// <summary>After a partial erase: the copies that were left can be tried again.</summary>
    public bool CanEraseAgain => Stage == EraseStage.Done && Copies.Count > 0;

    /// <summary>The steps and the list are shown while confirming and while erasing.</summary>
    public bool ShowsPlan => Stage is EraseStage.Confirm or EraseStage.Erasing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteStep), nameof(BackupStep))]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand))]
    public partial ErasePlan? Plan { get; private set; }

    /// <summary>The copies the third step deletes, or after a partial erase those that were left.</summary>
    public ObservableCollection<ErasableCopyRowViewModel> Copies { get; } = [];

    public string BackupStep => UiText.EraseStepBackup(replacesEarlier: Plan?.Superseded.Count > 0);

    public string DeleteStep => UiText.EraseStepDelete(Plan?.Copies.Count ?? 0, Plan?.CopiesBytes ?? 0);

    /// <summary>The running answers and summaries the yes stops; null when none runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmText))]
    public partial string? RunningWork { get; private set; }

    public string ConfirmText => RunningWork is null ? UiText.EraseConfirm : UiText.EraseStopAndConfirm;

    /// <summary>Too little free space: the erase is refused and nothing changes.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand))]
    public partial string? SpaceProblem { get; private set; }

    /// <summary>Why it did not go ahead or did not finish: a changed list, a failed step, paused storage.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    /// <summary>What was done, once it ran.</summary>
    [ObservableProperty]
    public partial string? ResultText { get; private set; }

    /// <summary>The last inspection; tests await it.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The last press of 彻底清除; tests await it.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    public void Open()
    {
        if (IsOpen)
        {
            return;
        }

        Problem = null;
        ResultText = null;
        IsOpen = true;
        Loading = InspectAsync();
    }

    private async Task InspectAsync()
    {
        Stage = EraseStage.Checking;
        Plan = null;
        Copies.Clear();
        ErasePlan plan;
        try
        {
            plan = await _erasure.InspectAsync(CancellationToken.None);
        }
#pragma warning disable CA1031 // Any failure to look means: nothing can be erased now, and the dialog says so.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            Problem = UiText.LoadFailed;
            Stage = EraseStage.Done;
            return;
        }

        Show(plan);
        NameRunningWork();
        Stage = EraseStage.Confirm;
    }

    private void Show(ErasePlan plan)
    {
        Plan = plan;
        Copies.Clear();
        foreach (var copy in plan.Copies)
        {
            Copies.Add(new ErasableCopyRowViewModel(copy));
        }

        SpaceProblem = plan.Space.IsEnough ? null : UiText.EraseNotEnoughSpace(plan.Space.Needed, plan.Space.Available ?? 0);
    }

    /// <summary>Names what runs now; true when that is more than the dialog named before (the yes did not cover it).</summary>
    private bool NameRunningWork()
    {
        var work = _generation.UnfinishedUserWork;
        var more = work.Answers > _named.Answers || work.Summaries > _named.Summaries;
        _named = work;
        RunningWork = work.Any ? UiText.EraseStopsWork(work.Answers, work.Summaries) : null;
        return more;
    }

    private bool CanCancel() => Stage != EraseStage.Erasing;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        IsOpen = false;
        Plan = null;
        Copies.Clear();
        _named = new UnfinishedUserWork(0, 0);
    }

    private bool CanErase() => (Stage == EraseStage.Confirm && Plan is not null && SpaceProblem is null) || (Stage == EraseStage.Done && Copies.Count > 0);

    [RelayCommand(CanExecute = nameof(CanErase))]
    private Task EraseAsync()
    {
        Running = RunAsync();
        return Running;
    }

    private async Task RunAsync()
    {
        if (Stage == EraseStage.Done)
        {
            // "Erase again" after some copies were left: look again first, then confirm as before.
            Problem = null;
            ResultText = null;
            await InspectAsync();
            return;
        }

        if (Plan is not { } plan)
        {
            return;
        }

        Problem = null;

        // Work that started after the dialog named it is named now and needs another yes.
        if (NameRunningWork())
        {
            return;
        }

        Stage = EraseStage.Erasing;
        var stopped = false;
        EraseOutcome outcome;
        try
        {
            if (_named.Any)
            {
                stopped = true;
                await _generation.StopForExitAsync(_options.StopWait);
            }

            outcome = await _erasure.EraseAsync(plan, CancellationToken.None);
        }
        catch (StorageWriteException)
        {
            Problem = UiText.StoragePausedReason;
            Stage = EraseStage.Confirm;
            return;
        }
#pragma warning disable CA1031 // Anything unexpected: the steps are each safe, so the user may simply try again.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            Problem = UiText.UnexpectedError;
            Stage = EraseStage.Confirm;
            return;
        }
        finally
        {
            if (stopped)
            {
                _generation.Reopen();
            }

            _requests.Change();
        }

        Finish(outcome);
    }

    private void Finish(EraseOutcome outcome)
    {
        switch (outcome.Status)
        {
            case EraseStatus.Erased:
                Copies.Clear();
                ResultText = UiText.EraseDone(outcome.Plan.Copies.Count);
                Stage = EraseStage.Done;
                break;
            case EraseStatus.PartlyErased:
                Copies.Clear();
                foreach (var copy in outcome.Left ?? [])
                {
                    Copies.Add(new ErasableCopyRowViewModel(copy));
                }

                ResultText = UiText.ErasePartly(Copies.Count);
                Stage = EraseStage.Done;
                break;
            case EraseStatus.NotEnoughSpace:
                Show(outcome.Plan);
                Stage = EraseStage.Confirm;
                break;
            case EraseStatus.Changed:
                Show(outcome.Plan);
                Problem = UiText.EraseChanged;
                Stage = EraseStage.Confirm;
                break;
            case EraseStatus.RewriteFailed:
                Problem = UiText.EraseRewriteFailed;
                Stage = EraseStage.Confirm;
                break;
            default:
                Problem = UiText.EraseBackupFailed;
                Stage = EraseStage.Confirm;
                break;
        }

        _named = new UnfinishedUserWork(0, 0);
        RunningWork = null;
        EraseCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One copy the erase deletes: its date, what it is, its size, and what may be lost with it.</summary>
public sealed class ErasableCopyRowViewModel(ErasableCopy copy)
{
    public ErasableCopy Copy { get; } = copy;

    public string TimeText => UiText.FormatTime(Copy.At);

    /// <summary>Why the copy was made ("删除会话前", "恢复时替换下的旧数据"), or that it cannot be read.</summary>
    public string? Badge => Copy.Unreadable ? UiText.EraseUnreadable
        : Copy.Backup is { } backup ? UiText.BackupReasonLabel(backup.Reason)
        : UiText.LeftoverDatabase;

    public bool IsUnreadable => Copy.Unreadable;

    public string? Hint => Copy.Unreadable ? UiText.EraseUnreadableHint : null;

    /// <summary>
    /// Beside a "恢复前" backup or a replaced database: it holds the data from before a restore, so what it has beyond the
    /// current data may be what was written then, not only what was deleted (health-1.0 P1-1). The backup list warns
    /// before deleting these too. Null for other copies, and for one that cannot be read, which nothing can restore.
    /// </summary>
    public string? Warning => !Copy.Unreadable && (Copy.IsReplaced || Copy.Backup?.Reason == BackupReason.BeforeRestore)
        ? UiText.EraseOnlyCopyBeforeRestore
        : null;

    public string SizeText => UiText.FormatSize(Copy.SizeBytes);
}
