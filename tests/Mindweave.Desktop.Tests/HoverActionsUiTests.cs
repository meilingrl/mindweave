using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Mindweave.Application.Languages;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// A message's actions and time show only while the pointer is over it or focus is within it; the newest answer keeps
/// them in view, and an earlier stopped answer's state hides with them (the owner, 2026-12-05: "(b) Hide it"). Hidden, they keep their place, so
/// nothing moves when they appear, and they stay in the tab order.
/// </summary>
[Collection(Text.LanguageTests.Name)] // Drawn in both languages.
public sealed class HoverActionsUiTests
{
    [AvaloniaTheory]
    [InlineData(UiLanguage.Chinese)]
    [InlineData(UiLanguage.English)]
    public async Task Actions_show_on_hover_and_focus_and_stay_on_the_newest_answer(UiLanguage language)
    {
        try
        {
            CurrentLanguage.Set(language);
            var en = language == UiLanguage.English ? "-en" : string.Empty;
            await using var app = DesktopHarness.Create();
            var window = app.ShowWindow();
            var page = await TwoTurnsWithAStopAsync(app, window);
            // The whole conversation in view, from its first question.
            Row(window, page.Messages[0]).FindAncestorOfType<ScrollViewer>()!.Offset = default;
            window.MouseMove(new Point(2, 2));
            window.UpdateLayout();

            // At rest: only the newest answer shows its actions and time; the stopped attempt's state hides with them.
            Assert.True(page.Messages[4].KeepsActionsShown);
            Assert.All(page.Messages.Take(4), m => Assert.False(m.KeepsActionsShown));
            Assert.Equal(0, Shown(window, page.Messages[0], "QuestionMeta"));
            Assert.Equal(0, Shown(window, page.Messages[1], "AnswerCopy"));
            Assert.Equal(0, Shown(window, page.Messages[1], "AnswerTime"));
            Assert.Equal(0, Shown(window, page.Messages[3], "AnswerTime"));
            Assert.Equal(0, Shown(window, page.Messages[3], "StateText"));
            Assert.Equal(1, Shown(window, page.Messages[4], "AnswerCopy"));
            Assert.Equal(1, Shown(window, page.Messages[4], "RetryButton"));
            Assert.Equal(1, Shown(window, page.Messages[4], "AnswerTime"));
            Screenshots.Capture(window, "hover-rest" + en);

            // The pointer over the first answer shows its row, and only its row.
            var first = Row(window, page.Messages[1]);
            window.MouseMove(first.TranslatePoint(new Point(40, first.Bounds.Height / 2), window)!.Value);
            window.UpdateLayout();
            Assert.Equal(1, Shown(window, page.Messages[1], "AnswerCopy"));
            Assert.Equal(1, Shown(window, page.Messages[1], "AnswerTime"));
            Assert.Equal(0, Shown(window, page.Messages[0], "QuestionMeta"));
            Screenshots.Capture(window, "hover-answer" + en);

            var question = Row(window, page.Messages[2]);
            window.MouseMove(question.TranslatePoint(new Point(question.Bounds.Width - 40, 12), window)!.Value);
            window.UpdateLayout();
            Assert.Equal(1, Shown(window, page.Messages[2], "QuestionMeta"));
            Assert.Equal(0, Shown(window, page.Messages[1], "AnswerCopy"));
            Screenshots.Capture(window, "hover-question" + en);

            var stopped = Row(window, page.Messages[3]);
            window.MouseMove(stopped.TranslatePoint(new Point(40, stopped.Bounds.Height / 2), window)!.Value);
            window.UpdateLayout();
            Assert.Equal(1, Shown(window, page.Messages[3], "StateText"));
            Screenshots.Capture(window, "hover-stopped" + en);

            // Keyboard: the hidden copy button is still reached by focus, and shows itself and its row.
            window.MouseMove(new Point(2, 2));
            var copy = Revealed(window, page.Messages[1], "AnswerCopy");
            Assert.True(copy.Focusable && copy.IsTabStop && copy.IsEffectivelyVisible);
            copy.Focus(NavigationMethod.Tab);
            window.UpdateLayout();
            Assert.Equal(1, Shown(window, page.Messages[1], "AnswerCopy"));
            Assert.Equal(1, Shown(window, page.Messages[1], "AnswerTime"));
            Screenshots.Capture(window, "hover-focus" + en);
            window.Close();
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    /// <summary>
    /// A first question answered, then a second whose answer was stopped after half a sentence and retried: the messages
    /// are the first question and answer, the second question, the stopped attempt and the newest answer.
    /// </summary>
    private static async Task<ConversationViewModel> TwoTurnsWithAStopAsync(DesktopHarness app, Window window)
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

        var held = app.Client.Hold("第一台蒸汽机车由");
        page.Composer.Text = "蒸汽机车谁造的";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5));
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[3].Body == "第一台蒸汽机车由");
        await page.StopCommand.ExecuteAsync(null);
        await UiWait.StoredAsync(page, 3, MessageState.Stopped);

        app.Client.Reply("第一台实用的蒸汽机车由理查德·特里维西克在 1804 年造出。");
        await page.RetryCommand.ExecuteAsync(page.Messages[3]);
        await UiWait.StoredAsync(page, 4, MessageState.Complete);
        await UiWait.AnswersRenderedAsync(window);
        return page;
    }

    private static StackPanel Row(Window window, MessageItemViewModel message) =>
        CurrentView(window).GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("message") && p.DataContext == message);

    private static Control Revealed(Window window, MessageItemViewModel message, string name) =>
        Row(window, message).GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);

    /// <summary>
    /// The opacity a message's action or time is drawn at: its own and that of each control above it, up to its row (the
    /// question's time and actions, or the answer's), which hides and shows as a whole.
    /// </summary>
    private static double Shown(Window window, MessageItemViewModel message, string name)
    {
        var opacity = 1.0;
        foreach (var visual in Revealed(window, message, name).GetSelfAndVisualAncestors())
        {
            opacity *= visual.Opacity;
            if (visual is Control { Name: "QuestionMeta" or "AnswerActions" })
            {
                return opacity;
            }
        }

        throw new InvalidOperationException($"{name} is in neither row of actions.");
    }
}
