using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Conversations;

/// <summary>
/// Listed conversations as their branch tree, built once from the rows: root conversations newest activity first
/// (activity anywhere in their tree counts, ties keep the rows' order), each branch under its parent in creation
/// order. A branch whose parent is not among the rows is a root. Built without recursion, so a very deep chain of
/// branches cannot overflow the stack.
/// </summary>
public sealed class ConversationTree
{
    private readonly Dictionary<ConversationId, ConversationId> _parents;

    private ConversationTree(List<ConversationTreeRow> rows, Dictionary<ConversationId, ConversationId> parents)
    {
        Rows = rows;
        _parents = parents;
    }

    public static ConversationTree Empty { get; } = new([], []);

    /// <summary>Every conversation in depth-first order, each with its level (0 for a root) and its listed parent.</summary>
    public IReadOnlyList<ConversationTreeRow> Rows { get; }

    public static ConversationTree Of(IReadOnlyList<ConversationSummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var known = summaries.Select(s => s.Conversation.Id).ToHashSet();
        var children = summaries.Where(s => s.Parent is { } p && known.Contains(p))
            .GroupBy(s => s.Parent!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Conversation.CreatedAt).ToList());
        var parents = new Dictionary<ConversationId, ConversationId>();

        // Each root's rows in depth-first order; its tree's latest activity is the latest of those rows.
        var trees = new List<(List<ConversationTreeRow> Rows, DateTimeOffset Latest, int Index)>();
        var seen = new HashSet<ConversationId>();
        var index = 0;
        foreach (var root in summaries.Where(s => s.Parent is not { } p || !known.Contains(p)))
        {
            var rows = new List<ConversationTreeRow>();
            var latest = DateTimeOffset.MinValue;
            var stack = new Stack<(ConversationSummary Summary, int Depth, ConversationId? Parent)>();
            stack.Push((root, 0, null));
            while (stack.Count > 0)
            {
                var (summary, depth, parent) = stack.Pop();
                if (!seen.Add(summary.Conversation.Id))
                {
                    continue;
                }

                rows.Add(new ConversationTreeRow(summary, depth, parent));
                if (parent is { } p)
                {
                    parents[summary.Conversation.Id] = p;
                }

                latest = latest > summary.Conversation.UpdatedAt ? latest : summary.Conversation.UpdatedAt;
                var below = children.GetValueOrDefault(summary.Conversation.Id) ?? [];
                for (var i = below.Count - 1; i >= 0; i--)
                {
                    stack.Push((below[i], depth + 1, summary.Conversation.Id));
                }
            }

            trees.Add((rows, latest, index++));
        }

        var ordered = trees.OrderByDescending(t => t.Latest).ThenBy(t => t.Index).SelectMany(t => t.Rows).ToList();
        return new ConversationTree(ordered, parents);
    }

    /// <summary>The listed parent; null for a root or a conversation not in the tree.</summary>
    public ConversationId? ParentOf(ConversationId conversation) => _parents.TryGetValue(conversation, out var parent) ? parent : null;

    /// <summary>The listed parents of a conversation, nearest first.</summary>
    public IEnumerable<ConversationId> Ancestors(ConversationId conversation)
    {
        var steps = 0;
        while (_parents.TryGetValue(conversation, out var parent) && steps++ < _parents.Count)
        {
            yield return parent;
            conversation = parent;
        }
    }

    /// <summary>Whether <paramref name="conversation"/> lies somewhere below <paramref name="ancestor"/>.</summary>
    public bool IsBelow(ConversationId conversation, ConversationId ancestor) => Ancestors(conversation).Contains(ancestor);
}

/// <summary>One conversation of a <see cref="ConversationTree"/>: its level (0 for a root) and its listed parent.</summary>
public sealed record ConversationTreeRow(ConversationSummary Summary, int Depth, ConversationId? Parent);
