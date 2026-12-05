using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Core.Conversations;
using Mindweave.Application;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Folding branches in the sidebar (requirements §6.1 folding, D-059), for looking at (MINDWEAVE_SCREENSHOT_DIR,
/// MINDWEAVE_GALLERY_THEME, run with <c>--filter FullyQualifiedName~FoldGallery</c>). In the gallery's workspace, with
/// 「雨山试验的比赛规则」 and 「高铁为什么快」 folded and a new answer in the hidden 「缆索牵引」: fold-1 at rest, fold-2 the
/// pointer on 「火车的发明」, fold-3 the tooltip of folded 「高铁为什么快」, fold-4 and fold-5 both explorations folded while
/// an answer runs in one and failed in the other, with each tooltip, fold-6 a fold over the open conversation.
/// </summary>
[Trait("Category", "Gallery")]
public class FoldGalleryTests
{
    private static readonly DateTimeOffset GalleryStart = new(2026, 3, 14, 1, 30, 0, TimeSpan.Zero);

    [AvaloniaFact]
    public async Task Folding_as_it_looks()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")), "Screenshots only.");
        var theme = string.Equals(Environment.GetEnvironmentVariable("MINDWEAVE_GALLERY_THEME"), "Dark", StringComparison.OrdinalIgnoreCase) ? ThemeVariant.Dark : ThemeVariant.Light;
        await using var app = DesktopHarness.Create(services =>
        {
            var time = ManualTime.Running(GalleryStart);
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton<IClock>(time);
        });
        var window = app.ShowWindow(900, 600, theme);
        var seed = await GalleryTests.SeedAsync(app);
        await app.Services.GetRequiredService<Application.Preferences.INewsAlerts>().SetInWorkspaceAsync(false, CancellationToken.None);
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var list = app.ShellPage.Conversations;
        await GalleryTests.OpenConversationAsync(app, window, seed.FirstRailway);
        app.Client.Reply("这是一个新的回答。");
        await conversations.AskAsync(seed.Cable, "缆绳多久换一次？", CancellationToken.None);
        await UiWait.UntilAsync(() => Item(list, seed.Cable).IsUnread);
        list.Fold(Item(list, seed.Rainhill), true);
        list.Fold(Item(list, seed.HighSpeed), true);
        Away(window);
        await GalleryTests.SettleAsync(window);
        Screenshots.Capture(window, "fold-1-rest");

        Hover(window, Row(window, seed.Root));
        await GalleryTests.SettleAsync(window);
        Screenshots.Capture(window, "fold-2-hover-open-row");

        await TipAsync(window, seed.HighSpeed, "fold-3-tip-folded");

        // Both explorations folded while an answer runs in one and failed in the other.
        list.Fold(Item(list, seed.Rainhill), false);
        list.Fold(Item(list, seed.Root), true);
        var pantograph = list.Items.Single(i => i.Title == "受电弓").Id;
        app.Client.Fail(GenerationErrorKind.Network, "connection reset", "受电弓");
        await conversations.AskAsync(pantograph, "受电弓多久更换一次？", CancellationToken.None);
        await UiWait.UntilAsync(() => Item(list, pantograph).NeedsAttention);
        var held = app.Client.Hold("轨距");
        await conversations.AskAsync(seed.Gauge, "其他国家用什么轨距？", CancellationToken.None);
        await held.Started.Task.WaitAsync(TestWaits.Seconds(5));
        await UiWait.UntilAsync(() => Item(list, seed.Root).ShowsSpinner);
        await TipAsync(window, seed.Root, "fold-4-marks-running");
        await TipAsync(window, seed.HighSpeed, "fold-5-marks-failed");
        held.Finish("多数用标准轨距。");
        await UiWait.UntilAsync(() => !conversations.HasUnfinishedAnswer(seed.Gauge));

        // The open conversation inside a fold: the folded row carries its look.
        list.Fold(Item(list, seed.Root), false);
        await GalleryTests.OpenConversationAsync(app, window, seed.Gauge);
        list.Fold(Item(list, seed.Root), true);
        Away(window);
        await GalleryTests.SettleAsync(window);
        Screenshots.Capture(window, "fold-6-open-inside-fold");
        window.Close();
    }

    private static async Task TipAsync(MainWindow window, ConversationId row, string name)
    {
        var chevron = Chevron(window, row);
        Hover(window, chevron);
        ToolTip.SetIsOpen(chevron, true);
        await GalleryTests.SettleAsync(window);
        Screenshots.Capture(window, name);
        ToolTip.SetIsOpen(chevron, false);
        Away(window);
        await GalleryTests.SettleAsync(window);
    }

    private static ConversationItemViewModel Item(ConversationListViewModel list, ConversationId id) => list.Items.Single(i => i.Id == id);

    private static Button Row(Window window, ConversationId id) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("nav") && b.DataContext is ConversationItemViewModel item && item.Id == id);

    private static Border Chevron(Window window, ConversationId id) =>
        Row(window, id).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FoldToggle");

    private static void Hover(Window window, Control target) =>
        window.MouseMove(target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value);

    private static void Away(Window window) => window.MouseMove(new Point(700, 500));
}
