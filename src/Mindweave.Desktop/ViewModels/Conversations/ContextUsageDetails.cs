using Mindweave.Application.Conversations;

namespace Mindweave.Desktop.ViewModels.Conversations;

/// <summary>
/// One line of the context usage card: what the part is and about how much it takes, and for context summaries and
/// attachments a short muted detail of what does not go as it is, with the whole of it in the row's tooltip.
/// </summary>
public sealed record ContextUsageRow(ContextUsageKind Kind, int Tokens, string? Detail = null, string? Tip = null)
{
    public string Label => UiText.ContextPart(Kind);

    public string Amount => "~" + UiText.CompactTokens(Tokens);

    public bool HasDetail => Detail is not null;

    public string DetailText => Detail is null ? string.Empty : "· " + Detail;

    public string Name => Detail is null ? Label + " " + Amount : Label + " " + Amount + ", " + (Tip ?? Detail);
}

/// <summary>
/// The third level of the context ring (the owner, 2026-11-23): the total, and what it is made of. What holds for every
/// later question is said here, in the rows, rather than under each answer (requirements §9.6, §10.4.3; the owner,
/// 2026-12-05: "Fold into the rows").
/// </summary>
public sealed class ContextUsageDetails
{
    public ContextUsageDetails(ContextUsage usage)
    {
        Usage = usage ?? throw new ArgumentNullException(nameof(usage));
        var attachments = usage.Attachments.Select(UiText.AttachmentInputLine).ToList();
        var parts = usage.Parts.ToList();
        if (attachments.Count > 0 && !parts.Any(p => p.Kind == ContextUsageKind.Attachments))
        {
            // Earlier images left out take nothing, but the row still says they are left out.
            parts.Add(new ContextUsagePart(ContextUsageKind.Attachments, 0));
        }

        Rows = [.. parts.OrderBy(p => Order(p.Kind)).Select(p => p.Kind switch
        {
            ContextUsageKind.ContextSummaries => new ContextUsageRow(p.Kind, p.Tokens, UiText.ContextSummariesDetail(usage), UiText.ContextSummariesTip(usage)),
            ContextUsageKind.Attachments when attachments.Count > 0 =>
                new ContextUsageRow(p.Kind, p.Tokens, UiText.ContextAttachmentsDetail(attachments.Count), string.Join("\n", attachments)),
            _ => new ContextUsageRow(p.Kind, p.Tokens),
        })];
    }

    public ContextUsage Usage { get; }

    public string Percent => UiText.ContextPercent(Usage);

    public string Total => UiText.ContextTotal(Usage);

    /// <summary>What every request carries first, then what the reader brought.</summary>
    public IReadOnlyList<ContextUsageRow> Rows { get; }

    public string? Note => UiText.ContextUsageNote(Usage);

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
