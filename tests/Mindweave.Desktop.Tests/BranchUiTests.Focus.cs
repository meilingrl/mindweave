using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

public partial class BranchUiTests
{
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
