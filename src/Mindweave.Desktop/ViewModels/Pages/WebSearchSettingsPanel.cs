using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Credentials;
using Mindweave.Application.Preferences;
using Mindweave.Core.Runs;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// 设置 › 工具 › 网络搜索 (requirements §10.4.5, decision W14): the service, whether a key is set (the key itself is never shown
/// again), replacing, removing and testing it, and the default of the composer's switch. Greyed out with 工具 when the model
/// cannot call tools or tools are off; a saved key is kept.
/// </summary>
public sealed partial class WebSearchSettingsPanel : ViewModelBase, Navigation.ICarriesViewState
{
    private readonly IWebSearchSettings _settings;

    public WebSearchSettingsPanel(IWebSearchSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        Mode = new(nameof(Mode), default, null, settings.SetDefaultModeAsync, UiText.WebSearchSaveFailed);
        Mode.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingChoice<WebSearchMode>.Value))
            {
                OnPropertyChanged(nameof(DefaultMode));
                OnPropertyChanged(nameof(IsAuto));
                OnPropertyChanged(nameof(IsOn));
                OnPropertyChanged(nameof(IsOff));
            }
        };

        // The mode shares the section's status line with the key and the test.
        Mode.SaveEnded += (_, failed) => (Status, StatusIsError) = failed ? (UiText.WebSearchSaveFailed, true) : (UiText.LimitsSaved, false);
        ServiceName = settings.Provider.DisplayName;
        Loaded = LoadAsync();
    }

    public Task Loaded { get; private set; }

    /// <summary>
    /// Reads whether a key is set again, when the settings page is shown again: 诊断's 移除所有密钥 or another workspace's page
    /// may have changed it. A key typed and not yet saved stays.
    /// </summary>
    public void Reload() => Loaded = LoadAsync();

    /// <summary>A key typed and not yet saved, carried over a language switch (bilingual-ui.md §6.6).</summary>
    public object? CaptureViewState() => NewKey.Length > 0 ? NewKey : null;

    public void RestoreViewState(object state)
    {
        if (state is string key)
        {
            NewKey = key;
        }
    }

    public string ServiceName { get; }

    /// <summary>Set by the 工具 section: the model can call tools and tools are on.</summary>
    [ObservableProperty]
    public partial bool IsAvailable { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyState))]
    [NotifyCanExecuteChangedFor(nameof(RemoveKeyCommand))]
    public partial bool HasKey { get; private set; }

    public string KeyState => HasKey ? UiText.WebSearchKeySet : UiText.WebSearchKeyNotSet;

    /// <summary>A new key being typed; cleared once saved. Never filled from the store.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveKeyCommand))]
    public partial string NewKey { get; set; } = string.Empty;

    /// <summary>Whether a question searches the web, unless its own switch says otherwise (requirements §10.4.5).</summary>
    public SettingChoice<WebSearchMode> Mode { get; }

    public WebSearchMode DefaultMode => Mode.Value;

    public bool IsAuto { get => DefaultMode == WebSearchMode.Auto; set => Choose(value, WebSearchMode.Auto); }

    public bool IsOn { get => DefaultMode == WebSearchMode.On; set => Choose(value, WebSearchMode.On); }

    public bool IsOff { get => DefaultMode == WebSearchMode.Off; set => Choose(value, WebSearchMode.Off); }

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; private set; }

    /// <summary>A failed test, as the failure block (D2 §2.1); in place of <see cref="Status"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    public partial FailureViewModel? Failure { get; private set; }

    public bool HasFailure => Failure is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand))]
    public partial bool IsTesting { get; private set; }

    private bool CanSaveKey() => !string.IsNullOrWhiteSpace(NewKey);

    [RelayCommand(CanExecute = nameof(CanSaveKey))]
    private Task SaveKeyAsync() => RunAsync(async () =>
    {
        await _settings.SetKeyAsync(NewKey, CancellationToken.None);
        NewKey = string.Empty;
        HasKey = true;
        return (UiText.WebSearchKeySaved, false);
    });

    [RelayCommand(CanExecute = nameof(HasKey))]
    private Task RemoveKeyAsync() => RunAsync(async () =>
    {
        // A key store that is locked or does not answer leaves the item for a later cleanup (D2 §2.6); the page says so.
        var left = await _settings.RemoveKeyAsync(CancellationToken.None);
        HasKey = false;
        return (left ? UiText.WebSearchKeyLeft : UiText.WebSearchKeyRemoved, false);
    });

    private bool CanTest() => !IsTesting;

    /// <summary>One real search with the typed key, or the saved one (1 credit).</summary>
    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        IsTesting = true;
        Failure = null;
        (Status, StatusIsError) = (UiText.WebSearchTesting, false);
        try
        {
            var result = await _settings.TestAsync(string.IsNullOrWhiteSpace(NewKey) ? null : NewKey, CancellationToken.None);
            if (result.Succeeded)
            {
                (Status, StatusIsError) = (UiText.WebSearchTestOk, false);
            }
            else
            {
                (Status, StatusIsError) = (null, true);
                Failure = new FailureViewModel(result.Problem?.ToString() ?? UiText.WebSearchTestFailed, UiText.SearchFailureAdvice(result.Kind), details: result.Details);
            }
        }
        finally
        {
            IsTesting = false;
        }
    }

    private void Choose(bool chosen, WebSearchMode mode)
    {
        if (chosen)
        {
            Mode.Value = mode;
        }
    }

    private async Task LoadAsync()
    {
        Mode.BeginLoad();
        try
        {
            var state = await _settings.GetAsync(CancellationToken.None);
            HasKey = state.HasKey;
            Mode.Show(state.DefaultMode);
        }
#pragma warning disable CA1031 // A store that cannot be read shows no key; saving says why if it fails too.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
        }
    }

    private async Task RunAsync(Func<Task<(string Message, bool Error)>> action)
    {
        try
        {
            (Status, StatusIsError) = await action();
        }
        catch (CredentialUnavailableException ex) when (ex.MaxBytes is { } max)
        {
            (Status, StatusIsError) = (UiText.CredentialTooLong(max), true);
        }
#pragma warning disable CA1031 // A credential store or preference that fails is said so on the page.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            (Status, StatusIsError) = (UiText.WebSearchSaveFailed, true);
        }
    }
}
