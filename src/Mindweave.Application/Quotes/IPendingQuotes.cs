using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>The quotes taken from outside that wait to be sent, as the view uses them (<see cref="PendingQuotes"/>).</summary>
public interface IPendingQuotes
{
    /// <summary>The waiting quotes in their order, numbered from 1.</summary>
    IReadOnlyList<QuoteBlock> Quotes { get; }

    int Count { get; }

    /// <summary>Raised after the list changed and was saved, on whichever thread finished the save.</summary>
    event EventHandler? Changed;

    /// <summary>Raised after a deleted workspace took the pictures kept in it: a composer looks whether its pictures are gone.</summary>
    event EventHandler? PicturesGone;

    /// <summary>The resources of those of <paramref name="quoted"/> that are no longer stored.</summary>
    Task<IReadOnlySet<Core.Resources.ResourceId>> GoneAsync(IEnumerable<QuotePicture?> quoted, CancellationToken cancellationToken);

    /// <summary>Reads the quotes kept from before.</summary>
    Task LoadAsync(CancellationToken cancellationToken);

    /// <summary>Keeps a quote taken from another application, after the others.</summary>
    Task<PendingQuoteOutcome> AddAsync(string text, QuoteSource from, string? note, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps a picture taken from the screen (PNG bytes) with the text recognized in it, after the others. Its resource is
    /// kept in <paramref name="workspace"/>, the one a question about it most likely goes to.
    /// </summary>
    Task<PendingQuoteOutcome> AddPictureAsync(
        Core.Workspaces.WorkspaceId workspace, byte[] png, string recognizedText, QuoteSource from, string? note, CancellationToken cancellationToken);

    /// <summary>Changes the waiting quotes from the list as it is when this change's turn comes; false when not saved.</summary>
    Task<bool> ChangeAsync(Func<IReadOnlyList<QuoteBlock>, IReadOnlyList<QuoteBlock>> change, CancellationToken cancellationToken);
}
