using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Credentials;
using Mindweave.Application.Startup;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels;

/// <summary>
/// Ends this session, erases the data files and starts the next session on the empty data folder (requirements v0.38
/// §10.8, architecture §17.5); the application session implements it. Called only after every task is stopped and saved
/// and the keys are removed.
/// </summary>
public interface IInAppReset
{
    Task EraseAllAsync();
}

/// <summary>
/// What the build says about copies kept outside Mindweave. The daily build's script, which is not packaged, stamps its
/// builds with the build property <c>MindweaveScriptKeepsCopies</c> (Mindweave.Desktop.csproj); no other build has it.
/// </summary>
public sealed class EraseAllOptions
{
    private const string StampKey = "MindweaveScriptKeepsCopies";

    /// <summary>The script that made this build keeps copies of the data, which an erase does not reach.</summary>
    public bool ScriptKeepsCopies { get; init; }

    public static EraseAllOptions Read(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var stamp = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == StampKey)?.Value;
        return new EraseAllOptions { ScriptKeepsCopies = string.Equals(stamp, "true", StringComparison.OrdinalIgnoreCase) };
    }
}

/// <summary>Where nothing can replace the session (services built without a host): a reset is refused.</summary>
internal sealed class UnavailableInAppReset : IInAppReset
{
    public Task EraseAllAsync() => throw new InvalidOperationException("Erasing all data needs the application host's session.");
}

/// <summary>
/// 清除全部数据 (requirements v0.38 §10.8, design diagnostics-and-upkeep.md §2.4.1), opened from 设置 › 数据与存储. It lists what
/// goes and what it does not reach, offers a manual backup first, and goes ahead only once its name is typed; 取消 is the
/// default. Then the exit sequence's prompts and steps run in the reset's words; the keys go first, so a locked key store
/// changes nothing; then the session hands over and the next one shows first-launch setup.
/// </summary>
public sealed partial class EraseAllViewModel : ViewModelBase, IWindowDialog, IDisposable
{
    private readonly IEraseAll _eraseAll;
    private readonly ExitCoordinator _exit;
    private readonly IInAppReset _reset;
    private readonly BackupRequests _requests;
    private readonly ManualBackupViewModel _manualBackup;
    private TaskCompletionSource _handedOver = new();

    public EraseAllViewModel(IEraseAll eraseAll, ExitCoordinator exit, IInAppReset reset, BackupRequests requests, ManualBackupViewModel manualBackup, EraseAllOptions options)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(options);
        NotReached = UiText.EraseAllNotReached(options.ScriptKeepsCopies);
        _eraseAll = eraseAll;
        _exit = exit;
        _reset = reset;
        _requests = requests;
        _manualBackup = manualBackup;
        requests.EraseAllRequested += OnEraseAllRequested;
    }

    public void Dispose() => _requests.EraseAllRequested -= OnEraseAllRequested;

    private void OnEraseAllRequested(object? sender, EventArgs e) => Open();

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial bool IsChecking { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand))]
    public partial EraseAllPlan? Plan { get; private set; }

    /// <summary>What the erase does not reach.</summary>
    public string NotReached { get; }

    /// <summary>What goes, one line each.</summary>
    public ObservableCollection<string> Goes { get; } = [];

    /// <summary>What the user typed; the action goes ahead only when it is the action's name.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand))]
    public partial string Typed { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EraseCommand), nameof(CancelCommand), nameof(SaveBackupFirstCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The last look at what goes; tests await it.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The last press of 全部清除, up to the hand-over or to its end without one; tests await it.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    public void Open()
    {
        if (IsOpen || IsBusy)
        {
            return;
        }

        Typed = string.Empty;
        Problem = null;
        IsOpen = true;
        Loading = InspectAsync();
    }

    private async Task InspectAsync()
    {
        IsChecking = true;
        Plan = null;
        Goes.Clear();
        try
        {
            var plan = await _eraseAll.InspectAsync(CancellationToken.None);
            foreach (var line in UiText.EraseAllGoes(plan))
            {
                Goes.Add(line);
            }

            Plan = plan;
        }
#pragma warning disable CA1031 // A failure to look only means the list is missing; the dialog says so and nothing is erased.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            Problem = UiText.LoadFailed;
        }
        finally
        {
            IsChecking = false;
        }
    }

    private bool CanCancel() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        IsOpen = false;
        Typed = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void SaveBackupFirst() => _manualBackup.Open();

    private bool CanErase() => Plan is not null && !IsBusy && string.Equals(Typed.Trim(), UiText.EraseAllName, StringComparison.Ordinal);

    [RelayCommand(CanExecute = nameof(CanErase))]
    private Task EraseAsync()
    {
        Running = RunAsync();
        return Running;
    }

    private async Task RunAsync()
    {
        IsBusy = true;
        Problem = null;
        var ended = new TaskCompletionSource();
        if (!_exit.BeginEraseAll(EraseStepAsync, () => { IsBusy = false; ended.TrySetResult(); }))
        {
            IsBusy = false;
            return;
        }

        await Task.WhenAny(ended.Task, _handedOver.Task);
    }

    /// <summary>
    /// Everything is stopped and saved: the keys go first (a locked key store stops the reset with nothing changed), then
    /// the session hands over. False when it did not go ahead.
    /// </summary>
    private async Task<bool> EraseStepAsync()
    {
        try
        {
            await _eraseAll.RemoveKeysAsync(CancellationToken.None);
        }
        catch (CredentialUnavailableException ex)
        {
            DesktopLog.Swallowed(ex);
            Problem = UiText.EraseAllKeysLocked;
            return false;
        }

        IsOpen = false;
        var handedOver = _handedOver;
        _handedOver = new TaskCompletionSource();
        handedOver.TrySetResult();
        await _reset.EraseAllAsync();
        return true;
    }
}
