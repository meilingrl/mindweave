using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Preferences;
using Mindweave.Application.Quotes;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// 设置 › 引用 (requirements §10.11.1): the shortcut, starting at login, and the two permissions quoting from outside needs,
/// with how to grant each. Shown only where quoting from outside exists (macOS and Windows); a permission row only where the
/// system asks for that permission (macOS). The permissions and the login item are the system's: they are read again whenever
/// the page comes back into view (<see cref="Refresh"/>), since the user changes them in the system's settings.
/// </summary>
public sealed partial class QuotingSettingsPanel : ViewModelBase, IDisposable
{
    private readonly QuotingShortcut _shortcut;
    private readonly IQuoteSettings _settings;
    private readonly ILoginItem _login;
    private readonly ISelectionReader _reader;
    private readonly IScreenCapture _capture;
    private LoginItemState _loginState;

    public QuotingSettingsPanel(QuotingShortcut shortcut, IQuoteSettings settings, ILoginItem login, ISelectionReader reader, IScreenCapture capture)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(login);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(capture);
        _shortcut = shortcut;
        _settings = settings;
        _login = login;
        _reader = reader;
        _capture = capture;
        _shortcut.Changed += OnShortcutChanged;
        Refresh();
    }

    /// <summary>Quoting from outside exists here (macOS, Windows): otherwise the section is not shown.</summary>
    public bool IsShown => _shortcut.IsAvailable;

    // The shortcut

    /// <summary>Waiting for the user to press a new shortcut; the one in use is paused meanwhile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutText))]
    public partial bool IsRecording { get; private set; }

    /// <summary>The shortcut in use, or what to do while a new one is awaited.</summary>
    public string ShortcutText => IsRecording ? UiText.ShortcutRecording : UiText.ShortcutText(_shortcut.Current);

    /// <summary>The default can be taken back once another shortcut is in use.</summary>
    public bool CanReset => _shortcut.Current != Shortcut.Default;

    public static string ResetText => UiText.ShortcutReset(Shortcut.Default);

    /// <summary>Why the last change did not take, or that the shortcut in use is held by another application; null otherwise.</summary>
    [ObservableProperty]
    public partial string? ShortcutStatus { get; private set; }

    // Starting at login

    public bool CanStartAtLogin => _loginState != LoginItemState.NotAvailable;

    /// <summary>On, or waiting for the user's approval in System Settings.</summary>
    public bool StartsAtLogin
    {
        get => _loginState is LoginItemState.On or LoginItemState.NeedsApproval;
        set
        {
            if (value != StartsAtLogin && CanStartAtLogin)
            {
                SetLoginState(_login.Turn(value));
            }
        }
    }

    public bool LoginNeedsApproval => _loginState == LoginItemState.NeedsApproval;

    /// <summary>The short line under the switch: why it cannot be turned on in this build, or that macOS waits for the user.</summary>
    public string? LoginCaption => !CanStartAtLogin ? UiText.StartAtLoginUnavailable : LoginNeedsApproval ? UiText.StartAtLoginNeedsApproval : null;

    // The permissions

    /// <summary>The system asks the user's permission to read the selection (macOS); otherwise the row is not shown.</summary>
    public bool ShowsReadingPermission => _reader.AsksPermission;

    /// <summary>The system asks the user's permission to take pictures of the screen (macOS); otherwise the row is not shown.</summary>
    public bool ShowsScreenPermission => _capture.AsksPermission;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadingState), nameof(ReadingCaption))]
    public partial bool ReadingAllowed { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScreenState), nameof(ScreenCaption))]
    public partial bool ScreenAllowed { get; private set; }

    public string ReadingState => ReadingAllowed ? UiText.PermissionAllowed : UiText.PermissionNotAllowed;

    public string ScreenState => ScreenAllowed ? UiText.PermissionAllowed : UiText.PermissionNotAllowed;

    public string? ReadingCaption => ReadingAllowed ? null : UiText.ReadingNotAllowedCaption;

    public string? ScreenCaption => ScreenAllowed ? null : UiText.ScreenNotAllowedCaption;

    /// <summary>Reads again what the system holds: the permissions and the login item.</summary>
    public void Refresh()
    {
        ReadingAllowed = _reader.IsAllowed;
        ScreenAllowed = _capture.IsAllowed;
        SetLoginState(_login.State);
        if (!IsRecording)
        {
            ShortcutStatus = TakenStatus();
        }
    }

    /// <summary>
    /// The keys pressed while a new shortcut is awaited. One that cannot be global says why and keeps waiting; otherwise
    /// it is tried in place of the shortcut in use.
    /// </summary>
    public async Task RecordAsync(Shortcut pressed)
    {
        if (!IsRecording)
        {
            return;
        }

        if (!pressed.IsValid)
        {
            ShortcutStatus = UiText.ShortcutNeedsModifier;
            return;
        }

        IsRecording = false;
        await ApplyAsync(pressed);
    }

    /// <summary>A key that cannot be part of a shortcut was pressed while waiting: it says which keys can, and keeps waiting.</summary>
    public void RecordUnusableKey()
    {
        if (IsRecording)
        {
            ShortcutStatus = UiText.ShortcutKeyNotUsable;
        }
    }

    /// <summary>The shortcut box was left while waiting: the shortcut in use stays.</summary>
    public void StopRecording()
    {
        if (IsRecording)
        {
            IsRecording = false;
            ShortcutStatus = TakenStatus();
            _shortcut.Resume();
        }
    }

    public void Dispose()
    {
        StopRecording();
        _shortcut.Changed -= OnShortcutChanged;
    }

    [RelayCommand]
    private void Record()
    {
        if (IsRecording)
        {
            StopRecording();
            return;
        }

        _shortcut.Pause();
        ShortcutStatus = null;
        IsRecording = true;
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        StopRecording();
        await ApplyAsync(Shortcut.Default);
    }

    [RelayCommand]
    private void OpenLoginItems() => _login.OpenSystemSettings();

    /// <summary>
    /// The system's own prompt the first time, which adds Mindweave to the list and leads to System Settings; System
    /// Settings directly once Mindweave has asked before.
    /// </summary>
    [RelayCommand]
    private async Task AllowReadingAsync()
    {
        if (await _settings.GetAccessAskedAsync(CancellationToken.None))
        {
            _reader.OpenSystemSettings();
            return;
        }

        _reader.AskToAllow();
        await _settings.SetAccessAskedAsync(CancellationToken.None);
    }

    /// <summary>The request adds Mindweave to the list (macOS asks only the first time); System Settings opens at that list.</summary>
    [RelayCommand]
    private void AllowScreen()
    {
        _capture.AskToAllow();
        _capture.OpenSystemSettings();
    }

    private async Task ApplyAsync(Shortcut next)
    {
        var before = _shortcut.Current;
        var change = await _shortcut.ChangeAsync(next);
        ShortcutStatus = change.Registration switch
        {
            ShortcutRegistration.Registered when !change.Saved => UiText.ShortcutNotSaved,
            ShortcutRegistration.Registered => null,
            ShortcutRegistration.Taken => UiText.ShortcutRefused(next, before),
            _ => UiText.ShortcutNotAccepted(next, before),
        };
    }

    private string? TakenStatus() =>
        _shortcut.Registration == ShortcutRegistration.Taken ? UiText.ShortcutTaken(_shortcut.Current) : null;

    private void SetLoginState(LoginItemState state)
    {
        _loginState = state;
        OnPropertyChanged(nameof(CanStartAtLogin));
        OnPropertyChanged(nameof(StartsAtLogin));
        OnPropertyChanged(nameof(LoginNeedsApproval));
        OnPropertyChanged(nameof(LoginCaption));
    }

    private void OnShortcutChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ShortcutText));
        OnPropertyChanged(nameof(CanReset));
        if (!IsRecording && ShortcutStatus is null)
        {
            ShortcutStatus = TakenStatus();
        }
    }
}
