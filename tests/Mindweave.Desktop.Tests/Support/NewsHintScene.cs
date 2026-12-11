using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Desktop.ViewModels;
using Mindweave.Testing;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Two workspaces, 火车 and 高铁 (open), a standing clock for the hints' time, and a window: the scene of the news hint,
/// reading start and view rebuild tests.
/// </summary>
internal sealed class NewsHintScene : IAsyncDisposable
{
    private NewsHintScene(DesktopHarness app, ManualTime clock)
    {
        App = app;
        Clock = clock;
    }

    public DesktopHarness App { get; }

    public ManualTime Clock { get; }

    public Window Window { get; private set; } = null!;

    public WorkspaceNewsViewModel News => App.ShellPage.WorkspaceNews;

    public Workspace Trains { get; private set; } = null!;

    public Workspace HighSpeed { get; private set; } = null!;

    public static async Task<NewsHintScene> StartAsync(Action<IServiceCollection>? overrides = null)
    {
        var clock = new ManualTime();
        var app = DesktopHarness.Create(s =>
        {
            s.AddSingleton(new WorkspaceNewsOptions { Time = clock });
            overrides?.Invoke(s);
        });
        var scene = new NewsHintScene(app, clock) { Window = app.ShowWindow() };
        scene.Trains = await app.StartWithWorkspaceAsync("火车");
        await app.ConfigureModelAsync();
        scene.HighSpeed = await scene.AddWorkspaceAsync("高铁");
        return scene;
    }

    /// <summary>Creates a workspace through the shell (which opens it), then goes back to 高铁 when that exists.</summary>
    public async Task<Workspace> AddWorkspaceAsync(string name)
    {
        App.ShellPage.NewWorkspace.Name = name;
        await App.ShellPage.NewWorkspace.SubmitCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => App.Workbench.CurrentWorkspace?.Name.Value == name);
        var created = App.Workbench.CurrentWorkspace!;
        if (HighSpeed is not null)
        {
            App.ShellPage.SelectedWorkspace = HighSpeed;
            await UiWait.UntilAsync(() => App.Workbench.CurrentWorkspace?.Id == HighSpeed.Id);
        }

        return created;
    }

    /// <summary>Starts a conversation in <paramref name="workspace"/> and waits until its answer has ended and been counted.</summary>
    public async Task<ConversationId> AnswerAsync(Workspace workspace, string question, bool expectHint = true)
    {
        var marks = App.Services.GetRequiredService<IConversationMarks>();
        var sent = await App.Services.GetRequiredService<ConversationService>().StartAsync(workspace.Id, question, CancellationToken.None);
        Assert.Null(sent.Rejection);
        await UiWait.UntilAsync(() => marks.IsUnread(sent.Conversation));
        if (expectHint)
        {
            await UiWait.UntilAsync(() => News.Toasts.Any(t => t.Workspace == workspace.Id && t.Conversations.Contains(sent.Conversation)));
        }

        return sent.Conversation;
    }

    /// <summary>Asks again in <paramref name="conversation"/> (off screen) and waits until that answer has ended and been noted.</summary>
    public async Task AskAsync(ConversationId conversation, string question)
    {
        var conversations = App.Services.GetRequiredService<ConversationService>();
        await UiWait.UntilAsync(() => !conversations.HasUnfinishedAnswer(conversation));
        var noted = News.MarksNoted;
        var asked = await conversations.AskAsync(conversation, question, CancellationToken.None);
        Assert.Null(asked.Rejection);
        await UiWait.UntilAsync(() => News.MarksNoted > noted);
    }

    /// <summary>Past the hints' 100 ms refresh delay and any refresh it started, so a hint that would come has come.</summary>
    public async Task SettledAsync()
    {
        await Task.Delay(300);
        await News.Loaded;
        Window.UpdateLayout();
    }

    public async ValueTask DisposeAsync() => await App.DisposeAsync();
}
