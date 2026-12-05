using Mindweave.Application.Conversations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>The branch tree the sidebar and the archived page draw: its order, levels and parents.</summary>
public class ConversationTreeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Branches_follow_their_parent_and_roots_are_ordered_by_activity_anywhere_in_their_tree()
    {
        var quiet = Summary("quiet", minutes: 50);
        var busy = Summary("busy", minutes: 10);
        var first = Summary("busy/1", minutes: 20, parent: busy);
        var deep = Summary("busy/1/a", minutes: 90, parent: first);
        var second = Summary("busy/2", minutes: 30, parent: busy);

        // Storage order: most recently updated first.
        var tree = ConversationTree.Of([deep, quiet, second, first, busy]);

        Assert.Equal(["busy", "busy/1", "busy/1/a", "busy/2", "quiet"], tree.Rows.Select(t => t.Summary.FirstQuestion));
        Assert.Equal([0, 1, 2, 1, 0], tree.Rows.Select(t => t.Depth));
        Assert.Equal([null, busy.Conversation.Id, first.Conversation.Id, busy.Conversation.Id, null], tree.Rows.Select(t => t.Parent));
    }

    [Fact]
    public void A_branch_whose_parent_is_not_listed_is_shown_as_a_root()
    {
        var orphan = Summary("orphan", minutes: 5, parent: Summary("missing", minutes: 1));

        var tree = ConversationTree.Of([orphan]);

        var row = Assert.Single(tree.Rows);
        Assert.Equal(0, row.Depth);
        Assert.Null(row.Parent);
        Assert.Null(tree.ParentOf(orphan.Conversation.Id));
        Assert.Empty(tree.Ancestors(orphan.Conversation.Id));
    }

    [Fact]
    public void Ancestors_go_from_the_nearest_parent_to_the_root()
    {
        var root = Summary("root", minutes: 1);
        var child = Summary("root/1", minutes: 2, parent: root);
        var grandchild = Summary("root/1/a", minutes: 3, parent: child);
        var other = Summary("other", minutes: 4);

        var tree = ConversationTree.Of([root, child, grandchild, other]);

        Assert.Equal([child.Conversation.Id, root.Conversation.Id], tree.Ancestors(grandchild.Conversation.Id));
        Assert.True(tree.IsBelow(grandchild.Conversation.Id, root.Conversation.Id));
        Assert.False(tree.IsBelow(root.Conversation.Id, grandchild.Conversation.Id));
        Assert.False(tree.IsBelow(other.Conversation.Id, root.Conversation.Id));
        Assert.Equal(child.Conversation.Id, tree.ParentOf(grandchild.Conversation.Id));
    }

    [Fact]
    public void A_very_deep_chain_of_branches_is_built_without_recursion()
    {
        const int length = 100_000;
        var chain = new List<ConversationSummary> { Summary("0", minutes: 0) };
        for (var i = 1; i < length; i++)
        {
            chain.Add(Summary(i.ToString(System.Globalization.CultureInfo.InvariantCulture), minutes: 0, parent: chain[^1]));
        }

        var tree = ConversationTree.Of(chain);

        Assert.Equal(length, tree.Rows.Count);
        Assert.Equal(length - 1, tree.Rows[^1].Depth);
        Assert.Equal(length - 1, tree.Ancestors(chain[^1].Conversation.Id).Count());
    }

    private static ConversationSummary Summary(string name, int minutes, ConversationSummary? parent = null)
    {
        // Created in the order of their names' depth; updated at the given minute.
        var created = T0.AddMinutes(name.Count(c => c == '/') + (name.EndsWith('2') ? 1 : 0));
        var conversation = new Conversation(ConversationId.New(), WorkspaceId.New(), null, TitleSource.None, created, T0.AddMinutes(minutes));
        return new ConversationSummary(conversation, name, MessageState.Complete, parent?.Conversation.Id, parent is null ? null : name);
    }
}
