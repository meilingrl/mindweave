using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mindweave.Application.Conversations;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.Navigation;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>Workspace entry page: start a conversation or pick one from the sidebar. Its title is the workspace's name.</summary>
public sealed partial class ExploreHomeViewModel(Workspace workspace, IContentNavigator content) : PageViewModel(ExploreHomeRoute.Instance), IShowsWorkspaceName
{
    public Workspace Workspace { get; private set; } = workspace;

    public override string Title => Workspace.Name.Value;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    public partial IReadOnlyList<RecentExploration> Recent { get; private set; } = [];

    public bool HasRecent => Recent.Count > 0;

    /// <summary>
    /// Use the sidebar's visible trees, already ordered by latest activity. Keep one way back into each topic,
    /// even if its last five updates were in five different branches.
    /// </summary>
    internal void ShowRecent(IReadOnlyList<ConversationTreeRow> rows)
    {
        List<RecentExploration> recent = [];
        var i = 0;
        while (i < rows.Count && recent.Count < 5)
        {
            var root = rows[i++].Summary;
            var latest = root;
            var count = 0;
            while (i < rows.Count && rows[i].Depth > 0)
            {
                var branch = rows[i++].Summary;
                count++;
                if (branch.Conversation.UpdatedAt > latest.Conversation.UpdatedAt)
                {
                    latest = branch;
                }
            }

            var conversation = latest.Conversation;
            var from = latest == root ? null : Name(root);
            recent.Add(new RecentExploration(conversation.Id, Name(latest), UiText.RecentContext(from, count),
                UiText.RecentTime(conversation.UpdatedAt), UiText.FormatTime(conversation.UpdatedAt)));
        }

        if (!Recent.SequenceEqual(recent))
        {
            Recent = recent;
        }

        static string Name(ConversationSummary summary) =>
            UiText.ConversationTitle(summary.Conversation, summary.FirstQuestion, summary.Quote);
    }

    [RelayCommand]
    private void Resume(ConversationId id)
    {
        if (Recent.Any(entry => entry.Id == id))
        {
            content.Push(new ConversationRoute(id));
        }
    }

    public void WorkspaceRenamed(Workspace renamed)
    {
        ArgumentNullException.ThrowIfNull(renamed);
        Workspace = renamed;
        OnPropertyChanged(nameof(Workspace));
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void NewConversation() => content.Push(NewConversationRoute.Instance);
}

/// <summary>One recent topic. The destination is the most recently updated conversation in its visible tree.</summary>
public sealed record RecentExploration(ConversationId Id, string Title, string? Context, string Time, string Updated)
{
    public string Label => Context is null ? $"{Title} · {Updated}" : $"{Title} · {Context} · {Updated}";
}
