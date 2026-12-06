using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;

namespace Mindweave.Infrastructure.Tests.Performance;

/// <summary>
/// The query-plan audit (docs/evolution.md D4: "WAL and suitable indexes are usually enough"), run by hand in two steps:
/// <list type="number">
///   <item><c>MINDWEAVE_SQL_LOG=FILE</c> on any test run records every distinct statement the app issues to FILE.</item>
///   <item><c>MINDWEAVE_SQL_AUDIT=FILE</c> runs <see cref="Statements_read_through_indexes"/>, which asks SQLite how it
///   would run each recorded statement on the current schema and lists every full scan of a table that grows with use.</item>
/// </list>
/// The plans do not depend on how much data there is: the app never runs ANALYZE, so SQLite plans from the schema alone.
/// </summary>
public static partial class QueryPlanAudit
{
    /// <summary>Tables whose size grows with use; a full scan of any other is cheap.</summary>
    private static readonly HashSet<string> Growing = new(StringComparer.Ordinal)
    {
        "conversation", "message", "message_block", "generation_task", "ai_request", "branch_source", "branch_context",
        "summary_node", "summary_version", "summary_coverage", "summary_link", "embedding", "resource", "resource_chunk",
        "resource_derivative", "message_resource", "run", "run_step", "reading_state", "context_summary",
    };

    private static readonly ConcurrentDictionary<string, bool> Seen = new(StringComparer.Ordinal);
    private static readonly Lock Gate = new();

#pragma warning disable CA2255 // A test assembly's module initializer is the intended use.
    [ModuleInitializer]
    internal static void Record()
#pragma warning restore CA2255
    {
        if (Environment.GetEnvironmentVariable("MINDWEAVE_SQL_LOG") is not { Length: > 0 } path)
        {
            return;
        }

        // Only the app's own statements: the first caller outside SqliteCommands is in the Infrastructure assembly (a test's
        // own SQL, sent through the same helpers, is left out).
        var app = typeof(SqliteCommands).Assembly;
        SqliteCommands.Statements = sql =>
        {
            if (!Seen.TryAdd(sql, true))
            {
                return;
            }

            var caller = new System.Diagnostics.StackTrace().GetFrames()
                .Select(f => f.GetMethod())
                .FirstOrDefault(m => m?.DeclaringType is { } t && t != typeof(SqliteCommands) && t != typeof(QueryPlanAudit) && !t.FullName!.StartsWith("Mindweave.Infrastructure.Tests.Performance.QueryPlanAudit", StringComparison.Ordinal));
            if (caller?.DeclaringType?.Assembly != app)
            {
                return;
            }

            var where = caller.DeclaringType!.FullName!.Split('+')[0].Replace("Mindweave.Infrastructure.", "", StringComparison.Ordinal);
            lock (Gate)
            {
                File.AppendAllText(path, JsonSerializer.Serialize(new[] { where, sql }) + Environment.NewLine);
            }
        };
    }

    public sealed class Audit
    {
        [Fact]
        public async Task Statements_read_through_indexes()
        {
            Assert.SkipUnless(Environment.GetEnvironmentVariable("MINDWEAVE_SQL_AUDIT") is { Length: > 0 }, "Set MINDWEAVE_SQL_AUDIT to a file MINDWEAVE_SQL_LOG wrote.");
            var file = Environment.GetEnvironmentVariable("MINDWEAVE_SQL_AUDIT")!;
            var recorded = File.ReadAllLines(file).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize<string[]>(l)!).DistinctBy(r => r[1]).OrderBy(r => r[0], StringComparer.Ordinal).ToList();
            await using var h = await ChatHarness.StartAsync(configure: false);
            using var connection = SqliteConnections.OpenReadOnly(h.DatabasePath);

            var report = new StringBuilder();
            var scans = 0;
            var statements = 0;
            foreach (var (where, sql) in recorded.Select(r => (r[0], r[1])))
            {
                foreach (var statement in Split(sql))
                {
                    statements++;
                    var plan = Explain(connection, statement);
                    var aliases = Aliases(statement);
                    var full = plan.Where(line => IsFullScan(line, aliases)).ToList();
                    if (full.Count > 0)
                    {
                        scans++;
                        report.AppendLine("---- " + where).AppendLine(Squeeze(statement)).AppendLine(string.Join(Environment.NewLine, plan.Select(p => "  " + p)));
                    }
                }
            }

            report.Insert(0, $"{statements} statements from {recorded.Count} recorded texts; {scans} scan a growing table in full{Environment.NewLine}");
            report.AppendLine("==== foreign keys without an index on the child column (a parent's delete or update scans the child table)");
            foreach (var line in UnindexedForeignKeys(connection))
            {
                report.AppendLine("  " + line);
            }

            var output = Path.ChangeExtension(file, ".plans.txt");
            await File.WriteAllTextAsync(output, report.ToString(), TestContext.Current.CancellationToken);
            TestContext.Current.TestOutputHelper?.WriteLine($"Written to {output}");
        }
    }

    /// <summary>The plan's lines, each indented by its depth in the plan.</summary>
    private static List<string> Explain(SqliteConnection connection, string statement)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + statement;
        foreach (var name in Parameter().Matches(statement).Select(m => m.Value).Distinct(StringComparer.Ordinal))
        {
            command.Parameters.AddWithValue(name, DBNull.Value);
        }

        var lines = new List<string>();
        var depth = new Dictionary<long, int>();
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                var level = depth.TryGetValue(reader.GetInt64(1), out var parent) ? parent + 1 : 0;
                depth[id] = level;
                lines.Add(new string(' ', level * 2) + reader.GetString(3));
            }
        }
        catch (SqliteException failure)
        {
            lines.Add("(not explained: " + failure.Message + ")");
        }

        return lines;
    }

    /// <summary>
    /// A "SCAN t" of a growing table: every row is read, in the table's order or an index's (a scan through an index, even a
    /// covering one, still reads it all; a narrowing use of an index is a SEARCH).
    /// </summary>
    private static bool IsFullScan(string line, IReadOnlyDictionary<string, string> aliases)
    {
        var match = Scan().Match(line);
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["table"].Value;
        return Growing.Contains(aliases.GetValueOrDefault(name, name));
    }

    /// <summary>The tables a statement names after FROM, JOIN, UPDATE or INTO, by the alias it gives them.</summary>
    private static Dictionary<string, string> Aliases(string statement)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Table().Matches(statement))
        {
            var table = match.Groups["table"].Value;
            map[table] = table;
            if (match.Groups["alias"].Success && !Keywords.Contains(match.Groups["alias"].Value.ToUpperInvariant()))
            {
                map[match.Groups["alias"].Value] = table;
            }
        }

        return map;
    }

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "WHERE", "JOIN", "LEFT", "INNER", "CROSS", "ON", "USING", "GROUP", "ORDER", "LIMIT", "SET", "VALUES", "SELECT", "AND", "OR",
        "UNION", "EXCEPT", "INTERSECT", "WINDOW", "HAVING", "RETURNING", "NATURAL", "OUTER", "DEFAULT", "AS", "NOT", "INDEXED",
    };

    /// <summary>Foreign keys whose child column is not the first column of any index of the child table.</summary>
    private static IEnumerable<string> UnindexedForeignKeys(SqliteConnection connection)
    {
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        foreach (var table in tables)
        {
            var leading = new HashSet<string>(StringComparer.Ordinal);
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT ii.name FROM pragma_index_list($t) il JOIN pragma_index_info(il.name) ii WHERE ii.seqno = 0;";
                command.Parameters.AddWithValue("$t", table);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    leading.Add(reader.GetString(0));
                }
            }

            using (var command = connection.CreateCommand())
            {
                // A rowid alias or the first column of the primary key is indexed too.
                command.CommandText = "SELECT name FROM pragma_table_info($t) WHERE pk = 1;";
                command.Parameters.AddWithValue("$t", table);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    leading.Add(reader.GetString(0));
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT \"table\", \"from\" FROM pragma_foreign_key_list($t) WHERE seq = 0;";
                command.Parameters.AddWithValue("$t", table);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    if (!leading.Contains(reader.GetString(1)))
                    {
                        yield return $"{table}.{reader.GetString(1)} -> {reader.GetString(0)}";
                    }
                }
            }
        }
    }

    /// <summary>The statements of a text, split at semicolons outside quotes.</summary>
    private static IEnumerable<string> Split(string sql)
    {
        var start = 0;
        char? quote = null;
        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (quote is { } q)
            {
                if (c == q)
                {
                    quote = null;
                }
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c == ';')
            {
                if (sql[start..i].Trim() is { Length: > 0 } one)
                {
                    yield return one;
                }

                start = i + 1;
            }
        }

        if (sql[start..].Trim() is { Length: > 0 } last)
        {
            yield return last;
        }
    }

    private static string Squeeze(string sql) => Whitespace().Replace(sql, " ").Trim();

    [GeneratedRegex(@"[$@:][A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Parameter();

    [GeneratedRegex(@"^\s*SCAN (?<table>\w+)")]
    private static partial Regex Scan();

    [GeneratedRegex(@"\b(?:FROM|JOIN|UPDATE|INTO)\s+(?<table>[a-z_][a-z0-9_]*)(?:\s+(?:AS\s+)?(?<alias>[A-Za-z_][A-Za-z0-9_]*))?", RegexOptions.IgnoreCase)]
    private static partial Regex Table();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
