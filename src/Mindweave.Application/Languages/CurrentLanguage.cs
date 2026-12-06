namespace Mindweave.Application.Languages;

/// <summary>
/// The one interface language of this process. It is set before the first view is built and changed only by a
/// language switch, which rebuilds the views (docs/design/bilingual-ui.md §6), so text is read, never subscribed to.
/// A piece of work that must speak one language from start to end (an answer's run) holds it with <see cref="Hold"/>.
/// </summary>
public static class CurrentLanguage
{
    private static volatile UiLanguage _value = UiLanguage.English;

    // The language held by the work running in this flow; null where none is held.
    private static readonly AsyncLocal<UiLanguage?> Held = new();

    public static UiLanguage Value => Held.Value ?? _value;

    public static void Set(UiLanguage language) => _value = language;

    /// <summary>
    /// Holds the interface's language as it is now for the rest of this flow until disposed, whatever a switch sets
    /// meanwhile: an answer's run builds its instructions once, so its later requests and steps must not change language
    /// halfway (docs/design/bilingual-ui.md §13).
    /// </summary>
    internal static IDisposable Hold() => Enter(_value);

    /// <summary>
    /// Lets go of a held language for the rest of this flow until disposed: subscribers told of a run's progress speak the
    /// interface's language, not the run's.
    /// </summary>
    internal static IDisposable Release() => Held.Value is null ? NoScope.Instance : Enter(null);

    private static Scope Enter(UiLanguage? language)
    {
        var scope = new Scope(Held.Value);
        Held.Value = language;
        return scope;
    }

    private sealed class Scope(UiLanguage? before) : IDisposable
    {
        public void Dispose() => Held.Value = before;
    }

    private sealed class NoScope : IDisposable
    {
        public static readonly NoScope Instance = new();

        public void Dispose()
        {
        }
    }
}
