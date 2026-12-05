using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Mindweave.Application.Conversations;
using Mindweave.Application.Languages;
using Mindweave.Application.Storage;
using Mindweave.Core.Context;
using Mindweave.Core.Resources;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views.Conversations;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The context details behind the context ring (requirements §9.6, §10.4.3): what holds for every later question, earlier
/// conversation as a context summary and how earlier attachments go, is said once in the rows it concerns, short and muted,
/// with the whole in the row's tooltip (the owner, 2026-12-05: "Fold into the rows").
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class ContextDetailsTests
{
    private static readonly ContextUsage Reduced = new(41_800, 96_000, 64_000, Compressed: true, TooLong: false)
    {
        Parts =
        [
            new(ContextUsageKind.Instructions, 1_900),
            new(ContextUsageKind.ContextSummaries, 3_100),
            new(ContextUsageKind.Conversation, 24_600),
            new(ContextUsageKind.Attachments, 12_200),
        ],
        Attachments =
        [
            new ResourceInput(ResourceId.New(), "蒸汽机车史.pdf", ResourceForm.Summary, [], 40),
            new ResourceInput(ResourceId.New(), "机车.png", ResourceForm.ImageUnsupported, [], 0),
        ],
    };

    private static readonly ContextUsage Plain = new(18_400, 18_400, 64_000, Compressed: false, TooLong: false)
    {
        Parts =
        [
            new(ContextUsageKind.Instructions, 1_900),
            new(ContextUsageKind.Conversation, 12_300),
            new(ContextUsageKind.Attachments, 4_200),
        ],
    };

    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese, "· 完整约 96K", "· 2 个未发原件", "《蒸汽机车史.pdf》：只有摘要")]
    [InlineData(UiLanguage.English, "· 96K in full", "· 2 not sent in full", "“蒸汽机车史.pdf”: digest only")]
    public void Summaries_and_earlier_attachments_are_said_in_their_rows(UiLanguage language, string summaries, string attachments, string firstTip)
    {
        try
        {
            CurrentLanguage.Set(language);
            var details = Show(Reduced, language == UiLanguage.English ? "context-details-reduced-en" : "context-details-reduced");

            Assert.Null(details.Note);
            Assert.Equal(summaries, Row(details, ContextUsageKind.ContextSummaries).DetailText);
            Assert.Contains("96K", Row(details, ContextUsageKind.ContextSummaries).Tip, StringComparison.Ordinal);
            var row = Row(details, ContextUsageKind.Attachments);
            Assert.Equal(attachments, row.DetailText);
            Assert.StartsWith(firstTip, row.Tip, StringComparison.Ordinal);
            Assert.Equal(2, row.Tip!.Split('\n').Length);
            Assert.All(details.Rows.Where(r => r.Kind is not (ContextUsageKind.ContextSummaries or ContextUsageKind.Attachments)), r => Assert.False(r.HasDetail));
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public void Nothing_reduced_adds_nothing_to_the_rows(UiLanguage language)
    {
        try
        {
            CurrentLanguage.Set(language);
            var details = Show(Plain, language == UiLanguage.English ? "context-details-plain-en" : "context-details-plain");

            Assert.Null(details.Note);
            Assert.All(details.Rows, r => Assert.False(r.HasDetail));
            Assert.All(details.Rows, r => Assert.Null(r.Tip));
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    /// <summary>
    /// The longest realistic rows, a million-token model far into a long exploration with a dozen attachments reduced: a
    /// clear gap always stays before the amount (the owner, 2026-12-05: "fix the gap"). In Chinese each detail is whole; in
    /// English the card is too narrow for them at this size, so they end in an ellipsis and the tooltip has them whole.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public void The_longest_details_keep_a_gap_before_the_amount(UiLanguage language)
    {
        var longest = Reduced with
        {
            Tokens = 888_800,
            FullTokens = 1_250_000,
            Budget = 1_000_000,
            Parts =
            [
                new(ContextUsageKind.Instructions, 1_900),
                new(ContextUsageKind.ContextSummaries, 12_400),
                new(ContextUsageKind.Conversation, 688_800),
                new(ContextUsageKind.Attachments, 185_700),
            ],
            Attachments = [.. Enumerable.Range(1, 12).Select(i => new ResourceInput(ResourceId.New(), $"第{i}章.pdf", ResourceForm.Summary, [], 40))],
        };
        try
        {
            CurrentLanguage.Set(language);
            var rows = new List<(string Text, bool Cut, double Gap)>();
            var details = Show(longest, language == UiLanguage.English ? "context-details-longest-en" : "context-details-longest", window =>
            {
                foreach (var detail in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ContextRowDetail" && t.IsVisible))
                {
                    var amount = ((Panel)detail.Parent!).Children.OfType<TextBlock>().Single(t => t.Name == "ContextRowAmount");
                    rows.Add((detail.Text!, detail.TextLayout.TextLines.Any(l => l.HasCollapsed), amount.Bounds.X - (detail.Bounds.X + detail.TextLayout.WidthIncludingTrailingWhitespace)));
                }
            });

            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.True(r.Gap >= 12, $"{r.Text}: a gap of {r.Gap:0.#} before the amount"));
            if (language == UiLanguage.Chinese)
            {
                Assert.Equal(["· 完整约 1.25M", "· 12 个未发原件"], rows.Select(r => r.Text));
                Assert.All(rows, r => Assert.False(r.Cut, r.Text + " is cut short"));
            }
            else
            {
                Assert.Contains("1.25M", Row(details, ContextUsageKind.ContextSummaries).Tip, StringComparison.Ordinal);
                Assert.Equal(12, Row(details, ContextUsageKind.Attachments).Tip!.Split('\n').Length);
            }
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    /// <summary>The card as the owner saw it (96K in full) has every detail whole in English too.</summary>
    [AvaloniaFact]
    public void The_usual_english_details_are_whole()
    {
        try
        {
            CurrentLanguage.Set(UiLanguage.English);
            var cut = new List<string>();
            Show(Reduced, "context-details-reduced-en", window => cut.AddRange(window.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name == "ContextRowDetail" && t.IsVisible && t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text!)));

            Assert.Empty(cut);
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [Fact]
    public void Earlier_images_left_out_still_get_the_attachments_row()
    {
        var usage = Plain with
        {
            Parts = [new(ContextUsageKind.Conversation, 12_300)],
            Attachments = [new ResourceInput(ResourceId.New(), "机车.png", ResourceForm.ImageOmitted, [], 0)],
        };

        var row = Row(new ContextUsageDetails(usage), ContextUsageKind.Attachments);
        Assert.Equal(0, row.Tokens);
        Assert.True(row.HasDetail);
    }

    [Fact]
    public void Attachments_reduced_without_compressed_conversation_do_not_claim_a_context_summary()
    {
        var usage = Reduced with { Compressed = false, Tokens = 30_000 };

        Assert.Null(UiText.ContextUsageNote(usage));
    }

    private static ContextUsageRow Row(ContextUsageDetails details, ContextUsageKind kind) => Assert.Single(details.Rows, r => r.Kind == kind);

    private static ContextUsageDetails Show(ContextUsage usage, string shot, Action<Window>? check = null)
    {
        var details = new ContextUsageDetails(usage);
        var window = new Window { Width = 300, Height = 230, Content = new ContextUsageView { DataContext = details, Margin = new(16) } };
        window.Show();
        window.UpdateLayout();
        check?.Invoke(window);
        Screenshots.Capture(window, shot);
        window.Close();
        return details;
    }
}
