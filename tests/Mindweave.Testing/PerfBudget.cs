using System.Globalization;

namespace Mindweave.Testing;

/// <summary>
/// How much longer a perceptible class (<see cref="PerfCase"/>) is allowed on this machine. The classes are what a person
/// notices on the development machines; on a CI runner each is three times as long, a coarse guard only. CI has no
/// baseline (its hardware changes from run to run); the 25% comparison runs on the development Mac (D-051,
/// docs/design/testing.md "Performance").
/// <c>MINDWEAVE_PERF_BUDGET_SCALE</c> (a whole number, 1 or more) sets the factor anywhere.
/// </summary>
public static class PerfBudget
{
    public static int Scale { get; } = ReadScale();

    /// <summary>The time allowed for <paramref name="budget"/> on this machine.</summary>
    public static TimeSpan Of(TimeSpan budget) => budget * Scale;

    /// <summary>The time allowed for <paramref name="milliseconds"/> on this machine.</summary>
    public static TimeSpan Ms(double milliseconds) => Of(TimeSpan.FromMilliseconds(milliseconds));

    private static int ReadScale()
    {
        if (int.TryParse(Environment.GetEnvironmentVariable("MINDWEAVE_PERF_BUDGET_SCALE"), NumberStyles.None, CultureInfo.InvariantCulture, out var scale)
            && scale >= 1)
        {
            return scale;
        }

        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase) ? 3 : 1;
    }
}
