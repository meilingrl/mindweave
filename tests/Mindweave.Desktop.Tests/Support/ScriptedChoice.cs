using Mindweave.Application.Languages;

namespace Mindweave.Desktop.Tests;

/// <summary>A stored choice whose writes are recorded, can be held, and can fail.</summary>
internal sealed class ScriptedChoice : ILanguageChoice
{
    public TaskCompletionSource? Gate { get; set; }

    public bool Succeeds { get; init; } = true;

    public List<UiLanguage> Writes { get; } = [];

    public UiLanguage Stored { get; private set; } = UiLanguage.English;

    /// <summary>The most writes under way at one time.</summary>
    public int MostAtOnce { get; private set; }

    private int _atOnce;

    public UiLanguage Read() => Stored;

    public Task<UiLanguage> ReadAsync() => Task.FromResult(Stored);

    public async Task<bool> WriteAsync(UiLanguage language)
    {
        Writes.Add(language);
        MostAtOnce = Math.Max(MostAtOnce, ++_atOnce);
        try
        {
            if (Gate is { } gate)
            {
                await gate.Task;
            }

            if (Succeeds)
            {
                Stored = language;
            }

            return Succeeds;
        }
        finally
        {
            _atOnce--;
        }
    }
}
