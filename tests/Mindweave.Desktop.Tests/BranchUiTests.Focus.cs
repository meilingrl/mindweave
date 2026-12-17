using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Mindweave.Desktop.Markdown;
using Mindweave.Testing;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Desktop.ViewModels.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

public partial class BranchUiTests
{
    private static void ReadingShortcut(Window window)
    {
        var modifiers = (OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control) | RawInputModifiers.Shift;
        window.KeyPress(Key.R, modifiers, PhysicalKey.R, "r");
        window.KeyRelease(Key.R, modifiers, PhysicalKey.R, "r");
    }

    private static void EscapeReading(Window window)
    {
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Focused_reading_keeps_the_sidebar_preference_and_a_live_draft(bool collapsed)
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        window.Width = 1240;
        window.Height = 760;
        var page = await StartConversationAsync(app, window, Scenes.RootQuestion, Scenes.RootAnswer);
        var input = Find<TextBox>(window, "Input");
        var sidebar = Part<Control>(window, "Sidebar");
        page.Composer.Text = "待补充的历史问题";
        app.ShellPage.SidebarWidth = 300;
        if (collapsed)
        {
            app.ShellPage.ToggleSidebarCommand.Execute(null);
        }

        await app.ShellPage.SidebarSaving;
        var save = app.ShellPage.SidebarSaving;
        var layout = app.ShellPage.Sidebar;
        await UiWait.LayoutSettledAsync(window);
        if (collapsed)
        {
            UiInput.Click(window, Find<Button>(window, "EnterFocusedReading"));
        }
        else
        {
            input.Focus();
            ReadingShortcut(window);
        }

        await UiWait.LayoutSettledAsync(window);
        Assert.False(sidebar.IsEffectivelyVisible);
        Assert.False(Part<Button>(window, "ExpandSidebar").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "ConversationActions").IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "ExitFocusedReading").IsEffectivelyVisible);
        Assert.False(input.IsEffectivelyVisible);
        Assert.Same(save, app.ShellPage.SidebarSaving);
        Assert.Equal(layout, app.ShellPage.Sidebar);
        Assert.Empty(CutOff.In(window));
        Screenshots.Capture(window, "focus-draft");
        UiInput.Click(window, Find<Button>(window, "ReadingReply"));
        await UiWait.LayoutSettledAsync(window);
        Assert.True(input.IsEffectivelyVisible && input.IsFocused);
        Assert.Equal("待补充的历史问题", input.Text);
        input.Text += "。";
        await UiWait.LayoutSettledAsync(window);
        Screenshots.Capture(window, "focus-writing");
        UiInput.Click(window, Find<Button>(window, "FoldReadingReply"));
        await UiWait.LayoutSettledAsync(window);
        Assert.False(input.IsEffectivelyVisible);
        page.Composer.Fill("待补充的历史问题。");
        await UiWait.LayoutSettledAsync(window);
        Assert.True(input.IsEffectivelyVisible && input.IsFocused);
        Assert.Equal(input.Text!.Length, input.CaretIndex);
        EscapeReading(window);
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal(!collapsed, sidebar.IsEffectivelyVisible);
        Assert.Equal(collapsed, Part<Button>(window, "ExpandSidebar").IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "ConversationActions").IsEffectivelyVisible);
        Assert.Same(input, Find<TextBox>(window, "Input"));
        Assert.True(input.IsEffectivelyVisible);
        Assert.Equal("待补充的历史问题。", page.Composer.Text);
        Assert.Same(save, app.ShellPage.SidebarSaving);
        Assert.Equal(layout, app.ShellPage.Sidebar);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Focused_reading_reflows_the_sentence_just_scrolled_to_and_preserves_the_new_place_on_exit()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        window.Width = 935;
        window.Height = 560;
        var page = await StartConversationAsync(app, window, "铁路", string.Join("\n\n", Enumerable.Range(0, 22).Select(i => $"{i} {Pad}{Pad}")));
        page.TextWidth.Pixels = null;
        await UiWait.LayoutSettledAsync(window);
        var scroller = Scroller(window);
        var blocks = SourceAnchors.Blocks(Answer(window).Renderer).Where(b => b.LayoutText.Contains(Pad, StringComparison.Ordinal)).ToList();
        Assert.Equal(22, blocks.Count);
        var original = Answer(window).Bounds.Width;
        Jump(8);
        ReadingShortcut(window);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(Answer(window).Bounds.Width > original + 40);
        Assert.InRange(Top(8), 2, 12);
        Assert.Null(page.TextWidth.Pixels);
        var before = scroller.Offset;
        window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(scroller.Offset.Y > before.Y);
        Jump(15);
        UiInput.Click(window, Find<Button>(window, "ExitFocusedReading"));
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal(original, Answer(window).Bounds.Width, 1);
        Assert.InRange(Top(15), 2, 12);
        Assert.Null(page.TextWidth.Pixels);
        window.Close();

        double Top(int index) => blocks[index].TranslatePoint(default, scroller)!.Value.Y;

        void Jump(int index)
        {
            scroller.Offset = new Vector(0, scroller.Offset.Y + Top(index) - 6);
            window.UpdateLayout();
            Assert.InRange(Top(index), 5, 7);
        }
    }

    [AvaloniaFact]
    public async Task Focused_reading_follows_a_branch_but_leaves_on_other_pages_and_escape_closes_the_source_first()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        window.Width = 1380;
        var root = await StartConversationAsync(app, window, Scenes.RootQuestion, Scenes.RootAnswer);
        var child = await BranchAsync(app, window, root, "1435 毫米");
        await OpenListedAsync(app, window, root.Id);
        ReadingShortcut(window);
        await UiWait.LayoutSettledAsync(window);
        var sidebar = Part<Control>(window, "Sidebar");
        Assert.False(sidebar.IsEffectivelyVisible);
        var note = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is BranchEntry entry && entry.Child == child.Id && b.IsEffectivelyVisible);
        Assert.True(note.FindAncestorOfType<BranchLayout>()!.InMargin);
        Screenshots.Capture(window, "focus-margin");
        await PageAsync(app, window, child.Id, () => UiInput.Click(window, note));
        await UiWait.LayoutSettledAsync(window);
        Assert.False(sidebar.IsEffectivelyVisible);
        Assert.Empty(child.Messages);
        Assert.True(Find<TextBox>(window, "Input").IsEffectivelyVisible);
        Assert.False(Find<Button>(window, "ReadingReply").IsEffectivelyVisible);
        var preview = Find<Button>(window, "PreviewSource");
        UiInput.Click(window, preview);
        await UiWait.UntilAsync(() => preview.Flyout!.IsOpen);
        EscapeReading(window);
        await UiWait.UntilAsync(() => !preview.Flyout!.IsOpen);
        Assert.False(sidebar.IsEffectivelyVisible);
        await PageAsync(app, window, root.Id, () => UiInput.Click(window, Find<Button>(window, "ReturnButton")));
        Assert.False(sidebar.IsEffectivelyVisible);
        Assert.NotEmpty(HighlightedBlocks(window));
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(sidebar.IsEffectivelyVisible);
        ReadingShortcut(window);
        Assert.True(sidebar.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Focused_reading_keeps_stop_in_reach_and_does_not_hide_the_next_question_in_progress()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        window.Width = 800;
        window.Height = 540;
        var page = await StartConversationAsync(app, window, Scenes.RootQuestion, Scenes.RootAnswer);
        var held = app.Client.Hold("新的回答");
        page.Composer.Text = "再讲讲蒸汽机";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5));
        await UiWait.UntilAsync(() => page.Composer.IsAnswerRunning);
        ReadingShortcut(window);
        await UiWait.LayoutSettledAsync(window);
        var input = Find<TextBox>(window, "Input");
        var stop = Find<Button>(window, "StopButton");
        Assert.True(stop.IsEffectivelyVisible);
        Assert.True(stop.IsEffectivelyEnabled);
        Assert.False(Find<Button>(window, "FoldReadingReply").IsEffectivelyVisible);
        Assert.Empty(CutOff.In(window));
        input.Focus();
        window.KeyTextInput("传动效率如何？");
        held.Release.TrySetResult();
        await UiWait.UntilAsync(() => !page.Composer.IsAnswerRunning);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(input.IsEffectivelyVisible && input.IsFocused);
        Assert.Equal("传动效率如何？", page.Composer.Text);
        UiInput.Click(window, Find<Button>(window, "FoldReadingReply"));
        await UiWait.LayoutSettledAsync(window);
        Assert.False(input.IsEffectivelyVisible);
        ReadingShortcut(window);
        await UiWait.LayoutSettledAsync(window);
        Assert.True(input.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_conversation_has_the_highlight_while_the_active_section_keeps_its_accent_icon()
    {
        await using var app = DesktopHarness.Create();
        var window = await OpenAsync(app);
        var page = await StartConversationAsync(app, window, Scenes.RootQuestion, Scenes.RootAnswer);
        await UiWait.UntilAsync(() => app.ShellPage.Conversations.Items.Any(i => i.Id == page.Id && i.IsSelected));
        await UiWait.LayoutSettledAsync(window);
        var row = window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter is ConversationItemViewModel item && item.Id == page.Id && b.Classes.Contains("nav"));
        Assert.True(row.IsEffectivelyVisible);
        AssertSelectedSection("NavExplore");
        Assert.Equal(ThemeColour("SelectedRow", window.ActualThemeVariant), BackgroundOf(row));

        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        await UiWait.LayoutSettledAsync(window);
        AssertSelectedSection("NavSettings");
        app.ShellPage.ShowSectionCommand.Execute(MainSection.SummaryNetwork);
        await UiWait.LayoutSettledAsync(window);
        AssertSelectedSection("NavSummaryNetwork");
        window.Close();

        static Color BackgroundOf(Button button) => Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color;

        void AssertSelectedSection(string name)
        {
            var section = Part<Button>(window, name);
            Assert.Equal(0, BackgroundOf(section).A);
            var icon = Assert.Single(section.GetVisualDescendants().OfType<PathIcon>());
            Assert.Equal(ThemeColour("AccentBrush", window.ActualThemeVariant), Assert.IsAssignableFrom<ISolidColorBrush>(icon.Foreground).Color);
            Assert.Equal(FontWeight.SemiBold, section.FontWeight);
        }
    }
}
