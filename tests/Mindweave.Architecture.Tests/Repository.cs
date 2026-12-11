namespace Mindweave.Architecture.Tests;

/// <summary>
/// The repository the tests were built from. The Architecture tests do not reference Mindweave.Testing, so they keep
/// this copy of <c>Mindweave.Testing.Repository</c>.
/// </summary>
internal static class Repository
{
    /// <summary>The repository root: the nearest folder above the test output that holds <c>Mindweave.slnx</c>.</summary>
    public static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Mindweave.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
