using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>One saved model in the list: its name, what it can do, whether it is current, and whether the form shows it.</summary>
public sealed partial class ModelConnectionModel : ObservableObject
{
    internal ModelConnectionModel(ModelSettings model, bool isCurrent, Func<ModelSettings, Task> edit, Func<ModelSettings, Task> use)
    {
        Settings = model;
        IsCurrent = isCurrent;
        EditCommand = new AsyncRelayCommand(() => edit(model));
        UseCommand = new AsyncRelayCommand(() => use(model));
    }

    internal ModelSettings Settings { get; }

    public string Id => Settings.ModelConfigId;

    public string Name => Settings.Model;

    public string Summary => Settings.Kind == Core.Models.ModelKind.Embedding ? UiText.EmbeddingModelSummary : UiText.CapabilitySummary(Settings.Capabilities);

    public bool IsCurrent { get; }

    /// <summary>Only a chat model can be the current model: an embedding model never answers.</summary>
    public bool CanUse => !IsCurrent && Settings.Kind == Core.Models.ModelKind.Chat;

    public string UseTip => UiText.UseModelTip(Settings.Model);

    public string EditName => UiText.EditModelName(Settings.Model);

    /// <summary>The form below edits this model.</summary>
    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    public IAsyncRelayCommand EditCommand { get; }

    public IAsyncRelayCommand UseCommand { get; }
}

/// <summary>One saved connection in the list, with its models.</summary>
public sealed class ModelConnectionItem
{
    internal ModelConnectionItem(IReadOnlyList<ModelConnectionModel> models, Func<string, Task> addModel)
    {
        Models = models;
        var first = models[0].Settings;
        Id = first.ConnectionId;
        Name = first.ConnectionName;
        Details = $"{Conversations.ModelPicker.HostOf(first.BaseUrl)} · {UiText.ProtocolName(first.Protocol)}";
        AddModelCommand = new AsyncRelayCommand(() => addModel(Id));
    }

    public string Id { get; }

    public string Name { get; }

    /// <summary>Its host and protocol.</summary>
    public string Details { get; }

    public IReadOnlyList<ModelConnectionModel> Models { get; }

    public IAsyncRelayCommand AddModelCommand { get; }
}

/// <summary>One choice of the model for background work: "same as the current model" (null) or a saved model.</summary>
public sealed record BackgroundChoice(string? ModelConfigId, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// One choice of the model for search by meaning: off (null) or a saved embedding model. <paramref name="OnMessages"/> marks
/// the stored choice of a model on a Messages connection, which is shown but never offered (requirements §10.11.3, item 1).
/// </summary>
public sealed record EmbeddingChoice(string? ModelConfigId, string Label, bool OnMessages = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// 设置 › 模型连接 as a list (requirements §10.11.2, item 1): the saved connections with their models, which is current, and
/// the way to add a connection or a model. The form under it (<see cref="ModelSettingsViewModel"/>) edits one of them.
/// </summary>
public sealed partial class ModelConnectionsViewModel : ViewModelBase, IDisposable
{
    private readonly IModelSettings _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly Application.MeaningSearch.IMeaningIndex _index;
    private IReadOnlyList<ModelSettings> _all = [];
    private bool _disposed;

    public ModelConnectionsViewModel(IModelSettings settings, ModelSettingsViewModel editor, IUiDispatcher dispatcher, Application.MeaningSearch.IMeaningIndex index)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        _index = index;
        Editor = editor;
        _settings.Changed += OnChanged;
        _index.Changed += OnIndexChanged;
        Editor.PropertyChanged += OnEditorChanged;
        MeaningIndexStatus = UiText.MeaningIndexStatus(_index.State);
        Loaded = Refresh();
    }

    internal Task Loaded { get; private set; }

    /// <summary>The list was read again (the current model may be another one now).</summary>
    public event EventHandler? Refreshed;

    public ModelSettingsViewModel Editor { get; }

    public ObservableCollection<ModelConnectionItem> Connections { get; } = [];

    [ObservableProperty]
    public partial bool HasConnections { get; private set; }

    /// <summary>The choices for the model for background work: the current model first, then every saved model.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BackgroundChoice> BackgroundChoices { get; private set; } = [];

    /// <summary>The model for background work (requirements §10.11.2, item 3); choosing one saves it at once.</summary>
    [ObservableProperty]
    public partial BackgroundChoice? Background { get; set; }

    /// <summary>Why the last choice could not be saved; null after a save that worked.</summary>
    [ObservableProperty]
    public partial string? BackgroundStatus { get; private set; }

    private bool _showingBackground;

    partial void OnBackgroundChanged(BackgroundChoice? value)
    {
        if (!_showingBackground && value is not null)
        {
            BackgroundSaved = SaveBackgroundAsync(value);
        }
    }

    /// <summary>The latest save of the model for background work (tests).</summary>
    internal Task BackgroundSaved { get; private set; } = Task.CompletedTask;

    private async Task SaveBackgroundAsync(BackgroundChoice choice)
    {
        try
        {
            await _settings.SetBackgroundAsync(choice.ModelConfigId, CancellationToken.None);
            BackgroundStatus = null;
        }
#pragma warning disable CA1031 // Said beside the choice; the next read shows what is saved.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            BackgroundStatus = UiText.BackgroundModelSaveFailed;
        }
    }

    /// <summary>
    /// The choices for the model for search by meaning: off first, then every saved embedding model on a connection that speaks
    /// Chat Completions or Responses (requirements §10.11.3, item 1). A stored choice on a Messages connection (an older version
    /// could store one; the form no longer offers Messages to a connection with an embedding model) is not rewritten: it comes
    /// last, marked, so the setting shows what is stored.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<EmbeddingChoice> EmbeddingChoices { get; private set; } = [];

    /// <summary>
    /// The model for search by meaning (requirements §10.11.3, item 1). Choosing one on this machine saves it at once; one
    /// elsewhere first shows what will be sent (<see cref="MeaningConsent"/>, item 2) and is saved only when confirmed.
    /// </summary>
    [ObservableProperty]
    public partial EmbeddingChoice? Embedding { get; set; }

    /// <summary>Why the last choice could not be saved; null after a save that worked.</summary>
    [ObservableProperty]
    public partial string? EmbeddingStatus { get; private set; }

    /// <summary>What turning it on would send, while the user decides; null otherwise.</summary>
    [ObservableProperty]
    public partial string? MeaningConsent { get; private set; }

    /// <summary>Where the index stands (building, paused, ready); null while search by meaning is off.</summary>
    [ObservableProperty]
    public partial string? MeaningIndexStatus { get; private set; }

    private bool _showingEmbedding;
    private string? _savedEmbedding;
    private EmbeddingChoice? _awaitingConsent;

    /// <summary>The address the statement waiting for consent names.</summary>
    private string? _consentFor;

    partial void OnEmbeddingChanged(EmbeddingChoice? value)
    {
        if (!_showingEmbedding && value is not null)
        {
            EmbeddingSaved = ChooseEmbeddingAsync(value);
        }
    }

    /// <summary>The latest choice of the model for search by meaning (tests).</summary>
    internal Task EmbeddingSaved { get; private set; } = Task.CompletedTask;

    private async Task ChooseEmbeddingAsync(EmbeddingChoice choice)
    {
        _awaitingConsent = null;
        MeaningConsent = null;
        if (choice.ModelConfigId == _savedEmbedding)
        {
            return;
        }

        if (choice.OnMessages)
        {
            // Shown only while it is the stored choice: once another is saved, it is not chosen again.
            ShowEmbedding(_savedEmbedding);
            return;
        }

        var model = _all.FirstOrDefault(m => m.ModelConfigId == choice.ModelConfigId);
        if (model is not null && !ServiceAddress.IsOnThisMachine(model.BaseUrl))
        {
            long characters;
            try
            {
                characters = await _index.IndexedCharactersAsync(CancellationToken.None);
            }
#pragma warning disable CA1031 // Without the estimate nothing is turned on; the choice goes back.
            catch (Exception swallowed)
#pragma warning restore CA1031
            {
                DesktopLog.Swallowed(swallowed);
                EmbeddingStatus = UiText.MeaningSearchSaveFailed;
                ShowEmbedding(_savedEmbedding);
                return;
            }

            _awaitingConsent = choice;
            _consentFor = model.BaseUrl;
            MeaningConsent = UiText.MeaningSearchConsent(model.ConnectionName, Conversations.ModelPicker.HostOf(model.BaseUrl), characters);
            return;
        }

        await SaveEmbeddingAsync(choice, statedFor: null);
    }

    /// <summary>Turns search by meaning on with the model elsewhere that waits for consent.</summary>
    [RelayCommand]
    private async Task ConfirmMeaningSearchAsync()
    {
        if (_awaitingConsent is not { } choice)
        {
            return;
        }

        _awaitingConsent = null;
        MeaningConsent = null;
        EmbeddingSaved = SaveEmbeddingAsync(choice, _consentFor);
        await EmbeddingSaved;
    }

    /// <summary>Leaves the setting as it was: nothing is sent.</summary>
    [RelayCommand]
    private void CancelMeaningSearch()
    {
        _awaitingConsent = null;
        MeaningConsent = null;
        ShowEmbedding(_savedEmbedding);
    }

    /// <summary>
    /// Saves the choice. One that no longer matches the list it was made from, its model now at a service elsewhere that
    /// <paramref name="statedFor"/> does not name, is refused and goes back; the list, read again, shows where the model is.
    /// </summary>
    private async Task SaveEmbeddingAsync(EmbeddingChoice choice, string? statedFor)
    {
        try
        {
            await _settings.SetEmbeddingAsync(choice.ModelConfigId, statedFor, CancellationToken.None);
            _savedEmbedding = choice.ModelConfigId;
            EmbeddingStatus = null;
        }
#pragma warning disable CA1031 // Said beside the choice; the next read shows what is saved.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            EmbeddingStatus = UiText.MeaningSearchSaveFailed;
            ShowEmbedding(_savedEmbedding);
        }
    }

    private void ShowEmbedding(string? modelConfigId)
    {
        _showingEmbedding = true;
        Embedding = EmbeddingChoices.FirstOrDefault(c => c.ModelConfigId == modelConfigId) ?? (EmbeddingChoices.Count > 0 ? EmbeddingChoices[0] : null);
        _showingEmbedding = false;
    }

    private void OnIndexChanged(object? sender, EventArgs e) =>
        _dispatcher.Post(() => MeaningIndexStatus = UiText.MeaningIndexStatus(_index.State));

    /// <summary>
    /// The ready entry for a model server on this machine (requirements §10.11.2, item 5): a new connection with the local
    /// server's address and no key, and its models listed at once (nothing leaves the machine, nothing is billed).
    /// </summary>
    [RelayCommand]
    private async Task AddLocalServerAsync()
    {
        await Editor.ShowAsync(ModelTarget.NewConnection);
        Editor.SelectedProvider = ProviderPresets.Ollama;
        MarkEditing();
        await Editor.DiscoverCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task AddConnectionAsync()
    {
        await Editor.ShowAsync(ModelTarget.NewConnection);
        MarkEditing();
    }

    private async Task AddModelAsync(string connectionId)
    {
        await Editor.ShowAsync(ModelTarget.NewModel(connectionId));
        MarkEditing();
    }

    private async Task EditAsync(ModelSettings model)
    {
        await Editor.ShowAsync(ModelTarget.Existing(model));
        MarkEditing();
    }

    private async Task UseAsync(ModelSettings model)
    {
        try
        {
            await _settings.SetCurrentAsync(model.ModelConfigId, CancellationToken.None);
        }
#pragma warning disable CA1031 // The list shows what is saved at the next read.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }

        Loaded = Refresh();
        await Loaded;
    }

    public void Dispose()
    {
        _disposed = true;
        _settings.Changed -= OnChanged;
        _index.Changed -= OnIndexChanged;
        Editor.PropertyChanged -= OnEditorChanged;
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        _dispatcher.Post(() => Loaded = Refresh());
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ModelSettingsViewModel.Target))
        {
            MarkEditing();
        }
    }

    private void MarkEditing()
    {
        var editing = Editor.Target.ModelConfigId;
        foreach (var model in Connections.SelectMany(c => c.Models))
        {
            model.IsEditing = model.Id == editing;
        }
    }

    /// <summary>The latest refresh started; an earlier one that ends after it shows nothing (its reads may be older).</summary>
    private int _refreshes;

    /// <summary>
    /// Reads the list, the current model and the model for background work, then shows them in one step: no row of the new list
    /// is visible before its marks (the current model, the one being edited) and the choices are set (CI run 46287980932).
    /// </summary>
    /// <summary>The newest refresh: one that is superseded waits for it, so whoever awaits a refresh sees what is saved now.</summary>
    private Task _latest = Task.CompletedTask;

    private Task Refresh()
    {
        var refresh = RefreshAsync(++_refreshes);
        _latest = refresh;
        return refresh;
    }

    private async Task RefreshAsync(int refresh)
    {
        IReadOnlyList<ModelSettings> all;
        string? current;
        try
        {
            all = await _settings.ListAsync(CancellationToken.None);
            current = (await _settings.GetAsync(CancellationToken.None))?.ModelConfigId;
        }
#pragma warning disable CA1031 // A display: the form still says what is wrong when it saves.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            return;
        }

        string? background;
        string? embedding;
        try
        {
            background = (await _settings.GetBackgroundAsync(CancellationToken.None))?.ModelConfigId;
            embedding = (await _settings.GetEmbeddingAsync(CancellationToken.None))?.ModelConfigId;
        }
#pragma warning disable CA1031 // A display: the choice shows the default until the setting can be read.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            background = null;
            embedding = null;
        }

        if (_disposed)
        {
            return;
        }

        if (refresh != _refreshes)
        {
            await _latest;
            return;
        }

        var editing = Editor.Target.ModelConfigId;
        Connections.Clear();
        foreach (var connection in all.GroupBy(m => m.ConnectionId))
        {
            Connections.Add(new ModelConnectionItem(
                [.. connection.Select(m => new ModelConnectionModel(m, m.ModelConfigId == current, EditAsync, UseAsync) { IsEditing = m.ModelConfigId == editing })],
                AddModelAsync));
        }

        HasConnections = Connections.Count > 0;
        _all = all;
        _showingBackground = true;
        BackgroundChoices = [new BackgroundChoice(null, UiText.BackgroundModelSame), .. all.Where(m => m.Kind == Core.Models.ModelKind.Chat).Select(m => new BackgroundChoice(m.ModelConfigId, UiText.BackgroundModelEntry(m.ConnectionName, m.Model)))];
        Background = BackgroundChoices.FirstOrDefault(c => c.ModelConfigId == background) ?? BackgroundChoices[0];
        _showingBackground = false;

        // A choice waiting for consent stays on screen while the list is read again, unless its model's connection moved to
        // another service since: the statement names the address it was made for (health check P8-3). Nor once the
        // connection speaks Messages, which has no embeddings.
        if (_awaitingConsent is { } waiting && !all.Any(m => m.ModelConfigId == waiting.ModelConfigId && ServiceAddress.SameService(m.BaseUrl, _consentFor)
                                                                && m.Protocol != Core.Models.ChatProtocol.Messages))
        {
            _awaitingConsent = null;
            MeaningConsent = null;
        }

        _savedEmbedding = embedding;
        _showingEmbedding = true;
        var embeddingModels = all.Where(m => m.Kind == Core.Models.ModelKind.Embedding).ToList();
        List<EmbeddingChoice> embeddingChoices =
        [
            new EmbeddingChoice(null, UiText.MeaningSearchOff),
            .. embeddingModels.Where(m => m.Protocol != Core.Models.ChatProtocol.Messages)
                .Select(m => new EmbeddingChoice(m.ModelConfigId, UiText.BackgroundModelEntry(m.ConnectionName, m.Model))),
        ];
        if (embeddingModels.FirstOrDefault(m => m.ModelConfigId == embedding && m.Protocol == Core.Models.ChatProtocol.Messages) is { } stored)
        {
            embeddingChoices.Add(new EmbeddingChoice(stored.ModelConfigId, UiText.MeaningSearchOnMessages(stored.ConnectionName, stored.Model), OnMessages: true));
        }

        EmbeddingChoices = embeddingChoices;
        Embedding = EmbeddingChoices.FirstOrDefault(c => c.ModelConfigId == (_awaitingConsent?.ModelConfigId ?? embedding)) ?? EmbeddingChoices[0];
        _showingEmbedding = false;
        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}
