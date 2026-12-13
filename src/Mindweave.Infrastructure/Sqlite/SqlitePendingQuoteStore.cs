using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Sqlite;

/// <summary>
/// The quotes from outside that wait to be sent: the rows of <c>pending_quote</c> that belong to no conversation (migration 24).
/// A composer's quotes are the rows with an owner (<see cref="SqliteReadingStateStore"/>).
/// </summary>
internal sealed class SqlitePendingQuoteStore(SqliteDatabase database) : IPendingQuoteStore
{
    public Task<IReadOnlyList<QuoteBlock>> GetAsync(CancellationToken cancellationToken) =>
        database.ReadAsync<IReadOnlyList<QuoteBlock>>(
            connection =>
            {
                using var command = connection.Command(null, """
                    SELECT text, data, resource_id FROM pending_quote WHERE conversation_id IS NULL ORDER BY ordinal;
                    """);
                using var reader = command.ExecuteReader();
                var quotes = new List<QuoteBlock>();
                while (reader.Read())
                {
                    quotes.Add(QuoteJson.Read(reader.GetString(0), reader.NullableString(1), reader.NullableString(2)) with { Number = quotes.Count + 1 });
                }

                return quotes;
            },
            cancellationToken);

    public Task SaveAsync(IReadOnlyList<QuoteBlock> quotes, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        return database.WriteAsync(
            (connection, transaction) =>
            {
                connection.Execute(transaction, "DELETE FROM pending_quote WHERE conversation_id IS NULL;");
                for (var i = 0; i < quotes.Count; i++)
                {
                    var quote = quotes[i] with { Number = i + 1 };
                    connection.Execute(transaction, """
                        INSERT INTO pending_quote (id, conversation_id, slot_key, ordinal, text, data, resource_id, created_at)
                        SELECT $id, NULL, NULL, $ordinal, $text, $data, $resource, $at
                        WHERE $resource IS NULL OR EXISTS (SELECT 1 FROM resource WHERE id = $resource);
                        """,
                        ("$id", Guid.NewGuid().ToString("N")), ("$ordinal", i), ("$text", quote.Text), ("$data", QuoteJson.Write(quote)),
                        ("$resource", QuoteJson.ResourceOf(quote)), ("$at", at.Ms()));
                }

                return quotes.Count;
            },
            cancellationToken);
    }
}
