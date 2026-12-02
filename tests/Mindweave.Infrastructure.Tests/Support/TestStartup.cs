using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Conversations;
using Mindweave.Application.Credentials;
using Mindweave.Application.Storage;
using Mindweave.Application.Startup;
using Mindweave.Core.Conversations;
using Mindweave.Core.Workspaces;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Infrastructure.Tests;

/// <summary>The start-up coordinator over a database, for tests that open the data and check what the start left.</summary>
internal static class TestStartup
{
    public static StartupCoordinator For(SqliteDatabase database, IConversationStore conversations, KeySweep? keys = null, IWorkspaceStore? workspaces = null, Application.Resources.IResources? resources = null) =>
        new(
            database,
            workspaces ?? new SqliteWorkspaceStore(database),
            conversations,
            new SystemClock(),
            new SqliteLocationStore(database, new SystemClock()),
            NullLogger<StartupCoordinator>.Instance,
            resources ?? new NoResources(),
            keys ?? TestKeySweep.For(database, conversations),
            new NoMarks());

    /// <summary>Unread marks that are never read or written: these tests check the data the start left.</summary>
    private sealed class NoMarks : IConversationMarks
    {
        public event EventHandler? Changed { add { } remove { } }

        public event EventHandler<ConversationId>? Marked { add { } remove { } }

        public event EventHandler<ConversationId>? Answered { add { } remove { } }

        public bool IsSummarizing(ConversationId conversation) => false;

        public bool IsUnread(ConversationId conversation) => false;

        public void SetViewing(ConversationId? conversation)
        {
        }

        public Task<IReadOnlyDictionary<WorkspaceId, IReadOnlyList<ConversationId>>> UnreadByWorkspaceAsync(IReadOnlyCollection<WorkspaceId> workspaces, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<WorkspaceId, IReadOnlyList<ConversationId>>>(new Dictionary<WorkspaceId, IReadOnlyList<ConversationId>>());

        public Task FlushAsync() => Task.CompletedTask;

        public Task LoadAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
