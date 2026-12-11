using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Desktop.Tests;

/// <summary>A full disk made real on the writer connection, and freed again.</summary>
internal static class DiskScenario
{
    /// <summary>A real full disk on the writer connection: the file may not grow by a single page from now on.</summary>
    public static Task FillDiskAsync(SqliteDatabase database) =>
        database.WriteAsync(
            (c, t) =>
            {
                if (c.Scalar<long>(t, "PRAGMA freelist_count;") is var free and > 0)
                {
                    c.Execute(t, $"INSERT OR REPLACE INTO app_state (key, value) VALUES ('test-filler', hex(zeroblob({free * 4096 / 2})));");
                }

                var pages = c.Scalar<long>(t, "PRAGMA page_count;");
                return c.Scalar<long>(t, $"PRAGMA max_page_count = {pages};");
            },
            CancellationToken.None);

    public static Task FreeDiskAsync(SqliteDatabase database) =>
        database.WriteAsync((c, t) => c.Scalar<long>(t, "PRAGMA max_page_count = 4294967294;"), CancellationToken.None);
}
