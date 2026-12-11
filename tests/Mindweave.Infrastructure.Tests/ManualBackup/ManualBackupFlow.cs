using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Export;
using Mindweave.Application.ManualBackup;
using Mindweave.Application.Share;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.ManualBackup;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests.ManualBackup;

/// <summary>
/// Manual backup steps on a <see cref="ChatHarness"/>, wired as the app wires them: saving, reading and importing a
/// package, and reading what an import changed. Shared by the backup, import and resource suites.
/// </summary>
internal static class ManualBackupFlow
{
    /// <summary>The time every backup made here is taken at.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The app's manual backups as the harness wires them, on a clock that stands still, so two copies can be compared.</summary>
    public static ManualBackupService Backups(ChatHarness h) => h.Create<ManualBackupService>(new FixedTime(Now));

    /// <summary>As <see cref="Backups(ChatHarness)"/>, with <paramref name="readBack"/> in place of the app's own read-back of the written package.</summary>
    public static ManualBackupService Backups(ChatHarness h, Func<string, CancellationToken, Task<ManualBackupReading>> readBack) =>
        h.Create<ManualBackupService>(new ManualBackupPackage(h.Blobs, h.Get<IExportFileWriter>(), h.Get<ISharePageWriter>()) { ReadBack = readBack }, new FixedTime(Now));

    /// <summary>Every entry of the package at <paramref name="path"/>, by name.</summary>
    public static Dictionary<string, byte[]> Entries(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    /// <summary>One workspace's document as the package at <paramref name="package"/> holds it.</summary>
    public static string Document(string package, WorkspaceId workspace) => Encoding.UTF8.GetString(Entries(package)[ManualBackupPackage.DocumentEntry(workspace)]);

    /// <summary>The app's manual backup import, on the harness's stores.</summary>
    public static ManualBackupImportService Importer(ChatHarness h) =>
        new(new ManualBackupReader(), new SqliteManualBackupImportStore(h.Database), h.Blobs, h.Conversations, h.Reading, h.Health, new SystemClock(),
            NullLogger<ManualBackupImportService>.Instance, h.SummaryService, h.Links);

    /// <summary>Reads the package at <paramref name="path"/>, which must not be refused.</summary>
    public static async Task<ManualBackupFile> ReadAsync(ChatHarness h, string path)
    {
        var read = await Importer(h).ReadAsync(path, Ct);
        Assert.Null(read.Refusal);
        return read.File!;
    }

    /// <summary>The context ranges stored for the branch <paramref name="id"/>: each ancestor and the last message taken from it.</summary>
    public static Task<IReadOnlyList<(ConversationId, int)>> RangesAsync(ChatHarness h, ConversationId id) => h.Database.ReadAsync<IReadOnlyList<(ConversationId, int)>>(
        connection => [.. SqliteBranchStore.ReadRanges(connection, null, id).Select(r => (r.Ancestor, r.MaxSeq))], Ct);

    /// <summary>Every row an import could touch.</summary>
    public static async Task<string> StateAsync(ChatHarness h, params string[] tables)
    {
        var all = tables.Length > 0 ? tables :
        [
            "workspace", "conversation", "branch_source", "branch_context_range", "import", "import_conversation", "conversation_archive", "message", "message_block",
            "summary_node", "summary_version", "summary_read_state", "summary_link", "resource", "resource_derivative", "resource_chunk", "generation_task", "run_step",
        ];
        var state = new List<string>();
        foreach (var table in all)
        {
            state.Add(table + "\n" + await ReadRowsAsync(h, $"SELECT * FROM {table} ORDER BY 1, 2;"));
        }

        return string.Join('\n', state);
    }

    /// <summary>The rows <paramref name="sql"/> returns, one line each, the columns joined by <c>|</c>.</summary>
    public static Task<string> ReadRowsAsync(ChatHarness h, string sql) => h.Database.ReadAsync(
        connection =>
        {
            using var command = connection.Command(null, sql);
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i).ToString())));
            }

            return string.Join('\n', rows);
        },
        Ct);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
