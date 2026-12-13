using Mindweave.Application.Models;
using Mindweave.Core.Workspaces;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// A data folder built once per test run by the real services, then copied for each test that starts from it, so a seed
/// that takes seconds of answers and summaries is not written again in every test (review tests-20261208,
/// slow-infrastructure.md, "The seeded folder"). The seed's harness is disposed before any copy: that drains the writes
/// and empties the log, so the database is one whole file, and every test gets a copy of its own.
/// <para>
/// A copy starts with the seed's workspace and adds none, and holds the seed's keys, which lived only in the seed harness's
/// memory. Nothing else in memory is carried: the fakes' queued replies, drafts not yet saved. Rows carry the time the seed
/// was built. A seed that fails to build fails every test that uses it, with its name in the message.
/// </para>
/// <para>
/// Use it for setup that many tests share and none of them is about; a test that needs a second tree or a second workspace
/// still makes that one itself.
/// </para>
/// </summary>
/// <param name="name">Named in the message when the seed cannot be built.</param>
/// <param name="build">Writes the seed through the harness. The folder it is given is kept for the run beside the data
/// folder, for files the seed needs outside it (a file to attach, a package saved once); tests treat it as read-only.</param>
/// <param name="model">The model the seed's harness is configured with; the harness's default when null.</param>
internal sealed class SeededFolder<T>(string name, Func<ChatHarness, string, Task<T>> build, ModelSettingsInput? model = null)
{
    private readonly Lazy<Task<Built>> _built = new(() => BuildAsync(name, build, model));

    /// <summary>The seed's own result: the identities it made, the files it kept.</summary>
    public async Task<T> SeedAsync() => (await _built.Value).Seed;

    /// <summary>A harness of the test's own on a copy of the seed, and what the seed made.</summary>
    public async Task<(ChatHarness Harness, T Seed)> StartAsync(int? slots = null, TimeSpan? storageRetry = null)
    {
        var built = await _built.Value;
        var copy = new TempDataDirectory();
        CopyDirectory(built.Directory.Paths.DataDirectory, copy.Paths.DataDirectory);
        return (await ChatHarness.StartOnCopyAsync(copy, ownsDirectory: true, built.Workspace, built.Keys, slots, storageRetry), built.Seed);
    }

    /// <summary>Copies the seed into <paramref name="into"/>, which the caller owns and opens itself.</summary>
    public async Task<T> CopyToAsync(TempDataDirectory into)
    {
        var built = await _built.Value;
        CopyDirectory(built.Directory.Paths.DataDirectory, into.Paths.DataDirectory);
        return built.Seed;
    }

    private static async Task<Built> BuildAsync(string name, Func<ChatHarness, string, Task<T>> build, ModelSettingsInput? model)
    {
        var directory = new TempDataDirectory();
        var files = directory.Paths.DataDirectory + "-files";
        try
        {
            Directory.CreateDirectory(files);
            T seed;
            WorkspaceId workspace;
            Dictionary<string, (string Secret, DateTimeOffset? Written)> keys;
            await using (var h = await ChatHarness.StartAsync(directory: directory, model: model))
            {
                seed = await build(h, files);

                // Settled before it is closed: a task still running would be stopped by the close, not finished.
                await ChatHarness.UntilAsync(() => h.Generation.UnfinishedCount == 0);
                workspace = h.Workspace;
                keys = h.Credentials.Items.ToDictionary(k => k.Key, k => (k.Value, h.Credentials.Written.TryGetValue(k.Key, out var at) ? at : (DateTimeOffset?)null));
            }

            AppDomain.CurrentDomain.ProcessExit += (_, _) => Remove(directory, files);
            return new Built(directory, workspace, keys, seed);
        }
        catch (Exception e)
        {
            Remove(directory, files);
            throw new InvalidOperationException($"The seeded folder \"{name}\" could not be built: {e.Message}", e);
        }
    }

    private static void Remove(TempDataDirectory directory, string files)
    {
        directory.Dispose();
        try
        {
            Directory.Delete(files, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private sealed record Built(TempDataDirectory Directory, WorkspaceId Workspace, IReadOnlyDictionary<string, (string Secret, DateTimeOffset? Written)> Keys, T Seed);
}
