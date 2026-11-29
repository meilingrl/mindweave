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

    public string Summary => UiText.CapabilitySummary(Settings.Capabilities);

    public bool IsCurrent { get; }

    public bool CanUse => !IsCurrent;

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
/// 设置 › 模型连接 as a list (requirements §10.11.2, item 1): the saved connections with their models, which is current, and
/// the way to add a connection or a model. The form under it (<see cref="ModelSettingsViewModel"/>) edits one of them.
/// </summary>
public sealed partial class ModelConnectionsViewModel : ViewModelBase, IDisposable
{
    private readonly IModelSettings _settings;
    private readonly IUiDispatcher? _dispatcher;
    private bool _disposed;

    public ModelConnectionsViewModel(IModelSettings settings, ModelSettingsViewModel editor, IUiDispatcher? dispatcher = null)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        Editor = editor;
        _settings.Changed += OnChanged;
        Editor.PropertyChanged += OnEditorChanged;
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
        Editor.PropertyChanged -= OnEditorChanged;
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null)
        {
            Loaded = Refresh();
        }
        else
        {
            _dispatcher.Post(() => Loaded = Refresh());
        }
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
        try
        {
            background = (await _settings.GetBackgroundAsync(CancellationToken.None))?.ModelConfigId;
        }
#pragma warning disable CA1031 // A display: the choice shows the default until the setting can be read.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            background = null;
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
        _showingBackground = true;
        BackgroundChoices = [new BackgroundChoice(null, UiText.BackgroundModelSame), .. all.Select(m => new BackgroundChoice(m.ModelConfigId, UiText.BackgroundModelEntry(m.ConnectionName, m.Model)))];
        Background = BackgroundChoices.FirstOrDefault(c => c.ModelConfigId == background) ?? BackgroundChoices[0];
        _showingBackground = false;
        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}
