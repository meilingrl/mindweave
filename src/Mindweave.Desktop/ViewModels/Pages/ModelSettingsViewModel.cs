using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Ai;
using Mindweave.Application.Credentials;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>One cache lifetime in the picker, with its name.</summary>
public sealed record CacheLifetimeChoice(CacheLifetime Value)
{
    public string Name => UiText.CacheLifetimeName(Value);

    public override string ToString() => Name;
}

/// <summary>
/// One protocol in the picker, with its name. Messages is not enabled while the connection holds an embedding model
/// (requirements §10.11.3, item 1: the Messages protocol has no embeddings); <see cref="BlockedReason"/> is its tooltip then.
/// </summary>
public sealed partial class ProtocolChoice(ChatProtocol value) : ObservableObject
{
    public ChatProtocol Value { get; } = value;

    public string Name => UiText.ProtocolName(Value);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BlockedReason))]
    public partial bool IsEnabled { get; set; } = true;

    /// <summary>Why the protocol is not enabled; null while it is.</summary>
    public string? BlockedReason => IsEnabled ? null : UiText.MessagesOnEmbeddingConnection;

    public override string ToString() => Name;
}

/// <summary>
/// One saved model and its connection, or a new one (requirements §10.11.2): <see cref="Target"/> says which; without one it
/// follows the current model, or a new connection while none is saved (first-run onboarding). The key field is write-only: a saved key is never shown again,
/// and leaving the field empty keeps it. Fetching models and the (possibly billed) test are separate,
/// explicit actions. A provider preset fills the address; the fetched models are offered as suggestions under the
/// model field, which still takes any typed name. The saved key belongs to the saved service: once the address points
/// at another host the key field asks for that service's key (the service refuses to send the old one there too).
/// </summary>
public sealed partial class ModelSettingsViewModel : ViewModelBase, Navigation.ICarriesViewState
{
    private readonly IModelSettings _settings;
    private bool _applyingPreset;
    private bool _settingModel;
    private bool _loading;
    private ModelSettings? _saved;

    /// <summary>What the form edits; null follows the current model (and a new connection while none is saved).</summary>
    private ModelTarget? _target;

    /// <summary>How many models the edited connection holds (removing its last one removes the connection).</summary>
    private int _connectionModels;

    /// <summary>
    /// The capabilities the form declares for the model as typed: the saved ones for the saved model, otherwise the
    /// preset's suggestion. The two flags shown (<see cref="DeclaresToolCalls"/>, <see cref="DeclaresImageInput"/>) are
    /// laid over it on save; the flags not shown ride along unchanged.
    /// </summary>
    private ModelCapabilities _capabilities = ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions);

    /// <summary>The address the fetched models came from; a different host drops them.</summary>
    private string? _modelsFrom;

    /// <summary>
    /// For the amount the statement before a move names. Without it (first-run onboarding, where no model for search by
    /// meaning is chosen yet) a save that moves that model elsewhere turns search by meaning off and says so.
    /// </summary>
    private readonly Application.MeaningSearch.IMeaningIndex? _index;

    /// <summary>The address the statement waiting for the user's answer (<see cref="MeaningMoveQuestion"/>) was made for.</summary>
    private string? _meaningStatedFor;

    public ModelSettingsViewModel(IModelSettings settings, Application.MeaningSearch.IMeaningIndex? index = null)
    {
        _settings = settings;
        _index = index;
        Loaded = LoadAsync();
    }

    internal Task Loaded { get; private set; }

    /// <summary>The settings were saved (first-run onboarding moves on to its next step).</summary>
    public event EventHandler? Saved;

    /// <summary>What the form edits now: a new connection, a new model on a saved one, or a saved model.</summary>
    public ModelTarget Target => _target ?? ModelTarget.NewConnection;

    /// <summary>The form edits a saved model (not a new connection or model).</summary>
    public bool EditsSavedModel => Target.ModelConfigId is not null;

    /// <summary>The heading over the form on the settings page: what it edits.</summary>
    [ObservableProperty]
    public partial string Heading { get; private set; } = UiText.NewConnectionHeading;

    /// <summary>Removing the model alone is possible: the connection holds others.</summary>
    [ObservableProperty]
    public partial bool CanRemoveModel { get; private set; }

    /// <summary>The removal waiting for the user's yes: its question, and whether it is the connection's or the model's.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingRemoval))]
    public partial string? RemovalQuestion { get; private set; }

    public bool IsConfirmingRemoval => RemovalQuestion is not null;

    private bool _removingConnection;
    private bool _stopRequestsOnRemoval;

    /// <summary>Shows <paramref name="target"/> in the form, dropping anything typed for what was shown before.</summary>
    public Task ShowAsync(ModelTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _target = target;
        Loaded = ResetAndLoadAsync();
        return Loaded;
    }

    /// <summary>Shows the current model again (or a new connection while none is saved).</summary>
    public Task ShowCurrentAsync()
    {
        _target = null;
        Loaded = ResetAndLoadAsync();
        return Loaded;
    }

    private async Task ResetAndLoadAsync()
    {
        _saved = null;
        Apply(ModelFormDraft.Empty);
        ApiKey = string.Empty;
        IsAdvancedOpen = false;
        IsConfirmingKeyRemoval = false;
        KeyRemovalQuestion = null;
        RemovalQuestion = null;
        MeaningMoveQuestion = null;
        _meaningStatedFor = null;
        Status = null;
        Failure = null;
        DropModels();
        FillCapabilities();
        await LoadAsync();
    }

    /// <summary>
    /// Shown again (health check 2026-11-12, ui-vm-3): the settings are the application's, and another workspace's
    /// settings page may have saved new ones. The form is read again unless the reader has changed it since it was read.
    /// </summary>
    public void ReloadIfUnchanged()
    {
        if (IsBusy || ApiKey.Length > 0 || Snapshot() != _shown)
        {
            return;
        }

        Loaded = LoadAsync();
    }

    /// <summary>What the reader typed and has not saved, carried over a language switch (bilingual-ui.md §6.6).</summary>
    private sealed record Input(
        ModelFormDraft Draft,
        string ApiKey,
        bool AdvancedOpen,
        ModelCapabilities Capabilities,
        string? ModelsFrom,
        IReadOnlyList<string> Models,
        ModelTarget? Target);

    /// <summary>The unsaved input, or null when the form shows what was last read and nothing more.</summary>
    public object? CaptureViewState() =>
        !IsAdvancedOpen && ApiKey.Length == 0 && AvailableModels.Count == 0
            && Snapshot() == _shown
            ? null
            : new Input(Snapshot(), ApiKey, IsAdvancedOpen, _capabilities, _modelsFrom, [.. AvailableModels], _target);

    /// <summary>Puts the carried input back once the stored settings have been read, so the read does not overwrite it.</summary>
    public void RestoreViewState(object state)
    {
        if (state is Input input)
        {
            if (input.Target is { } target && target != _target)
            {
                _target = target;
                Loaded = LoadAsync();
            }

            Loaded = RestoreAsync(Loaded, input);
        }
    }

    private async Task RestoreAsync(Task loading, Input input)
    {
        await loading;
        Apply(input.Draft);
        ApiKey = input.ApiKey;
        _capabilities = input.Capabilities;
        IsAdvancedOpen = input.AdvancedOpen;
        AvailableModels.Clear();
        foreach (var model in input.Models)
        {
            AvailableModels.Add(model);
        }

        _modelsFrom = input.ModelsFrom;
    }

    /// <summary>
    /// Everything the reader can type or choose in the form, except the key (health check 0.7, C3-7). A field added to the
    /// form is a member here, so "unchanged since read", the carried input and a reset cannot miss it.
    /// </summary>
    private sealed record ModelFormDraft(
        string Name,
        string BaseUrl,
        ChatProtocol Protocol,
        CacheLifetime CacheLifetime,
        string Model,
        string ContextWindow,
        string OutputLimit,
        bool ToolCalls,
        bool ImageInput,
        ModelKind Kind)
    {
        public static ModelFormDraft Empty { get; } =
            new(string.Empty, string.Empty, ChatProtocol.ChatCompletions, CacheLifetime.OneHour, string.Empty, string.Empty, string.Empty, false, false, ModelKind.Chat);
    }

    /// <summary>What the form was filled with by the last read; a different <see cref="Snapshot"/> means the reader is editing.</summary>
    private ModelFormDraft _shown = ModelFormDraft.Empty;

    /// <summary>What the form holds now.</summary>
    private ModelFormDraft Snapshot() =>
        new(Name, BaseUrl, Protocol, CacheLifetime, Model, ContextWindow, OutputLimit, DeclaresToolCalls, DeclaresImageInput, Kind);

    /// <summary>
    /// Fills the form with <paramref name="draft"/> as it is: a reset or carried input, not an edit, so the capabilities are
    /// not filled again and the model suggestions stay closed.
    /// </summary>
    private void Apply(ModelFormDraft draft)
    {
        _loading = true;
        _settingModel = true;
        Name = draft.Name;
        BaseUrl = draft.BaseUrl;
        Protocol = draft.Protocol;
        CacheLifetime = draft.CacheLifetime;
        Model = draft.Model;
        _settingModel = false;
        _loading = false;
        ContextWindow = draft.ContextWindow;
        OutputLimit = draft.OutputLimit;
        DeclaresToolCalls = draft.ToolCalls;
        DeclaresImageInput = draft.ImageInput;
        Kind = draft.Kind;
    }

    /// <summary>
    /// What the model is for (requirements §10.11.3, item 1): answering, or turning text into vectors for search by meaning.
    /// Chosen when a model is added; a saved model keeps its kind.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChatKind), nameof(IsEmbeddingKind), nameof(ShowsCacheLifetime), nameof(ShowsChatFields))]
    public partial ModelKind Kind { get; set; } = ModelKind.Chat;

    /// <summary>The radio buttons' side of <see cref="Kind"/>.</summary>
    public bool IsChatKind
    {
        get => Kind == ModelKind.Chat;
        set
        {
            if (value)
            {
                Kind = ModelKind.Chat;
            }
        }
    }

    /// <summary>The radio buttons' side of <see cref="Kind"/>.</summary>
    public bool IsEmbeddingKind
    {
        get => Kind == ModelKind.Embedding;
        set
        {
            if (value && CanChooseEmbeddingKind)
            {
                Kind = ModelKind.Embedding;
            }
        }
    }

    /// <summary>The kind is chosen for a model being added; a saved model's kind is shown in the list instead.</summary>
    public bool CanChooseKind => !EditsSavedModel;

    /// <summary>
    /// A connection that speaks Messages has no embeddings (requirements §10.11.3, item 1), so a model added to one is a chat
    /// model: the embedding kind is not enabled, and choosing Messages for a model being added as one makes it a chat model.
    /// </summary>
    public bool CanChooseEmbeddingKind => Protocol != ChatProtocol.Messages;

    /// <summary>The embedding kind's tooltip while it is not enabled; null otherwise.</summary>
    public string? EmbeddingKindBlockedReason => CanChooseEmbeddingKind ? null : UiText.EmbeddingKindOnMessages;

    /// <summary>The answer's settings (context, capabilities, output limit, cache) apply to a chat model only.</summary>
    public bool ShowsChatFields => Kind == ModelKind.Chat;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyPlaceholder), nameof(SavedKeyApplies))]
    public partial string BaseUrl { get; set; } = string.Empty;

    public IReadOnlyList<ProviderPreset> Providers { get; } = ProviderPresets.All;

    /// <summary>The protocols a connection can speak, for the picker (requirements §10.11.2, item 1).</summary>
    public IReadOnlyList<ProtocolChoice> Protocols { get; } = [new(ChatProtocol.ChatCompletions), new(ChatProtocol.Messages), new(ChatProtocol.Responses)];

    /// <summary>
    /// Messages in the picker. It is not enabled while the connection shown holds an embedding model, the model edited or one
    /// beside it: its models share the protocol, and the Messages protocol has no embeddings (requirements §10.11.3, item 1).
    /// Neither the picker nor a preset sets it then (a preset whose protocol is Messages is not enabled either,
    /// <see cref="CanChoosePreset"/>); a protocol already stored is shown, not rewritten. A connection with chat
    /// models only, and a model being added as an embedding model on a new connection (<see cref="CanChooseEmbeddingKind"/>),
    /// are not affected.
    /// </summary>
    private ProtocolChoice MessagesChoice => Protocols[1];

    /// <summary>
    /// Whether a preset can be chosen: one whose protocol is Messages cannot while <see cref="MessagesChoice"/> is not enabled,
    /// for the same reason, so both pickers follow one rule. Typing the preset's address still matches it.
    /// </summary>
    public bool CanChoosePreset(ProviderPreset preset) => preset.Protocol != ChatProtocol.Messages || MessagesChoice.IsEnabled;

    /// <summary>Why a preset cannot be chosen, for its tooltip; null while it can.</summary>
    public string? PresetBlockedReason(ProviderPreset preset) => CanChoosePreset(preset) ? null : UiText.MessagesOnEmbeddingConnection;

    /// <summary>The protocol of the connection shown; a preset sets it, and it can be chosen for any address.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedProtocol), nameof(CanChooseEmbeddingKind), nameof(EmbeddingKindBlockedReason))]
    public partial ChatProtocol Protocol { get; set; } = ChatProtocol.ChatCompletions;

    /// <summary>
    /// The picker's side of <see cref="Protocol"/>. A protocol that is not enabled is not taken; the picker itself goes back
    /// to the protocol kept (<c>ModelSettingsForm</c>), since a change notice raised inside the binding's own write is ignored.
    /// </summary>
    public ProtocolChoice SelectedProtocol
    {
        get => Protocols.First(p => p.Value == Protocol);
        set
        {
            if (value is { IsEnabled: true })
            {
                Protocol = value.Value;
            }
        }
    }

    partial void OnProtocolChanged(ChatProtocol value)
    {
        if (!CanChooseEmbeddingKind && CanChooseKind && Kind == ModelKind.Embedding)
        {
            Kind = ModelKind.Chat;
        }

        FillCapabilities();
        OnPropertyChanged(nameof(ShowsCacheLifetime));
    }

    /// <summary>The choices of how long a Messages connection's cache is kept (requirements §10.11.4, item 3).</summary>
    public IReadOnlyList<CacheLifetimeChoice> CacheLifetimes { get; } = [new(CacheLifetime.OneHour), new(CacheLifetime.FiveMinutes), new(CacheLifetime.Off)];

    /// <summary>How long the connection's cache is kept; one hour unless chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCacheLifetime))]
    public partial CacheLifetime CacheLifetime { get; set; } = CacheLifetime.OneHour;

    /// <summary>The picker's side of <see cref="CacheLifetime"/>.</summary>
    public CacheLifetimeChoice SelectedCacheLifetime
    {
        get => CacheLifetimes.First(c => c.Value == CacheLifetime);
        set
        {
            if (value is not null)
            {
                CacheLifetime = value.Value;
            }
        }
    }

    /// <summary>The lifetime is shown under 高级设置 for a Messages connection, the one protocol whose cache is asked for.</summary>
    public bool ShowsCacheLifetime => IsAdvancedOpen && Protocol == ChatProtocol.Messages && Kind == ModelKind.Chat;

    partial void OnIsAdvancedOpenChanged(bool value) => OnPropertyChanged(nameof(ShowsCacheLifetime));

    /// <summary>
    /// The preset matching the address, <see cref="ProviderPresets.Custom"/> for any other address, null while the
    /// address is empty. Choosing a preset fills its address; editing the address re-matches it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyPlaceholder))]
    public partial ProviderPreset? SelectedProvider { get; set; }

    [ObservableProperty]
    public partial string ApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Model { get; set; } = string.Empty;

    /// <summary>Declared context capacity in tokens; empty means unknown and the default applies.</summary>
    [ObservableProperty]
    public partial string ContextWindow { get; set; } = string.Empty;

    /// <summary>The answer output limit in tokens (高级设置); empty sends none and the service decides.</summary>
    [ObservableProperty]
    public partial string OutputLimit { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyPlaceholder), nameof(SavedKeyApplies))]
    public partial bool HasSavedKey { get; private set; }

    /// <summary>The advanced part of the form (the model's capabilities) is open; closed on every visit.</summary>
    [ObservableProperty]
    public partial bool IsAdvancedOpen { get; set; }

    /// <summary>
    /// 工具调用: the model may be offered tools. Filled from the preset for the service and model, and filled again
    /// whenever either changes; the user may override it for the model shown.
    /// </summary>
    [ObservableProperty]
    public partial bool DeclaresToolCalls { get; set; }

    /// <summary>图片输入: images may be sent to the model. Filled and overridden like <see cref="DeclaresToolCalls"/>.</summary>
    [ObservableProperty]
    public partial bool DeclaresImageInput { get; set; }

    /// <summary>A key is saved and the address is still the service it was saved for, so an empty key field keeps it.</summary>
    public bool SavedKeyApplies => HasSavedKey && ServiceAddress.SameService(_saved?.BaseUrl, BaseUrl);

    /// <summary>
    /// Shown inside the empty key field: a saved key that still applies (leaving it empty keeps it), the key another
    /// service needs, or what the preset needs.
    /// </summary>
    public string KeyPlaceholder =>
        SavedKeyApplies ? UiText.KeySavedPlaceholder
        : ServiceAddress.IsOnThisMachine(BaseUrl) ? UiText.KeyNotNeededPlaceholder
        : SelectedProvider?.KeyPlaceholder ?? (HasSavedKey ? UiText.KeyOtherServicePlaceholder : UiText.KeyMissingPlaceholder);

    /// <summary>Every model the service listed at the last fetch.</summary>
    public ObservableCollection<string> AvailableModels { get; } = [];

    /// <summary>The fetched models shown under the model field: all of them when the list opens, narrowed while typing.</summary>
    public ObservableCollection<string> ModelSuggestions { get; } = [];

    [ObservableProperty]
    public partial bool IsModelListOpen { get; set; }

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; private set; }

    /// <summary>A failed connection test or model list, as the failure block (D2 §2.1); in place of <see cref="Status"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    public partial FailureViewModel? Failure { get; private set; }

    public bool HasFailure => Failure is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DiscoverCommand), nameof(TestCommand), nameof(RemoveKeyCommand), nameof(ConfirmKeyRemovalCommand),
        nameof(RemoveConnectionCommand), nameof(RemoveModelCommand), nameof(ConfirmRemovalCommand),
        nameof(SaveKeepingMeaningSearchCommand), nameof(SaveTurningMeaningSearchOffCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>
    /// The statement shown before a save that moves the connection of the model for search by meaning to another service
    /// elsewhere (requirements §10.11.3, item 2): the save waits for the user's answer, keep it on there or turn it off.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingMeaningMove))]
    public partial string? MeaningMoveQuestion { get; private set; }

    public bool IsConfirmingMeaningMove => MeaningMoveQuestion is not null;

    /// <summary>The saved connection names a key (found or not), so 移除密钥 is offered (D2 §2.3).</summary>
    [ObservableProperty]
    public partial bool CanRemoveKey { get; private set; }

    /// <summary>Requests use the key: the user is asked whether to stop them and remove it.</summary>
    [ObservableProperty]
    public partial bool IsConfirmingKeyRemoval { get; private set; }

    /// <summary>How many requests the removal would stop, in words.</summary>
    [ObservableProperty]
    public partial string? KeyRemovalQuestion { get; private set; }

    /// <summary>移除密钥: at once when no request uses the key, otherwise after the user's yes.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RemoveKeyAsync() => RemoveSavedKeyAsync(stopRequests: false);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ConfirmKeyRemovalAsync() => RemoveSavedKeyAsync(stopRequests: true);

    [RelayCommand]
    private void CancelKeyRemoval()
    {
        IsConfirmingKeyRemoval = false;
        KeyRemovalQuestion = null;
    }

    private Task RemoveSavedKeyAsync(bool stopRequests) => RunAsync(async () =>
    {
        IsConfirmingKeyRemoval = false;
        KeyRemovalQuestion = null;
        // A key store that is locked or does not answer leaves the item for the next cleanup (D2 §2.6); the page says so.
        var removal = Target.ConnectionId is { } connection
            ? await _settings.RemoveKeyAsync(connection, stopRequests, CancellationToken.None)
            : new KeyRemoval(Removed: true, RequestsUsingKey: 0);
        if (!removal.Removed)
        {
            KeyRemovalQuestion = UiText.ModelKeyInUse(removal.RequestsUsingKey);
            IsConfirmingKeyRemoval = true;
            return;
        }

        await LoadAsync();
        Report(removal.KeyLeft ? UiText.ModelKeyLeft : UiText.ModelKeyRemoved, isError: false);
    });

    /// <summary>移除连接: asks first, then removes the connection with its models and key (requirements §10.11.2, item 9).</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void RemoveConnection()
    {
        if (_saved is null || Target.ConnectionId is null)
        {
            return;
        }

        _removingConnection = true;
        _stopRequestsOnRemoval = false;
        RemovalQuestion = UiText.RemoveConnectionQuestion(_saved.ConnectionName, _connectionModels);
    }

    /// <summary>移除模型: one model of a connection that holds others; asks first.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void RemoveModel()
    {
        if (_saved is null || !CanRemoveModel)
        {
            return;
        }

        _removingConnection = false;
        _stopRequestsOnRemoval = false;
        RemovalQuestion = UiText.RemoveModelQuestion(_saved.Model);
    }

    [RelayCommand]
    private void CancelRemoval() => RemovalQuestion = null;

    /// <summary>The user's yes to the question asked; a key in use asks once more, about stopping its requests.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ConfirmRemovalAsync() => RunAsync(async () =>
    {
        RemovalQuestion = null;
        var removal = _removingConnection
            ? await _settings.RemoveConnectionAsync(Target.ConnectionId!, _stopRequestsOnRemoval, CancellationToken.None)
            : await _settings.RemoveModelAsync(Target.ModelConfigId!, CancellationToken.None);

        switch (removal.Outcome)
        {
            case ConnectionRemovalOutcome.KeyInUse:
                _stopRequestsOnRemoval = true;
                RemovalQuestion = UiText.ConnectionKeyInUse(removal.RequestsUsingKey);
                return;
            case ConnectionRemovalOutcome.HoldsCurrentModel:
                Report(_removingConnection ? UiText.ConnectionHoldsCurrentModel : UiText.ModelIsCurrent, isError: true);
                return;
            case ConnectionRemovalOutcome.LastModel:
                _removingConnection = true;
                RemovalQuestion = UiText.RemoveConnectionQuestion(_saved?.ConnectionName ?? string.Empty, 1);
                return;
        }

        // What was shown is gone: the form shows the current model (or a new connection when none is left).
        var connection = _removingConnection;
        await ShowCurrentAsync();
        Report(!connection ? UiText.ModelRemoved : removal.KeyLeft ? UiText.ConnectionRemovedKeyLeft : UiText.ConnectionRemoved, isError: false);
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task SaveAsync() => RunAsync(async () =>
    {
        _ = TakeMeaningMoveAnswer();
        if (await MeaningMoveStatementAsync() is { } statement)
        {
            // Nothing is saved until the user answers.
            MeaningMoveQuestion = statement;
            return;
        }

        await SaveFormAsync(meaningSearchStatedFor: null);
    });

    /// <summary>The user's yes to the statement before the move: saved, and search by meaning goes on at the new address.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task SaveKeepingMeaningSearchAsync() => RunAsync(() => SaveFormAsync(TakeMeaningMoveAnswer()));

    /// <summary>The user's no: saved, and search by meaning is turned off.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task SaveTurningMeaningSearchOffAsync() => RunAsync(() =>
    {
        _ = TakeMeaningMoveAnswer();
        return SaveFormAsync(meaningSearchStatedFor: null);
    });

    /// <summary>The address the waiting statement was made for; the question closes.</summary>
    private string? TakeMeaningMoveAnswer()
    {
        var stated = _meaningStatedFor;
        _meaningStatedFor = null;
        MeaningMoveQuestion = null;
        return stated;
    }

    /// <summary>
    /// The statement of requirements §10.11.3, item 2, when this save would move the connection of the model for search by
    /// meaning to another service elsewhere (health check P8-3); null otherwise, or when the amount cannot be read: the save
    /// then turns search by meaning off and says so.
    /// </summary>
    private async Task<string?> MeaningMoveStatementAsync()
    {
        var baseUrl = ModelSettingsService.NormalizeBaseUrl(BaseUrl);
        if (_index is null || Target.ConnectionId is not { } connection
            || await _settings.GetEmbeddingAsync(CancellationToken.None) is not { } embedding
            || embedding.ConnectionId != connection || !ServiceAddress.MovesElsewhere(embedding.BaseUrl, baseUrl))
        {
            return null;
        }

        long characters;
        try
        {
            characters = await _index.IndexedCharactersAsync(CancellationToken.None);
        }
#pragma warning disable CA1031 // Without the amount there is no statement: the save turns search by meaning off and says so.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            Services.DesktopLog.Swallowed(swallowed);
            return null;
        }

        _meaningStatedFor = baseUrl;
        var host = Conversations.ModelPicker.HostOf(baseUrl);
        return UiText.MeaningSearchMoveConsent(embedding.Model, Name.Trim() is { Length: > 0 } name ? name : new Uri(baseUrl).Host, host, characters);
    }

    private async Task SaveFormAsync(string? meaningSearchStatedFor)
    {
        var declared = _capabilities
            .With(ModelCapability.ToolCalls, DeclaresToolCalls)
            .With(ModelCapability.ImageInput, DeclaresImageInput);
        var wasCurrent = _saved is not null && EditsSavedModel
                         && (await _settings.GetAsync(CancellationToken.None))?.ModelConfigId == Target.ModelConfigId;
        var (saved, turnedOff) = await _settings.SaveAsync(
            new ModelSettingsInput(
                Name,
                BaseUrl,
                Model,
                ApiKey,
                ParseTokens(ContextWindow, ModelSettingsProblem.InvalidContextWindow),
                declared,
                ParseTokens(OutputLimit, ModelSettingsProblem.InvalidOutputLimit))
            { Protocol = Protocol, CacheLifetime = CacheLifetime, Kind = Kind, MeaningSearchStatedFor = meaningSearchStatedFor },
            Target,
            CancellationToken.None);
        _target = ModelTarget.Existing(saved);
        ApiKey = string.Empty;
        await LoadAsync();
        var isCurrent = (await _settings.GetAsync(CancellationToken.None))?.ModelConfigId == saved.ModelConfigId;
        Report(
            turnedOff ? UiText.MeaningSearchTurnedOff(Conversations.ModelPicker.HostOf(saved.BaseUrl))
            : saved.Kind == ModelKind.Embedding ? UiText.EmbeddingModelSaved
            : isCurrent || wasCurrent ? UiText.SettingsSaved : UiText.ModelSaved,
            isError: false);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task DiscoverAsync() => RunAsync(async () =>
    {
        var models = await _settings.DiscoverModelsAsync(Target.ConnectionId, BaseUrl, ApiKey, CancellationToken.None);
        _modelsFrom = BaseUrl;
        AvailableModels.Clear();
        foreach (var model in models)
        {
            AvailableModels.Add(model);
        }

        Report(models.Count == 0 ? UiText.NoModelsFound : UiText.ModelsFound(models.Count), isError: models.Count == 0);
        if (models.Contains(Model.Trim()))
        {
            await ReadLocalDetailsAsync();
        }

        // Show what was found at once, whatever is already typed; typing narrows it from here.
        OpenModelList();
    });

    /// <summary>Opens the suggestions with every fetched model (on fetch, focus, click or the field's arrow).</summary>
    public void OpenModelList()
    {
        Suggest(AvailableModels);
        IsModelListOpen = ModelSuggestions.Count > 0;
    }

    [RelayCommand]
    private void ChooseModel(string? model)
    {
        if (model is null)
        {
            return;
        }

        _settingModel = true;
        Model = model;
        _settingModel = false;
        IsModelListOpen = false;
        _ = ReadLocalDetailsAsync();
    }

    /// <summary>
    /// For a server on this machine, what it says about the model in the field (requirements §10.11.2, item 5): its capabilities
    /// and the context it runs with fill the form, as a preset would; anything it does not tell stays as declared.
    /// </summary>
    internal async Task ReadLocalDetailsAsync()
    {
        var model = Model.Trim();
        if (!ServiceAddress.IsOnThisMachine(BaseUrl) || model.Length == 0)
        {
            return;
        }

        Application.Ai.ModelDetails? details;
        try
        {
            details = await _settings.DescribeModelAsync(Target.ConnectionId, BaseUrl, ApiKey, model, CancellationToken.None);
        }
#pragma warning disable CA1031 // Only a help to fill the form: what is not read is declared by hand.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            Services.DesktopLog.Swallowed(swallowed);
            return;
        }

        if (details is null || Model.Trim() != model)
        {
            return;
        }

        if (details.Capabilities is { } capabilities)
        {
            _capabilities = capabilities;
            DeclaresToolCalls = capabilities.ToolCalls;
            DeclaresImageInput = capabilities.ImageInput;
        }

        if (details.ContextWindowTokens is { } window)
        {
            ContextWindow = window.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        Report(UiText.LocalDetailsRead((details.Capabilities ?? _capabilities) with { ContextWindowTokens = details.ContextWindowTokens }), isError: false);
    }

    partial void OnModelChanged(string value)
    {
        FillCapabilities();
        if (_settingModel || AvailableModels.Count == 0)
        {
            return;
        }

        // Typed text narrows the suggestions; a name that matches none is kept as typed and the list closes.
        var typed = value.Trim();
        Suggest(typed.Length == 0 ? AvailableModels : AvailableModels.Where(m => m.Contains(typed, StringComparison.OrdinalIgnoreCase)));
        IsModelListOpen = ModelSuggestions.Count > 0 && !(ModelSuggestions.Count == 1 && ModelSuggestions[0] == typed);
    }

    partial void OnBaseUrlChanged(string value)
    {
        // A statement before a move names the address it was made for.
        MeaningMoveQuestion = null;
        _meaningStatedFor = null;

        // Models fetched from another host do not belong to this one, however the address changed.
        if (_modelsFrom is not null && !ServiceAddress.SameService(_modelsFrom, value))
        {
            DropModels();
        }

        if (!_applyingPreset)
        {
            SelectedProvider = PresetFor(value);
        }

        FillCapabilities();
    }

    /// <summary>
    /// Shows what the model as now typed can do: what was saved for it when it is the saved model on the saved service and
    /// was ever declared, otherwise the preset's suggestion for the service and model. Unknown is off. Any override the
    /// user made belonged to the model shown before and is dropped.
    /// </summary>
    private void FillCapabilities()
    {
        if (_loading)
        {
            return;
        }

        var model = Model.Trim();
        _capabilities = _saved is not null && _saved.Model == model && ServiceAddress.SameService(_saved.BaseUrl, BaseUrl)
                                            && WasDeclared(_saved.Capabilities)
            ? _saved.Capabilities
            : ModelCapabilityPresets.Suggest(BaseUrl, model, Protocol);
        DeclaresToolCalls = _capabilities.ToolCalls;
        DeclaresImageInput = _capabilities.ImageInput;
    }

    /// <summary>
    /// Settings saved before capabilities could be declared hold the bare protocol defaults; those are not a statement
    /// about the model, so the preset's suggestion is shown instead (and saved with the next save).
    /// </summary>
    private static bool WasDeclared(ModelCapabilities saved) =>
        saved with { ContextWindowTokens = null } != ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions);

    private void DropModels()
    {
        _modelsFrom = null;
        AvailableModels.Clear();
        ModelSuggestions.Clear();
        IsModelListOpen = false;
    }

    /// <summary>The preset an address matches: none while it is empty, Custom for any other address.</summary>
    private static ProviderPreset? PresetFor(string baseUrl) =>
        baseUrl.Trim().Length == 0 ? null : ProviderPresets.Match(baseUrl) ?? ProviderPresets.Custom;

    partial void OnSelectedProviderChanged(ProviderPreset? value)
    {
        if (value?.BaseUrl is not { } url || ProviderPresets.Match(BaseUrl) == value)
        {
            return;
        }

        if (!CanChoosePreset(value))
        {
            // Not enabled: nothing of the preset applies, and the preset goes back to the address's. The picker follows in
            // ModelSettingsForm, since a change notice raised inside the binding's own write is ignored.
            SelectedProvider = PresetFor(BaseUrl);
            return;
        }

        // A name that was empty, another preset's name or the old address's host (the saved default) follows the preset.
        var trimmed = Name.Trim();
        var followsPreset = trimmed.Length == 0 || ProviderPresets.All.Any(p => p.Name == trimmed)
            || (Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out var old) && string.Equals(old.Host, trimmed, StringComparison.OrdinalIgnoreCase));

        // Only a real address of another host counts; filling an empty field keeps whatever was typed beside it.
        var otherService = Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out _) && !ServiceAddress.SameService(BaseUrl, url);
        _applyingPreset = true;
        BaseUrl = url;
        _applyingPreset = false;
        Protocol = value.Protocol;

        DropModels();
        if (followsPreset)
        {
            Name = value.Name;
        }

        if (otherService)
        {
            // A typed key and a model name belong to the service they were typed for; the saved model comes back when
            // the preset returns to the saved service.
            ApiKey = string.Empty;
            _settingModel = true;
            Model = _saved is not null && ServiceAddress.SameService(_saved.BaseUrl, url) ? _saved.Model : string.Empty;
            _settingModel = false;
        }
    }

    private void Suggest(IEnumerable<string> models)
    {
        var list = models.ToList();
        if (list.SequenceEqual(ModelSuggestions))
        {
            return;
        }

        ModelSuggestions.Clear();
        foreach (var model in list)
        {
            ModelSuggestions.Add(model);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task TestAsync() => RunAsync(async () =>
    {
        var result = Kind == ModelKind.Embedding
            ? await _settings.TestEmbeddingAsync(Target.ConnectionId, BaseUrl, Model, ApiKey, CancellationToken.None)
            : await _settings.TestAsync(Target.ConnectionId, BaseUrl, Model, ApiKey, Protocol, CancellationToken.None);
        if (result.Succeeded)
        {
            Report(UiText.TestSucceeded, isError: false);
        }
        else
        {
            ReportFailure(result.Error, result.Details ?? Application.Diagnostics.FailureDetails.Kept(DateTimeOffset.UtcNow, Model, result.Detail));
        }
    });

    private bool IsIdle() => !IsBusy;

    private async Task LoadAsync()
    {
        var all = await _settings.ListAsync(CancellationToken.None);
        if (_target is null || (_target.ConnectionId is { } c && all.All(m => m.ConnectionId != c))
                            || (_target.ModelConfigId is { } m && all.All(x => x.ModelConfigId != m)))
        {
            // Following the current model, or what was shown is gone: the current model, else a new connection.
            _target = await _settings.GetAsync(CancellationToken.None) is { } current ? ModelTarget.Existing(current) : null;
        }

        var connection = all.Where(m => m.ConnectionId == Target.ConnectionId).ToList();
        _connectionModels = connection.Count;
        MessagesChoice.IsEnabled = !connection.Any(m => m.Kind == ModelKind.Embedding);
        CanRemoveModel = EditsSavedModel && _connectionModels > 1;
        OnPropertyChanged(nameof(Target));
        OnPropertyChanged(nameof(EditsSavedModel));
        OnPropertyChanged(nameof(CanChooseKind));
        var saved = Target.ModelConfigId is { } id
            ? connection.FirstOrDefault(m => m.ModelConfigId == id)
            : connection.FirstOrDefault() is { } sibling
                ? sibling with { ModelConfigId = string.Empty, Model = string.Empty, MaxOutputTokens = null, Capabilities = ModelCapabilities.DefaultsFor(sibling.Protocol), Kind = ModelKind.Chat }
                : null;
        Heading = saved is null ? UiText.NewConnectionHeading
            : EditsSavedModel ? UiText.EditingHeading(saved.ConnectionName, saved.Model)
            : UiText.NewModelHeading(saved.ConnectionName);
        if (saved is null)
        {
            _saved = null;
            CanRemoveKey = false;
            HasSavedKey = false;
            _shown = Snapshot();
            OnPropertyChanged(nameof(SavedKeyApplies));
            OnPropertyChanged(nameof(KeyPlaceholder));
            return;
        }

        _saved = saved;
        _loading = true;
        Kind = saved.Kind;
        Protocol = saved.Protocol;
        CacheLifetime = saved.CacheLifetime;
        Name = saved.ConnectionName;
        BaseUrl = saved.BaseUrl;
        _settingModel = true;
        Model = saved.Model;
        _settingModel = false;
        _loading = false;
        FillCapabilities();
        ContextWindow = saved.Capabilities.ContextWindowTokens?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        OutputLimit = saved.MaxOutputTokens?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        _shown = Snapshot();
        CanRemoveKey = saved.CredentialRef.Length > 0;
        HasSavedKey = await _settings.SavedKeyExistsAsync(saved.ConnectionId, CancellationToken.None);
        if (!CanRemoveKey && !ServiceAddress.IsOnThisMachine(saved.BaseUrl))
        {
            // The key was removed: the connection is not set up until one is entered.
            Report(UiText.ModelKeyNotSet, isError: false);
        }
        else if (CanRemoveKey && !HasSavedKey)
        {
            // A restored backup can point at a key replaced and deleted since: say so instead of "saved".
            Report(UiText.SavedKeyMissing, isError: true);
        }

        OnPropertyChanged(nameof(SavedKeyApplies));
        OnPropertyChanged(nameof(KeyPlaceholder));
    }

    private static int? ParseTokens(string text, ModelSettingsProblem invalid)
    {
        var digits = text.Replace(",", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal).Trim();
        if (digits.Length == 0)
        {
            return null;
        }

        return int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tokens)
            ? tokens
            : throw new ModelSettingsException(invalid);
    }

    private async Task RunAsync(Func<Task> action)
    {
        IsBusy = true;
        Status = null;
        Failure = null;
        try
        {
            await action();
        }
        catch (ModelSettingsException ex)
        {
            Report(UiText.SettingsProblem(ex.Problem), isError: true);
        }
        catch (ChatClientException ex)
        {
            ReportFailure(ex.Kind, Application.Diagnostics.FailureDetails.Of(ex, DateTimeOffset.UtcNow, null, TimeSpan.Zero) with { Duration = null });
        }
        catch (CredentialUnavailableException ex)
        {
            Report(ex.MaxBytes is { } max ? UiText.CredentialTooLong(max) : UiText.CredentialUnavailable(ex.Message), isError: true);
        }
        catch (StorageWriteException)
        {
            // Health check 2026-11-12: nothing was stored; what was typed stays on the page.
            Report(UiText.RowStoragePaused, isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Report(string message, bool isError)
    {
        Failure = null;
        Status = message;
        StatusIsError = isError;
    }

    /// <summary>The page is already where the fix is, so the block has no link; it says what to do and holds the details.</summary>
    private void ReportFailure(Core.Conversations.GenerationErrorKind? kind, Application.Diagnostics.FailureDetails details)
    {
        Status = null;
        StatusIsError = true;
        Failure = new FailureViewModel(UiText.ConnectionFailed(kind), UiText.ConnectionAdvice(kind, details.HttpStatus, BaseUrl), details: details);
    }
}
