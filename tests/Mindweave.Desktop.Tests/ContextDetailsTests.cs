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
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The context details behind the context ring (requirements §9.6, §10.4.3): what holds for every later question, earlier
/// conversation as a context summary and how earlier attachments go, is said here once instead of under every answer.
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class ContextDetailsTests
{
    private static readonly ContextUsage Usage = new(41_800, 96_000, 64_000, Compressed: true, TooLong: false)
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

    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese, "较早的对话以摘要发送（完整约 96K）。", "《蒸汽机车史.pdf》：只有摘要")]
    [InlineData(UiLanguage.English, "Earlier conversation is sent as a context summary (about 96K in full).", "“蒸汽机车史.pdf”: digest only")]
    public void The_details_say_once_how_earlier_conversation_and_attachments_go(UiLanguage language, string note, string digest)
    {
        try
        {
            CurrentLanguage.Set(language);
            var details = new ContextUsageDetails(Usage);
            var window = new Window { Width = 300, Height = 330, Content = new ContextUsageView { DataContext = details, Margin = new(16) } };
            window.Show();
            window.UpdateLayout();

            Assert.Equal(note, details.Note);
            Assert.Equal(2, details.Attachments.Count);
            Assert.Equal(digest, details.Attachments[0]);
            Assert.True(Find<StackPanel>(window, "ContextUsageAttachments").IsEffectivelyVisible);
            Screenshots.Capture(window, language == UiLanguage.English ? "context-details-en" : "context-details");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [Fact]
    public void Attachments_reduced_without_compressed_conversation_do_not_claim_a_context_summary()
    {
        var usage = Usage with { Compressed = false, Tokens = 30_000 };

        Assert.Null(UiText.ContextUsageNote(usage));
        Assert.True(new ContextUsageDetails(usage).HasAttachments);
    }
}
