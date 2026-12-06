using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>One line of the picker's menu: a connection's name above its models, or one saved model.</summary>
/// <param name="ModelConfigId">The model; null for a connection's heading.</param>
public sealed record ModelPickerEntry(string? ModelConfigId, string Text, bool IsCurrent)
{
    public bool IsHeading => ModelConfigId is null;
}

/// <summary>
/// The picker beside the input box (requirements §10.11.2, item 2): it shows the current model and where the next question
/// goes, and lists the saved models by connection. Choosing one makes it the current model for all new questions, in every
/// conversation; a question already accepted keeps its model. Hidden while no model is saved.
/// </summary>
public sealed partial class ModelPicker : ViewModelBase, IDisposable
{
    private readonly IModelSettings _models;
    private readonly IUiDispatcher _dispatcher;
    private bool _disposed;

    public ModelPicker(IModelSettings models, IUiDispatcher dispatcher)
    {
        _models = models;
        _dispatcher = dispatcher;
        _models.Changed += OnChanged;
        Loaded = Refresh();
    }

    /// <summary>The latest read (tests).</summary>
    internal Task Loaded { get; private set; }

    /// <summary>The saved models by connection, each connection's name first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ModelPickerEntry> Entries { get; private set; } = [];

    /// <summary>The current model's name, shown on the button; null while none is chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModels), nameof(AccessibleName))]
    public partial string? CurrentName { get; private set; }

    /// <summary>Where the next question goes, in words: the tooltip and the accessible name.</summary>
    [ObservableProperty]
    public partial string? Tip { get; private set; }

    public bool HasModels => CurrentName is not null;

    public string AccessibleName => UiText.ModelPickerName(CurrentName);

    /// <summary>A model was chosen and saved as current (or choosing it failed).</summary>
    [RelayCommand]
    private async Task ChooseAsync(string? modelConfigId)
    {
        if (modelConfigId is null || Entries.Any(e => e.ModelConfigId == modelConfigId && e.IsCurrent))
        {
            return;
        }

        try
        {
            await _models.SetCurrentAsync(modelConfigId, CancellationToken.None);
        }
#pragma warning disable CA1031 // The picker stays as it was; the next read shows what is saved.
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
        _models.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        _dispatcher.Post(() => Loaded = Refresh());
    }

    /// <summary>The latest read started; an earlier one that ends after it waits for it instead of showing older data.</summary>
    private int _refreshes;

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
        ModelSettings? current;
        try
        {
            // An embedding model never answers (requirements §10.11.3): the picker lists chat models only.
            all = [.. (await _models.ListAsync(CancellationToken.None)).Where(m => m.Kind == Core.Models.ModelKind.Chat)];
            current = await _models.GetAsync(CancellationToken.None);
        }
#pragma warning disable CA1031 // A display: when the settings cannot be read, sending says what is wrong.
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

        if (refresh != _refreshes)
        {
            await _latest;
            return;
        }

        Entries = [.. Build(all, current?.ModelConfigId)];
        CurrentName = current?.Model;
        Tip = current is null ? null : UiText.ModelPickerTip(current.ConnectionName, HostOf(current.BaseUrl));
    }

    private static IEnumerable<ModelPickerEntry> Build(IReadOnlyList<ModelSettings> all, string? current)
    {
        foreach (var connection in all.GroupBy(m => m.ConnectionId))
        {
            yield return new ModelPickerEntry(null, connection.First().ConnectionName, IsCurrent: false);
            foreach (var model in connection)
            {
                yield return new ModelPickerEntry(model.ModelConfigId, model.Model, model.ModelConfigId == current);
            }
        }
    }

    internal static string HostOf(string baseUrl) => Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri.Authority : baseUrl;
}
