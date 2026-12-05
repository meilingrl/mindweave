using Mindweave.Application.Storage;

namespace Mindweave.Application.Preferences;

/// <summary>
/// What quoting from outside remembers between runs (requirements §10.11.1), kept in the preference store (one key, no
/// migration). Whether the user has been asked for the accessibility permission: once asked, a press of the shortcut that
/// cannot read a selection goes straight to the rectangle, since the permission was refused or is not in force yet.
/// </summary>
public sealed class QuoteSettings(IPreferenceStore store)
{
    public const string AccessAskedKey = "quotes.access-asked";

    private readonly PreferenceChoice _accessAsked = new(store, AccessAskedKey, fallback: false);

    public Task<bool> GetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.GetAsync(cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    public Task SetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.SetAsync(true, cancellationToken);
}
