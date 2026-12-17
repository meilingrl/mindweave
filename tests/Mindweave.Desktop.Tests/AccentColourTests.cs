using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Preferences;
using Mindweave.Application.Storage;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.Themes;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Pages.Settings;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

[Collection(Text.LanguageTests.Name)]
public class AccentColourTests
{
    [AvaloniaFact]
    public async Task Presets_apply_immediately_and_survive_restart_independently_of_bold_and_theme()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720, ThemeVariant.Light);
        await app.StartWithWorkspaceAsync("火车历史");
        var settings = await OpenAsync(app, window);
        Assert.True(Find<RadioButton>(window, "AccentBlue").IsChecked);
        UiInput.Click(window, Find<RadioButton>(window, "AccentPine"));
        await settings.Saving;
        Assert.Equal(AccentColour.Pine, app.Theme.Accents[^1].Colour);
        var store = app.Services.GetRequiredService<IPreferenceStore>();
        Assert.Equal("pine", await store.GetAsync("accent-colour", CancellationToken.None));
        Assert.True(settings.IsBoldBrown);
        Assert.True(settings.IsFollowSystem);
        await app.RestartAsync();
        Assert.Equal(AccentColour.Pine, app.Theme.Accents[^1].Colour);
        var again = app.ShowWindow(1100, 720, ThemeVariant.Light);
        settings = await OpenAsync(app, again);
        Assert.True(Find<RadioButton>(again, "AccentPine").IsChecked);
        UiInput.Click(again, Find<Button>(again, "AccentReset"));
        await settings.Saving;
        Assert.True(Find<RadioButton>(again, "AccentBlue").IsChecked);
    }

    [AvaloniaFact]
    public void The_initial_ink_blue_contrasts_with_both_reading_surfaces()
    {
        Assert.Equal(Color.Parse("#213F67"), ThemeColour("AccentBrush", ThemeVariant.Light));
        Assert.Equal(Color.Parse("#C2D9FA"), ThemeColour("AccentBrush", ThemeVariant.Dark));
    }

    [AvaloniaFact]
    public async Task Custom_preview_is_reversible_and_only_a_valid_confirmed_colour_is_saved()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("火车历史");
        var settings = await OpenAsync(app, window);
        var store = app.Services.GetRequiredService<IPreferenceStore>();
        UiInput.Click(window, Find<RadioButton>(window, "AccentWine"));
        await settings.Saving;
        var custom = Find<Button>(window, "AccentCustom");
        UiInput.Click(window, custom);
        await UiWait.LayoutSettledAsync(window);
        var field = Find<TextBox>(window, "AccentHex");
        var confirm = Find<Button>(window, "AccentConfirm");
        field.Text = "#FFD600";
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal(new AccentChoice(AccentColour.Custom, 0xFFD600), app.Theme.Accents[^1]);
        Assert.Equal("wine", await store.GetAsync(AppearanceService.AccentKey, CancellationToken.None));
        field.Text = "oops";
        await UiWait.LayoutSettledAsync(window);
        Assert.False(confirm.IsEffectivelyEnabled);
        Assert.Equal(0xFFD600, app.Theme.Accents[^1].CustomRgb);
        field.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await UiWait.UntilAsync(() => !custom.Flyout!.IsOpen);
        Assert.Equal(AccentColour.Wine, app.Theme.Accents[^1].Colour);
        UiInput.Click(window, custom);
        await UiWait.LayoutSettledAsync(window);
        field.Text = "025aff";
        await UiWait.LayoutSettledAsync(window);
        Assert.True(confirm.IsEffectivelyEnabled);
        UiInput.Click(window, confirm);
        await UiWait.UntilAsync(() => !custom.Flyout!.IsOpen);
        await settings.Saving;
        Assert.Equal("#025AFF", await store.GetAsync(AppearanceService.AccentKey, CancellationToken.None));
        UiInput.Click(window, Find<RadioButton>(window, "AccentSystem"));
        await settings.Saving;
        Assert.Equal(AccentColour.System, app.Theme.Accents[^1].Colour);
        Assert.Equal("system:#025AFF", await store.GetAsync(AppearanceService.AccentKey, CancellationToken.None));
        UiInput.Click(window, custom);
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal("#025AFF", field.Text);
        Assert.Equal(new AccentChoice(AccentColour.Custom, 0x025AFF), app.Theme.Accents[^1]);
        UiInput.Click(window, Find<Button>(window, "AccentCancel"));
        await UiWait.UntilAsync(() => !custom.Flyout!.IsOpen);
        Assert.Equal(AccentColour.System, app.Theme.Accents[^1].Colour);
    }

    [Fact]
    public void Stored_choices_round_trip_with_the_last_custom_colour_and_invalid_values_fall_back()
    {
        foreach (var colour in Enum.GetValues<AccentColour>())
        {
            var selected = new AccentChoice(colour, 0x03AA42);
            Assert.Equal(selected, AccentChoice.Parse(selected.Format()));
        }

        foreach (var value in new[] { null, "", "missing", "custom", "#abcd", "#ggddee", "#AA770000", "blue:0000" })
        {
            Assert.Equal(AccentChoice.Default, AccentChoice.Parse(value));
        }

        Assert.Equal(0xABCDEF, AccentChoice.Parse("#abCdeF").CustomRgb);
        Assert.Equal("#000001", new AccentChoice(AccentColour.Custom, 1).Format());
        Assert.True(AccentChoice.TryHex("  abc  ", out var shortRgb));
        Assert.Equal(0xAABBCC, shortRgb);
        Assert.False(AccentChoice.TryHex("#12xz34", out _));
        Assert.False(AccentChoice.TryHex("#FEDC0\0", out _));
    }

    [AvaloniaFact]
    public void The_button_preserves_a_readable_custom_or_system_colour_and_only_lightens_or_darkens_when_needed()
    {
        foreach (var (theme, rgb) in new[]
        {
            (ThemeVariant.Light, 0x235688),
            (ThemeVariant.Dark, 0xFDCD61),
            (ThemeVariant.Light, 0x0000FF),
            (ThemeVariant.Dark, 0xFFD600),
            (ThemeVariant.Dark, 0x00FF00),
        })
        {
            var seed = AccentPalette.Rgb(rgb);
            var custom = AccentPalette.Create(new AccentChoice(AccentColour.Custom, rgb), theme, null);
            var system = AccentPalette.Create(new AccentChoice(AccentColour.System), theme, seed);
            Assert.Equal(seed, custom["AccentBrush"]);
            Assert.Equal(seed, system["AccentBrush"]);
        }

        var orange = AccentPalette.Create(new AccentChoice(AccentColour.Custom, 0xC26E21), ThemeVariant.Light, null);
        Assert.InRange(orange["AccentBrush"].R, 158, 193);
    }

    [AvaloniaFact]
    public void Every_preset_and_a_grid_of_custom_colours_have_readable_text_marks_and_focus_in_both_themes()
    {
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            foreach (var preset in Enum.GetValues<AccentColour>())
            {
                Check(AccentPalette.Create(new AccentChoice(preset), theme, null));
            }

            // Include the neutral axis, saturated primaries and #FFD600.
            Check(AccentPalette.Create(new AccentChoice(AccentColour.Custom, 0xFFD600), theme, null));
            for (var r = 0; r <= 255; r += 51)
            {
                for (var g = 0; g <= 255; g += 51)
                {
                    for (var b = 0; b <= 255; b += 51)
                    {
                        Check(AccentPalette.Create(new AccentChoice(AccentColour.Custom, (r << 16) | (g << 8) | b), theme, null));
                    }
                }
            }

            void Check(IReadOnlyDictionary<string, Color> colours)
            {
                foreach (var fill in new[] { "AccentBrush", "AccentHoverBrush", "AccentPressedBrush" })
                {
                    Contrast("OnAccentText", fill);
                }

                Assert.NotEqual(colours["AccentBrush"], colours["AccentHoverBrush"]);
                Assert.NotEqual(colours["AccentBrush"], colours["AccentPressedBrush"]);
                Assert.NotEqual(colours["AccentHoverBrush"], colours["AccentPressedBrush"]);
                Contrast("AccentBrush", "WindowBackground");
                Contrast("AccentBrush", "SelectedRow", 3);
                Contrast("AccentBrush", "BadgeAccentBackground", 3);
                Contrast("LinkText", "WindowBackground");
                Contrast("LinkText", "PanelBackground");
                Contrast("LinkText", "NoticeInfoBackground");
                Contrast("ReadingSelectionText", "ReadingSelection");
                Contrast("BadgeAccentText", "BadgeAccentBackground");
                Contrast("PrimaryText", "SelectedRow");
                Contrast("PrimaryText", "CheckedRow");
                Contrast("PrimaryText", "CheckedRowHover");
                Contrast("FocusRing", "WindowBackground", 3);
                Contrast("FocusRing", "SidebarBackground", 3);
                Contrast("BranchMark", "BranchMarkRail", 3);
                Contrast("TextControlBorderBrushFocused", "TextControlBackground", 3);

                void Contrast(string ink, string paper, double min = 4.5)
                {
                    var a = colours.TryGetValue(ink, out var first) ? first : ThemeColour(ink, theme);
                    var b = colours.TryGetValue(paper, out var second) ? second : ThemeColour(paper, theme);
                    var ratio = Colours.Contrast(a, b);
                    Assert.True(ratio >= min, $"{ink} {a} on {paper} {b} in {theme} gives {ratio:F2}");
                }
            }
        }
    }

    [AvaloniaFact]
    public void Switching_accents_updates_existing_controls_without_changing_reading_ink_or_semantic_colours()
    {
        using var applier = new AvaloniaThemeApplier();
        var control = new Button { Classes = { "primary" }, Content = "OK" };
        var window = new Window { RequestedThemeVariant = ThemeVariant.Light, Content = control };
        window.Show();
        try
        {
            string[] fixedKeys = ["WindowBackground", "PrimaryText", "BoldText", "SourceHighlight", "DangerText", "WarningText", "SummaryNetworkLink", "SummaryNetworkRecommendation"];
            var initial = fixedKeys.Select(x => ThemeColour(x, ThemeVariant.Light)).ToArray();
            applier.ApplyAccent(new AccentChoice(AccentColour.Wine));
            Assert.Equal(Color.Parse("#6A3046"), Assert.IsAssignableFrom<ISolidColorBrush>(control.Background).Color);
            Assert.Equal(initial, fixedKeys.Select(x => ThemeColour(x, ThemeVariant.Light)));
            window.RequestedThemeVariant = ThemeVariant.Dark;
            Assert.Equal(Color.Parse("#EFC9D3"), Assert.IsAssignableFrom<ISolidColorBrush>(control.Background).Color);
            applier.ApplyAccent(new AccentChoice(AccentColour.Custom, 0xFFD600));
            var yellow = Assert.IsAssignableFrom<ISolidColorBrush>(control.Background).Color;
            Assert.True(yellow.R > yellow.B && yellow.G > yellow.B);
        }
        finally
        {
            applier.ApplyAccent(AccentChoice.Default);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pending_system_colour_updates_cannot_override_a_new_choice_or_a_new_session()
    {
        using var applier = new AvaloniaThemeApplier();
        try
        {
            var system = new AccentChoice(AccentColour.System);
            var platform = Assert.IsAssignableFrom<IPlatformSettings>(Avalonia.Application.Current!.PlatformSettings);
            applier.ApplyAccent(system);
            Assert.Equal(Expected(platform.GetColorValues().AccentColor1), Ink());
            Notify(Colors.Navy);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Expected(Colors.Navy), Ink());
            Notify(Colors.Red);
            applier.ApplyAccent(AccentChoice.Default);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#213F67"), Ink());
            applier.ApplyAccent(system);
            Notify(Colors.Pink);
            applier.ApplyAccent(AccentChoice.Default);
            applier.ApplyAccent(system);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Expected(platform.GetColorValues().AccentColor1), Ink());
            var before = Ink();
            Notify(Colors.White);
            applier.Dispose();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, Ink());

            void Notify(Color colour) => applier.OnColoursChanged(platform, new PlatformColorValues { AccentColor1 = colour });
            Color Expected(Color seed) => AccentPalette.Create(system, ThemeVariant.Light, seed)["AccentBrush"];
            static Color Ink() => ThemeColour("AccentBrush", ThemeVariant.Light);
        }
        finally
        {
            AccentPalette.Apply(Avalonia.Application.Current!, AccentChoice.Default, null);
        }
    }

    [AvaloniaFact]
    public async Task Finding_a_swatch_and_leaving_the_editor_restores_the_saved_colour()
    {
        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("火车历史");
        var settings = await OpenAsync(app, window);
        var query = Find<TextBox>(window, "FindSettingsBox");
        query.Text = UiText.AccentWine;
        await UiWait.LayoutSettledAsync(window);
        var wine = Find<RadioButton>(window, "AccentWine");
        Assert.True(wine.IsEffectivelyVisible);
        UiInput.Click(window, wine);
        await settings.Saving;
        var custom = Find<Button>(window, "AccentCustom");
        UiInput.Click(window, custom);
        await UiWait.LayoutSettledAsync(window);
        Find<TextBox>(window, "AccentHex").Text = "#123";
        await UiWait.LayoutSettledAsync(window);
        Assert.Equal("#112233", settings.Accent.Label);
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Explore);
        await UiWait.LayoutSettledAsync(window);
        Assert.False(custom.Flyout!.IsOpen);
        Assert.Equal(new AccentChoice(AccentColour.Wine), app.Theme.Accents[^1]);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Picking_with_pointer_and_keyboard_previews_the_applied_shade_and_preserves_the_seed(bool compact)
    {
        var language = CurrentLanguage.Value;
        var original = Avalonia.Application.Current!.RequestedThemeVariant;
        var theme = compact ? ThemeVariant.Dark : ThemeVariant.Light;
        var name = compact ? "en-dark" : "zh-light";
        using var applier = new AvaloniaThemeApplier();
        CurrentLanguage.Set(compact ? UiLanguage.English : UiLanguage.Chinese);
        try
        {
            await using var app = DesktopHarness.Create(s => s.AddSingleton<IThemeApplier>(applier));
            var window = app.ShowWindow(compact ? 720 : 1100, compact ? 480 : 720, theme);
            if (compact)
            {
                window.MinHeight = window.Height = 437.5;
            }

            await app.StartWithWorkspaceAsync("火车历史");
            var settings = await OpenAsync(app, window);
            var custom = Find<Button>(window, "AccentCustom");
            custom.BringIntoView();
            await UiWait.LayoutSettledAsync(window);
            Screenshots.Capture(window, $"accent-{name}-settings");
            var system = Find<RadioButton>(window, "AccentSystem");
            UiInput.Click(window, system);
            await settings.Saving;
            await UiWait.LayoutSettledAsync(window);
            Assert.True(system.IsChecked);
            Assert.Empty(CutOff.In(window));
            Screenshots.Capture(window, $"accent-{name}-system");
            UiInput.Click(window, Find<RadioButton>(window, "AccentGraphite"));
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Assert.True(Find<RadioButton>(window, "AccentBlue").IsChecked);
            await settings.Saving;
            UiInput.Click(window, custom);
            await UiWait.LayoutSettledAsync(window);
            var field = Find<ColourSurface>(window, "AccentField");
            var hue = Find<ColourSurface>(window, "AccentHue");
            var hex = Find<TextBox>(window, "AccentHex");
            var confirm = Find<Button>(window, "AccentConfirm");
            Assert.True(hex.IsFocused);
            Assert.Equal(compact ? "#C2D9FA" : "#213F67", hex.Text);
            Assert.Equal(hex.Text, hex.SelectedText);
            Assert.Empty(CutOff.In(window));
            UiInput.Click(window, hue, at: new Point(28, 12));
            Assert.InRange(hue.Colour.H, 26, 32);
            var start = field.TranslatePoint(new Point(80, 60), window)!.Value;
            var end = field.TranslatePoint(new Point(235, 44), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Assert.InRange(field.Colour.S, 0.81, 0.85);
            var value = field.Colour.V;
            window.KeyPress(Key.Up, RawInputModifiers.Shift, PhysicalKey.ArrowUp, null);
            Assert.Equal(value + 0.1, field.Colour.V, 4);
            await UiWait.LayoutSettledAsync(window);
            Assert.True(AccentChoice.TryHex(hex.Text, out var seed));
            var choice = new AccentChoice(AccentColour.Custom, seed);
            var expected = AccentPalette.Create(choice, theme, null)["AccentBrush"];
            Assert.Equal(expected, ThemeColour("AccentBrush", theme));
            Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(confirm.Background).Color);
            foreach (var (sample, variant) in new[] { ("AccentOnLight", ThemeVariant.Light), ("AccentOnDark", ThemeVariant.Dark) })
            {
                var button = Find<Border>(window, sample);
                var selection = Find<Border>(window, sample + "Row");
                var paper = Find<Border>(window, sample + "Paper");
                Assert.Equal(ThemeColour("AccentBrush", variant), Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color);
                Assert.Equal(ThemeColour("SelectedRow", variant), Assert.IsAssignableFrom<ISolidColorBrush>(selection.Background).Color);
                Assert.Equal(ThemeColour("WindowBackground", variant), Assert.IsAssignableFrom<ISolidColorBrush>(paper.Background).Color);
                Assert.True(selection.IsEffectivelyVisible && button.IsEffectivelyVisible);
                Assert.False(paper.IsHitTestVisible);
                Assert.True(paper.IsVisualAncestorOf(button) && paper.IsVisualAncestorOf(selection));
            }

            Assert.Equal(AccentColour.Blue, settings.Accent.Choice.Value.Colour);
            Assert.Equal(choice.Format(), settings.Accent.Label);
            Assert.False(Find<RadioButton>(window, "AccentBlue").IsChecked);
            Screenshots.Capture(window, $"accent-{name}-picker");
            hex.Text = "#ZZZ";
            await UiWait.LayoutSettledAsync(window);
            Assert.Empty(CutOff.In(window));
            Screenshots.Capture(window, $"accent-{name}-invalid");
            hex.Focus();
            hex.Text = choice.Format();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await UiWait.UntilAsync(() => !custom.Flyout!.IsOpen);
            await settings.Saving;
            Assert.Equal(choice, settings.Accent.Choice.Value);
            Assert.Equal(choice.Format(), settings.Accent.Label);
            Assert.Equal(expected, ThemeColour("AccentBrush", theme));
            await UiWait.LayoutSettledAsync(window);
            Screenshots.Capture(window, $"accent-{name}-saved");
            UiInput.Click(window, Find<Button>(window, "AccentReset"));
            await settings.Saving;
            Assert.True(settings.Accent.IsBlue);
            Assert.Equal(seed, settings.Accent.Choice.Value.CustomRgb);
            UiInput.Click(window, custom);
            await UiWait.LayoutSettledAsync(window);
            Assert.Equal(choice.Format(), hex.Text);
            hex.Text = "#F00";
            await UiWait.LayoutSettledAsync(window);
            window.MouseDown(new Point(24, 24), MouseButton.Left);
            window.MouseUp(new Point(24, 24), MouseButton.Left);
            await UiWait.UntilAsync(() => !custom.Flyout!.IsOpen);
            Assert.True(settings.Accent.IsBlue);
            Assert.Equal(seed, settings.Accent.Choice.Value.CustomRgb);
            Assert.Equal(ThemeColour("AccentBlueSample", theme), ThemeColour("AccentBrush", theme));
        }
        finally
        {
            applier.ApplyAccent(AccentChoice.Default);
            Avalonia.Application.Current.RequestedThemeVariant = original;
            CurrentLanguage.Set(language);
        }
    }

    [AvaloniaFact]
    public async Task Discrete_accent_choices_blend_but_live_picking_immediately_replaces_the_transition()
    {
        using var applier = new AvaloniaThemeApplier();
        await using var app = DesktopHarness.Create(s => s.AddSingleton<IThemeApplier>(applier));
        var window = app.ShowWindow(1100, 720);
        await app.StartWithWorkspaceAsync("火车历史");
        var settings = await OpenAsync(app, window);
        var light = ThemeVariant.Light;
        var dark = ThemeVariant.Dark;
        var wine = new AccentChoice(AccentColour.Wine);
        var custom = new AccentChoice(AccentColour.Custom, 0xFA8925);
        try
        {
            Motion.Enabled = true;
            Motion.DurationScale = 100;
            settings.Accent.IsWine = true;
            Tick();
            Assert.True(settings.Accent.IsWine);
            Assert.NotEqual(AccentPalette.Create(wine, light, null)["SelectedRow"], ThemeColour("SelectedRow", light));
            Assert.NotEqual(AccentPalette.Create(wine, dark, null)["AccentBrush"], ThemeColour("AccentBrush", dark));
            settings.Accent.IsPine = true;
            settings.Accent.Preview(custom.CustomRgb!.Value);
            foreach (var theme in new[] { light, dark })
            {
                Assert.Equal(AccentPalette.Create(custom, theme, null)["AccentBrush"], ThemeColour("AccentBrush", theme));
            }

            Tick();
            Assert.Equal(AccentPalette.Create(custom, dark, null)["SelectedRow"], ThemeColour("SelectedRow", dark));
            settings.Accent.Cancel();
            Motion.DurationScale = 1;
            settings.Accent.IsWine = true;
            await UiWait.UntilAsync(() =>
            {
                Tick();
                return ThemeColour("AccentBrush", light) == AccentPalette.Create(wine, light, null)["AccentBrush"];
            });
            await settings.Saving;
            Assert.Equal(AccentPalette.Create(wine, dark, null)["AccentBrush"], ThemeColour("AccentBrush", dark));
        }
        finally
        {
            Motion.Enabled = false;
            Motion.DurationScale = 1;
            applier.ApplyAccent(AccentChoice.Default);
            window.Close();
        }

        static void Tick()
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static async Task<SettingsHomeViewModel> OpenAsync(DesktopHarness app, Window window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var page = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        await UiWait.LayoutSettledAsync(window);
        return page;
    }
}
