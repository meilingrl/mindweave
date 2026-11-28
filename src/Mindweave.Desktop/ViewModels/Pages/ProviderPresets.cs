namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// A well-known OpenAI-compatible Chat Completions service the settings page can fill in. Only the base address
/// (the part before <c>/chat/completions</c>) is filled: model names change too often to guess, and the fetched list
/// shows them. <see cref="BaseUrl"/> is null for "custom", which keeps whatever address is typed.
/// The name and key hint are read each time they are shown, so they follow the interface language after a switch.
/// </summary>
public sealed record ProviderPreset(Func<string> NameOf, string? BaseUrl, Func<string>? KeyPlaceholderOf = null, params string[] Aliases)
{
    /// <summary>The protocol the preset's service is used with (requirements §10.11.2, item 1).</summary>
    public Mindweave.Core.Models.ChatProtocol Protocol { get; init; } = Mindweave.Core.Models.ChatProtocol.ChatCompletions;

    public string Name => NameOf();

    public string? KeyPlaceholder => KeyPlaceholderOf?.Invoke();

    public bool IsCustom => BaseUrl is null;

    public override string ToString() => Name;
}

/// <summary>
/// The preset list. Provider names live only in the desktop project: Core and Application decide by declared
/// capability, never by vendor (E4, <c>SeamTests</c>). Each address is the provider's documented OpenAI-compatible base.
/// </summary>
public static class ProviderPresets
{
    public static ProviderPreset DeepSeek { get; } = new(() => "DeepSeek", "https://api.deepseek.com", null, "https://api.deepseek.com/v1");

    public static ProviderPreset OpenAI { get; } = new(() => "OpenAI", "https://api.openai.com/v1");

    /// <summary>Anthropic's own service in its Messages protocol, where reasoning and prompt caching work (design ask-anywhere.md).</summary>
    public static ProviderPreset Anthropic { get; } = new(() => UiText.ProviderAnthropic, "https://api.anthropic.com/v1") { Protocol = Mindweave.Core.Models.ChatProtocol.Messages };

    public static ProviderPreset DashScope { get; } = new(() => UiText.ProviderDashScope, "https://dashscope.aliyuncs.com/compatible-mode/v1");

    public static ProviderPreset Moonshot { get; } = new(() => UiText.ProviderMoonshot, "https://api.moonshot.cn/v1");

    public static ProviderPreset Zhipu { get; } = new(() => UiText.ProviderZhipu, "https://open.bigmodel.cn/api/paas/v4");

    public static ProviderPreset OpenRouter { get; } = new(() => "OpenRouter", "https://openrouter.ai/api/v1");

    public static ProviderPreset SiliconFlow { get; } = new(() => UiText.ProviderSiliconFlow, "https://api.siliconflow.cn/v1");

    /// <summary>
    /// The ready entry for a model server on this machine (requirements §10.11.2, item 5): Ollama's address, no key. Mindweave
    /// neither installs nor starts it; the settings link to how.
    /// </summary>
    public static ProviderPreset Ollama { get; } = new(() => UiText.ProviderOllama, "http://localhost:11434/v1", null, "http://127.0.0.1:11434/v1");

    public static ProviderPreset Custom { get; } = new(() => UiText.ProviderCustom, null);

    public static IReadOnlyList<ProviderPreset> All { get; } =
        [DeepSeek, OpenAI, Anthropic, DashScope, Moonshot, Zhipu, OpenRouter, SiliconFlow, Ollama, Custom];

    /// <summary>The preset whose address (or an alias) is <paramref name="baseUrl"/>, ignoring case of scheme and host and a trailing slash.</summary>
    public static ProviderPreset? Match(string? baseUrl)
    {
        var key = Normalize(baseUrl);
        if (key is null)
        {
            return null;
        }

        return All.FirstOrDefault(p => p.BaseUrl is { } url && (Normalize(url) == key || p.Aliases.Any(a => Normalize(a) == key)));
    }

    private static string? Normalize(string? url)
    {
        if (!Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        // Scheme and host come back lower-case from Uri; the path is compared as typed.
        return $"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath.TrimEnd('/')}";
    }
}
