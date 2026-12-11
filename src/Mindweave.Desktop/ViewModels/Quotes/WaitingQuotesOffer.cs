using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Conversations;

namespace Mindweave.Desktop.ViewModels.Quotes;

/// <summary>
/// Above a conversation's input, while quotes from outside wait in the menu-bar item: one action that adds them to this
/// question's list, where they mix with passages of the conversation (requirements §10.11.1). They stop waiting once they are
/// in the list, which keeps them like its own (D-054). Not offered where a question would start a branch (a received
/// conversation), since quotes from outside never do.
/// </summary>
public sealed partial class WaitingQuotesOffer : ViewModelBase, IDisposable
{
    private readonly IPendingQuotes _pending;
    private readonly IUiDispatcher _dispatcher;
    private readonly Composer _composer;

    public WaitingQuotesOffer(IPendingQuotes pending, IUiDispatcher dispatcher, Composer composer)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(composer);
        _pending = pending;
        _dispatcher = dispatcher;
        _composer = composer;
        Count = pending.Count;
        pending.Changed += OnPendingChanged;
        pending.PicturesGone += OnPicturesGone;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(Label))]
    public partial int Count { get; private set; }

    /// <summary>Whether this page may take quotes from outside at all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool IsOffered { get; set; } = true;

    public bool IsShown => IsOffered && Count > 0;

    public string Label => UiText.AddWaitingQuotes(Count);

    public void Dispose()
    {
        _pending.Changed -= OnPendingChanged;
        _pending.PicturesGone -= OnPicturesGone;
    }

    /// <summary>Takes as many waiting quotes as the list has room for, in their order; the rest keep waiting.</summary>
    [RelayCommand]
    private async Task AddAsync()
    {
        var room = ConversationService.MaxQuotes - _composer.Quotes.Count;
        if (room <= 0)
        {
            // The list is full: the composer says so.
            _composer.AddQuote(_pending.Quotes[0]);
            return;
        }

        // Taken from the list as it is when the change's turn comes, so nothing is added twice or lost.
        List<QuoteBlock> taken = [];
        if (!await _pending.ChangeAsync(
                now =>
                {
                    taken = [.. now.Take(room)];
                    return [.. now.Skip(taken.Count)];
                },
                CancellationToken.None))
        {
            return;
        }

        foreach (var quote in taken)
        {
            _composer.AddQuote(quote);
        }
    }

    private void OnPendingChanged(object? sender, EventArgs e) => _dispatcher.Post(() => Count = _pending.Count);

    /// <summary>A workspace was deleted: this question lets go of the pictures quoted from it (the offer serves every composer that takes quotes).</summary>
    private void OnPicturesGone(object? sender, EventArgs e) => _dispatcher.Post(() => _ = DropGonePicturesAsync());

    private async Task DropGonePicturesAsync()
    {
        var quoted = _composer.Quotes.Select(q => q.Picture).ToList();
        if (quoted.All(p => p is null))
        {
            return;
        }

        try
        {
            _composer.DropPictures(await _pending.GoneAsync(quoted, CancellationToken.None));
        }
#pragma warning disable CA1031 // The look failed: the quote stays, and Send says it is missing if it is.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed);
        }
    }
}
