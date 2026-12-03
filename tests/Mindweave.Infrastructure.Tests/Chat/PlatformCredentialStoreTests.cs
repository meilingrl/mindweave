using Mindweave.Application.Credentials;
using Mindweave.Infrastructure.Credentials;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Exercises the real Keychain / Credential Manager. Opt-in (MINDWEAVE_CREDENTIAL_TESTS=1) because it writes to
/// the signed-in user's secret store; it uses a unique throwaway namespace and deletes what it creates.
/// </summary>
public class PlatformCredentialStoreTests
{
    [Fact]
    public async Task Write_read_update_and_delete_round_trip()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_CREDENTIAL_TESTS") == "1", "Set MINDWEAVE_CREDENTIAL_TESTS=1 to touch the real credential store.");
        Assert.SkipUnless(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "No platform credential store.");
        var ct = TestContext.Current.CancellationToken;
        var store = CredentialStores.ForPlatform($"test-{Guid.NewGuid():N}", TimeProvider.System);
        var reference = $"{Guid.NewGuid():D}/{Guid.NewGuid():D}";
        try
        {
            Assert.Null(await store.ReadAsync(reference, ct));
            await store.WriteAsync(reference, "sk-测试-1", ct);
            Assert.Equal("sk-测试-1", await store.ReadAsync(reference, ct));
            await store.WriteAsync(reference, "sk-2", ct);
            Assert.Equal("sk-2", await store.ReadAsync(reference, ct));
        }
        finally
        {
            await store.DeleteAsync(reference, ct);
        }

        Assert.Null(await store.ReadAsync(reference, ct));
        await store.DeleteAsync(reference, ct);
    }

    /// <summary>
    /// D2 §2.3: listing gives this channel's items only, by reference and write time, and asks for no value. On macOS it ran
    /// with no prompt (2026-11-28). Uses throwaway channels, never a real one.
    /// </summary>
    [Fact]
    public async Task Listing_gives_this_channels_references_and_write_times_only()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_CREDENTIAL_TESTS") == "1", "Set MINDWEAVE_CREDENTIAL_TESTS=1 to touch the real credential store.");
        Assert.SkipUnless(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "No platform credential store.");
        var ct = TestContext.Current.CancellationToken;
        var channel = $"test-{Guid.NewGuid():N}";
        var store = CredentialStores.ForPlatform(channel, TimeProvider.System);
        var neighbour = CredentialStores.ForPlatform(channel + "x", TimeProvider.System);
        var references = new[] { $"{Guid.NewGuid():D}/{Guid.NewGuid():D}", $"websearch/tavily/{Guid.NewGuid():D}" };
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        try
        {
            Assert.Empty(await store.ListAsync(ct));
            foreach (var reference in references)
            {
                await store.WriteAsync(reference, "sk-list-测试", ct);
            }

            await neighbour.WriteAsync("other", "sk-neighbour", ct);

            var listed = await store.ListAsync(ct);
            Assert.Equal(references.Order(StringComparer.Ordinal), listed.Select(i => i.Reference).Order(StringComparer.Ordinal));
            Assert.All(listed, i => Assert.InRange(i.LastWritten!.Value, before, DateTimeOffset.UtcNow.AddMinutes(1)));
            Assert.Equal("other", Assert.Single(await neighbour.ListAsync(ct)).Reference);
        }
        finally
        {
            foreach (var reference in references)
            {
                await store.DeleteAsync(reference, ct);
            }

            await neighbour.DeleteAsync("other", ct);
        }

        Assert.Empty(await store.ListAsync(ct));
        Assert.Empty(await neighbour.ListAsync(ct));
    }

    /// <summary>
    /// Credential Manager holds at most 2,560 bytes in one item: a secret of exactly that many is kept, one byte more is refused
    /// with the limit named, before anything is written (found by the Windows candidate run of 2026-12-03).
    /// </summary>
    [Fact]
    public async Task Credential_Manager_keeps_2560_bytes_and_refuses_one_more_with_the_limit()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_CREDENTIAL_TESTS") == "1", "Set MINDWEAVE_CREDENTIAL_TESTS=1 to touch the real credential store.");
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The limit is Windows Credential Manager's.");
        var ct = TestContext.Current.CancellationToken;
        var store = CredentialStores.ForPlatform($"test-{Guid.NewGuid():N}", TimeProvider.System);
        var kept = $"{Guid.NewGuid():D}/kept";
        var refused = $"{Guid.NewGuid():D}/refused";
        try
        {
            await store.WriteAsync(kept, new string('x', 2560), ct);
            Assert.Equal(2560, (await store.ReadAsync(kept, ct))!.Length);

            var error = await Assert.ThrowsAsync<CredentialUnavailableException>(() => store.WriteAsync(refused, new string('x', 2561), ct));
            Assert.Equal(2560, error.MaxBytes);
            Assert.Null(await store.ReadAsync(refused, ct));

            // Bytes, not characters: 854 Chinese characters are 2,562 bytes in UTF-8.
            error = await Assert.ThrowsAsync<CredentialUnavailableException>(() => store.WriteAsync(refused, new string('测', 854), ct));
            Assert.Equal(2560, error.MaxBytes);
        }
        finally
        {
            await store.DeleteAsync(kept, ct);
            await store.DeleteAsync(refused, ct);
        }
    }
}
