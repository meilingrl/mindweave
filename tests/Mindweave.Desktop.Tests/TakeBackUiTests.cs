using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A question taken back (requirements v0.50 §6.2, D-061) and its attempts fold into one quiet line 「已撤回的提问」, which
/// opens to show them dimmed; the question sent again follows them. Taking back itself is the conversation's action, so
/// here the question is marked in the store and the page reloads when the next question is sent.
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class TakeBackUiTests
{
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public async Task A_question_taken_back_folds_into_one_line_that_opens(UiLanguage language)
    {
        try
        {
            CurrentLanguage.Set(language);
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow();
            await app.StartWithWorkspaceAsync("火车");
            await app.ConfigureModelAsync();
            app.Client.Reply("铁路源于矿山里的轨道运输。");
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = "火车是怎么发明的？";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await page.Loaded;
            await UiWait.StoredAsync(page, 1, MessageState.Complete);

            app.Client.Fail(GenerationErrorKind.Network, "connection reset", ["第一台蒸汽机车由"]);
            page.Composer.Text = "蒸汽机车谁造的";
            await page.Composer.SendCommand.ExecuteAsync(null);
            await UiWait.StoredAsync(page, 3, MessageState.Failed);

            var store = app.Services.GetRequiredService<IConversationStore>();
            await store.TakeBackAsync(page.Id, page.Messages[2].Id, DateTimeOffset.UtcNow, CancellationToken.None);
            app.Client.Reply("第一台实用的蒸汽机车由理查德·特里维西克在 1804 年造出。");
            page.Composer.Text = "第一台蒸汽机车是谁造的？";
            await page.Composer.SendCommand.ExecuteAsync(null);
            await UiWait.StoredAsync(page, 5, MessageState.Complete);
            await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);
            window.UpdateLayout();

            var line = Line(window);
            Assert.True(line.IsEffectivelyVisible);
            Assert.Same(page.Messages[2].TakenBack, page.Messages[3].TakenBack);
            Assert.False(page.Messages[2].ShowsContent);
            Assert.False(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanRetry);
            Assert.True(page.Messages[4].ShowsContent);
            Assert.DoesNotContain(Bubbles(window), b => b == "蒸汽机车谁造的");
            Screenshots.Capture(window, language == UiLanguage.English ? "take-back-folded-en" : "take-back-folded");

            line.Command!.Execute(null);
            window.UpdateLayout();
            Assert.True(page.Messages[2].ShowsContent);
            Assert.True(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanBranch);
            Assert.Contains(Bubbles(window), b => b == "蒸汽机车谁造的");
            Assert.Equal(UiText.TakenBackHide, ToolTip.GetTip(line));
            Screenshots.Capture(window, language == UiLanguage.English ? "take-back-open-en" : "take-back-open");
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    private static Button Line(Window window) =>
        CurrentView(window).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TakenBackLine" && b.IsVisible);

    private static List<string?> Bubbles(Window window) =>
        [.. CurrentView(window).GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible && t.Parent is Border { Classes: var c } && c.Contains("question")).Select(t => t.Text)];
}
