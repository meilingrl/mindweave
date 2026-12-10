using System.Collections.Concurrent;
using System.Text;
using Mindweave.Application.Credentials;

namespace Mindweave.Testing;

public sealed class MemoryCredentialStore : ICredentialStore
{
    /// <summary>The items. One put here directly has no write time, as an item a previous run left behind.</summary>
    public ConcurrentDictionary<string, string> Items { get; } = new();

    /// <summary>When each item was last written through <see cref="WriteAsync"/>.</summary>
    public ConcurrentDictionary<string, DateTimeOffset> Written { get; } = new();

    /// <summary>The time a write records; the system's clock unless a test sets it.</summary>
    public TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>Simulates a locked or missing system credential service.</summary>
    public bool Unavailable { get; set; }

    /// <summary>Simulates a store that holds at most this many UTF-8 bytes in one item, as Windows Credential Manager (2,560).</summary>
    public int? MaxBytes { get; set; }

    /// <summary>Simulates a store that does not answer (a locked keychain waiting for the user): reads never complete.</summary>
    public bool Hangs { get; set; }

    /// <summary>
    /// What the user does while a write waits, before its item is stored: a slow store, as a locked keychain asking to be
    /// unlocked (within the store's time limit).
    /// </summary>
    public Func<Task>? WhileWriting { get; set; }

    /// <summary>
    /// What the user does while a read waits, before it answers: a keychain prompt answered after something else is done
    /// (within the store's time limit).
    /// </summary>
    public Func<Task>? WhileReading { get; set; }

    /// <summary>
    /// What the user does while a delete waits, before its item goes: a keychain prompt answered late, so the delete lands
    /// after the store's time limit if this takes longer.
    /// </summary>
    public Func<Task>? WhileDeleting { get; set; }

    /// <summary>How many times the items were listed.</summary>
    public int Listed { get; private set; }

    public Task<string?> ReadAsync(string reference, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        if (Hangs)
        {
            return new TaskCompletionSource<string?>().Task;
        }

        return WhileReading is { } meanwhile ? ReadAfterAsync(meanwhile(), reference) : Task.FromResult(Items.GetValueOrDefault(reference));
    }

    private async Task<string?> ReadAfterAsync(Task meanwhile, string reference)
    {
        await meanwhile.ConfigureAwait(false);
        return Items.GetValueOrDefault(reference);
    }

    public Task WriteAsync(string reference, string secret, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        if (MaxBytes is { } max && Encoding.UTF8.GetByteCount(secret) > max)
        {
            throw new CredentialUnavailableException("simulated: longer than one item holds") { MaxBytes = max };
        }

        return WhileWriting is { } meanwhile ? StoreAfterAsync(meanwhile(), reference, secret) : Store(reference, secret);
    }

    private async Task StoreAfterAsync(Task meanwhile, string reference, string secret)
    {
        await meanwhile.ConfigureAwait(false);
        await Store(reference, secret).ConfigureAwait(false);
    }

    private Task Store(string reference, string secret)
    {
        Items[reference] = secret;
        Written[reference] = Time.GetUtcNow();
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string reference, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        return WhileDeleting is { } meanwhile ? DeleteAfterAsync(meanwhile(), reference) : Delete(reference);
    }

    private async Task DeleteAfterAsync(Task meanwhile, string reference)
    {
        await meanwhile.ConfigureAwait(false);
        await Delete(reference).ConfigureAwait(false);
    }

    private Task Delete(string reference)
    {
        Items.TryRemove(reference, out _);
        Written.TryRemove(reference, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        Listed++;
        return Task.FromResult<IReadOnlyList<StoredCredential>>(
            [.. Items.Keys.Order(StringComparer.Ordinal).Select(r => new StoredCredential(r, Written.TryGetValue(r, out var at) ? at : null))]);
    }

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new CredentialUnavailableException("simulated: keychain locked");
        }
    }
}
