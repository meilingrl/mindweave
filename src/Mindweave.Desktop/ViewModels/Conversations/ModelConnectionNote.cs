using CommunityToolkit.Mvvm.ComponentModel;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Storage;
using Mindweave.Core.Models;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// 新探索 while no model is connected (2026-11-17): a workspace exists but the guide's model step was left for later, or
/// the settings were never made. Says so before a question is typed, with the way to 设置; it goes as soon as settings
/// are saved, wherever. The quote panel holds one too (requirements §10.11.1), and reads from the same check whether the
/// connected model refuses a picture with no text, so the panel's note and its marks never disagree.
/// </summary>
public sealed partial class ModelConnectionNote : ViewModelBase, IDisposable
{
    private readonly IModelSettings _models;
    private readonly IConversations _conversations;
    private readonly IUiDispatcher _dispatcher;
    private bool _disposed;

    public ModelConnectionNote(IModelSettings models, IConversations conversations, IUiDispatcher dispatcher)
    {
        _models = models;
        _conversations = conversations;
        _dispatcher = dispatcher;
        conversations.ModelChanged += OnModelChanged;
        Checked = CheckAsync();
    }

    /// <summary>No model settings are saved, or they hold no key.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    /// <summary>A model is connected and it cannot view images (<see cref="ModelRefusesPictures"/>).</summary>
    [ObservableProperty]
    public partial bool RefusesPictures { get; private set; }

    /// <summary>The latest check (tests).</summary>
    internal Task Checked { get; private set; }

    /// <summary>
    /// No model can be asked: none is chosen, or its key was removed since (D2 §2.3). A server on this machine needs no key
    /// (requirements §10.11.2, item 5). A send meets the same rule (<c>SendRejection.NotConfigured</c>).
    /// </summary>
    public static bool IsMissing(ModelSettings? current) =>
        current is null || (current.CredentialRef.Length == 0 && !ServiceAddress.IsOnThisMachine(current.BaseUrl));

    /// <summary>
    /// A picture with no recognized text cannot go to the current model: one is connected and it cannot view images
    /// (requirements §10.11.1). With none connected nothing can be sent, and that is the reason given instead.
    /// </summary>
    public static bool ModelRefusesPictures(ModelSettings? current) =>
        !IsMissing(current) && !current!.Capabilities.Has(ModelCapability.ImageInput);

    /// <summary>Reads <see cref="ModelRefusesPictures"/> for the current model.</summary>
    public static async Task<bool> ModelRefusesPicturesAsync(IModelSettings models)
    {
        ArgumentNullException.ThrowIfNull(models);
        return ModelRefusesPictures(await models.GetAsync(CancellationToken.None));
    }

    public void Dispose()
    {
        _disposed = true;
        _conversations.ModelChanged -= OnModelChanged;
    }

    private void OnModelChanged(object? sender, EventArgs e)
    {
        _dispatcher.Post(() => Checked = CheckAsync());
    }

    private async Task CheckAsync()
    {
        bool missing;
        bool refuses;
        try
        {
            var current = await _models.GetAsync(CancellationToken.None);
            missing = IsMissing(current);
            refuses = ModelRefusesPictures(current);
        }
#pragma warning disable CA1031 // A hint: when the settings cannot be read, sending says what is wrong.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            missing = false;
            refuses = false;
        }

        if (!_disposed)
        {
            RefusesPictures = refuses;
            IsShown = missing;
        }
    }
}
