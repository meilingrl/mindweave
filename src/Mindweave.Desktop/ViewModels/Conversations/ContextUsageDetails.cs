using Mindweave.Application.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>One line of the context usage card: what the part is and about how much it takes.</summary>
public sealed record ContextUsageRow(ContextUsageKind Kind, int Tokens)
{
    public string Label => UiText.ContextPart(Kind);

    public string Amount => "~" + UiText.CompactTokens(Tokens);

    public string Name => Label + " " + Amount;
}

/// <summary>The third level of the context ring (the owner, 2026-11-23): the total, and what it is made of.</summary>
public sealed class ContextUsageDetails(ContextUsage usage)
{
    public ContextUsage Usage { get; } = usage ?? throw new ArgumentNullException(nameof(usage));

    public string Percent => UiText.ContextPercent(Usage);

    public string Total => UiText.ContextTotal(Usage);

    /// <summary>What every request carries first, then what the reader brought.</summary>
    public IReadOnlyList<ContextUsageRow> Rows { get; } =
        [.. usage.Parts.OrderBy(p => Order(p.Kind)).Select(p => new ContextUsageRow(p.Kind, p.Tokens))];

    public string? Note => UiText.ContextUsageNote(Usage);

    /// <summary>
    /// How the attachments that do not go as they are go with the next question: earlier ones as digests, an image left out
    /// or as text. Here rather than under each answer, since it holds for every later question (requirements §10.4.3).
    /// </summary>
    public IReadOnlyList<string> Attachments { get; } = [.. usage.Attachments.Select(UiText.AttachmentInputLine)];

    public bool HasAttachments => Attachments.Count > 0;

    public bool HasNote => Note is not null;

    private static int Order(ContextUsageKind kind) => kind switch
    {
        ContextUsageKind.Instructions => 0,
        ContextUsageKind.Tools => 1,
        ContextUsageKind.Ancestors => 2,
        ContextUsageKind.ContextSummaries => 3,
        ContextUsageKind.Conversation => 4,
        _ => 5,
    };
}
