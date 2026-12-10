using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Preferences;
using Mindweave.Application.Quotes;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels.Pages;
using Mindweave.Desktop.Views.Pages;
using Mindweave.Desktop.Views.Quotes;
using Mindweave.Testing;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// 设置 › 引用 (requirements §10.11.1): the shortcut is changed by pressing a new one on its box, and the menu-bar item follows;
/// a shortcut another application holds is refused and the one in use stays; starting at login and the two permissions say
/// what the system holds and how to change it.
/// </summary>
[Collection(Text.LanguageTests.Name)] // One test switches the language.
public class QuotingSettingsUiTests
{
    private static readonly RawInputModifiers ControlOption = RawInputModifiers.Control | RawInputModifiers.Alt;

    [AvaloniaFact]
    public async Task A_new_shortcut_pressed_on_its_box_is_used_kept_and_shown_in_the_item()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var login, out var reader, out var capture));
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var settings = await OpenSettingsAsync(app, window);
        var panel = settings.Quoting;
        Assert.True(panel.IsShown);
        Assert.True(Find<StackPanel>(window, "QuotingSection").IsEffectivelyVisible);
        Assert.Equal(ShortcutShown.Keys("⌃⌥Q"), Find<Button>(window, "ShortcutBox").Content);
        Assert.False(Find<Button>(window, "ShortcutResetButton").IsVisible);
        Assert.Equal("未允许", Find<TextBlock>(window, "ReadingStateText").Text);
        Assert.Equal("已允许", Find<TextBlock>(window, "ScreenStateText").Text);
        Assert.True(Find<Button>(window, "AllowReadingButton").IsVisible);
        Assert.False(Find<Button>(window, "AllowScreenButton").IsVisible);
        Assert.False(Find<CheckBox>(window, "StartAtLoginToggle").IsChecked);
        ShowSection(window);
        Screenshots.Capture(window, "settings-quoting");

        // Clicking the box waits for a new shortcut; the one in use lets its keys through meanwhile.
        var box = Find<Button>(window, "ShortcutBox");
        box.Focus();
        box.Command!.Execute(null);
        Assert.True(panel.IsRecording);
        Assert.Equal("按下新的快捷键…", box.Content);
        Assert.False(shortcut.IsRegistered);
        window.UpdateLayout();
        Screenshots.Capture(window, "settings-quoting-recording");

        // A key alone is not a global shortcut: it says why and keeps waiting.
        window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, null);
        Assert.True(panel.IsRecording);
        Assert.Equal(UiText.ShortcutNeedsModifier, panel.ShortcutStatus);

        window.KeyPress(Key.W, ControlOption, PhysicalKey.W, null);
        await UiWait.UntilAsync(() => !panel.IsRecording && panel.ShortcutStatus is null);
        Assert.Equal(ShortcutShown.Keys("⌃⌥W"), box.Content);
        Assert.Equal(new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Option, "W"), shortcut.Registered);
        Assert.Equal($"引用选中的文字或屏幕区域：{ShortcutShown.Keys("⌃⌥W")}", ShortcutLine(quoting));
        // The status clears only once the change was saved.
        Assert.Equal(shortcut.Registered, await QuoteSettings(app).GetShortcutAsync(CancellationToken.None));

        // The default comes back with one click, and is kept as no value.
        window.UpdateLayout();
        Assert.True(Find<Button>(window, "ShortcutResetButton").IsVisible);
        await panel.ResetCommand.ExecuteAsync(null);
        Assert.Equal(ShortcutShown.Keys("⌃⌥Q"), box.Content);
        Assert.Equal(Shortcut.Default, shortcut.Registered);
        Assert.Null(await QuoteSettings(app).GetShortcutAsync(CancellationToken.None));
    }

    [AvaloniaFact]
    public async Task A_shortcut_another_app_holds_is_refused_and_the_one_in_use_stays()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out _, out _, out _));
        shortcut.Held.Add(new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Option, "E"));
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var settings = await OpenSettingsAsync(app, window);
        var panel = settings.Quoting;
        var box = Find<Button>(window, "ShortcutBox");
        box.Focus();
        box.Command!.Execute(null);

        window.KeyPress(Key.E, ControlOption, PhysicalKey.E, null);
        await UiWait.UntilAsync(() => !panel.IsRecording);
        Assert.Equal($"{ShortcutShown.Keys("⌃⌥E")} 已被其他应用占用，仍在使用 {ShortcutShown.Keys("⌃⌥Q")}。", panel.ShortcutStatus);
        Assert.Equal(ShortcutShown.Keys("⌃⌥Q"), box.Content);
        Assert.Equal(Shortcut.Default, shortcut.Registered);
        Assert.Null(await QuoteSettings(app).GetShortcutAsync(CancellationToken.None));
        ShowSection(window);
        Screenshots.Capture(window, "settings-quoting-refused");

        // Esc while waiting keeps the shortcut in use, registered again.
        box.Command!.Execute(null);
        Assert.False(shortcut.IsRegistered);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(panel.IsRecording);
        Assert.Equal(Shortcut.Default, shortcut.Registered);
    }

    /// <summary>
    /// Each row says a thing once: its ⓘ what the permission is for, the line under it where to allow it and what works
    /// until then; the button next to it opens System Settings, so the line does not name them again.
    /// </summary>
    [AvaloniaFact]
    public async Task A_permission_not_allowed_says_where_to_allow_it_once()
    {
        try
        {
            await using var app = DesktopHarness.Create(Fakes(out _, out _, out var reader, out var capture));
            reader.IsAllowed = false;
            capture.IsAllowed = false;
            var (window, quoting) = await OpenAsync(app);
            using var owned = quoting;
            await LanguageSwitchTests.SwitchAsync(app, UiLanguage.English);
            var settings = await OpenSettingsAsync(app, window);
            var panel = settings.Quoting;

            Assert.Equal("Allow it under Accessibility. Until then, the shortcut takes a rectangle of the screen instead.", panel.ReadingCaption);
            Assert.Equal(
                "Allow it under Screen & System Audio Recording, then open Mindweave again. Until then, you can still quote text or paste a screenshot.",
                panel.ScreenCaption);
            foreach (var info in (string[])[UiText.PermissionReadingInfo, UiText.PermissionScreenInfo, UiText.StartAtLoginInfo])
            {
                Assert.DoesNotContain("System Settings", info, StringComparison.Ordinal);
                Assert.DoesNotContain("Without it", info, StringComparison.Ordinal);
            }

            ShowSection(window);
            Screenshots.Capture(window, "settings-quoting-not-allowed-en");
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    [AvaloniaFact]
    public async Task A_stored_shortcut_another_app_now_holds_says_so_in_settings_and_the_item()
    {
        var chosen = new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Option, "E");
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out _, out _, out _));
        shortcut.Held.Add(chosen);
        var (window, quoting) = await OpenAsync(app, before: () => QuoteSettings(app).SetShortcutAsync(chosen, CancellationToken.None));
        using var owned = quoting;
        await UiWait.UntilAsync(() => quoting.Registration == ShortcutRegistration.Taken);
        Assert.Equal($"{ShortcutShown.Keys("⌃⌥E")} 已被其他应用占用", ShortcutLine(quoting));

        var settings = await OpenSettingsAsync(app, window);
        Assert.Equal($"{ShortcutShown.Keys("⌃⌥E")} 已被其他应用占用，现在不起作用，请换一个。", settings.Quoting.ShortcutStatus);
    }

    [AvaloniaFact]
    public async Task Starting_at_login_follows_the_system_and_says_when_it_waits_for_approval()
    {
        await using var app = DesktopHarness.Create(Fakes(out _, out var login, out var reader, out var capture));
        login.Approves = false;
        reader.IsAllowed = true;
        capture.IsAllowed = false;
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var settings = await OpenSettingsAsync(app, window);
        var panel = settings.Quoting;

        Find<CheckBox>(window, "StartAtLoginToggle").IsChecked = true;
        Assert.Equal(LoginItemState.NeedsApproval, login.State);
        Assert.Equal(OperatingSystem.IsWindows() ? "它在 Windows 设置 › 应用 › 启动中被关闭了，请在那里打开。" : "需要在系统设置 › 通用 › 登录项中允许。", panel.LoginCaption);
        window.UpdateLayout();
        Assert.True(Find<Button>(window, "LoginItemsButton").IsVisible);
        Assert.Equal("已允许", Find<TextBlock>(window, "ReadingStateText").Text);
        Assert.True(Find<Button>(window, "AllowScreenButton").IsVisible);
        ShowSection(window);
        Screenshots.Capture(window, "settings-quoting-login");

        Find<Button>(window, "AllowScreenButton").Command!.Execute(null);
        Assert.Equal((1, 1), (capture.Asked, capture.Opened));

        // Allowed in System Settings meanwhile: read again when the page is shown again.
        login.State = LoginItemState.On;
        capture.IsAllowed = true;
        panel.Refresh();
        Assert.Null(panel.LoginCaption);
        Assert.True(panel.StartsAtLogin);
        Assert.Equal("已允许", panel.ScreenState);

        Find<CheckBox>(window, "StartAtLoginToggle").IsChecked = false;
        Assert.Equal(LoginItemState.Off, login.State);
    }

    /// <summary>
    /// Windows asks no permission to read the selection or take a rectangle: the two permission rows are not shown, where they
    /// would only say "allowed", and finding a setting does not find them. The button beside starting at sign-in names the
    /// system's own settings app, as its line does.
    /// </summary>
    [AvaloniaFact]
    public async Task Where_the_system_asks_no_permission_the_rows_are_not_shown()
    {
        await using var app = DesktopHarness.Create(Fakes(out _, out var login, out var reader, out var capture));
        reader.AsksPermission = false;
        reader.IsAllowed = true;
        capture.AsksPermission = false;
        login.Approves = false;
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        await OpenSettingsAsync(app, window);

        Find<CheckBox>(window, "StartAtLoginToggle").IsChecked = true;
        ShowSection(window);
        Assert.True(Find<StackPanel>(window, "QuotingSection").IsEffectivelyVisible);
        Assert.False(Find<SettingRow>(window, "ReadingPermissionRow").IsVisible);
        Assert.False(Find<SettingRow>(window, "ScreenPermissionRow").IsVisible);
        Assert.Equal(OperatingSystem.IsWindows() ? "打开设置" : "打开系统设置", Find<Button>(window, "LoginItemsButton").Content);
        Screenshots.Capture(window, "settings-quoting-no-permissions");

        // Finding a setting does not find a row that is not offered.
        Find<TextBox>(window, "FindSettingsBox").Text = UiText.PermissionReading;
        await UiWait.SettledAsync(() =>
        {
            Assert.True(Find<TextBlock>(window, "NothingFound").IsVisible);
            Assert.False(Find<StackPanel>(window, "QuotingSection").IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task A_build_that_cannot_start_at_login_says_why()
    {
        await using var app = DesktopHarness.Create(Fakes(out _, out var login, out _, out _));
        login.State = LoginItemState.NotAvailable;
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var settings = await OpenSettingsAsync(app, window);
        Assert.False(Find<CheckBox>(window, "StartAtLoginToggle").IsEnabled);
        Assert.Equal("只有安装好的 Mindweave 能在登录时启动。", settings.Quoting.LoginCaption);
    }

    [AvaloniaFact]
    public async Task The_section_is_not_shown_where_there_is_no_global_shortcut()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out _, out _, out _));
        shortcut.IsAvailable = false;
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("火车历史");
        await OpenSettingsAsync(app, window);
        Assert.False(Find<StackPanel>(window, "QuotingSection").IsVisible);
        Assert.False(Find<RadioButton>(window, "CategoryQuoting").IsVisible);

        // Finding one of its settings, or clearing the box again, does not bring it up. The version line shows the find
        // has run: it is hidden while words are looked for.
        foreach (var words in new[] { UiText.StartAtLogin, string.Empty })
        {
            Find<TextBox>(window, "FindSettingsBox").Text = words;
            await UiWait.SettledAsync(() =>
            {
                Assert.Equal(words.Length == 0, Find<TextBlock>(window, "AppVersion").IsVisible);
                Assert.False(Find<StackPanel>(window, "QuotingSection").IsVisible);
            });
        }
    }

    [Theory]
    [InlineData(Key.Q, KeyModifiers.Control | KeyModifiers.Alt, "Control+Option+Q")]
    [InlineData(Key.D7, KeyModifiers.Meta | KeyModifiers.Shift, "Shift+Command+7")]
    [InlineData(Key.F5, KeyModifiers.None, "F5")]
    [InlineData(Key.Space, KeyModifiers.Alt, "Option+Space")]
    public void Keys_pressed_become_a_shortcut(Key key, KeyModifiers modifiers, string stored) =>
        Assert.Equal(stored, ShortcutKeys.Of(key, modifiers)?.ToString());

    [Fact]
    public void A_key_that_cannot_be_part_of_a_shortcut_gives_none() =>
        Assert.Null(ShortcutKeys.Of(Key.OemMinus, KeyModifiers.Control));

    private static IQuoteSettings QuoteSettings(DesktopHarness app) => app.Services.GetRequiredService<IQuoteSettings>();

    private static string? ShortcutLine(OutsideQuoting quoting) => ((NativeMenuItem)quoting.Menu!.Items[3]).Header;

    /// <summary>Brings the section to the top, as its category does.</summary>
    private static void ShowSection(Window window)
    {
        var category = Find<RadioButton>(window, "CategoryQuoting");
        category.IsChecked = true;
        category.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
    }

    /// <param name="before">What the data holds before the menu-bar item starts, once the database is open.</param>
    private static async Task<(Window Window, OutsideQuoting Quoting)> OpenAsync(DesktopHarness app, Func<Task>? before = null)
    {
        var window = app.ShowWindow();
        await app.StartWithWorkspaceAsync("火车历史");
        if (before is not null)
        {
            await before();
        }

        window.UpdateLayout();
        var quoting = new OutsideQuoting(() => app.Services, window.BringToFront);
        quoting.Ready();
        await UiWait.UntilAsync(() => quoting.Menu is not null && quoting.Registration != ShortcutRegistration.NotAvailable);
        return (window, quoting);
    }

    private static async Task<SettingsHomeViewModel> OpenSettingsAsync(DesktopHarness app, Window window)
    {
        app.ShellPage.ShowSectionCommand.Execute(MainSection.Settings);
        var settings = Assert.IsType<SettingsHomeViewModel>(app.Workbench.CurrentPage);
        await settings.Loaded;
        window.UpdateLayout();
        return settings;
    }

    private static Action<IServiceCollection> Fakes(out FakeShortcut shortcut, out FakeLoginItem login, out FakeReader reader, out FakeCapture capture)
    {
        var s = shortcut = new FakeShortcut();
        var l = login = new FakeLoginItem();
        var r = reader = new FakeReader();
        var c = capture = new FakeCapture();
        return services =>
        {
            services.AddSingleton<IGlobalShortcut>(s);
            services.AddSingleton<ILoginItem>(l);
            services.AddSingleton<ISelectionReader>(r);
            services.AddSingleton<IScreenCapture>(c);
        };
    }

    /// <summary>The system's shortcut: one registered at a time, and some combinations held by other applications.</summary>
    private sealed class FakeShortcut : IGlobalShortcut
    {
        public bool IsAvailable { get; set; } = true;

        public HashSet<Shortcut> Held { get; } = [];

        public Shortcut? Registered { get; private set; }

        public bool IsRegistered => Registered is not null;

        public event EventHandler? Pressed;

        public ShortcutRegistration Register(Shortcut shortcut)
        {
            Unregister();
            if (Held.Contains(shortcut))
            {
                return ShortcutRegistration.Taken;
            }

            Registered = shortcut;
            return ShortcutRegistration.Registered;
        }

        public void Unregister() => Registered = null;

        public void Press() => Pressed?.Invoke(this, EventArgs.Empty);

        public void Dispose()
        {
        }
    }

    private sealed class FakeLoginItem : ILoginItem
    {
        public LoginItemState State { get; set; } = LoginItemState.Off;

        /// <summary>False: turning it on waits for the user's approval in System Settings.</summary>
        public bool Approves { get; set; } = true;

        public int Opened { get; private set; }

        public LoginItemState Turn(bool start) => State = !start ? LoginItemState.Off : Approves ? LoginItemState.On : LoginItemState.NeedsApproval;

        public void OpenSystemSettings() => Opened++;
    }

    private sealed class FakeReader : ISelectionReader
    {
        public bool AsksPermission { get; set; } = true;

        public bool IsAvailable => true;

        public bool IsAllowed { get; set; }

        public int Asked { get; private set; }

        public void AskToAllow() => Asked++;

        public void OpenSystemSettings()
        {
        }

        public void KeepReady()
        {
        }

        public SelectionReading Read() => SelectionReading.Failed(SelectionFailure.NoApplication);

        public void ReturnToSource()
        {
        }
    }

    private sealed class FakeCapture : IScreenCapture
    {
        public bool AsksPermission { get; set; } = true;

        public bool IsAvailable => true;

        public bool IsAllowed { get; set; } = true;

        public int Asked { get; private set; }

        public int Opened { get; private set; }

        public void AskToAllow() => Asked++;

        public void OpenSystemSettings() => Opened++;

        public Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken) => Task.FromResult(ScreenCapture.Failed(CaptureFailure.Cancelled));
    }
}
