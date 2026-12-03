using Mindweave.Application.Storage;

namespace Mindweave.Application.Preferences;

/// <summary>
/// “自动写回顾” (Write recaps automatically; requirements v0.33 §10.10, common rules), in 设置 › 提示 beside 自动准备推荐:
/// on unless turned off. Off, no new recap is written; recaps already written stay and still show.
/// </summary>
public interface IRecapSettings
{
    /// <summary>The choice changed (raised once it applies, also when the write then fails).</summary>
    event EventHandler? Changed;

    Task<bool> GetAutoAsync(CancellationToken cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    Task SetAutoAsync(bool enabled, CancellationToken cancellationToken);
}

/// <summary>One preference key (no migration), held in memory once read or made.</summary>
public sealed class RecapSettingsService(IPreferenceStore store, Microsoft.Extensions.Logging.ILogger<RecapSettingsService> logger) : IRecapSettings
{
    public const string AutoKey = "recap.auto";

    private readonly PreferenceChoice _auto = new(store, AutoKey, fallback: true);

    public event EventHandler? Changed;

    public Task<bool> GetAutoAsync(CancellationToken cancellationToken) => _auto.GetAsync(cancellationToken);

    public async Task SetAutoAsync(bool enabled, CancellationToken cancellationToken)
    {
        try
        {
            await _auto.SetAsync(enabled, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Notify.All(Changed, this, logger);
        }
    }
}
