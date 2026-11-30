using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Credentials;
using Mindweave.Application.Storage;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests;

/// <summary>The start-up key sweep over a database, for tests that build the start-up coordinator by hand.</summary>
internal static class TestKeySweep
{
    public static KeySweep For(SqliteDatabase database, IConversationStore conversations, ICredentialStore? credentials = null, ILogger<KeySweep>? logger = null)
    {
        credentials ??= new MemoryCredentialStore();
        var models = new SqliteModelSettingsStore(database);
        var retired = new RetiredCredentials(models, conversations, credentials, NullLogger<RetiredCredentials>.Instance);
        return new KeySweep(retired, credentials, models, conversations, new SqlitePreferenceStore(database), new SystemClock(), logger ?? NullLogger<KeySweep>.Instance);
    }
}
