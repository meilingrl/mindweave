using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Taking a question back (requirements v0.50 §6.2, D-061): the last question whose answer did not complete offers
/// 撤回并编辑; it goes back into the input box, and with its attempts folds into one quiet line 「已撤回的提问」 that opens
/// to show them dimmed. A draft already in the input box is replaced only after the user confirms.
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class TakeBackUiTests
{
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public async Task A_question_taken_back_returns_to_the_input_and_folds_into_one_line(UiLanguage language)
    {
        try
        {
            CurrentLanguage.Set(language);
            var en = language == UiLanguage.English ? "-en" : string.Empty;
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow();
            var page = await FailedAsync(app);
            window.UpdateLayout();

            // Only the last question, whose answer failed, offers it.
            Assert.False(page.Messages[0].CanTakeBack);
            Assert.True(page.Messages[2].CanTakeBack);
            await UiWait.UntilAsync(() => Row(app, page).Mark == ConversationMark.NeedsAttention);
            var button = Visible<Button>(window, "TakeBackButton");
            Assert.Same(page.Messages[2], button.DataContext);
            Screenshots.Capture(window, "take-back-offered" + en);

            // An icon after copy, named in its tip; a completed question has copy alone.
            var meta = QuestionMeta(window, page.Messages[2]);
            Assert.Equal(["QuestionTime", "QuestionCopy", "TakeBackButton"], meta.Children.Where(c => c.IsVisible).Select(c => c.Name));
            Assert.IsType<PathIcon>(button.Content);
            Assert.StartsWith(UiText.TakeBack, (string?)ToolTip.GetTip(button));
            Assert.Equal(["QuestionTime", "QuestionCopy"], QuestionMeta(window, page.Messages[0]).Children.Where(c => c.IsVisible).Select(c => c.Name));
            Screenshots.Capture(window, (Control)meta.Parent!, "take-back-row" + en);
            Screenshots.Capture(window, (Control)QuestionMeta(window, page.Messages[0]).Parent!, "take-back-row-completed" + en);

            UiInput.Click(window, button);
            await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);

            // The failure was dealt with by taking it back: the sidebar no longer asks for attention.
            await UiWait.UntilAsync(() => Row(app, page).Mark == ConversationMark.None);
            window.UpdateLayout();
            Assert.Equal("蒸汽机车谁造的", page.Composer.Text);
            Assert.False(page.Messages[2].ShowsContent);
            Assert.False(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanRetry);
            Assert.False(page.Messages[2].CanTakeBack);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "TakeBackButton" && b.IsEffectivelyVisible);
            Assert.DoesNotContain(Bubbles(window), b => b == "蒸汽机车谁造的");
            Screenshots.Capture(window, "take-back-folded" + en);

            // Sent again, edited: it follows the folded line.
            app.Client.Reply("第一台实用的蒸汽机车由理查德·特里维西克在 1804 年造出。");
            page.Composer.Text = "第一台蒸汽机车是谁造的？";
            await page.Composer.SendCommand.ExecuteAsync(null);
            await UiWait.StoredAsync(page, 5, MessageState.Complete);
            window.UpdateLayout();
            Assert.Same(page.Messages[2].TakenBack, page.Messages[3].TakenBack);
            Assert.True(page.Messages[4].ShowsContent);
            Screenshots.Capture(window, "take-back-sent-again" + en);

            var line = Visible<Button>(window, "TakenBackLine");
            line.Command!.Execute(null);
            window.UpdateLayout();
            Assert.True(page.Messages[2].ShowsContent);
            Assert.True(page.Messages[3].ShowsContent);
            Assert.False(page.Messages[3].CanBranch);
            Assert.Contains(Bubbles(window), b => b == "蒸汽机车谁造的");
            Assert.Equal(UiText.TakenBackHide, ToolTip.GetTip(line));
            Screenshots.Capture(window, "take-back-open" + en);
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [AvaloniaFact]
    public async Task A_draft_in_the_input_is_replaced_only_after_confirming()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow();
        var page = await FailedAsync(app);
        page.Composer.Text = "还没写完的草稿";

        page.TakeBackCommand.Execute(page.Messages[2]);
        Assert.Equal(UiText.TakeBackReplaceConfirm, page.Lifecycle.Confirmation?.Message);
        page.Lifecycle.CancelConfirmationCommand.Execute(null);
        Assert.Equal("还没写完的草稿", page.Composer.Text);
        Assert.False(page.Messages[2].IsTakenBack);

        page.TakeBackCommand.Execute(page.Messages[2]);
        await page.Lifecycle.ConfirmCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages[2].IsTakenBack);
        Assert.Equal("蒸汽机车谁造的", page.Composer.Text);
        window.Close();
    }

    /// <summary>A conversation whose first question was answered and whose second failed after half a sentence.</summary>
    private static async Task<ConversationViewModel> FailedAsync(DesktopHarness app)
    {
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
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[2].CanTakeBack);
        return page;
    }

    private static ConversationItemViewModel Row(DesktopHarness app, ConversationViewModel page) =>
        app.ShellPage.Conversations.Items.Single(i => i.Id == page.Id);

    private static T Visible<T>(Window window, string name)
        where T : Control =>
        CurrentView(window).GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static StackPanel QuestionMeta(Window window, MessageItemViewModel question) =>
        CurrentView(window).GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "QuestionMeta" && p.DataContext == question);

    private static List<string?> Bubbles(Window window) =>
        [.. CurrentView(window).GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible && t.Parent is Border { Classes: var c } && c.Contains("question")).Select(t => t.Text)];
}
