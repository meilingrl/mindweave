using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Models;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.ViewModels.Quotes;

/// <summary>
/// Where the panel's question goes (requirements §10.11.1): a new exploration in a workspace, or the conversation open in the
/// main window. Quotes from outside never start a branch, so a received conversation, where a question would, is not offered.
/// </summary>
public sealed record QuoteTarget(string Label, WorkspaceId Workspace, ConversationId? Conversation)
{
    public override string ToString() => Label;
}

/// <summary>
/// The panel the menu-bar item opens (requirements §10.11.1): the waiting quotes, numbered, each with its note and where it
/// came from and each removable; one field for the question; and the target line. Sending puts the question there; the
/// quotes it took stop waiting, and the main window comes to that conversation. With no model, the quotes are kept and Send
/// is off, with the reason; a picture with no text is marked when the current model cannot view images.
/// </summary>
public sealed partial class QuotePanelViewModel : ViewModelBase, IDisposable, IQuotePictureSource
{
    private readonly Application.Resources.IResources? _resources;
    private readonly ITextRecognizer? _recognizer;
    private readonly IPendingQuotes _pending;
    private readonly IConversations _conversations;
    private readonly IModelSettings _models;
    private readonly Workbench _workbench;
    private readonly Action<WorkspaceId, ConversationId> _opened;
    private readonly IUiDispatcher _dispatcher;
    private bool _syncing;
    private bool _seesImages = true;
    private bool _disposed;

    public QuotePanelViewModel(IPendingQuotes pending, IConversations conversations, IModelSettings models, Workbench workbench, IUiDispatcher dispatcher, Shortcut shortcut, Action<WorkspaceId, ConversationId> opened,
        Application.Resources.IResources? resources = null, ITextRecognizer? recognizer = null)
    {
        _resources = resources;
        _recognizer = recognizer;
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(opened);
        _pending = pending;
        _conversations = conversations;
        _models = models;
        _workbench = workbench;
        _opened = opened;
        _dispatcher = dispatcher;
        EmptyText = UiText.QuotePanelEmpty(shortcut);
        ModelNote = new ModelConnectionNote(models, conversations, dispatcher);
        ModelNote.PropertyChanged += OnModelNoteChanged;
        Targets = [.. TargetsNow()];
        Target = Targets.Count > 0 ? Targets[0] : null;
        Load();
        _pending.Changed += OnPendingChanged;
        _conversations.ModelChanged += OnModelChanged;
        _ = ReadImagesAsync();
    }

    /// <summary>No model is connected: the quotes are kept, and Send is off with this note as the reason.</summary>
    public ModelConnectionNote ModelNote { get; }

    public ObservableCollection<ComposerQuote> Quotes { get; } = [];

    public Task<byte[]?> PictureAsync(Core.Resources.ResourceId picture) => QuotePictures.ReadAsync(_resources, picture);

    public bool HasQuotes => Quotes.Count > 0;

    public string EmptyText { get; }

    public IReadOnlyList<QuoteTarget> Targets { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial QuoteTarget? Target { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Why the last send did not go, or what changed meanwhile; null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    public bool HasNotice => Notice is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsSending { get; private set; }

    /// <summary>The quotes with the notes as written in the panel.</summary>
    public IReadOnlyList<QuoteBlock> Blocks => [.. Quotes.Select(q => q.Block)];

    /// <summary>
    /// Writes the notes written in the panel to the quotes still waiting; called when it closes. Only notes change: a quote
    /// sent or removed meanwhile stays gone, and one kept meanwhile stays. False when they could not be saved.
    /// </summary>
    public Task<bool> SaveNotesAsync()
    {
        var written = Blocks;
        return _pending.ChangeAsync(
            now => [.. now.Select(q => written.FirstOrDefault(w => PendingQuotes.IsSame(w, q)) is { } w ? q with { Note = w.Note } : q)],
            CancellationToken.None);
    }

    public void Dispose()
    {
        _disposed = true;
        _pending.Changed -= OnPendingChanged;
        _conversations.ModelChanged -= OnModelChanged;
        ModelNote.PropertyChanged -= OnModelNoteChanged;
        ModelNote.Dispose();
    }

    /// <summary>
    /// A screenshot pasted into the panel (requirements §10.11.1: the way to quote a picture when the screen recording
    /// permission is refused): kept as a picture quote, with the text recognized in it, in the target's workspace.
    /// </summary>
    public async Task PastePictureAsync(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        var workspace = Target?.Workspace ?? _workbench.CurrentWorkspace?.Id;
        if (workspace is not { } into)
        {
            return;
        }

        var text = _recognizer is null ? string.Empty : await _recognizer.RecognizeAsync(png, CancellationToken.None);
        var outcome = await _pending.AddPictureAsync(into, png, text, new QuoteSource(UiText.PastedSourceName, null), null, CancellationToken.None);
        Notice = outcome switch
        {
            PendingQuoteOutcome.Kept or PendingQuoteOutcome.Empty => null,
            PendingQuoteOutcome.Cut => UiText.QuoteCut(textCut: true, picture: true, noteCut: false),
            PendingQuoteOutcome.Full => UiText.QuoteListFull,
            _ => UiText.PictureNotSaved,
        };
    }

    private bool CanSend() => HasQuotes && Target is not null && !IsSending && !ModelNote.IsShown;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var target = Target!;
        var sent = Blocks;
        var question = new Question(Text) { Quotes = sent };
        IsSending = true;
        try
        {
            var outcome = target.Conversation is { } open
                ? await _conversations.AskAsync(open, question, CancellationToken.None)
                : await _conversations.StartAsync(target.Workspace, question, CancellationToken.None);
            if (!outcome.Accepted)
            {
                if (outcome.Rejection is SendRejection.ConversationMissing or SendRejection.ConversationArchived && target.Conversation is not null)
                {
                    // The conversation went meanwhile: the target returns to a new exploration (requirements §10.11.1).
                    Target = Targets.FirstOrDefault(t => t.Conversation is null && t.Workspace == target.Workspace) ?? Targets.FirstOrDefault(t => t.Conversation is null);
                    Notice = UiText.QuoteTargetGone;
                }
                else
                {
                    Notice = outcome.Rejection is { } rejection ? UiText.SendRejected(rejection) : UiText.QuoteSendFailed;
                }

                return;
            }

            // The question has them now; they stop waiting. Quotes kept meanwhile (another shortcut press) stay.
            await _pending.ChangeAsync(now => PendingQuotes.Without(now, sent), CancellationToken.None);
            Clear();
            Text = string.Empty;
            Notice = null;
            _opened(target.Workspace, outcome.Conversation);
        }
        finally
        {
            IsSending = false;
        }
    }

    private IEnumerable<QuoteTarget> TargetsNow()
    {
        var current = _workbench.CurrentWorkspace;
        var workspaces = _workbench.Workspaces.OrderBy(w => w.Id == current?.Id ? 0 : 1).ToList();
        foreach (var workspace in workspaces)
        {
            yield return new QuoteTarget(UiText.QuoteTargetNew(workspace.Name.Value), workspace.Id, null);
        }

        if (current is not null && _workbench.CurrentPage is ConversationViewModel { IsOpen: true, IsReceived: false } page)
        {
            yield return new QuoteTarget(UiText.QuoteTargetOpen(page.Title), current.Id, page.Id);
        }
    }

    private void Load()
    {
        _syncing = true;
        try
        {
            // Notes being written here are kept when the list changes elsewhere (a quote kept by the shortcut meanwhile).
            var written = Quotes.GroupBy(q => (q.Text, q.Block.From, q.Picture?.Resource)).ToDictionary(g => g.Key, g => g.First().Note);
            Quotes.Clear();
            foreach (var quote in _pending.Quotes)
            {
                var note = written.TryGetValue((quote.Text, quote.From, quote.Picture?.Resource), out var kept) ? kept : quote.Note;
                Quotes.Add(new ComposerQuote(quote with { Note = note }, Remove) { ModelSeesImages = _seesImages });
            }
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(HasQuotes));
        SendCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The panel's quotes went with the question; nothing is left here to save when it closes.</summary>
    private void Clear()
    {
        Quotes.Clear();
        OnPropertyChanged(nameof(HasQuotes));
        SendCommand.NotifyCanExecuteChanged();
    }

    private void Remove(ComposerQuote quote) => _ = RemoveAsync(quote.Block);

    private async Task RemoveAsync(QuoteBlock gone)
    {
        if (!await _pending.ChangeAsync(now => PendingQuotes.Without(now, [gone]), CancellationToken.None))
        {
            Notice = UiText.QuoteNotSaved;
        }
    }

    private void OnModelNoteChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => SendCommand.NotifyCanExecuteChanged();

    // Raised on whichever thread saved the settings.
    private void OnModelChanged(object? sender, EventArgs e) => _dispatcher.Post(() => _ = ReadImagesAsync());

    /// <summary>Whether the current model can view images, for the mark on a picture with no text.</summary>
    private async Task ReadImagesAsync()
    {
        bool sees;
        try
        {
            sees = await _models.ActiveModelHasAsync(ModelCapability.ImageInput, CancellationToken.None);
        }
#pragma warning disable CA1031 // A mark: when the settings cannot be read, sending says what is wrong.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
            sees = true;
        }

        if (_disposed)
        {
            return;
        }

        _seesImages = sees;
        foreach (var quote in Quotes)
        {
            quote.ModelSeesImages = sees;
        }
    }

    // Raised on whichever thread finished the save.
    private void OnPendingChanged(object? sender, EventArgs e) => _dispatcher.Post(() =>
    {
        if (!_syncing)
        {
            Load();
        }
    });
}
