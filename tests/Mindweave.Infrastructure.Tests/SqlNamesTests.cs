using Mindweave.Application.Diagnostics;
using Mindweave.Application.Storage;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using Mindweave.Core.Reading;
using Mindweave.Core.Summaries;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests;

/// <summary>
/// Low finding tests-6 (triage 2026-11-14): every value of every stored enumeration is written as its own name and read
/// back as itself. A value added to an enumeration but not to both directions here would be stored unreadable, or read
/// back as another value (unknown error kinds read as "invalid response").
/// </summary>
public class SqlNamesTests
{
    [Fact]
    public void Every_stored_enumeration_value_round_trips()
    {
        RoundTrips<MessageRole>(SqlNames.Of, SqlNames.ParseRole);
        RoundTrips<MessageState>(SqlNames.Of, SqlNames.ParseMessageState);
        RoundTrips<TitleSource>(SqlNames.Of, SqlNames.ParseTitleSource);
        RoundTrips<GenerationTaskState>(SqlNames.Of, SqlNames.ParseTaskState);
        RoundTrips<SummaryOrigin>(SqlNames.Of, SqlNames.ParseOrigin);
        RoundTrips<NameSource>(SqlNames.Of, SqlNames.ParseNameSource);
        RoundTrips<ReadSource>(SqlNames.Of, SqlNames.ParseReadSource);
        RoundTrips<GenerationErrorKind>(SqlNames.Of, SqlNames.ParseErrorKind);
        RoundTrips<ChatProtocol>(SqlNames.Of, SqlNames.ParseProtocol);
        RoundTrips<AiRequestOutcome>(SqlNames.Of, SqlNames.ParseOutcome);
        RoundTrips<CitationKind>(SqlNames.Of, SqlNames.ParseCitationKind);
        // Name suggestions are never task rows (they run as transient work and are recorded per workspace, migration v10).
        Assert.All(Enum.GetValues<GenerationTaskKind>(), kind => Assert.False(string.IsNullOrEmpty(SqlNames.Of(kind))));
    }

    /// <summary>
    /// Health check 1.0, C2-1: a citation's kind is stored in its block's data by a word of its own (none for the web), so a
    /// renamed member cannot leave conversations with citations unreadable.
    /// </summary>
    [Fact]
    public async Task A_citation_of_each_kind_is_stored_by_its_word_and_read_back()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var h = await Chat.ChatHarness.StartAsync();
        var (_, answer) = await h.SeedStreamingAsync();
        CitationBlock Cite(int number, CitationKind kind) =>
            new(number, "Source " + number, kind == CitationKind.Web ? new Uri("https://example.com/a") : null, null, null, 0, 4) { Kind = kind, Target = kind == CitationKind.Web ? null : "notes.txt" };
        IReadOnlyList<ContentBlock> blocks = [Cite(1, CitationKind.Web), Cite(2, CitationKind.Attachment), Cite(3, CitationKind.Material), Cite(4, CitationKind.Summary)];

        Assert.True(await h.Store.CheckpointAsync(answer, blocks, 1, ct));

        var stored = await h.Database.ReadAsync(
            c =>
            {
                using var cmd = c.Command(null, "SELECT json_extract(data, '$.kind') FROM message_block WHERE message_id = $id ORDER BY ordinal;", ("$id", answer.ToString()));
                using var r = cmd.ExecuteReader();
                var all = new List<string?>();
                while (r.Read())
                {
                    all.Add(r.IsDBNull(0) ? null : r.GetString(0));
                }

                return all;
            },
            ct);
        Assert.Equal([null, "attachment", "material", "summary"], stored);
        Assert.Equal(blocks, (await h.GetMessageAsync(answer))!.Blocks);
    }

    private static void RoundTrips<T>(Func<T, string> write, Func<string, T> read)
        where T : struct, Enum
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in Enum.GetValues<T>())
        {
            var name = write(value);
            Assert.True(names.Add(name), $"{typeof(T).Name}.{value} is written as '{name}', like another value.");
            Assert.Equal(value, read(name));
        }
    }
}
