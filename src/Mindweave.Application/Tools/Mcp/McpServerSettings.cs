using System.Text.Json;
using System.Text.Json.Serialization;
using Mindweave.Application.Credentials;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Languages;
using Mindweave.Application.Storage;
using Mindweave.Core.Runs;

namespace Mindweave.Application.Tools.Mcp;

/// <summary>The secret values of a server (decision M3): its environment's values and its header's value.</summary>
public sealed record McpServerSecrets(IReadOnlyDictionary<string, string> Environment, string? HeaderValue)
{
    public static McpServerSecrets None { get; } = new(new Dictionary<string, string>(), null);

    /// <summary>The values long enough to be worth removing from text (log lines, errors), longest first.</summary>
    public IReadOnlyList<string> Values =>
        [.. Environment.Values.Append(HeaderValue ?? string.Empty).Where(v => v.Length >= Redaction.MinSecretLength).Distinct(StringComparer.Ordinal).OrderByDescending(v => v.Length)];

    /// <summary>
    /// <paramref name="text"/> without these values and without credential shapes (decision M13). Every standard error line and
    /// error text that comes from the server or from the library about it goes through this before the app keeps, shows, logs or
    /// passes it on; a tool's result goes through <see cref="RemoveValues"/>.
    /// </summary>
    public string Scrub(string text) => Redaction.Scrub(text, Values);

    /// <inheritdoc cref="Scrub(string)"/>
    public BilingualText Scrub(BilingualText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var known = Values;
        return new BilingualText(Redaction.Scrub(text.English, known), Redaction.Scrub(text.Chinese, known));
    }

    /// <summary>
    /// A tool's result without these values in any of its texts: text, embedded text, a link's name and address, and the types
    /// and media types the server named (decision M15). Credential shapes stay: a result is the server's data, which the model
    /// reads and passes back (a page token, code). An image's bytes are kept as they are.
    /// </summary>
    public McpCallResult RemoveValues(McpCallResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var known = Values;
        string Clean(string text) => Redaction.RemoveKnown(text, known);
        string? CleanOrNull(string? text) => text is null ? null : Clean(text);
        return result with
        {
            Content = [.. result.Content.Select(item => item switch
            {
                McpContent.Text text => new McpContent.Text(Clean(text.Value)),
                McpContent.Image image => new McpContent.Image(image.Data, Clean(image.MediaType)),
                McpContent.ResourceLink link => new McpContent.ResourceLink(Clean(link.Uri), CleanOrNull(link.Name), CleanOrNull(link.MediaType)),
                McpContent.Embedded embedded => new McpContent.Embedded(Clean(embedded.Uri), CleanOrNull(embedded.Body), CleanOrNull(embedded.MediaType)),
                McpContent.Other other => new McpContent.Other(Clean(other.Type)),
                _ => item,
            })],
        };
    }
}

/// <summary>
/// 设置 › 工具 › MCP 服务器 (requirements §10.4.6): the servers the user added and the tools they turned on. Kept in the
/// preference store as one JSON value (<c>mcp.servers</c>, decision M2); secrets in the credential store (decision M3). Only
/// the user adds or removes servers (architecture §15.8): nothing from a conversation reaches these methods.
/// </summary>
public interface IMcpServers
{
    Task<IReadOnlyList<McpServerConfig>> ListAsync(CancellationToken cancellationToken);

    Task<McpServerConfig?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>What the confirmation shows, or why the draft cannot be added.</summary>
    McpAddPreview Preview(McpServerDraft draft);

    /// <summary>Saves a server after the user confirmed <see cref="Preview"/>; it is not started. Throws <see cref="ArgumentException"/> for a draft that cannot be added.</summary>
    Task<McpServerConfig> AddAsync(McpServerDraft draft, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a server, its secrets and its working folder (decision M4). The manager stops it first. Returns whether the
    /// system's key store kept the secrets (locked, or no answer): they are then retired for a later cleanup (D2 §2.6).
    /// </summary>
    Task<bool> RemoveAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// The secret values for a connection. Throws <see cref="CredentialUnavailableException"/> when the store cannot be read,
    /// and <see cref="McpServerException"/> with <see cref="McpServerSettings.SecretsMissing"/> when the secrets are gone.
    /// </summary>
    Task<McpServerSecrets> ReadSecretsAsync(McpServerConfig server, CancellationToken cancellationToken);

    /// <summary>Turns a tool on with its current definition (decision M5); the name the model gets is fixed now (decision M9).</summary>
    Task<McpToolSetting> EnableToolAsync(string serverId, McpToolInfo tool, CancellationToken cancellationToken);

    /// <summary>Turns a tool off (its setting is forgotten).</summary>
    Task DisableToolAsync(string serverId, string tool, CancellationToken cancellationToken);

    /// <summary>The user's choice of risk for an enabled tool; null goes back to the one its definition gave.</summary>
    Task SetRiskAsync(string serverId, string tool, ToolRisk? risk, CancellationToken cancellationToken);

    /// <summary>
    /// Compares what the server lists now with the enabled tools' definitions (decision M6): a tool whose definition changed,
    /// or that is gone, is turned off with the reason. Returns the tools turned off now.
    /// </summary>
    Task<IReadOnlyList<string>> ReconcileAsync(string serverId, IReadOnlyList<McpToolInfo> listed, CancellationToken cancellationToken);

    /// <summary>A server was added or removed, or a tool's setting changed.</summary>
    event EventHandler? Changed;
}

public sealed class McpServerSettings(
    IPreferenceStore store,
    ICredentialStore credentials,
    RetiredCredentials retired,
    IMcpConnector connector,
    Microsoft.Extensions.Logging.ILogger<McpServerSettings> logger) : IMcpServers, IDisposable
{
    public const string Key = "mcp.servers";

    /// <summary>Why a tool was turned off (decision M6). Stored as a tool's disabled reason in the language of that moment.</summary>
    public static BilingualText ChangedDefinition { get; } = new(
        "The tool’s definition has changed (its description, input format or read-only declaration). Review it before turning it on again.",
        "工具的定义已变化（说明、输入格式或只读声明），请重新查看后再启用。");

    /// <summary>Why a tool was turned off: the server no longer lists it (decision M6). Stored like <see cref="ChangedDefinition"/>.</summary>
    public static BilingualText Vanished { get; } = new(
        "The server no longer offers this tool (it may have been renamed). Review it before turning it on again.",
        "服务器已不再提供这个工具（可能改了名字），请重新查看后再启用。");

    /// <summary>The server is not in the settings any more.</summary>
    public static BilingualText Removed { get; } = new("This server has been removed.", "这个服务器已被移除。");

    /// <summary>The server has a credential reference, but the system credential store no longer has it.</summary>
    public static BilingualText SecretsMissing { get; } = new(
        "This server’s secrets can’t be found in the system credential store. Remove the server and add it again.",
        "这个服务器的密钥在系统凭据服务中找不到了，请移除后重新添加。");

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public event EventHandler? Changed;

    public void Dispose() => _gate.Dispose();

    public async Task<IReadOnlyList<McpServerConfig>> ListAsync(CancellationToken cancellationToken) =>
        Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false));

    public async Task<McpServerConfig?> GetAsync(string id, CancellationToken cancellationToken) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Id == id);

    public McpAddPreview Preview(McpServerDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var env = draft.Environment ?? new Dictionary<string, string>();
        // Each argument without the spaces around it (a trailing space pasted into a line is never meant); blank ones dropped.
        IReadOnlyList<string> arguments = [.. (draft.Arguments ?? []).Select(a => a.Trim()).Where(a => a.Length > 0)];
        BilingualText? problem = null;
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            problem = new("Enter the server’s name.", "请填写服务器的名称。");
        }

        if (draft.Kind == McpServerKind.Command)
        {
            if (problem is null && string.IsNullOrWhiteSpace(draft.Command))
            {
                problem = new("Enter the command to run.", "请填写要运行的命令。");
            }

            var bad = env.Keys.FirstOrDefault(k => !McpNames.IsEnvironmentName(k));
            if (problem is null && bad is not null)
            {
                problem = new(
                    $"The environment variable name “{bad}” isn’t valid: use only letters, digits and underscores, and don’t start with a digit.",
                    $"环境变量名“{bad}”不合法：只能用字母、数字与下划线，不能以数字开头。");
            }

            return new McpAddPreview(problem, draft.Command?.Trim(), arguments, connector.WorkingDirectoryOf(draft.Id), [.. env.Keys.Order(StringComparer.Ordinal)], null, null);
        }

        Uri? url = null;
        if (problem is null && (!Uri.TryCreate(draft.Url?.Trim(), UriKind.Absolute, out url) || url.Scheme is not ("http" or "https")))
        {
            problem = new("Enter a full address that starts with http:// or https://.", "请填写以 http:// 或 https:// 开头的完整地址。");
        }
        else if (problem is null && url!.UserInfo.Length > 0)
        {
            problem = new(
                "The address can’t contain a user name or password. If a key is needed, enter it as a header.",
                "地址里不能带用户名或密码；需要密钥时请填写请求头。");
        }

        var header = string.IsNullOrWhiteSpace(draft.HeaderName) ? null : draft.HeaderName.Trim();
        if (problem is null && header is not null && !McpNames.IsHeaderName(header))
        {
            problem = new($"The header name “{header}” isn’t valid.", $"请求头名称“{header}”不合法。");
        }

        if (problem is null && header is not null && string.IsNullOrEmpty(draft.HeaderValue))
        {
            problem = new("Enter the header’s value.", "请填写请求头的值。");
        }

        if (problem is null && header is null && !string.IsNullOrEmpty(draft.HeaderValue))
        {
            problem = new("Enter the header’s name.", "请填写请求头的名称。");
        }

        return new McpAddPreview(problem, null, [], null, [], problem is null ? url : null, header);
    }

    public async Task<McpServerConfig> AddAsync(McpServerDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var preview = Preview(draft);
        if (!preview.CanAdd)
        {
            throw new ArgumentException(preview.Problem?.ToString(), nameof(draft));
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        McpServerConfig server;
        try
        {
            var all = Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false)).ToList();
            var env = draft.Kind == McpServerKind.Command ? draft.Environment ?? new Dictionary<string, string>() : new Dictionary<string, string>();
            var headerValue = draft.Kind == McpServerKind.Http ? draft.HeaderValue : null;
            string? reference = null;
            if (env.Count > 0 || !string.IsNullOrEmpty(headerValue))
            {
                reference = $"mcp/{draft.Id}/{Guid.CreateVersion7():N}";
                var secret = JsonSerializer.Serialize(new SecretsDto { Env = new Dictionary<string, string>(env), Header = headerValue }, Json);
                await credentials.WriteAsync(reference, secret, cancellationToken).ConfigureAwait(false);
            }

            server = new McpServerConfig(
                draft.Id,
                draft.Name.Trim(),
                McpNames.Slug(draft.Name, all.Select(s => s.Slug)),
                draft.Kind,
                preview.Command,
                draft.Kind == McpServerKind.Command ? [.. preview.Arguments] : [],
                preview.EnvironmentNames,
                preview.Url,
                preview.HeaderName,
                reference,
                []);
            all.Add(server);
            try
            {
                await SaveAsync(all, cancellationToken).ConfigureAwait(false);
            }
            catch when (reference is not null)
            {
                // Not stored, so nothing names the secrets just written and no cleanup or sweep would ever delete them (health
                // check P3-2).
                await retired.DeleteUnstoredAsync(reference).ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }

        Notify.All(Changed, this, logger);
        return server;
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        McpServerConfig? removed;
        try
        {
            var all = Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false)).ToList();
            removed = all.FirstOrDefault(s => s.Id == id);
            if (removed is null)
            {
                return false;
            }

            all.Remove(removed);
            await SaveAsync(all, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        var left = await retired.DeleteDroppedAsync(removed.Credential).ConfigureAwait(false);
        connector.DeleteWorkingDirectory(id);
        Notify.All(Changed, this, logger);
        return left;
    }

    public async Task<McpServerSecrets> ReadSecretsAsync(McpServerConfig server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (server.Credential is not { } reference)
        {
            return McpServerSecrets.None;
        }

        var text = await credentials.ReadAsync(reference, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(text))
        {
            throw new McpServerException(McpFailureKind.StartFailed, SecretsMissing);
        }

        var dto = JsonSerializer.Deserialize<SecretsDto>(text, Json) ?? new SecretsDto();
        return new McpServerSecrets(dto.Env ?? [], dto.Header);
    }

    public Task<McpToolSetting> EnableToolAsync(string serverId, McpToolInfo tool, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tool);
        return UpdateAsync(serverId, (all, server) =>
        {
            var taken = all.Where(s => s.Id != serverId).SelectMany(s => s.Tools)
                .Concat(server.Tools.Where(t => t.Name != tool.Name))
                .Select(t => t.ModelName)
                .Concat(BuiltInNames)
                .ToList();
            var existing = server.Tool(tool.Name);
            var setting = new McpToolSetting(
                tool.Name,
                existing?.ModelName is { } kept && !taken.Contains(kept, StringComparer.Ordinal) ? kept : McpNames.ToolName(server.Slug, tool.Name, taken),
                tool,
                tool.Hash(),
                tool.DefaultRisk,
                existing?.ChosenRisk);
            return (server with { Tools = [.. server.Tools.Where(t => t.Name != tool.Name), setting] }, setting);
        }, cancellationToken);
    }

    public Task DisableToolAsync(string serverId, string tool, CancellationToken cancellationToken) =>
        UpdateAsync(serverId, (_, server) => (server with { Tools = [.. server.Tools.Where(t => t.Name != tool)] }, true), cancellationToken);

    public Task SetRiskAsync(string serverId, string tool, ToolRisk? risk, CancellationToken cancellationToken) =>
        UpdateAsync(serverId, (_, server) =>
        {
            var setting = server.Tool(tool) ?? throw new InvalidOperationException($"Tool {tool} is not enabled.");
            return (server with { Tools = [.. server.Tools.Select(t => t.Name == tool ? t with { ChosenRisk = risk == t.DefaultRisk ? null : risk } : t)] }, true);
        }, cancellationToken);

    public async Task<IReadOnlyList<string>> ReconcileAsync(string serverId, IReadOnlyList<McpToolInfo> listed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listed);
        var byName = listed.GroupBy(t => t.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var changed = new List<string>();
        await UpdateAsync(serverId, (_, server) =>
        {
            var tools = server.Tools.Select(t =>
            {
                if (!t.Enabled)
                {
                    return t;
                }

                // Stored data: the reason is written in the language of this moment and stays so.
                var reason = !byName.TryGetValue(t.Name, out var now) ? Vanished.ToString()
                    : now.Hash() != t.Hash ? ChangedDefinition.ToString()
                    : null;
                if (reason is null)
                {
                    return t;
                }

                changed.Add(t.Name);
                return t with { Enabled = false, DisabledReason = reason };
            }).ToList();
            return (changed.Count == 0 ? server : server with { Tools = tools }, true);
        }, cancellationToken, notify: false).ConfigureAwait(false);
        if (changed.Count > 0)
        {
            Notify.All(Changed, this, logger);
        }

        return changed;
    }

    /// <summary>Names the built-in tools use; a third-party tool never gets one of them.</summary>
    private static readonly string[] BuiltInNames = [SearchAttachmentsTool.ToolName, SearchSummariesTool.ToolName, SearchConversationsTool.ToolName, WebSearchTool.ToolName, FetchPageTool.ToolName];

    private async Task<T> UpdateAsync<T>(string serverId, Func<IReadOnlyList<McpServerConfig>, McpServerConfig, (McpServerConfig Server, T Result)> change, CancellationToken cancellationToken, bool notify = true)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        T result;
        try
        {
            var all = Parse(await store.GetAsync(Key, cancellationToken).ConfigureAwait(false)).ToList();
            var index = all.FindIndex(s => s.Id == serverId);
            if (index < 0)
            {
                throw new InvalidOperationException(Removed.ToString());
            }

            (var updated, result) = change(all, all[index]);
            if (!ReferenceEquals(updated, all[index]))
            {
                all[index] = updated;
                await SaveAsync(all, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (notify)
        {
            Notify.All(Changed, this, logger);
        }

        return result;
    }

    private Task SaveAsync(IReadOnlyList<McpServerConfig> servers, CancellationToken cancellationToken) =>
        store.SetAsync(Key, JsonSerializer.Serialize(servers.Select(ServerDto.Of).ToList(), Json), cancellationToken);

    /// <summary>The stored list; an unreadable value is an empty list (nothing is offered from it).</summary>
    public static IReadOnlyList<McpServerConfig> Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return [];
        }

        try
        {
            return [.. (JsonSerializer.Deserialize<List<ServerDto>>(stored, Json) ?? []).Select(d => d.ToConfig())];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // The words the stored list names kinds and risks by, written out so that renaming a member never changes stored data
    // (health check 1.0, C2-1). An unknown word makes the list unreadable, as any other damage does.
    private static string NameOf(McpServerKind kind) => kind switch
    {
        McpServerKind.Command => "command",
        McpServerKind.Http => "http",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static McpServerKind ParseKind(string value) => value switch
    {
        "command" => McpServerKind.Command,
        "http" => McpServerKind.Http,
        _ => throw new JsonException($"Unknown server kind '{value}'."),
    };

    private static string NameOf(ToolRisk risk) => risk switch
    {
        ToolRisk.LocalRead => "localRead",
        ToolRisk.NetworkRead => "networkRead",
        ToolRisk.SideEffect => "sideEffect",
        _ => throw new ArgumentOutOfRangeException(nameof(risk)),
    };

    private static ToolRisk ParseRisk(string value) => value switch
    {
        "localRead" => ToolRisk.LocalRead,
        "networkRead" => ToolRisk.NetworkRead,
        "sideEffect" => ToolRisk.SideEffect,
        _ => throw new JsonException($"Unknown tool risk '{value}'."),
    };

    private sealed class SecretsDto
    {
        public Dictionary<string, string>? Env { get; set; }

        public string? Header { get; set; }
    }

    private sealed class ServerDto
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Slug { get; set; } = string.Empty;

        public string Kind { get; set; } = "command";

        public string? Command { get; set; }

        public List<string>? Arguments { get; set; }

        public List<string>? Environment { get; set; }

        public string? Url { get; set; }

        public string? Header { get; set; }

        public string? Credential { get; set; }

        public List<ToolDto>? Tools { get; set; }

        public static ServerDto Of(McpServerConfig s) => new()
        {
            Id = s.Id,
            Name = s.Name,
            Slug = s.Slug,
            Kind = NameOf(s.Kind),
            Command = s.Command,
            Arguments = [.. s.Arguments],
            Environment = [.. s.EnvironmentNames],
            Url = s.Url?.OriginalString,
            Header = s.HeaderName,
            Credential = s.Credential,
            Tools = [.. s.Tools.Select(ToolDto.Of)],
        };

        public McpServerConfig ToConfig() => new(
            Id,
            Name,
            Slug,
            ParseKind(Kind),
            Command,
            Arguments ?? [],
            Environment ?? [],
            Url is null ? null : new Uri(Url, UriKind.Absolute),
            Header,
            Credential,
            [.. (Tools ?? []).Select(t => t.ToSetting())]);
    }

    private sealed class ToolDto
    {
        public string Name { get; set; } = string.Empty;

        public string ModelName { get; set; } = string.Empty;

        public string? Title { get; set; }

        public string? Description { get; set; }

        public string Schema { get; set; } = "{}";

        public bool? ReadOnly { get; set; }

        public bool? Destructive { get; set; }

        public bool? Idempotent { get; set; }

        public bool? OpenWorld { get; set; }

        public string Hash { get; set; } = string.Empty;

        public string DefaultRisk { get; set; } = "sideEffect";

        public string? Risk { get; set; }

        public bool Enabled { get; set; } = true;

        public string? DisabledReason { get; set; }

        public static ToolDto Of(McpToolSetting t) => new()
        {
            Name = t.Name,
            ModelName = t.ModelName,
            Title = t.Definition.Title,
            Description = t.Definition.Description,
            Schema = t.Definition.InputSchema,
            ReadOnly = t.Definition.ReadOnlyHint,
            Destructive = t.Definition.DestructiveHint,
            Idempotent = t.Definition.IdempotentHint,
            OpenWorld = t.Definition.OpenWorldHint,
            Hash = t.Hash,
            DefaultRisk = NameOf(t.DefaultRisk),
            Risk = t.ChosenRisk is { } chosen ? NameOf(chosen) : null,
            Enabled = t.Enabled,
            DisabledReason = t.DisabledReason,
        };

        public McpToolSetting ToSetting() => new(
            Name,
            ModelName,
            new McpToolInfo(Name, Title, Description, Schema, ReadOnly, Destructive, Idempotent, OpenWorld),
            Hash,
            ParseRisk(DefaultRisk),
            Risk is null ? null : ParseRisk(Risk),
            Enabled,
            DisabledReason);
    }
}
