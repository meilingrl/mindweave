using Microsoft.Data.Sqlite;
using Mindweave.Application.Storage;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// Workspace state as <c>app_state</c> rows keyed <c>pref:&lt;prefix&gt;&lt;workspace&gt;</c>, where every prefix ends in
/// ':'. That key form is a stored convention: <see cref="RemoveAll"/> finds a workspace's rows by it, whatever their owner.
/// No migration: the rows and keys are the ones the owners wrote before this type existed.
/// </summary>
internal sealed class SqliteWorkspaceState(SqliteDatabase database) : IWorkspaceState
{
    public Task<string?> GetAsync(WorkspaceId workspace, string prefix, CancellationToken cancellationToken)
    {
        var key = Key(workspace, prefix);
        return database.ReadAsync(
            connection => connection.Scalar<string>(null, "SELECT value FROM app_state WHERE key = $key;", ("$key", key)),
            cancellationToken);
    }

    public Task<bool> SetAsync(WorkspaceId workspace, string prefix, string value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        var key = Key(workspace, prefix);
        return database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction, """
                INSERT INTO app_state (key, value)
                SELECT $key, $value
                WHERE EXISTS (SELECT 1 FROM workspace WHERE id = $ws)
                ON CONFLICT (key) DO UPDATE SET value = excluded.value;
                """,
                ("$key", key), ("$value", value), ("$ws", workspace.ToString())) > 0,
            cancellationToken);
    }

    public Task RemoveAsync(WorkspaceId workspace, string prefix, CancellationToken cancellationToken)
    {
        var key = Key(workspace, prefix);
        return database.WriteAsync(
            (connection, transaction) => connection.Execute(transaction, "DELETE FROM app_state WHERE key = $key;", ("$key", key)),
            cancellationToken);
    }

    /// <summary>Every value of the workspace, in the caller's transaction (the workspace's delete).</summary>
    internal static void RemoveAll(SqliteConnection connection, SqliteTransaction transaction, WorkspaceId workspace)
    {
        var suffix = ":" + workspace;
        connection.Execute(transaction,
            "DELETE FROM app_state WHERE key GLOB 'pref:*' AND substr(key, -length($suffix)) = $suffix;",
            ("$suffix", suffix));
    }

    private static string Key(WorkspaceId workspace, string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        if (!prefix.EndsWith(':'))
        {
            throw new ArgumentException("A workspace state prefix ends in ':'.", nameof(prefix));
        }

        return SqlitePreferenceStore.Prefix + prefix + workspace;
    }
}
