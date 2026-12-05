using Mindweave.Application.Preferences;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;

namespace Mindweave.Infrastructure.Tests.Preferences;

/// <summary>The sidebar's folds in their one preference (requirements §6.1 folding point 5, D-059).</summary>
public class SidebarFoldsTests
{
    [Fact]
    public async Task Each_workspace_keeps_its_own_folds()
    {
        var store = new Store();
        using var folds = new SidebarFoldsService(store);
        var (one, two) = (WorkspaceId.New(), WorkspaceId.New());
        var (a, b, c) = (ConversationId.New(), ConversationId.New(), ConversationId.New());

        await folds.SetAsync(one, [a, b], CancellationToken.None);
        await folds.SetAsync(two, [c], CancellationToken.None);

        Assert.True((await folds.GetAsync(one, CancellationToken.None)).SetEquals([a, b]));
        Assert.Equal([c], await folds.GetAsync(two, CancellationToken.None));
        Assert.Empty(await folds.GetAsync(WorkspaceId.New(), CancellationToken.None));

        // Unfolding everything in a workspace drops it; the last one gone removes the preference.
        await folds.SetAsync(one, [], CancellationToken.None);
        Assert.Empty(await folds.GetAsync(one, CancellationToken.None));
        Assert.Equal([c], await folds.GetAsync(two, CancellationToken.None));
        await folds.SetAsync(two, [], CancellationToken.None);
        Assert.False(store.Values.ContainsKey(SidebarFoldsService.Key));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"x\": [\"y\"]}")]
    [InlineData("{\"0193a3f0-0000-7000-8000-000000000001\": \"one\"}")]
    [InlineData("")]
    public void An_unreadable_value_means_nothing_is_folded(string stored) => Assert.Empty(SidebarFoldsService.Parse(stored));

    [Fact]
    public void Ids_that_do_not_parse_are_left_out_and_the_rest_are_kept()
    {
        var parsed = SidebarFoldsService.Parse(
            "{\"0193a3f0-0000-7000-8000-000000000001\": [\"0193a3f0-0000-7000-8000-0000000000aa\", \"nope\", 3]}");

        var folded = Assert.Single(parsed).Value;
        Assert.Equal([ConversationId.Parse("0193a3f0-0000-7000-8000-0000000000aa")], folded);
    }

    [Fact]
    public async Task Folds_set_at_the_same_time_are_all_kept()
    {
        using var folds = new SidebarFoldsService(new Store(delay: true));
        var workspaces = Enumerable.Range(0, 8).Select(_ => WorkspaceId.New()).ToList();

        await Task.WhenAll(workspaces.Select(w => folds.SetAsync(w, [ConversationId.New()], CancellationToken.None)));

        foreach (var workspace in workspaces)
        {
            Assert.Single(await folds.GetAsync(workspace, CancellationToken.None));
        }
    }

    private sealed class Store(bool delay = false) : IPreferenceStore
    {
        public Dictionary<string, string> Values { get; } = [];

        public async Task<string?> GetAsync(string key, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Yield();
            }

            lock (Values)
            {
                return Values.GetValueOrDefault(key);
            }
        }

        public async Task SetAsync(string key, string value, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Yield();
            }

            lock (Values)
            {
                Values[key] = value;
            }
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken)
        {
            lock (Values)
            {
                Values.Remove(key);
            }

            return Task.CompletedTask;
        }
    }
}
