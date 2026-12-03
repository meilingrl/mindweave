namespace Mindweave.Application.Credentials;

/// <summary>
/// The operating system's secret store (Keychain, Windows Credential Manager). Secrets never enter the
/// database; it stores only the reference. When the store is locked or missing this fails loudly —
/// there is no plain-text fallback.
/// </summary>
public interface ICredentialStore
{
    /// <summary>Returns null when no secret exists for the reference.</summary>
    Task<string?> ReadAsync(string reference, CancellationToken cancellationToken);

    Task WriteAsync(string reference, string secret, CancellationToken cancellationToken);

    Task DeleteAsync(string reference, CancellationToken cancellationToken);

    /// <summary>
    /// Every item of this channel (D2 §2.3): its reference and when it was last written, never its value. Reading the list
    /// asks the system for attributes only, so it raises no prompt.
    /// </summary>
    Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>One item of the key store, without its value.</summary>
/// <param name="LastWritten">When the item was last written; null when the store does not say.</param>
public sealed record StoredCredential(string Reference, DateTimeOffset? LastWritten);

public sealed class CredentialUnavailableException : Exception
{
    public CredentialUnavailableException()
    {
    }

    public CredentialUnavailableException(string message)
        : base(message)
    {
    }

    public CredentialUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Set when the secret is longer than the store holds in one item (Windows Credential Manager: 2,560 bytes). Nothing
    /// was written, and trying again cannot help: only a shorter value can be saved.
    /// </summary>
    public int? MaxBytes { get; init; }
}
