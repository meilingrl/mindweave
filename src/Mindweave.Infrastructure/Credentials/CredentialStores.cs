using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Mindweave.Application.Credentials;
using Mindweave.Application.Diagnostics;

namespace Mindweave.Infrastructure.Credentials;

public static class CredentialStores
{
    /// <summary>
    /// How long a call to the system's key store may take (D2 §2.3, gap-native-interop-1). A locked store can wait for the
    /// user without end; the request then fails and gives its slot up instead of holding it.
    /// </summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The platform store, namespaced by channel so separate tracks and builds never share secrets, with every call limited
    /// to <see cref="AnswerWait"/>.
    /// </summary>
    public static ICredentialStore ForPlatform(string channel, TimeProvider time)
    {
        var name = $"Mindweave.{channel}";
        if (OperatingSystem.IsMacOS())
        {
            return Limited(new MacKeychainCredentialStore(name), AnswerWait, time);
        }

        if (OperatingSystem.IsWindows())
        {
            return Limited(new WindowsCredentialStore(name), AnswerWait, time);
        }

        return new UnsupportedCredentialStore();
    }

    /// <summary>
    /// Wraps the key store registered in <paramref name="services"/> so every key read from it or written to it is given to
    /// <see cref="KnownSecrets"/>, which the file log scrubs (D2, architecture §17.2). Called once all stores are registered.
    /// </summary>
    public static void RecordKeys(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var registered = services.LastOrDefault(d => d.ServiceType == typeof(ICredentialStore));
        if (registered is null)
        {
            return;
        }

        services.RemoveAll<ICredentialStore>();
        services.AddSingleton<ICredentialStore>(sp => new RecordingCredentialStore(Inner(sp, registered), sp.GetRequiredService<KnownSecrets>()));

        static ICredentialStore Inner(IServiceProvider sp, ServiceDescriptor registered) =>
            registered.ImplementationInstance as ICredentialStore
            ?? registered.ImplementationFactory?.Invoke(sp) as ICredentialStore
            ?? (ICredentialStore)ActivatorUtilities.CreateInstance(sp, registered.ImplementationType!);
    }

    /// <summary>Remembers each key it passes; reads, writes and deletes are the inner store's own.</summary>
    private sealed class RecordingCredentialStore(ICredentialStore inner, KnownSecrets secrets) : ICredentialStore
    {
        public async Task<string?> ReadAsync(string reference, CancellationToken cancellationToken)
        {
            var secret = await inner.ReadAsync(reference, cancellationToken).ConfigureAwait(false);
            StoredKeys.AddEach(secrets, secret);
            return secret;
        }

        public Task WriteAsync(string reference, string secret, CancellationToken cancellationToken)
        {
            StoredKeys.AddEach(secrets, secret); // An MCP server's secrets are one JSON item: each value is a key of its own.
            return inner.WriteAsync(reference, secret, cancellationToken);
        }

        public Task DeleteAsync(string reference, CancellationToken cancellationToken) => inner.DeleteAsync(reference, cancellationToken);

        public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);
    }

    /// <summary><paramref name="inner"/>, with every call failing as unavailable once it has taken <paramref name="wait"/>.</summary>
    internal static ICredentialStore Limited(ICredentialStore inner, TimeSpan wait, TimeProvider time) => new LimitedCredentialStore(inner, wait, time);

    /// <summary>
    /// A call the system does not answer in time fails as <see cref="CredentialUnavailableException"/>, which every caller
    /// already treats as a locked store. The native call cannot be taken back: it goes on in the background and its result is
    /// dropped. A write that lands after that is deleted again: its caller saw it fail and stores no reference to it, so
    /// nothing would ever name it or sweep it (health check P3-2). A delete is retried, since the reference stays retired.
    /// </summary>
    private sealed class LimitedCredentialStore(ICredentialStore inner, TimeSpan wait, TimeProvider time) : ICredentialStore
    {
        public Task<string?> ReadAsync(string reference, CancellationToken cancellationToken) =>
            LimitAsync(inner.ReadAsync(reference, cancellationToken), cancellationToken);

        public async Task WriteAsync(string reference, string secret, CancellationToken cancellationToken)
        {
            var call = inner.WriteAsync(reference, secret, cancellationToken);
            try
            {
                await LimitAsync(call, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is CredentialUnavailableException or OperationCanceledException)
            {
                // Abandoned, not failed: if it lands later, nothing names it. A delete that fails then is only observed.
                _ = call.ContinueWith(
                        _ => Observe(inner.DeleteAsync(reference, CancellationToken.None)),
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                throw;
            }
        }

        public Task DeleteAsync(string reference, CancellationToken cancellationToken) =>
            LimitAsync(inner.DeleteAsync(reference, cancellationToken), cancellationToken);

        public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken) =>
            LimitAsync(inner.ListAsync(cancellationToken), cancellationToken);

        private async Task LimitAsync(Task call, CancellationToken cancellationToken)
        {
            try
            {
                await call.WaitAsync(wait, time, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                Observe(call);
                throw NoAnswer(ex);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Observe(call);
                throw;
            }
        }

        private async Task<T> LimitAsync<T>(Task<T> call, CancellationToken cancellationToken)
        {
            try
            {
                return await call.WaitAsync(wait, time, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                Observe(call);
                throw NoAnswer(ex);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Observe(call);
                throw;
            }
        }

        private CredentialUnavailableException NoAnswer(TimeoutException ex) =>
            new($"The system's key store did not answer within {wait.TotalSeconds:0} seconds; unlock it and retry.", ex);

        /// <summary>The abandoned call's own failure, if it ever fails, is not left unobserved.</summary>
        private static void Observe(Task call) =>
            _ = call.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>Linux is a later target: say so clearly instead of storing secrets somewhere weaker.</summary>
    private sealed class UnsupportedCredentialStore : ICredentialStore
    {
        public Task<string?> ReadAsync(string reference, CancellationToken cancellationToken) => throw Unsupported();

        public Task WriteAsync(string reference, string secret, CancellationToken cancellationToken) => throw Unsupported();

        public Task DeleteAsync(string reference, CancellationToken cancellationToken) => throw Unsupported();

        public Task<IReadOnlyList<StoredCredential>> ListAsync(CancellationToken cancellationToken) => throw Unsupported();

        private static CredentialUnavailableException Unsupported() =>
            new("No supported credential store on this platform yet.");
    }
}
