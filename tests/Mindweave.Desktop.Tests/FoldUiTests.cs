using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Preferences;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Testing;
using TextBlock = Avalonia.Controls.TextBlock;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Folding branches in the sidebar (requirements §6.1 folding, D-059), through the real window with real pointer and key
/// input. The seed is root › middle › leaf and root › sibling; the sidebar lists root, middle, leaf, sibling.
/// </summary>
public class FoldUiTests
{
    [AvaloniaFact]
    public async Task The_chevron_after_the_title_folds_and_unfolds_without_opening_the_row()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, sibling) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;
        var page = app.Workbench.CurrentPage;

        // Only rows with branches have a chevron; an unfolded one shows only while the pointer is on its row.
        Assert.True(Chevron(window, root).IsVisible);
        Assert.True(Chevron(window, middle).IsVisible);
        Assert.False(Chevron(window, leaf).IsVisible);
        Assert.False(Chevron(window, sibling).IsVisible);
        window.MouseMove(new Point(900, 600));
        Settle(window);
        Assert.Equal(0, Chevron(window, middle).Opacity);
        Hover(window, Row(window, middle));
        Assert.Equal(1, Chevron(window, middle).Opacity);
        Assert.Equal(UiText.FoldBranches, ToolTip.GetTip(Chevron(window, middle)));

        // Right after the title, not at the row's end.
        var title = Find<TextBlock>(Row(window, middle), "RowTitle");
        var titleEnd = title.TranslatePoint(new Point(title.Bounds.Width, 0), window)!.Value.X;
        var chevronStart = Chevron(window, middle).TranslatePoint(default, window)!.Value.X;
        Assert.InRange(chevronStart - titleEnd, 0, 8);

        UiInput.Click(window, Chevron(window, middle), hover: true);
        Settle(window);
        Assert.True(Item(list, middle).IsFolded);
        Assert.False(Shown(window, leaf));
        Assert.True(Shown(window, sibling));
        Assert.Same(page, app.Workbench.CurrentPage);
        Assert.Contains("folded", Chevron(window, middle).Classes);
        Assert.Equal(UiText.UnfoldBranches(1, 0, 0, 0, 0), ToolTip.GetTip(Chevron(window, middle)));

        // A folded row's › stays when the pointer leaves.
        window.MouseMove(new Point(900, 600));
        Settle(window);
        Assert.Equal(1, Chevron(window, middle).Opacity);
        await list.FoldsSaving;
        Assert.Equal([middle], await StoredAsync(app));

        // A double click on the chevron folds and unfolds again; it does not rename the row.
        UiInput.DoubleClick(window, Chevron(window, middle));
        Settle(window);
        Assert.True(Item(list, middle).IsFolded);
        Assert.False(Item(list, middle).IsRenaming);

        UiInput.Click(window, Chevron(window, middle), hover: true);
        Settle(window);
        Assert.False(Item(list, middle).IsFolded);
        Assert.True(Shown(window, leaf));
        await list.FoldsSaving;
        Assert.Empty(await StoredAsync(app));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Arrow_keys_fold_and_unfold_the_focused_row()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, _) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;

        Row(window, root).Focus(NavigationMethod.Tab);
        Key(window, Avalonia.Input.Key.Left);
        Assert.True(Item(list, root).IsFolded);
        Assert.False(Shown(window, middle));
        Key(window, Avalonia.Input.Key.Left);
        Assert.True(Item(list, root).IsFolded);
        Key(window, Avalonia.Input.Key.Right);
        Assert.False(Item(list, root).IsFolded);
        Assert.True(Shown(window, middle));

        // A row without branches ignores them.
        Row(window, leaf).Focus(NavigationMethod.Tab);
        Key(window, Avalonia.Input.Key.Left);
        Assert.False(Item(list, leaf).IsFolded);
        Assert.DoesNotContain(list.Items, i => i.IsFolded);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_folded_row_shows_the_most_urgent_mark_below_it_and_its_tooltip_counts_them()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, sibling) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;
        var conversations = app.Services.GetRequiredService<ConversationService>();

        // The leaf's answer fails: needs attention.
        app.Client.Fail(GenerationErrorKind.Network, "connection reset");
        await conversations.AskAsync(leaf, "再问一次？", CancellationToken.None);
        await UiWait.UntilAsync(() => Item(list, leaf).NeedsAttention);
        list.Fold(Item(list, middle), true);
        Settle(window);
        Assert.True(Item(list, middle).ShowsAttention);
        Assert.Equal(ConversationMark.None, Item(list, middle).Mark);
        Assert.True(Row(window, middle).GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("attention-badge")).IsEffectivelyVisible);
        Assert.Equal(UiText.UnfoldBranches(1, 0, 0, 1, 0), ToolTip.GetTip(Chevron(window, middle)));
        Assert.Equal(UiText.MarkerNeedsAttention, Item(list, middle).HelpText);

        // An answer runs in the sibling: folded, the root shows the spinner (more urgent), and counts both.
        var held = app.Client.Hold("铁轨");
        await conversations.AskAsync(sibling, "铁轨多长？", CancellationToken.None);
        await held.Started.Task.WithinAsync(TestWaits.Seconds(5));
        await UiWait.UntilAsync(() => Item(list, sibling).IsGenerating);
        list.Fold(Item(list, root), true);
        Settle(window);
        Assert.True(Item(list, root).ShowsSpinner);
        Assert.Equal(UiText.UnfoldBranches(3, 1, 0, 1, 0), ToolTip.GetTip(Chevron(window, root)));

        // Its own menu still follows its own state; archiving it is refused while something runs below, as before.
        Assert.True(Item(list, root).CanSummarize);
        Assert.False(Item(list, root).CanArchive);

        // Unfolded, each mark is on its own row again.
        list.Fold(Item(list, root), false);
        list.Fold(Item(list, middle), false);
        Settle(window);
        Assert.False(Item(list, root).ShowsSpinner);
        Assert.False(Item(list, middle).ShowsAttention);
        Assert.True(Item(list, sibling).ShowsSpinner);
        Assert.True(Item(list, leaf).ShowsAttention);

        held.Finish("很长。");
        await UiWait.UntilAsync(() => !conversations.HasUnfinishedAnswer(sibling));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Opening_a_conversation_from_elsewhere_unfolds_the_rows_above_it_and_a_fold_over_the_open_one_takes_its_look()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, sibling) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;

        // Folding the row above the open conversation hides it; the folded row says where the user is.
        list.Fold(Item(list, root), true);
        Settle(window);
        Assert.True(Item(list, root).IsSelected);
        Assert.False(Item(list, sibling).IsSelected);

        // Opened from elsewhere (as the summary network or a branch entry does): the rows above it unfold and stay so.
        list.Fold(Item(list, middle), true);
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(leaf)));
        await ((ConversationViewModel)app.Workbench.CurrentPage!).Loaded;
        Settle(window);
        Assert.False(Item(list, root).IsFolded);
        Assert.False(Item(list, middle).IsFolded);
        Assert.True(Shown(window, leaf));
        Assert.True(Item(list, leaf).IsSelected);
        await list.FoldsSaving;
        Assert.Empty(await StoredAsync(app));

        // A new branch made in a folded conversation: it is listed only after it opens, and its row shows then.
        list.Fold(Item(list, root), true);
        await list.ContinueInBranchRowCommand.ExecuteAsync(Item(list, root));
        var child = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage).Id;
        await UiWait.UntilAsync(() => list.Items.Any(i => i.Id == child));
        await list.Loaded;
        Settle(window);
        Assert.False(Item(list, root).IsFolded);
        Assert.True(Shown(window, child));
        Assert.True(Item(list, child).IsSelected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_shift_click_selects_only_visible_rows_and_folding_unticks_the_rows_it_hides()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, sibling) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;

        list.Toggle(Item(list, leaf));
        list.Toggle(Item(list, sibling));
        Assert.Equal(2, list.SelectedCount);
        UiInput.Click(window, Chevron(window, middle), hover: true);
        Settle(window);
        Assert.False(Item(list, leaf).IsChecked);
        Assert.Equal([sibling], list.Selection.Select(i => i.Id));
        Assert.Equal(1, list.SelectedCount);

        // From the sibling up to the root: the folded middle stands for the leaf, which is not ticked.
        UiInput.Click(window, Find<TextBlock>(Row(window, root), "RowTitle"), RawInputModifiers.Shift, new Point(4, 6));
        Settle(window);
        Assert.Equal([root, middle, sibling], list.Selection.Select(i => i.Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Folds_are_kept_across_a_restart_and_a_deleted_conversation_drops_out()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        var (root, middle, leaf, _) = await SeedAsync(app, window);
        var list = app.ShellPage.Conversations;
        list.Fold(Item(list, middle), true);
        list.Fold(Item(list, root), true);
        await list.FoldsSaving;
        window.Close();

        await app.RestartAsync();
        window = app.ShowWindow(1100, 720);
        list = app.ShellPage.Conversations;
        await UiWait.UntilAsync(() => list.Items.Count == 4);
        await list.Loaded;
        Settle(window);

        // The page a start restores does not unfold anything: the folds are as the user left them.
        Assert.True(Item(list, root).IsFolded);
        Assert.True(Item(list, middle).IsFolded);
        Assert.False(Shown(window, leaf));
        Assert.True(Item(list, root).IsSelected);

        // Deleting the middle (with its leaf) takes it out of the stored folds.
        var deletion = app.Services.GetRequiredService<IConversationDeletion>();
        var scope = await deletion.InspectAsync([middle], CancellationToken.None);
        await deletion.DeleteAsync(scope, CancellationToken.None);
        await UiWait.UntilAsync(() => list.Items.Count == 2);
        await list.Loaded;
        await list.FoldsSaving;
        Assert.Equal([root], await StoredAsync(app));
        window.Close();
    }

    private static async Task<(ConversationId Root, ConversationId Middle, ConversationId Leaf, ConversationId Sibling)> SeedAsync(DesktopHarness app, MainWindow window)
    {
        await SummaryNetworkScenario.SeedSeenAsync(app);
        var list = app.ShellPage.Conversations;
        await UiWait.UntilAsync(() => list.Items.Count == 4);
        var ids = list.Items.Select(i => i.Id).ToList();
        app.Workbench.Navigate(new NavigationRequest(MainSection.Explore, new ConversationRoute(ids[3])));
        await ((ConversationViewModel)app.Workbench.CurrentPage!).Loaded;
        await UiWait.UntilAsync(() => list.Items.Single(i => i.Id == ids[3]).IsSelected);
        window.UpdateLayout();
        return (ids[0], ids[1], ids[2], ids[3]);
    }

    private static async Task<List<ConversationId>> StoredAsync(DesktopHarness app) =>
        [.. await app.Services.GetRequiredService<ISidebarFolds>().GetAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None)];

    private static ConversationItemViewModel Item(ConversationListViewModel list, ConversationId id) => list.Items.Single(i => i.Id == id);

    private static Button Row(Window window, ConversationId id) =>
        Find<ItemsControl>(window, "ConversationList").GetVisualDescendants().OfType<Button>()
            .Single(b => b.Classes.Contains("nav") && b.DataContext is ConversationItemViewModel item && item.Id == id);

    /// <summary>
    /// Whether the row is drawn. The sidebar builds only the rows in view and leaves out those a fold hides, so a hidden
    /// row has no control at all.
    /// </summary>
    private static bool Shown(Window window, ConversationId id) =>
        Find<ItemsControl>(window, "ConversationList").GetVisualDescendants().OfType<Button>()
            .Any(b => b.Classes.Contains("nav") && b.DataContext is ConversationItemViewModel item && item.Id == id && b.IsEffectivelyVisible);

    private static Border Chevron(Window window, ConversationId id) => Find<Border>(Row(window, id), "FoldToggle");

    private static void Hover(Window window, Control target)
    {
        window.MouseMove(target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value);
        Settle(window);
    }

    private static void Key(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
