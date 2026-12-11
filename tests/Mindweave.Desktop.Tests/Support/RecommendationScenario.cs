using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Recommendations;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.Views;
using Mindweave.Desktop.Views.Conversations;
using Mindweave.Infrastructure.Sqlite;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>Steps of the recommended-question tests: questions made, the new conversation page opened, and what a conversation remembers of the recommendation it came from.</summary>
internal static class RecommendationScenario
{
    /// <summary>The network scenario's workspace with three questions made (by 换一批's request, as the fake answers it).</summary>
    public static async Task SeedAsync(DesktopHarness app)
    {
        await SummaryNetworkScenario.SeedAsync(app);
        var outcome = await app.Services.GetRequiredService<IRecommendations>().RefreshQuestionsAsync(app.Workbench.CurrentWorkspace!.Id, CancellationToken.None);
        Assert.Equal(new RecommendationOutcome(3), outcome);
    }

    /// <summary>Opens a new conversation page and waits until its input has the focus.</summary>
    public static async Task<(NewConversationViewModel Page, NewConversationView View)> OpenAsync(DesktopHarness app, Window window)
    {
        app.ShellPage.Conversations.NewCommand.Execute(null);
        var page = Assert.IsType<NewConversationViewModel>(app.Workbench.CurrentPage);
        await page.Loaded;
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<NewConversationView>().Single();

        // The page puts the focus in the input once it is loaded; waited for, so it does not move a focus set later.
        await UiWait.UntilAsync(() => Find<GhostTextBox>(view, "Input").IsFocused);
        window.UpdateLayout();
        return (page, view);
    }

    /// <summary>What the conversation remembers of the recommendation it was started from (requirements §10.3.5), or nulls.</summary>
    public static Task<(string? Recommendation, string? Kind, string? Basis)> StartingAsync(DesktopHarness app, Core.Conversations.ConversationId conversation) =>
        app.Services.GetRequiredService<Infrastructure.Sqlite.SqliteDatabase>().ReadAsync(
            c =>
            {
                using var command = c.Command(null, "SELECT recommendation_id, kind, basis_node_id FROM starting_recommendation WHERE conversation_id = $id;", ("$id", conversation.ToString()));
                using var reader = command.ExecuteReader();
                return reader.Read()
                    ? (reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2))
                    : ((string?)null, (string?)null, (string?)null);
            },
            CancellationToken.None);
}
