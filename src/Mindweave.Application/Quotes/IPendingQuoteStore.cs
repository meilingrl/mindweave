using Mindweave.Core.Conversations;

namespace Mindweave.Application.Quotes;

/// <summary>
/// Where quotes from outside wait to be sent (architecture §18.2): they belong to no conversation until then and survive a
/// restart. They share one table with the quotes in a composer, as the owner decided (D-054).
/// </summary>
public interface IPendingQuoteStore
{
    /// <summary>The waiting quotes in their order, numbered from 1.</summary>
    Task<IReadOnlyList<QuoteBlock>> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the waiting quotes with <paramref name="quotes"/>, in that order, in one transaction. A quote whose picture is
    /// gone (its workspace was deleted) is left out.
    /// </summary>
    Task SaveAsync(IReadOnlyList<QuoteBlock> quotes, DateTimeOffset at, CancellationToken cancellationToken);
}
