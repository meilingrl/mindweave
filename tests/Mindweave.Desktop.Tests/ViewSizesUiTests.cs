using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Preferences;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Infrastructure.Hosting;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>Zoom and text size (requirements §10.12, architecture §3.6).</summary>
public sealed class ViewSizesUiTests
{
    private static RawInputModifiers Command => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    [AvaloniaFact]
    public async Task Keys_zoom_the_whole_window_in_steps_show_the_percentage_and_are_kept()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("火车");
            var box = Find<ZoomBox>(window, "ZoomRoot");
            // Shown is recorded as it happens: on a loaded machine the zoomed layout can outlast the time it stays.
            var shown = false;
            Find<Border>(window, "ZoomPercent").PropertyChanged += (_, e) => shown |= e.Property.Name == "Opacity" && Equals(e.NewValue, 1d);

            window.KeyPress(Key.OemPlus, Command | RawInputModifiers.Shift, PhysicalKey.Equal, "+");
            window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");
            window.KeyPress(Key.Add, Command, PhysicalKey.NumPadAdd, "+");
            window.UpdateLayout();

            Assert.Equal(150, app.Root.Zoom.Percent);
            Assert.Equal(1.5, Assert.IsType<ScaleTransform>(box.LayoutTransform).ScaleX);
            // Layout sees the window as its size divided by the zoom.
            Assert.InRange(box.Child!.Bounds.Width, (1100 / 1.5) - 1, (1100 / 1.5) + 1);
            Assert.True(shown);
            Assert.Equal("150%", Find<TextBlock>(window, "ZoomPercentText").Text);
            Screenshots.Capture(window, "zoom-150-home");

            window.KeyPress(Key.OemMinus, Command, PhysicalKey.Minus, "-");
            Assert.Equal(125, app.Root.Zoom.Percent);
            window.KeyPress(Key.D0, Command, PhysicalKey.Digit0, "0");
            Assert.Equal(100, app.Root.Zoom.Percent);
            Assert.Equal(1.0, Assert.IsType<ScaleTransform>(box.LayoutTransform).ScaleX);

            // A key without ⌘ (Ctrl) is typing, not zooming.
            window.KeyPress(Key.OemPlus, RawInputModifiers.None, PhysicalKey.Equal, "=");
            Assert.Equal(100, app.Root.Zoom.Percent);

            await app.Root.Zoom.Saving;
            Assert.Equal(100, new FileViewSizeChoice(app.Paths.DataDirectory).ReadZoom());
            window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");
            await app.Root.Zoom.Saving;
            Assert.Equal(110, new FileViewSizeChoice(app.Paths.DataDirectory).ReadZoom());

            // The percentage goes about a second and a half after the last key.
            await UiWait.UntilAsync(() => Find<Border>(window, "ZoomPercent").Opacity == 0);
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task At_either_end_a_key_does_nothing()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("火车");
            for (var i = 0; i < 12; i++)
            {
                window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");
            }

            Assert.Equal(200, app.Root.Zoom.Percent);
            for (var i = 0; i < 12; i++)
            {
                window.KeyPress(Key.OemMinus, Command, PhysicalKey.Minus, "-");
            }

            Assert.Equal(80, app.Root.Zoom.Percent);
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task The_keys_work_while_typing_and_leave_the_typed_text_alone()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("火车");
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = "蒸汽机车";
            window.UpdateLayout();
            var input = window.GetVisualDescendants().OfType<GhostTextBox>().Single(b => b.IsEffectivelyVisible);
            input.Focus();

            window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");
            window.KeyPress(Key.D0, Command, PhysicalKey.Digit0, "0");
            window.KeyPress(Key.OemPlus, Command, PhysicalKey.Equal, "=");

            Assert.Equal(110, app.Root.Zoom.Percent);
            Assert.Equal("蒸汽机车", draft.Composer.Text);
            Assert.True(input.IsFocused);
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task Settings_change_zoom_and_text_size_and_the_reading_text_follows_but_the_interface_text_does_not()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("物理");
            await app.ConfigureModelAsync();
            app.Client.Reply("# 标题\n\n正文第一段。\n\n- 一项\n\n```\ncode\n```");
            app.ShellPage.Conversations.NewCommand.Execute(null);
            var draft = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
            draft.Composer.Text = "问题？";
            await draft.Composer.SendCommand.ExecuteAsync(null);
            var page = Assert.IsType<ConversationViewModel>(app.Workbench.CurrentPage);
            await UiWait.UntilAsync(() => page.Messages.Count == 2 && page.Messages[1].CanBranch);
            await UiWait.UntilAsync(() => Answers(window).Any(a => a.IsRendered));
            window.UpdateLayout();
            var sidebarTitle = Part<Control>(window, "Sidebar").GetVisualDescendants().OfType<TextBlock>().First(t => !string.IsNullOrEmpty(t.Text));
            var sidebarSize = sidebarTitle.FontSize;

            app.ShellPage.ShowSectionCommand.Execute(Navigation.MainSection.Settings);
            var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            await settings.Loaded;
            window.UpdateLayout();
            Assert.Equal("100%", Find<TextBlock>(window, "ZoomValue").Text);
            Assert.False(Find<Button>(window, "ZoomResetButton").IsEffectivelyEnabled);
            Assert.Equal(Mindweave.Desktop.Text.UiText.TextSizePixels(14), Find<TextBlock>(window, "TextSizeValue").Text);

            for (var i = 0; i < 4; i++)
            {
                settings.Sizes.TextLargerCommand.Execute(null);
            }

            settings.Sizes.ZoomInCommand.Execute(null);
            window.UpdateLayout();
            Assert.Equal(Mindweave.Desktop.Text.UiText.TextSizePixels(18), Find<TextBlock>(window, "TextSizeValue").Text);
            Assert.Equal(18, Find<TextBlock>(window, "TextSizeSample").FontSize);
            Assert.Equal("110%", Find<TextBlock>(window, "ZoomValue").Text);
            Assert.True(Find<Button>(window, "ZoomResetButton").IsEffectivelyEnabled);
            Screenshots.Capture(window, "zoom-110-text-18-settings");

            settings.Sizes.ResetZoomCommand.Execute(null);
            Assert.Equal(100, app.Root.Zoom.Percent);

            app.ShellPage.ShowSectionCommand.Execute(Navigation.MainSection.Explore);
            await UiWait.UntilAsync(() => Answers(window).Any(a => a.IsRendered));
            window.UpdateLayout();
            var answer = Answers(window).Last();
            var blocks = answer.Renderer.GetVisualDescendants().OfType<MarkdownTextBlock>().ToList();
            Assert.Equal(18, blocks.First(b => b.Classes.Contains("ParagraphBlock")).FontSize);
            Assert.Equal(31, blocks.Single(b => b.Classes.Contains("Heading1")).FontSize); // 24 at 14
            Assert.Equal(31, blocks.First(b => b.Classes.Contains("ParagraphBlock")).LineHeight); // 24 at 14
            var question = window.GetVisualDescendants().OfType<SelectableTextBlock>().First(t => t.Text == "问题？");
            Assert.Equal(18, question.FontSize);
            Assert.Equal(18, window.GetVisualDescendants().OfType<GhostTextBox>().Single(b => b.IsEffectivelyVisible).FontSize);
            Assert.Equal(sidebarSize, sidebarTitle.FontSize);
            Screenshots.Capture(window, "text-18-conversation");

            await app.Services.GetRequiredService<TextSize>().Saving;
            Assert.Equal(18, new FileViewSizeChoice(app.Paths.DataDirectory).ReadTextSize());
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task A_start_applies_the_kept_zoom_and_text_size()
    {
        await using var app = DesktopHarness.Create(services => services.AddSingleton<IViewSizeChoice>(new KeptSizes(125, 16)));
        try
        {
            // The session was made with the kept sizes read; at startup that is before Avalonia runs, so nothing is applied yet.
            var zoom = app.Session.Root.GetRequiredService<Zoom>();
            Assert.Equal((double)TextSizeLevel.Default, Avalonia.Application.Current!.Resources[TextSize.FontSizeKey]);

            // As App does before the first window.
            ViewSizesInEffect.Apply(app.Session.Root);
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("火车");
            window.UpdateLayout();

            Assert.Equal(125, zoom.Percent);
            Assert.Equal(1.25, Assert.IsType<ScaleTransform>(Find<ZoomBox>(window, "ZoomRoot").LayoutTransform).ScaleX);
            Assert.Equal(16d, Avalonia.Application.Current!.Resources[TextSize.FontSizeKey]);
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task A_window_too_small_for_the_new_zoom_grows_to_the_smallest_size_it_needs()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(800, 500);
            await app.StartWithWorkspaceAsync("火车");

            app.Root.Zoom.ZoomIn(); // 110: 720 × 110% = 792 fits in 800 wide, 480 × 110% = 528 does not fit in 500 high
            Assert.Equal(800, window.Width);
            Assert.Equal(528, window.Height, 3);

            app.Root.Zoom.Reset();
            Assert.Equal(720, window.MinWidth);
            Assert.Equal(528, window.Height, 3); // Zooming out never shrinks the window.
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    [AvaloniaFact]
    public async Task A_menu_opens_at_the_zoom_of_its_window()
    {
        await using var app = DesktopHarness.Create();
        try
        {
            var window = app.ShowWindow(1100, 720);
            await app.StartWithWorkspaceAsync("火车");
            app.Root.Zoom.ZoomIn();
            app.Root.Zoom.ZoomIn();
            app.Root.Zoom.ZoomIn();
            window.UpdateLayout();

            app.ShellPage.ShowSectionCommand.Execute(Navigation.MainSection.Settings);
            var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
            await settings.Loaded;
            window.UpdateLayout();

            // Every popup (menus, drop-downs, the model list) takes the transform of the control it opens on.
            var popups = window.GetLogicalDescendants().OfType<Popup>().ToList();
            Assert.NotEmpty(popups);
            Assert.All(popups, p => Assert.True(p.InheritsTransform));
            window.Close();
        }
        finally
        {
            ResetSizes();
        }
    }

    /// <summary>The tests share one application: its resources go back to the defaults after each test.</summary>
    private static void ResetSizes()
    {
        Zoom.Apply(ZoomLevel.Default);
        TextSize.Apply(TextSizeLevel.Default);
    }

    private sealed class KeptSizes(int zoom, int textSize) : IViewSizeChoice
    {
        public int ReadZoom() => zoom;

        public int ReadTextSize() => textSize;

        public Task<bool> WriteZoomAsync(int percent) => Task.FromResult(true);

        public Task<bool> WriteTextSizeAsync(int pixels) => Task.FromResult(true);
    }
}
