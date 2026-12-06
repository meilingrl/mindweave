using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Quotes;
using Mindweave.Infrastructure.Platform;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>
/// The global shortcut on Windows (requirements §10.11.1, Windows trial): how a shortcut becomes a <c>RegisterHotKey</c> call,
/// and what the answer means. The message-only window is faked; the last test registers a real one on Windows.
/// </summary>
public sealed class WindowsShortcutTests
{
    [Fact]
    public void Every_key_a_shortcut_may_use_has_its_own_virtual_key()
    {
        var keys = Enumerable.Range('A', 26).Select(c => ((char)c).ToString())
            .Concat(Enumerable.Range('0', 10).Select(c => ((char)c).ToString()))
            .Concat(Enumerable.Range(1, 12).Select(i => $"F{i}"))
            .Append("Space")
            .ToList();
        Assert.All(keys, key => Assert.NotNull(WindowsGlobalShortcut.VirtualKey(key)));
        Assert.Equal(keys.Count, keys.Select(WindowsGlobalShortcut.VirtualKey).Distinct().Count());
        Assert.Equal(0x51u, WindowsGlobalShortcut.VirtualKey("Q"));
        Assert.Equal(0x37u, WindowsGlobalShortcut.VirtualKey("7"));
        Assert.Equal(0x70u, WindowsGlobalShortcut.VirtualKey("F1"));
        Assert.Equal(0x7Bu, WindowsGlobalShortcut.VirtualKey("F12"));
        Assert.Equal(0x20u, WindowsGlobalShortcut.VirtualKey("Space"));
        Assert.Null(WindowsGlobalShortcut.VirtualKey("F13"));
        Assert.Null(WindowsGlobalShortcut.VirtualKey("F0"));
        Assert.Null(WindowsGlobalShortcut.VirtualKey("q"));
        Assert.Null(WindowsGlobalShortcut.VirtualKey("Tab"));
    }

    [Fact]
    public void Option_is_alt_and_command_is_the_windows_key()
    {
        Assert.Equal(0x2u | 0x1u, WindowsGlobalShortcut.Modifiers(ShortcutModifiers.Control | ShortcutModifiers.Option));
        Assert.Equal(0x4u | 0x8u, WindowsGlobalShortcut.Modifiers(ShortcutModifiers.Shift | ShortcutModifiers.Command));
        Assert.Equal(0u, WindowsGlobalShortcut.Modifiers(ShortcutModifiers.None));
    }

    [Fact]
    public void The_default_registers_as_ctrl_alt_q_without_repeats()
    {
        var window = new FakeHotKeyWindow();
        using var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () => window);

        Assert.Equal(ShortcutRegistration.Registered, shortcut.Register(Shortcut.Default));

        var (id, modifiers, key) = Assert.Single(window.Registered);
        Assert.Equal(WindowsGlobalShortcut.Id, id);
        Assert.Equal(WindowsGlobalShortcut.ModControl | WindowsGlobalShortcut.ModAlt | WindowsGlobalShortcut.ModNoRepeat, modifiers);
        Assert.Equal((uint)'Q', key);
    }

    [Fact]
    public void A_combination_another_application_holds_is_taken_and_other_refusals_are_not_available()
    {
        var window = new FakeHotKeyWindow { Error = WindowsGlobalShortcut.ErrorHotKeyAlreadyRegistered };
        using var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () => window);
        Assert.Equal(ShortcutRegistration.Taken, shortcut.Register(Shortcut.Default));

        window.Error = 87; // ERROR_INVALID_PARAMETER
        Assert.Equal(ShortcutRegistration.NotAvailable, shortcut.Register(Shortcut.Default));

        Assert.Equal(ShortcutRegistration.NotAvailable, shortcut.Register(new Shortcut(ShortcutModifiers.Shift, "Q")));
    }

    [Fact]
    public void A_new_shortcut_replaces_the_old_one_and_the_window_is_made_once()
    {
        var made = 0;
        var window = new FakeHotKeyWindow();
        using var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () =>
        {
            made++;
            return window;
        });

        _ = shortcut.Register(Shortcut.Default);
        _ = shortcut.Register(new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Shift, "Space"));

        Assert.Equal(1, made);
        Assert.Equal([WindowsGlobalShortcut.Id], window.Unregistered);
        Assert.Equal(2, window.Registered.Count);
    }

    [Fact]
    public void A_press_is_raised_only_for_its_own_id_and_only_while_registered()
    {
        var window = new FakeHotKeyWindow();
        using var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () => window);
        var presses = 0;
        shortcut.Pressed += (_, _) => presses++;
        _ = shortcut.Register(Shortcut.Default);

        window.Press(WindowsGlobalShortcut.Id);
        window.Press(7);
        Assert.Equal(1, presses);

        shortcut.Unregister();
        window.Press(WindowsGlobalShortcut.Id);
        Assert.Equal(1, presses);
    }

    [Fact]
    public void A_handler_that_throws_does_not_reach_the_window_procedure()
    {
        var window = new FakeHotKeyWindow();
        using var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () => window);
        shortcut.Pressed += (_, _) => throw new InvalidOperationException("boom");
        _ = shortcut.Register(Shortcut.Default);

        window.Press(WindowsGlobalShortcut.Id);
    }

    [Fact]
    public void Disposing_unregisters_and_destroys_the_window()
    {
        var window = new FakeHotKeyWindow();
        var shortcut = new WindowsGlobalShortcut(NullLogger.Instance, () => window);
        _ = shortcut.Register(Shortcut.Default);

        shortcut.Dispose();

        Assert.Equal([WindowsGlobalShortcut.Id], window.Unregistered);
        Assert.True(window.Disposed);
    }

    [Fact]
    public void Windows_registers_a_real_hot_key_and_refuses_it_to_a_second_window()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        var rare = new Shortcut(ShortcutModifiers.Control | ShortcutModifiers.Option | ShortcutModifiers.Shift, "F11");
        using var first = GlobalShortcuts.ForPlatform(NullLogger.Instance);
        using var second = GlobalShortcuts.ForPlatform(NullLogger.Instance);

        Assert.Equal(ShortcutRegistration.Registered, first.Register(rare));
        Assert.Equal(ShortcutRegistration.Taken, second.Register(rare));

        first.Unregister();
        Assert.Equal(ShortcutRegistration.Registered, second.Register(rare));
    }

    private sealed class FakeHotKeyWindow : IHotKeyWindow
    {
        public List<(int Id, uint Modifiers, uint Key)> Registered { get; } = [];

        public List<int> Unregistered { get; } = [];

        public int Error { get; set; }

        public bool Disposed { get; private set; }

        public event EventHandler<int>? HotKey;

        public int Register(int id, uint modifiers, uint virtualKey)
        {
            if (Error != 0)
            {
                return Error;
            }

            Registered.Add((id, modifiers, virtualKey));
            return 0;
        }

        public void Unregister(int id) => Unregistered.Add(id);

        public void Press(int id) => HotKey?.Invoke(this, id);

        public void Dispose() => Disposed = true;
    }
}
