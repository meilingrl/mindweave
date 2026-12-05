using Mindweave.Application.Quotes;
using Mindweave.Application.Storage;

namespace Mindweave.Application.Preferences;

/// <summary>
/// What quoting from outside remembers between runs (requirements §10.11.1), kept in the preference store (one key, no
/// migration). Whether the user has been asked for the accessibility permission: once asked, a press of the shortcut that
/// cannot read a selection goes straight to the rectangle, since the permission was refused or is not in force yet. And the
/// shortcut chosen in Settings, when it is not the default.
/// </summary>
public interface IQuoteSettings
{
    Task<bool> GetAccessAskedAsync(CancellationToken cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    Task SetAccessAskedAsync(CancellationToken cancellationToken);

    /// <summary>The shortcut chosen in Settings; null for the default, or when what is stored is not a shortcut.</summary>
    Task<Shortcut?> GetShortcutAsync(CancellationToken cancellationToken);

    /// <summary>Keeps <paramref name="shortcut"/>; the default is kept as no value, so a later default would apply.</summary>
    Task SetShortcutAsync(Shortcut shortcut, CancellationToken cancellationToken);
}

/// <summary>Keeps the choices in the preference store (two keys, no migration).</summary>
public sealed class QuoteSettings(IPreferenceStore store) : IQuoteSettings
{
    public const string AccessAskedKey = "quotes.access-asked";

    public const string ShortcutKey = "quotes.shortcut";

    private readonly PreferenceChoice _accessAsked = new(store, AccessAskedKey, fallback: false);

    public Task<bool> GetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.GetAsync(cancellationToken);

    public Task SetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.SetAsync(true, cancellationToken);

    public async Task<Shortcut?> GetShortcutAsync(CancellationToken cancellationToken) =>
        Shortcut.Parse(await store.GetAsync(ShortcutKey, cancellationToken).ConfigureAwait(false));

    public Task SetShortcutAsync(Shortcut shortcut, CancellationToken cancellationToken) =>
        shortcut == Shortcut.Default
            ? store.RemoveAsync(ShortcutKey, cancellationToken)
            : store.SetAsync(ShortcutKey, shortcut.ToString(), cancellationToken);
}
