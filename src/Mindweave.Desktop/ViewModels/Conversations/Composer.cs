using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>Question input shared by the new-conversation and conversation pages.</summary>
public sealed partial class Composer : ViewModelBase
{
    private readonly Func<Question, Task<SendOutcome>> _send;

    public Composer(Func<string, Task<SendOutcome>> send)
        : this((text, _) => send(text), null)
    {
    }

    /// <param name="attachments">Where attachments are stored and which draft they belong to; null offers none.</param>
    public Composer(Func<string, IReadOnlyList<ResourceId>, Task<SendOutcome>> send, ComposerAttachmentServices? attachments)
        : this(question => send(question.Text, question.Attachments), attachments)
    {
    }

    /// <param name="send">Sends the question as the composer holds it: words, attachments and quotes.</param>
    /// <param name="attachments">Where attachments are stored and which draft they belong to; null offers none.</param>
    public Composer(Func<Question, Task<SendOutcome>> send, ComposerAttachmentServices? attachments)
    {
        _send = send;
        _attachments = attachments;
        Viewer = new AttachmentViewer(attachments?.Resources);
        Attachments.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasAttachments));
            SendCommand.NotifyCanExecuteChanged();
        };
        Quotes.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasQuotes));
            OnPropertyChanged(nameof(Notice));
            OnPropertyChanged(nameof(ShowNotice));
            OnPropertyChanged(nameof(ShowSettingsLink));
            SendCommand.NotifyCanExecuteChanged();
            QuotesChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>The quotes that go with the next question, numbered [1]…[k] in this order (requirements §10.11.1).</summary>
    public ObservableCollection<ComposerQuote> Quotes { get; } = [];

    public bool HasQuotes => Quotes.Count > 0;

    /// <summary>The quotes as they go with the question.</summary>
    public IReadOnlyList<QuoteBlock> QuoteBlocks => [.. Quotes.Select(q => q.Block)];

    /// <summary>A quote was added or removed, or its note changed: the page keeps the draft's quotes (D-054).</summary>
    public event EventHandler? QuotesChanged;

    /// <summary>
    /// Adds a quote at the end of the list and puts the focus in the input. Refused, with the reason shown, when the list is
    /// full.
    /// </summary>
    public bool AddQuote(QuoteBlock quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (Quotes.Count >= ConversationService.MaxQuotes)
        {
            Show(SendRejection.TooManyQuotes);
            return false;
        }

        Quotes.Add(Track(new ComposerQuote(quote with { Number = Quotes.Count + 1 }, RemoveQuote)));
        if (Rejection == SendRejection.TooManyQuotes)
        {
            Show(null);
        }

        FillRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Shows the draft's kept quotes when the page opens or the draft changed elsewhere; no save follows.</summary>
    public void LoadQuotes(IReadOnlyList<QuoteBlock> quotes)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        var handlers = QuotesChanged;
        QuotesChanged = null;
        try
        {
            foreach (var quote in Quotes)
            {
                quote.PropertyChanged -= OnQuoteChanged;
            }

            Quotes.Clear();
            foreach (var quote in quotes)
            {
                Quotes.Add(Track(new ComposerQuote(quote with { Number = Quotes.Count + 1 }, RemoveQuote)));
            }
        }
        finally
        {
            QuotesChanged = handlers;
        }
    }

    private ComposerQuote Track(ComposerQuote quote)
    {
        quote.ModelRefusesPictures = _refusesPictures;
        quote.PropertyChanged += OnQuoteChanged;
        return quote;
    }

    private void OnQuoteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComposerQuote.Note))
        {
            QuotesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Takes away the quotes whose picture is one of <paramref name="gone"/>: it went with a deleted workspace, so it is not
    /// shown until Send refuses it. The rest are numbered again, and the draft follows.
    /// </summary>
    public void DropPictures(IReadOnlySet<ResourceId> gone)
    {
        ArgumentNullException.ThrowIfNull(gone);
        foreach (var quote in Quotes.Where(q => q.Picture is { } p && gone.Contains(p.Resource)).ToList())
        {
            RemoveQuote(quote);
        }
    }

    private void RemoveQuote(ComposerQuote quote)
    {
        quote.PropertyChanged -= OnQuoteChanged;
        Quotes.Remove(quote);
        Renumber();
    }

    private void Renumber()
    {
        for (var i = 0; i < Quotes.Count; i++)
        {
            Quotes[i].Number = i + 1;
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsBlocked { get; set; }

    /// <summary>Core storage is failing (§9.3): sending is paused and says why; the text stays editable.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyPropertyChangedFor(nameof(Notice), nameof(ShowNotice), nameof(ShowSettingsLink))]
    public partial bool IsStoragePaused { get; set; }

    /// <summary>
    /// No model is connected (none chosen, or its key removed), as read with the capabilities. Quotes in the list then keep
    /// Send off, with the reason and the way to settings shown before any click (requirements §10.11.1, permissions and
    /// failures 5). A question without quotes is refused when sent, with the same reason.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyPropertyChangedFor(nameof(Notice), nameof(ShowNotice), nameof(ShowSettingsLink))]
    public partial bool IsModelMissing { get; private set; }

    /// <summary>Quotes wait in the list while no model is connected: they are kept, and Send is off with the reason.</summary>
    private bool QuotesWaitForModel => HasQuotes && IsModelMissing && !IsStoragePaused;

    /// <summary>What the empty input says.</summary>
    [ObservableProperty]
    public partial string Placeholder { get; set; } = UiText.AskPlaceholder;

    /// <summary>An answer is being written: the composer offers stop where send is (the conversation page sets it).</summary>
    [ObservableProperty]
    public partial bool IsAnswerRunning { get; set; }

    /// <summary>
    /// Recommended questions offered in the empty input as a placeholder (新探索 only, requirements §10.3.1): the first is
    /// drawn dimly, Tab puts it in. Null elsewhere.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<string>? GhostSuggestions { get; set; }

    /// <summary>
    /// How much of the model's context the conversation takes, for the ring beside send (2026-11-17); the conversation
    /// page keeps it current, a new conversation leaves it null and shows no ring.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsContextRing), nameof(ContextUsageTip), nameof(ContextUsageName), nameof(ContextUsageDetails))]
    public partial ContextUsage? ContextUsage { get; set; }

    public bool ShowsContextRing => ContextUsage is not null;

    /// <summary>On hover: the share and the figures.</summary>
    public string? ContextUsageTip => ContextUsage is { } usage ? UiText.ContextUsageShort(usage) : null;

    /// <summary>For a screen reader: the whole sentence.</summary>
    public string ContextUsageName => ContextUsage is { } usage ? UiText.ContextUsage(usage) : UiText.ContextRingName;

    /// <summary>On a press: what the context is made of.</summary>
    public ContextUsageDetails? ContextUsageDetails => ContextUsage is { } usage ? new ContextUsageDetails(usage) : null;

    /// <summary>The view puts the focus in the input, the caret at the end (after <see cref="Fill"/>).</summary>
    public event EventHandler? FillRequested;

    /// <summary>Puts <paramref name="text"/> in the input, not sent, and has the view focus it.</summary>
    public void Fill(string text)
    {
        Text = text;
        FillRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The web search switch (requirements §10.4.5); null when the page offers none.</summary>
    public WebSearchSwitch? WebSearch { get; init; }

    /// <summary>The model picker beside the input (requirements §10.11.2); null when the page offers none.</summary>
    public ModelPicker? ModelPicker { get; init; }

    /// <summary>Quotes from outside that wait in the menu-bar item and can join this list; null where none are offered.</summary>
    public Quotes.WaitingQuotesOffer? Waiting { get; set; }

    /// <summary>What goes with the next question beside its text (the switch's position); null without a switch.</summary>
    public SendOptions? Options => WebSearch?.Options;

    /// <summary>Stops the running answer; null on a page that never runs one (a new conversation).</summary>
    public ICommand? StopCommand { get; init; }

    /// <summary>
    /// The hosting page already explains a storage pause in its own notice, so the composer does not repeat it
    /// (S7: the same notice only once). A page without its own notice (a new conversation) leaves this false.
    /// </summary>
    public bool HostShowsStoragePause { get; init; }

    /// <summary>Why the last send was refused; cleared when the next one is accepted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSettingsLink), nameof(ShowNotice))]
    public partial SendRejection? Rejection { get; private set; }

    public string? Notice => IsStoragePaused ? UiText.SendRejected(SendRejection.StorageUnavailable)
        : QuotesWaitForModel ? UiText.SendRejected(SendRejection.NotConfigured)
        : Rejection is SendRejection.QuestionTooLargeForModel && HasQuotes ? UiText.QuestionWithQuotesTooLarge
        : Rejection is { } r ? UiText.SendRejected(r) : null;

    /// <summary>Whether the composer shows <see cref="Notice"/>: not when it only repeats the page's storage notice.</summary>
    public bool ShowNotice => Notice is not null && !(HostShowsStoragePause && IsStoragePaused);

    /// <summary>Refusals the reader can fix in settings: no model yet, or a model whose context is too small.</summary>
    public bool ShowSettingsLink => QuotesWaitForModel
        || Rejection is SendRejection.NotConfigured or SendRejection.QuestionTooLargeForModel or SendRejection.HistoryTooLongForModel;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var sent = Text;
        var chips = Attachments.ToList();
        var quotes = Quotes.ToList();
        var outcome = await _send(new Question(sent) { Attachments = [.. chips.Select(c => c.Resource!.Value)], Quotes = [.. quotes.Select(q => q.Block)] });
        Rejection = outcome.Rejection;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(ShowNotice));
        if (outcome.Accepted)
        {
            // The question is stored; only now is the input cleared. A refused question stays editable. Text typed while
            // the send was under way is the next question, and stays (low finding ui-vm-10).
            if (Text == sent)
            {
                Text = string.Empty;
            }

            // The attachments left the draft with the question (they are part of it now).
            foreach (var chip in chips)
            {
                Attachments.Remove(chip);
            }

            // So did the quotes; one added while the send was under way stays for the next question.
            foreach (var quote in quotes)
            {
                quote.PropertyChanged -= OnQuoteChanged;
                Quotes.Remove(quote);
            }

            Renumber();

            _lastConversion = null;
        }
    }

    /// <summary>Shows the outcome of an action taken elsewhere on the page (e.g. retry).</summary>
    public void Show(SendRejection? rejection)
    {
        Rejection = rejection;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(ShowNotice));
    }

    /// <summary>
    /// Text, attachments, quotes or any of them; every attachment ready (one still being read, or one that could not be added, keeps the
    /// question from being sent until it is removed, requirements §10.4.3).
    /// </summary>
    private bool CanSend() =>
        !IsBlocked && !IsStoragePaused && !QuotesWaitForModel && (!string.IsNullOrWhiteSpace(Text) || Attachments.Count > 0 || Quotes.Any(q => !string.IsNullOrWhiteSpace(q.Text)))
        && Attachments.All(c => c.IsReady);

    partial void OnIsStoragePausedChanged(bool value)
    {
        // A refusal for the pause that just ended is stale.
        if (!value && Rejection == SendRejection.StorageUnavailable)
        {
            Rejection = null;
        }
    }
}
