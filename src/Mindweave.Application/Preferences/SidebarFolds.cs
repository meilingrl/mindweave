using System.Text.Json;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Application.Preferences;

/// <summary>
/// The conversations folded in the sidebar, per workspace (requirements §6.1 folding point 5, D-059): restored when a
/// workspace's list loads, kept when the user folds or unfolds.
/// </summary>
public interface ISidebarFolds
{
    Task<IReadOnlySet<ConversationId>> GetAsync(WorkspaceId workspace, CancellationToken cancellationToken);

    /// <summary>Replaces the workspace's folds; an empty set removes the workspace from the stored value.</summary>
    Task SetAsync(WorkspaceId workspace, IReadOnlyCollection<ConversationId> folded, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps the folds in one preference (no migration): a JSON object from workspace id to the folded conversations' ids.
/// A missing or unreadable value, and any id that does not parse, mean nothing is folded there.
/// </summary>
public sealed class SidebarFoldsService(IPreferenceStore store) : ISidebarFolds, IDisposable
{
    public const string Key = "sidebar.folded";

    /// <summary>Two folds in quick succession each read and rewrite the one value; one at a time, so neither is lost.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlySet<ConversationId>> GetAsync(WorkspaceId workspace, CancellationToken cancellationToken)
    {
        var all = Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false));
        return all.TryGetValue(workspace, out var folded) ? folded : new HashSet<ConversationId>();
    }

    public async Task SetAsync(WorkspaceId workspace, IReadOnlyCollection<ConversationId> folded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folded);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var all = Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false));
            if (folded.Count == 0)
            {
                all.Remove(workspace);
            }
            else
            {
                all[workspace] = [.. folded];
            }

            if (all.Count == 0)
            {
                await store.RemoveAsync(Key, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await store.SetAsync(Key, Format(all), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    public static Dictionary<WorkspaceId, HashSet<ConversationId>> Parse(string? stored)
    {
        var all = new Dictionary<WorkspaceId, HashSet<ConversationId>>();
        if (string.IsNullOrWhiteSpace(stored))
        {
            return all;
        }

        try
        {
            using var document = JsonDocument.Parse(stored);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return all;
            }

            foreach (var entry in document.RootElement.EnumerateObject())
            {
                if (!Guid.TryParseExact(entry.Name, "D", out var workspace) || entry.Value.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var folded = entry.Value.EnumerateArray()
                    .Select(e => e.ValueKind == JsonValueKind.String && Guid.TryParseExact(e.GetString(), "D", out var id) ? new ConversationId(id) : (ConversationId?)null)
                    .OfType<ConversationId>()
                    .ToHashSet();
                if (folded.Count > 0)
                {
                    all[new WorkspaceId(workspace)] = folded;
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return all;
    }

    public static string Format(IReadOnlyDictionary<WorkspaceId, HashSet<ConversationId>> all)
    {
        ArgumentNullException.ThrowIfNull(all);
        return JsonSerializer.Serialize(all.OrderBy(e => e.Key.Value).ToDictionary(
            e => e.Key.ToString(),
            e => e.Value.Select(id => id.ToString()).Order(StringComparer.Ordinal).ToArray()));
    }
}
