using Mindweave.Application.Preferences;
using Mindweave.Application.Quotes;

namespace Mindweave.Desktop.Services;

/// <summary>
/// The shortcut for quoting from outside (requirements §10.11.1): the one chosen in Settings, or ⌃⌥Q, registered with the
/// system while Mindweave runs. The menu-bar item and Settings share it. Used on the UI thread only, as the system's shortcut
/// is; its awaits come back there.
/// </summary>
public sealed class QuotingShortcut : IDisposable
{
    private readonly IGlobalShortcut _shortcut;
    private readonly IQuoteSettings _settings;
    private Task? _started;
    private bool _paused;

    public QuotingShortcut(IGlobalShortcut shortcut, IQuoteSettings settings)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        ArgumentNullException.ThrowIfNull(settings);
        _shortcut = shortcut;
        _settings = settings;
        _shortcut.Pressed += OnPressed;
    }

    /// <summary>Whether this platform has a global shortcut (macOS).</summary>
    public bool IsAvailable => _shortcut.IsAvailable;

    /// <summary>The shortcut in use: the one chosen, or the default.</summary>
    public Shortcut Current { get; private set; } = Shortcut.Default;

    /// <summary>Whether <see cref="Current"/> is registered; taken when another application holds it.</summary>
    public ShortcutRegistration Registration { get; private set; } = ShortcutRegistration.NotAvailable;

    /// <summary>Raised when <see cref="Current"/> or <see cref="Registration"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised each time the shortcut is pressed in any application.</summary>
    public event EventHandler? Pressed;

    /// <summary>Reads the chosen shortcut and registers it; once, whoever asks first.</summary>
    public Task StartAsync() => _started ??= StartOnceAsync();

    /// <summary>
    /// Uses <paramref name="next"/> in place of the shortcut in use. When the system refuses it, the one before stays
    /// registered and the answer says why. Kept for later runs once it is registered; <see cref="ShortcutChange.Saved"/> says
    /// whether that worked.
    /// </summary>
    public async Task<ShortcutChange> ChangeAsync(Shortcut next)
    {
        if (!next.IsValid)
        {
            throw new ArgumentException("Not a shortcut that can be global.", nameof(next));
        }

        _paused = false;
        var registration = _shortcut.Register(next);
        if (registration != ShortcutRegistration.Registered)
        {
            Register();
            return new(registration, Saved: false);
        }

        Current = next;
        Registration = registration;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            await _settings.SetShortcutAsync(next, CancellationToken.None);
            return new(registration, Saved: true);
        }
#pragma warning disable CA1031 // Not saved: the shortcut still works until Mindweave quits, and Settings say it was not kept.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
            return new(registration, Saved: false);
        }
    }

    /// <summary>
    /// Lets the shortcut's keys reach Mindweave's own window while Settings wait for a new shortcut: a registered shortcut
    /// would take them first. <see cref="Resume"/> or <see cref="ChangeAsync"/> ends it.
    /// </summary>
    public void Pause()
    {
        _paused = true;
        _shortcut.Unregister();
    }

    /// <summary>Registers the shortcut in use again after <see cref="Pause"/>.</summary>
    public void Resume()
    {
        if (_paused)
        {
            _paused = false;
            Register();
        }
    }

    /// <summary>Unregisters the shortcut, when Mindweave quits.</summary>
    public void Stop() => _shortcut.Unregister();

    public void Dispose() => _shortcut.Pressed -= OnPressed;

    private async Task StartOnceAsync()
    {
        try
        {
            Current = await _settings.GetShortcutAsync(CancellationToken.None) ?? Shortcut.Default;
        }
#pragma warning disable CA1031 // Unreadable: the default shortcut, as before any was chosen.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(ex);
        }

        if (!_paused)
        {
            Register();
        }
    }

    private void Register()
    {
        Registration = _shortcut.Register(Current);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPressed(object? sender, EventArgs e) => Pressed?.Invoke(this, EventArgs.Empty);
}

/// <summary>What changing the shortcut came to: whether the system took it, and whether it was kept for later runs.</summary>
public readonly record struct ShortcutChange(ShortcutRegistration Registration, bool Saved);
