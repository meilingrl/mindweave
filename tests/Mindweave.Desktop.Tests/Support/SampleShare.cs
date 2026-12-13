using Mindweave.Application.Exchange;
using Mindweave.Core.Conversations;

namespace Mindweave.Desktop.Tests;

/// <summary>A share to import, as the import tests and the cut-off scenes open it.</summary>
internal static class SampleShare
{
    public static readonly ConversationId Root = ConversationId.Parse("0190f000-0000-7000-8000-000000000101");
    public static readonly ConversationId Gauge = ConversationId.Parse("0190f000-0000-7000-8000-000000000102");
    public static readonly ConversationId Unnamed = ConversationId.Parse("0190f000-0000-7000-8000-000000000103");

    public static readonly DateTimeOffset Day = new(2026, 11, 18, 11, 42, 30, TimeSpan.Zero);

    /// <summary>A structure-only share of three conversations: 火车起源, its branch 标准轨距, and an unnamed branch of that.</summary>
    public static ExchangeDocument Share => new(
        ExchangeDocument.StructureKind, "火车是怎么来的", Day.AddDays(7), "0.7.0",
        [new(Root, null, "火车起源", Day, 3, true), new(Gauge, Root, "标准轨距", Day.AddMinutes(9), 1, false), new(Unnamed, Gauge, null, Day.AddMinutes(30), 2, false)], []);
}
