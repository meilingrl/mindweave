using Mindweave.Application.Exchange;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Share;

/// <summary>
/// A conversation the share dialog offers, already as it would leave: its name never holds message text, so a
/// conversation without a title has none (docs/design/sharing.md §6.6, points 1 and 2).
/// </summary>
/// <param name="Name">Its title, or its summary's name as the Mindweave page shows it; null when it has neither. While its
/// summary stays home it leaves by <see cref="ShareableConversation.Title"/> instead (<see cref="ShareableConversation.NameWith"/>).</param>
/// <param name="Questions">How many questions were asked in it, up to the last finished answer (§9).</param>
/// <param name="IsAnswering">An answer is still being generated in it.</param>
public sealed record ShareableConversation(
    ConversationId Id,
    ConversationId? Parent,
    string? Name,
    DateTimeOffset StartedAt,
    int Questions,
    bool HasSummary,
    bool IsAnswering)
{
    /// <summary>
    /// The name the app uses for it, which can be the sentence it branched off from or its first question: only a share
    /// with content carries it (§6.6, point 1).
    /// </summary>
    public string? ContentName { get; init; } = Name;

    /// <summary>Its own title; null without one. It goes by this while its summary stays home (S6).</summary>
    public string? Title { get; init; }

    /// <summary>
    /// The branches its summary was written with that still exist (requirements §10.10.6); empty for a summary of the
    /// conversation alone. While any of them is unticked the summary stays home, its name too (S6).
    /// </summary>
    public IReadOnlyList<ConversationId> SummaryBranches { get; init; } = [];

    /// <summary>
    /// Whether its summary stays home with these ticks: it is ticked, and its summary was written with a branch that is not
    /// (S6). Nothing of an unticked conversation leaves, so it keeps its name.
    /// </summary>
    public bool SummaryStaysHome(IReadOnlySet<ConversationId> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        return ticked.Contains(Id) && SummaryBranches.Any(b => !ticked.Contains(b));
    }

    /// <summary>The name it leaves by with these ticks, with content or without; null for none.</summary>
    public string? NameWith(IReadOnlySet<ConversationId> ticked, bool content) =>
        SummaryStaysHome(ticked) ? Title : content ? ContentName : Name;

    /// <summary>By value, the summary's branches compared item by item (a record compares a list by reference).</summary>
    public bool Equals(ShareableConversation? other) =>
        other is not null
        && Id == other.Id && Parent == other.Parent && Name == other.Name && StartedAt == other.StartedAt && Questions == other.Questions
        && HasSummary == other.HasSummary && IsAnswering == other.IsAnswering && ContentName == other.ContentName && Title == other.Title
        && SummaryBranches.SequenceEqual(other.SummaryBranches);

    public override int GetHashCode() => HashCode.Combine(Id, Name, ContentName, Title, Questions, HasSummary, IsAnswering, SummaryBranches.Count);
}

/// <summary>What of a workspace can be shared: no message text beyond a name, no workspace name, no state of the user's.</summary>
public sealed record ShareSource(IReadOnlyList<ShareableConversation> Conversations, IReadOnlyList<ExchangeLink> Links)
{
    public IReadOnlyDictionary<ConversationId, ConversationId?> Parents => Conversations.ToDictionary(c => c.Id, c => c.Parent);
}
