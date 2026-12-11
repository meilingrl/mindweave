namespace Mindweave.Testing;

/// <summary>The repository the tests were built from, for tests that read its source or its records.</summary>
public static class Repository
{
    /// <summary>The repository root: the nearest folder above the test output that holds <c>Mindweave.slnx</c>.</summary>
    public static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Mindweave.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (Mindweave.slnx) was not found above the test output.");
    }
}
