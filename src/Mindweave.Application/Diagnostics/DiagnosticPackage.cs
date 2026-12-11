using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Credentials;
using Mindweave.Application.Export;
using Mindweave.Application.Languages;
using Mindweave.Application.Preferences;
using Mindweave.Application.Startup;
using Mindweave.Application.Storage;
using Mindweave.Application.Tools.Mcp;

namespace Mindweave.Application.Diagnostics;

/// <summary>What the user chose to leave in the package (D2 §2.2): both on by default.</summary>
public sealed record DiagnosticChoice(bool ModelsAndHosts = true, bool Logs = true);

/// <summary>One plain file of the package, by its path inside the zip.</summary>
public sealed record DiagnosticFile(string Path, string Text);

/// <summary>Counts of what the database holds; no names, no content.</summary>
public sealed record DataCounts(
    long Workspaces,
    long Conversations,
    long Messages,
    long SummaryNodes,
    long SummaryVersions,
    IReadOnlyList<(string Origin, long Count)> Resources);

/// <summary>A size on disk, named by what it is, never by its path.</summary>
public sealed record SizeOnDisk(string What, long Bytes);

/// <summary>One log file as far as it could be read.</summary>
public sealed record LogFile(string Name, string Text);

/// <summary>Facts the package reads from the machine (Infrastructure); none of them opens what the user wrote.</summary>
public interface IDiagnosticFacts
{
    /// <summary>Counts from the open database. Throws when it is not open.</summary>
    Task<DataCounts> CountAsync(CancellationToken cancellationToken);

    /// <summary>The database file and the data folders' sizes; a part that cannot be measured is left out.</summary>
    IReadOnlyList<SizeOnDisk> Sizes();

    /// <summary>The log files, oldest first, each read as far as it goes (one in use is still read).</summary>
    IReadOnlyList<LogFile> ReadLogs();
}

/// <summary>Writes the package as one zip through the atomic file write (Infrastructure).</summary>
public interface IDiagnosticPackageWriter
{
    /// <exception cref="ExportWriteException">The file could not be written; no partial file is left where it can be.</exception>
    Task<ExportWriteMode> WriteAsync(ExportDestination destination, IReadOnlyList<DiagnosticFile> files, CancellationToken cancellationToken);
}

/// <summary>What the export dialog lists before anything is written.</summary>
public sealed record DiagnosticPreview(int Requests, int LogFiles, long LogBytes, bool DataAvailable);

/// <summary>The diagnostic package as the dialog uses it (D2 §2.2).</summary>
public interface IDiagnosticPackage
{
    /// <summary>What would leave: the number of request records and of log files.</summary>
    Task<DiagnosticPreview> PreviewAsync(bool dataAvailable, CancellationToken cancellationToken);

    /// <summary>Builds the package and writes it to <paramref name="destination"/>.</summary>
    Task<ExportWriteMode> SaveAsync(ExportDestination destination, DiagnosticChoice choice, bool dataAvailable, CancellationToken cancellationToken);
}

/// <summary>
/// The diagnostic package (D2 §2.2, requirements §10.8, architecture §17.2): a zip of plain files the user saves and sends by
/// their own means. It is built from a list of allowed fields, never by serializing storage records (the E5 rule); the log and
/// a request's error text are its only free text, scrubbed again with every stored key and the log with the home folder
/// written as <c>~</c>. In the log what local MCP servers wrote to standard error is left out, an MCP
/// server's command and arguments are masked, and with model names and hosts left out they are replaced in the log and in a
/// request's error text as in the tables. Without the database (the recovery page) it holds the summary and the logs only.
/// </summary>
public sealed partial class DiagnosticPackageService(
    AppEnvironment environment,
    IDiagnosticFacts facts,
    IRequestList requests,
    IBackupFiles backups,
    IStorageStatus storage,
    IModelSettingsStore models,
    IToolSettings tools,
    IWebSearchSettings webSearch,
    IMcpServers mcp,
    StoredKeys keys,
    IClock clock,
    IDiagnosticPackageWriter writer,
    ILogger<DiagnosticPackageService> logger) : IDiagnosticPackage
{
    /// <summary>How far back the request records go, as the log does.</summary>
    public const int DaysKept = 14;

    /// <summary>More requests than this in two weeks are cut, newest kept.</summary>
    public const int MaxRequests = 50_000;

    /// <summary>How the app logs a line an MCP server wrote to standard error: "MCP server {name} (stderr): {line}".</summary>
    private const string StandardErrorMark = " (stderr): ";

    /// <summary>The MCP library's words before a failed server's last standard error lines.</summary>
    private const string TailMark = "stderr tail:";

    private const string LeftOut = "[left out]";

    /// <summary>What would leave: the number of request records and of log files, for the dialog.</summary>
    public async Task<DiagnosticPreview> PreviewAsync(bool dataAvailable, CancellationToken cancellationToken)
    {
        var count = 0;
        if (dataAvailable)
        {
            count = (await requests.RecentAsync(clock.UtcNow.AddDays(-DaysKept), failuresOnly: false, MaxRequests, cancellationToken).ConfigureAwait(false)).Count;
        }

        var logs = facts.ReadLogs();
        return new DiagnosticPreview(count, logs.Count, logs.Sum(l => (long)Encoding.UTF8.GetByteCount(l.Text)), dataAvailable);
    }

    /// <summary>The files of the package; <paramref name="dataAvailable"/> false builds the recovery page's (summary and logs).</summary>
    public async Task<IReadOnlyList<DiagnosticFile>> BuildAsync(DiagnosticChoice choice, bool dataAvailable, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var names = new Pseudonyms(choice.ModelsAndHosts);
        var scrub = await keys.ReadAllAsync(dataAvailable, cancellationToken).ConfigureAwait(false);
        var files = new List<DiagnosticFile>();
        DataCounts? counts = null;
        string? settings = null;
        string? rows = null;
        IReadOnlyList<McpServerConfig> servers = [];
        if (dataAvailable)
        {
            try
            {
                counts = await facts.CountAsync(cancellationToken).ConfigureAwait(false);
                var recent = await requests.RecentAsync(clock.UtcNow.AddDays(-DaysKept), failuresOnly: false, MaxRequests, cancellationToken).ConfigureAwait(false);
                servers = await mcp.ListAsync(cancellationToken).ConfigureAwait(false);

                // Every name the package knows is numbered before any file is written, so a name in free text is replaced
                // even where it shows before its own row: the rows in order, then the current model, then the saved ones.
                foreach (var row in recent)
                {
                    names.Model(row.Model);
                    names.Host(row.Host);
                }

                var active = await models.GetActiveAsync(cancellationToken).ConfigureAwait(false);
                foreach (var model in (active is null ? [] : new[] { active }).Concat(await models.ListAsync(cancellationToken).ConfigureAwait(false)))
                {
                    names.Model(model.Model);
                    names.Host(RequestRow.HostOf(model.BaseUrl));
                }

                rows = RequestsCsv(recent, names, scrub.Keys);
                settings = await SettingsAsync(names, servers, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Whatever kept the data from being read, the package is still made with what does not need it.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogDataUnavailable(logger, ex);
                dataAvailable = false;
            }
        }

        files.Add(new DiagnosticFile("summary.txt", Summary(counts, dataAvailable, scrub)));
        if (rows is not null)
        {
            files.Add(new DiagnosticFile("requests.csv", rows));
        }

        if (settings is not null)
        {
            files.Add(new DiagnosticFile("settings.txt", settings));
        }

        if (choice.Logs)
        {
            foreach (var log in facts.ReadLogs())
            {
                files.Add(new DiagnosticFile("logs/" + log.Name, names.Hide(WithoutCommandLines(ScrubLog(WithoutStandardError(log.Text), scrub.Keys), servers))));
            }
        }

        return files;
    }

    /// <summary>Builds the package and writes it to <paramref name="destination"/>.</summary>
    public async Task<ExportWriteMode> SaveAsync(ExportDestination destination, DiagnosticChoice choice, bool dataAvailable, CancellationToken cancellationToken)
    {
        var files = await BuildAsync(choice, dataAvailable, cancellationToken).ConfigureAwait(false);
        var mode = await writer.WriteAsync(destination, files, cancellationToken).ConfigureAwait(false);
        var count = files.Count;
        LogSaved(logger, count, choice.ModelsAndHosts, choice.Logs);
        return mode;
    }

    /// <summary>A log line as it leaves: every stored key and credential shape removed, the home folder as <c>~</c>.</summary>
    internal static string ScrubLog(string text, IReadOnlyList<string> knownKeys)
    {
        var scrubbed = Redaction.Scrub(text, knownKeys);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 1 ? scrubbed.Replace(home, "~", StringComparison.Ordinal) : scrubbed;
    }

    /// <summary>
    /// The log with the servers' commands and arguments masked in every entry about MCP (requirements §10.8). The app's own
    /// MCP lines leave them out when written; this also covers an older line, and a failed tool logged with its exception.
    /// An entry is a timestamped line with the lines after it (an exception); only those naming MCP are touched, so a short
    /// command such as <c>node</c> is not masked in unrelated text.
    /// </summary>
    internal static string WithoutCommandLines(string log, IReadOnlyList<McpServerConfig> servers)
    {
        if (servers.Count == 0)
        {
            return log;
        }

        var entries = EntryStart().Split(log);
        for (var i = 0; i < entries.Length; i++)
        {
            if (entries[i].Contains("MCP", StringComparison.Ordinal) || entries[i].Contains("Mcp", StringComparison.Ordinal))
            {
                entries[i] = servers.Aggregate(entries[i], (text, server) => server.WithoutCommandLine(text));
            }
        }

        return string.Concat(entries);
    }

    /// <summary>
    /// The log without what local MCP servers wrote to standard error (requirements §10.8; health check P2-4): a server may
    /// echo a tool call's arguments, which come from the conversation. The app logs each such line as its own entry,
    /// "MCP server {name} (stderr): {line}", and the MCP library ends a failed start's reason with the server's last lines
    /// after "stderr tail:", to the end of the entry. Both stay in the local log; here the line, and the tail, read
    /// "[left out]". The app's own note on a server's capped output stays. Older log lines have the same shape. A log over
    /// the size read is its last part, which can begin inside an entry, in a line or a tail without the mark it is found by:
    /// what comes before the first whole entry is dropped, so no later scrub sees it either. A whole file begins with one.
    /// </summary>
    internal static string WithoutStandardError(string log)
    {
        var lines = log.Split('\n');
        var kept = new List<string>(lines.Length);
        var inTail = true;
        foreach (var raw in lines)
        {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var end = raw.Length > line.Length ? "\r" : string.Empty;
            if (AppEntry().Match(line) is { Success: true } entry)
            {
                inTail = false;
                var message = entry.Groups["message"].Value;
                var at = message.IndexOf(StandardErrorMark, StringComparison.Ordinal);
                if (message.StartsWith("MCP server ", StringComparison.Ordinal) && at >= 0
                    && !CappedNote().IsMatch(message[(at + StandardErrorMark.Length)..]))
                {
                    kept.Add(entry.Groups["head"].Value + message[..(at + StandardErrorMark.Length)] + LeftOut + end);
                    continue;
                }
            }
            else if (inTail)
            {
                continue;
            }

            var tail = line.IndexOf(TailMark, StringComparison.OrdinalIgnoreCase);
            if (tail >= 0)
            {
                inTail = true;
                kept.Add(line[..(tail + TailMark.Length)] + " " + LeftOut + end);
                continue;
            }

            kept.Add(raw);
        }

        return string.Join('\n', kept);
    }

    /// <summary>
    /// A line that starts an entry of the file log (its format exactly: time to the millisecond, level, category), so a
    /// server's own timestamped line inside a tail does not end it.
    /// </summary>
    [GeneratedRegex(@"^(?<head>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z [A-Z-]{3} \S+: )(?<message>.*)$")]
    private static partial Regex AppEntry();

    /// <summary>The app's note when a server wrote more lines than are logged.</summary>
    [GeneratedRegex(@"^more than \d+ lines since it started; the rest is not logged$")]
    private static partial Regex CappedNote();

    /// <summary>The start of a log entry: a line that begins with its UTC timestamp (the file log's format).</summary>
    [GeneratedRegex(@"(?=^\d{4}-\d{2}-\d{2}T\d{2}:\d{2})", RegexOptions.Multiline)]
    private static partial Regex EntryStart();

    private string Summary(DataCounts? counts, bool dataAvailable, StoredKeys.Result scrub)
    {
        var text = new StringBuilder();
        Line("Mindweave diagnostic summary");
        Line($"Made: {Iso(clock.UtcNow)}");
        Line($"App: {Installation.App(environment)}{(environment.CommitDate is { } date ? $", commit of {date}" : string.Empty)}");
        Line($"Channel: {environment.Channel}");
        Line($"System: {Installation.System()}");
        Line($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Line($"Interface language: {CurrentLanguage.Value}");
        Line($"Schema version of this build: {environment.SchemaVersion}");
        Line($"Storage: {(!dataAvailable ? "the data could not be opened" : storage.IsBlocked ? "paused after a failed write" : "takes writes")}");
        Line($"Logs scrubbed with: {(scrub.StoreAnswered ? $"{scrub.Keys.Count} stored keys and credential shapes" : "credential shapes only; the system's key store did not answer")}");
        Line(string.Empty);
        Line("Sizes");
        foreach (var size in facts.Sizes())
        {
            Line($"  {size.What}: {size.Bytes.ToString("N0", CultureInfo.InvariantCulture)} bytes");
        }

        if (counts is not null)
        {
            Line(string.Empty);
            Line("Counts");
            Line($"  workspaces: {counts.Workspaces}");
            Line($"  conversations: {counts.Conversations}");
            Line($"  messages: {counts.Messages}");
            Line($"  summary nodes: {counts.SummaryNodes}");
            Line($"  summary versions: {counts.SummaryVersions}");
            foreach (var (origin, count) in counts.Resources)
            {
                Line($"  resources from {origin}: {count}");
            }
        }

        Line(string.Empty);
        Line("Backups");
        IReadOnlyList<BackupInfo> list;
        IReadOnlyList<LeftoverDatabase> leftovers;
        try
        {
            list = backups.ListBackups();
            leftovers = backups.ListLeftovers();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogBackupsUnreadable(logger, ex);
            list = [];
            leftovers = [];
        }

        foreach (var backup in list.OrderBy(b => b.CreatedAt))
        {
            Line($"  {Iso(backup.CreatedAt)}  {backup.Reason}  schema {backup.SchemaVersion}  {backup.SizeBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes");
        }

        if (list.Count == 0)
        {
            Line("  none");
        }

        Line($"Replaced databases kept: {leftovers.Count}");
        return text.ToString();

        void Line(string line) => text.Append(line).Append('\n');
    }

    private async Task<string> SettingsAsync(Pseudonyms names, IReadOnlyList<McpServerConfig> servers, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        var model = await models.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        var saved = await models.ListAsync(cancellationToken).ConfigureAwait(false);
        Line("Model connection");
        Line(string.Create(CultureInfo.InvariantCulture, $"  saved: {saved.Select(m => m.ConnectionId).Distinct().Count()} connections, {saved.Count} models; the current model:"));
        if (model is null)
        {
            Line("  not configured");
        }
        else
        {
            var c = model.Capabilities;
            Line($"  protocol: {model.Protocol}");
            Line($"  model: {names.Model(model.Model)}");
            Line($"  service host: {names.Host(RequestRow.HostOf(model.BaseUrl))}");
            Line($"  key: {(model.CredentialRef.Length > 0 ? "set" : "not set")}");
            Line($"  output limit: {(model.MaxOutputTokens is { } limit ? limit.ToString(CultureInfo.InvariantCulture) : "not set")}");
            Line($"  context window: {(c.ContextWindowTokens is { } window ? window.ToString(CultureInfo.InvariantCulture) : "default")}");
            Line($"  capabilities: streaming {YesNo(c.Streaming)}, tool calls {YesNo(c.ToolCalls)}, image input {YesNo(c.ImageInput)}, reasoning output {YesNo(c.ReasoningOutput)}, prompt caching {YesNo(c.PromptCaching)}");
        }

        Line(string.Empty);
        Line("Tools");
        Line($"  use tools: {(await tools.GetEnabledAsync(cancellationToken).ConfigureAwait(false) ? "on" : "off")}");
        var limits = await tools.GetLimitsAsync(cancellationToken).ConfigureAwait(false);
        Line(string.Create(CultureInfo.InvariantCulture, $"  run limits: {limits.ModelRequests} model requests, {limits.ToolCalls} tool calls, {limits.Duration.TotalMinutes:0} min, {limits.Tokens} tokens"));
        var web = await webSearch.GetAsync(cancellationToken).ConfigureAwait(false);
        Line($"  web search: {web.ProviderId}, key {(web.HasKey ? "set" : "not set")}, default {web.DefaultMode}");
        Line(string.Create(
            CultureInfo.InvariantCulture,
            $"  MCP servers: {servers.Count} ({servers.Count(s => s.Kind == McpServerKind.Command)} command, {servers.Count(s => s.Kind == McpServerKind.Http)} HTTP), {servers.Sum(s => s.Tools.Count)} tools enabled"));
        return text.ToString();

        void Line(string line) => text.Append(line).Append('\n');
    }

    /// <summary>RFC 4180 with CRLF line ends on every system, so the file reads the same wherever it is opened.</summary>
    private static string RequestsCsv(IReadOnlyList<RequestRow> rows, Pseudonyms names, IReadOnlyList<string> knownKeys)
    {
        var text = new StringBuilder();
        Row("started_at", "purpose", "model", "service_host", "outcome", "http_status", "request_id", "error_kind", "error_text", "duration_ms", "response_ms", "first_text_ms", "prompt_tokens", "completion_tokens", "cache_read_tokens", "cache_write_tokens");
        foreach (var r in rows)
        {
            Row(
                Iso(r.StartedAt),
                r.Purpose,
                names.Model(r.Model),
                names.Host(r.Host),
                r.Outcome.ToString(),
                Number(r.HttpStatus),
                r.ProviderRequestId,
                r.ErrorKind?.ToString(),
                r.ErrorDetail is { Length: > 0 } detail ? names.Hide(Redaction.Scrub(detail, knownKeys)) : null,
                Number((long)r.Duration.TotalMilliseconds),
                Number((long?)r.TimeToResponse?.TotalMilliseconds),
                Number((long?)r.TimeToFirstText?.TotalMilliseconds),
                Number(r.PromptTokens),
                Number(r.CompletionTokens),
                Number(r.CacheReadTokens),
                Number(r.CacheWriteTokens));
        }

        return text.ToString();

        void Row(params string?[] fields)
        {
            text.AppendJoin(',', fields.Select(Field)).Append("\r\n");
        }

        static string Field(string? value) =>
            value is null ? string.Empty
            : value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;

        static string? Number(long? value) => value?.ToString(CultureInfo.InvariantCulture);
    }

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string YesNo(bool value) => value ? "yes" : "no";

    [LoggerMessage(Level = LogLevel.Warning, Message = "The diagnostic package was made without the data; reading it failed")]
    private static partial void LogDataUnavailable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The diagnostic package lists no backups; the folder could not be read")]
    private static partial void LogBackupsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Diagnostic package saved: {Files} files, model names and hosts {ModelsAndHosts}, logs {Logs}")]
    private static partial void LogSaved(ILogger logger, int files, bool modelsAndHosts, bool logs);

    /// <summary>The host (with its port) of every address in a text, after its scheme and any user part.</summary>
    [GeneratedRegex(@"(?<lead>\b[A-Za-z][A-Za-z0-9+.\-]*://(?:[^/\s@]+@)?)(?<host>\[[0-9A-Fa-f:.]+\](?::\d+)?|[\p{L}\p{N}_\-]+(?:\.[\p{L}\p{N}_\-]+)*(?::\d+)?)")]
    private static partial Regex AddressHost();

    /// <summary>
    /// Model names and hosts as they are, or as "model 1", "host 1" (the same name the same number) when left out. Left
    /// out, they are left out of the free text too (<see cref="Hide"/>): the log and a request's error text.
    /// </summary>
    private sealed class Pseudonyms(bool keep)
    {
        private readonly Dictionary<string, string> _models = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _hosts = new(StringComparer.OrdinalIgnoreCase);

        public string? Model(string? name) => Name(name, _models, "model");

        public string? Host(string? name) => Name(name, _hosts, "host");

        /// <summary>
        /// <paramref name="text"/> with the host of every address in it and every known model name and host replaced, when
        /// they are left out. A host is also found without its port, so a log line that names it bare is covered.
        /// </summary>
        public string Hide(string text)
        {
            if (keep)
            {
                return text;
            }

            text = AddressHost().Replace(text, m => m.Groups["lead"].Value + Host(m.Groups["host"].Value));
            var known = new List<(string Name, string Alias, StringComparison Comparison)>();
            foreach (var (host, alias) in _hosts)
            {
                known.Add((host, alias, StringComparison.OrdinalIgnoreCase));
                if (PortAt(host) is > 0 and var colon)
                {
                    known.Add((host[..colon], alias, StringComparison.OrdinalIgnoreCase));
                }
            }

            known.AddRange(_models.Select(m => (m.Key, m.Value, StringComparison.Ordinal)));
            foreach (var (name, alias, comparison) in known.Where(k => k.Name.Length > 0).OrderByDescending(k => k.Name.Length))
            {
                text = text.Replace(name, alias, comparison);
            }

            return text;
        }

        /// <summary>Where the port of "host:port" starts (its colon), or -1; an IPv6 address in brackets counts only after them.</summary>
        private static int PortAt(string authority)
        {
            var colon = authority.LastIndexOf(':');
            return colon > authority.LastIndexOf(']') && colon < authority.Length - 1 && authority[(colon + 1)..].All(char.IsAsciiDigit) ? colon : -1;
        }

        private string? Name(string? name, Dictionary<string, string> seen, string kind)
        {
            if (keep || name is null)
            {
                return name;
            }

            if (!seen.TryGetValue(name, out var alias))
            {
                alias = string.Create(CultureInfo.InvariantCulture, $"{kind} {seen.Count + 1}");
                seen[name] = alias;
            }

            return alias;
        }
    }
}
