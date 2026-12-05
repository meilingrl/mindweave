using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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
    [InlineData(UiLanguage.Chinese, "· 较早对话，完整约 96K", "· 2 个未发原件", "《蒸汽机车史.pdf》：只有摘要")]
    [InlineData(UiLanguage.English, "· ~96K in full", "· 2 not sent in full", "“蒸汽机车史.pdf”: digest only")]
    public void Summaries_and_earlier_attachments_are_said_in_their_rows(UiLanguage language, string summaries, string attachments, string firstTip)
    {
        try
        {
            CurrentLanguage.Set(language);
            var details = Show(Reduced, language == UiLanguage.English ? "context-details-reduced-en" : "context-details-reduced");

            Assert.Null(details.Note);
            Assert.Equal(summaries, Row(details, ContextUsageKind.ContextSummaries).DetailText);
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

    private static ContextUsageDetails Show(ContextUsage usage, string shot)
    {
        var details = new ContextUsageDetails(usage);
        var window = new Window { Width = 300, Height = 230, Content = new ContextUsageView { DataContext = details, Margin = new(16) } };
        window.Show();
        window.UpdateLayout();
        Screenshots.Capture(window, shot);
        window.Close();
        return details;
    }
}
