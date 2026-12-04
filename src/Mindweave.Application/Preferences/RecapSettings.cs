using Mindweave.Application.Storage;

namespace Mindweave.Application.Preferences;

/// <summary>
/// How the summary network marks a dot whose recap left questions open (requirements v0.46 §10.10.4, D-056): the user
/// chooses, from the network's legend. Whatever is chosen, the selected dot's details list the questions in words.
/// </summary>
public enum OpenQuestionMark
{
    /// <summary>A dashed ring round the dot, outside its summary ring when it has one: the default.</summary>
    DashedRing,

    /// <summary>A small hollow circle low beside the dot, on the side away from its label; it takes no room.</summary>
    SmallCircle,

    /// <summary>No mark on the network.</summary>
    None,
}

/// <summary>
/// The user's choices about recaps (requirements §10.10): “自动写回顾” (Write recaps automatically), in 设置 › 通知与建议 beside
/// 自动准备推荐, on unless turned off (off, no new recap is written; recaps already written stay and still show); and the
/// mark of questions left open on the summary network.
/// </summary>
public interface IRecapSettings
{
    /// <summary>A choice changed (raised once it applies, also when the write then fails).</summary>
    event EventHandler? Changed;

    Task<bool> GetAutoAsync(CancellationToken cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    Task SetAutoAsync(bool enabled, CancellationToken cancellationToken);

    Task<OpenQuestionMark> GetMarkAsync(CancellationToken cancellationToken);

    /// <summary>Applies at once for this run, even when the write then fails.</summary>
    Task SetMarkAsync(OpenQuestionMark mark, CancellationToken cancellationToken);
}

/// <summary>Two preference keys (no migration), each held in memory once read or made.</summary>
public sealed class RecapSettingsService(IPreferenceStore store, Microsoft.Extensions.Logging.ILogger<RecapSettingsService> logger) : IRecapSettings
{
    public const string AutoKey = "recap.auto";

    /// <summary>The mark of questions left open: <c>dashed-ring</c>, <c>small-circle</c> or <c>none</c>; anything else is the default.</summary>
    public const string MarkKey = "recap.open-mark";

    private readonly PreferenceChoice _auto = new(store, AutoKey, fallback: true);

    private readonly Lock _gate = new();
    private OpenQuestionMark? _mark;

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

    public async Task<OpenQuestionMark> GetMarkAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_mark is { } known)
            {
                return known;
            }
        }

        var stored = ParseMark(await store.GetAsync(MarkKey, cancellationToken).ConfigureAwait(false));

        // A choice made while this was reading wins over what was stored before it.
        lock (_gate)
        {
            _mark ??= stored;
            return _mark.Value;
        }
    }

    public async Task SetMarkAsync(OpenQuestionMark mark, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _mark = mark;
        }

        try
        {
            await store.SetAsync(MarkKey, NameOf(mark), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Notify.All(Changed, this, logger);
        }
    }

    /// <summary>The stored name of a mark (a stored name: it does not follow code renames).</summary>
    public static string NameOf(OpenQuestionMark mark) => mark switch
    {
        OpenQuestionMark.SmallCircle => "small-circle",
        OpenQuestionMark.None => "none",
        _ => "dashed-ring",
    };

    public static OpenQuestionMark ParseMark(string? stored) => stored switch
    {
        "small-circle" => OpenQuestionMark.SmallCircle,
        "none" => OpenQuestionMark.None,
        _ => OpenQuestionMark.DashedRing,
    };
}
