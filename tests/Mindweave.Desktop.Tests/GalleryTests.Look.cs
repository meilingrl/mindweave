using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Mindweave.Application.Startup;
using static Mindweave.Desktop.Tests.Scenes;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Scenes for the look checks of 2026-12-07: the window's dialogs one by one, the primary button on hover, and the
/// Chinese faces the interface can be drawn with (low findings a11y-i18n-5 and cross-platform-9, health check C1-5).
/// </summary>
public partial class GalleryTests
{
    /// <summary>Deleting a conversation with branches: the counts in one sentence, 改为归档 beside 删除.</summary>
    [AvaloniaFact]
    public async Task L01_delete_conversation_confirmation()
    {
        await using var scene = Scene.Create("l01");
        var window = scene.App.ShowWindow(1100, 720, Theme);
        var seed = await SeedAsync(scene.App);
        var page = await OpenConversationAsync(scene.App, window, seed.Root);
        await page.Lifecycle.DeleteCommand.ExecuteAsync(null);
        var dialog = scene.App.Root.ConversationDeletion;
        Assert.True(dialog.IsOpen);
        await dialog.Loading;
        await SettleAsync(window);
        Capture(window, "l01-delete-conversation-confirmation");
        window.Close();
    }

    /// <summary>The restore confirmation with the pointer over its primary button, close up.</summary>
    [AvaloniaFact]
    public async Task L02_primary_button_on_hover()
    {
        await using var scene = Scene.Create("l02");
        var window = scene.App.ShowWindow(1100, 720, Theme);
        await SeedAsync(scene.App);
        await GalleryBackupsAsync(scene.App);
        var page = await OpenStorageDetailsAsync(scene.App, window);
        page.RestoreCommand.Execute(page.Rows.Single(r => r.Entry.Backup?.Reason == BackupReason.BeforeWorkspaceDelete));
        await SettleAsync(window);
        var dialog = Find<Border>(window, "BackupRestoreDialog");
        var primary = dialog.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("primary") && b.IsEffectivelyVisible);
        Screenshots.Capture(window, primary, "l02-primary-button-at-rest", room: 40);
        ((IPseudoClasses)primary.Classes).Set(":pointerover", true);
        await SettleAsync(window);
        Screenshots.Capture(window, primary, "l02-primary-button-on-hover", room: 40);
        window.Close();
    }

    /// <summary>
    /// The same interface words in a Simplified-Chinese face and in the faces a system's own fallback may pick instead:
    /// a Traditional-Chinese and a Japanese one draw some characters differently (骨, 直, 角, 写, 说).
    /// </summary>
    [AvaloniaFact]
    public async Task L03_chinese_faces_side_by_side()
    {
        await using var scene = Scene.Create("l03");
        var window = scene.App.ShowWindow(900, 420, Theme);
        const string words = "设置 › 外观 · 新探索 · 删除工作区 · 骨 直 角 写 说 · 总结网络";
        var lines = new StackPanel { Spacing = 14, Margin = new Thickness(28) };
        foreach (var (label, family) in new[]
                 {
                     ("PingFang SC (Simplified Chinese, the pinned list's first on macOS)", "PingFang SC"),
                     ("PingFang TC (Traditional Chinese, a possible fallback)", "PingFang TC"),
                     ("Hiragino Sans (Japanese, a possible fallback)", "Hiragino Sans"),
                 })
        {
            lines.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Brushes.Gray });
            lines.Children.Add(new TextBlock { Text = words, FontSize = 18, FontFamily = new FontFamily(family), HorizontalAlignment = HorizontalAlignment.Left });
        }

        var specimen = new Window { Width = 900, Height = 420, Content = lines, RequestedThemeVariant = Theme };
        specimen.Show();
        specimen.UpdateLayout();
        Screenshots.Capture(specimen, "l03-chinese-faces");
        specimen.Close();
        window.Close();
    }
}
