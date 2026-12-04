using Mindweave.Application.Storage;

namespace Mindweave.Application.Preferences;

/// <summary>
/// What quoting from outside remembers between runs (requirements §10.11.1). Whether the user has been asked for the
/// accessibility permission: once asked, a press of the shortcut that cannot read a selection goes straight to the
/// rectangle, since the permission was refused or is not in force yet.
/// </summary>
public interface IQuoteSettings
{
    Task<bool> GetAccessAskedAsync(CancellationToken cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    Task SetAccessAskedAsync(CancellationToken cancellationToken);
}

/// <summary>Keeps the choice in the preference store (one key, no migration).</summary>
public sealed class QuoteSettings(IPreferenceStore store) : IQuoteSettings
{
    public const string AccessAskedKey = "quotes.access-asked";

    private readonly PreferenceChoice _accessAsked = new(store, AccessAskedKey, fallback: false);

    public Task<bool> GetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.GetAsync(cancellationToken);

    public Task SetAccessAskedAsync(CancellationToken cancellationToken) => _accessAsked.SetAsync(true, cancellationToken);
}
