using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Sqlite;

namespace Mindweave.Desktop.Tests;

/// <summary>The real model settings store, whose saves are refused as on a full disk while <see cref="Refuse"/> is set.</summary>
internal sealed class RefusingSettingsStore
{
    public volatile bool Refuse;

    /// <summary>When set, a read of the model for background work waits for it: a slow read, for tests of what a page shows meanwhile.</summary>
    public volatile TaskCompletionSource? RoleReadGate;

    public IModelSettingsStore Wrap(SqliteDatabase database) => new Store(new SqliteModelSettingsStore(database), this);

    private sealed class Store(IModelSettingsStore inner, RefusingSettingsStore gate) : IModelSettingsStore
    {
        public Task<ModelSettings?> GetActiveAsync(CancellationToken cancellationToken) => inner.GetActiveAsync(cancellationToken);

        public Task<IReadOnlyList<ModelSettings>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);

        public Task SaveActiveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken) =>
            Refused() ?? inner.SaveActiveAsync(settings, at, cancellationToken);

        public Task SaveAsync(ModelSettings settings, DateTimeOffset at, CancellationToken cancellationToken) =>
            Refused() ?? inner.SaveAsync(settings, at, cancellationToken);

        public Task SetActiveAsync(string modelConfigId, CancellationToken cancellationToken) =>
            Refused() ?? inner.SetActiveAsync(modelConfigId, cancellationToken);

        public async Task<ModelSettings?> GetRoleAsync(Application.Models.ModelRole role, CancellationToken cancellationToken)
        {
            if (role == Application.Models.ModelRole.Background && gate.RoleReadGate is { } wait)
            {
                await wait.Task.WaitAsync(cancellationToken);
            }

            return await inner.GetRoleAsync(role, cancellationToken);
        }

        public Task SetRoleAsync(Application.Models.ModelRole role, string? modelConfigId, CancellationToken cancellationToken) =>
            Refused() ?? inner.SetRoleAsync(role, modelConfigId, cancellationToken);

        public Task DeleteModelAsync(string modelConfigId, CancellationToken cancellationToken) =>
            Refused() ?? inner.DeleteModelAsync(modelConfigId, cancellationToken);

        public Task DeleteConnectionAsync(string connectionId, CancellationToken cancellationToken) =>
            Refused() ?? inner.DeleteConnectionAsync(connectionId, cancellationToken);

        public Task<IReadOnlyDictionary<MessageId, AnsweringModel>> AnsweredByAsync(IReadOnlyCollection<MessageId> answers, CancellationToken cancellationToken) =>
            inner.AnsweredByAsync(answers, cancellationToken);

        public Task<IReadOnlyList<string>> ConnectionCredentialRefsAsync(CancellationToken cancellationToken) => inner.ConnectionCredentialRefsAsync(cancellationToken);

        public Task<IReadOnlyList<string>> RetiredCredentialRefsAsync(CancellationToken cancellationToken) => inner.RetiredCredentialRefsAsync(cancellationToken);

        public Task SetRetiredCredentialRefsAsync(IReadOnlyList<string> references, CancellationToken cancellationToken) =>
            inner.SetRetiredCredentialRefsAsync(references, cancellationToken);

        private Task? Refused() =>
            gate.Refuse ? Task.FromException(new StorageWriteException(StorageFailureKind.Full, "simulated full disk", null)) : null;
    }
}
