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
        Loaded = RefreshAsync();
    }

    internal Task Loaded { get; private set; }

    /// <summary>The list was read again (the current model may be another one now).</summary>
    public event EventHandler? Refreshed;

    public ModelSettingsViewModel Editor { get; }

    public ObservableCollection<ModelConnectionItem> Connections { get; } = [];

    [ObservableProperty]
    public partial bool HasConnections { get; private set; }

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

        Loaded = RefreshAsync();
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
            Loaded = RefreshAsync();
        }
        else
        {
            _dispatcher.Post(() => Loaded = RefreshAsync());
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

    private async Task RefreshAsync()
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

        if (_disposed)
        {
            return;
        }

        Connections.Clear();
        foreach (var connection in all.GroupBy(m => m.ConnectionId))
        {
            Connections.Add(new ModelConnectionItem(
                [.. connection.Select(m => new ModelConnectionModel(m, m.ModelConfigId == current, EditAsync, UseAsync))],
                AddModelAsync));
        }

        HasConnections = Connections.Count > 0;
        MarkEditing();
        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}
