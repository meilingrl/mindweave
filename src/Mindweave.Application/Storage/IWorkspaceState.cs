using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Storage;

/// <summary>
/// Small values kept per workspace (its prepared names, its network's 隐藏推荐 and 隐藏关联, its unsent first question):
/// rows of the preference store whose key is a prefix of the owner's and the workspace (<c>workspace.names:&lt;id&gt;</c>).
/// They are workspace state (architecture §3.4): they go in the delete's own transaction, and a write lands only while the
/// workspace exists. A workspace that comes back under its own identity (a manual backup imported) has none of them.
/// </summary>
public interface IWorkspaceState
{
    /// <summary>The value kept under <paramref name="prefix"/> for the workspace; null when none is.</summary>
    /// <param name="prefix">The owner's stored key prefix, ending in ':' (a constant named <c>…KeyPrefix</c>).</param>
    Task<string?> GetAsync(WorkspaceId workspace, string prefix, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps <paramref name="value"/> in one statement that writes only while the workspace exists. False when it does not
    /// (it was deleted): nothing was written, and an owner drops what it holds in memory for it.
    /// </summary>
    Task<bool> SetAsync(WorkspaceId workspace, string prefix, string value, CancellationToken cancellationToken);

    /// <summary>Removes the value; nothing happens when there is none.</summary>
    Task RemoveAsync(WorkspaceId workspace, string prefix, CancellationToken cancellationToken);
}
