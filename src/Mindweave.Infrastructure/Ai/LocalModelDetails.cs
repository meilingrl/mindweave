using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Mindweave.Application.Ai;
using Mindweave.Core.Models;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// Reads what a model server on this machine says about a model (requirements §10.11.2, item 5; architecture §7.5: part of
/// listing its models). Two servers tell it today, each in its own native interface beside the compatible one:
/// <list type="bullet">
/// <item>Ollama: <c>POST /api/show</c> gives <c>capabilities</c> (<c>tools</c>, <c>vision</c>, <c>thinking</c>) and, in its
/// <c>parameters</c>, the <c>num_ctx</c> the model runs with. Without one, Ollama runs a model with its own default context,
/// well below the model's trained length; that default is taken (<see cref="OllamaDefaultContext"/>), so long conversations are
/// compressed instead of being cut short by the server without a word.</item>
/// <item>LM Studio: <c>GET /api/v0/models/{id}</c> gives <c>type</c> (<c>vlm</c> sees images), <c>capabilities</c>
/// (<c>tool_use</c>) and the loaded or the largest context.</item>
/// </list>
/// Anything else, or a server that does not answer, tells nothing; the user declares it. Provider names stay in
/// Infrastructure (SeamTests).
/// </summary>
internal static class LocalModelDetails
{
    /// <summary>The context Ollama gives a model whose own settings name none (its documented default).</summary>
    internal const int OllamaDefaultContext = 4_096;

    public static async Task<ModelDetails?> ReadAsync(HttpClient http, string baseUrl, string apiKey, string model, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || !uri.IsLoopback || model.Length == 0)
        {
            return null;
        }

        var root = new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            return await OllamaAsync(http, root, apiKey, model, limit.Token).ConfigureAwait(false)
                   ?? await LmStudioAsync(http, root, apiKey, model, limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static async Task<ModelDetails?> OllamaAsync(HttpClient http, Uri root, string apiKey, string model, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(root, "api/show")) { Content = JsonContent.Create(new { model }) };
        Authorize(request, apiKey);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)) is not JsonObject body
            || body["capabilities"] is not JsonArray named)
        {
            return null;
        }

        var said = named.Select(n => n?.GetValue<string>()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var context = NumCtx(body["parameters"]?.GetValue<string>()) ?? OllamaDefaultContext;
        if (body["model_info"] is JsonObject info
            && info.FirstOrDefault(p => p.Key.EndsWith(".context_length", StringComparison.Ordinal)).Value is JsonValue trained
            && trained.TryGetValue<long>(out var most) && most > 0)
        {
            context = (int)Math.Min(context, most);
        }

        return new ModelDetails(Capabilities(tools: said.Contains("tools"), images: said.Contains("vision"), reasoning: said.Contains("thinking")), context);
    }

    /// <summary>The <c>num_ctx</c> line of a model's parameters, as Ollama prints them ("num_ctx    8192").</summary>
    private static int? NumCtx(string? parameters) =>
        (parameters ?? string.Empty).Split('\n')
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2 && parts[0] == "num_ctx")
            .Select(parts => int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : (int?)null)
            .FirstOrDefault();

    private static async Task<ModelDetails?> LmStudioAsync(HttpClient http, Uri root, string apiKey, string model, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, "api/v0/models/" + Uri.EscapeDataString(model)));
        Authorize(request, apiKey);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)) is not JsonObject body
            || body["type"]?.GetValue<string>() is not { } type)
        {
            return null;
        }

        var said = (body["capabilities"] as JsonArray)?.Select(n => n?.GetValue<string>()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var context = (body["loaded_context_length"] ?? body["max_context_length"]) is JsonValue value && value.TryGetValue<int>(out var n) && n > 0 ? n : (int?)null;
        return new ModelDetails(Capabilities(tools: said.Contains("tool_use"), images: type == "vlm", reasoning: false), context);
    }

    private static ModelCapabilities Capabilities(bool tools, bool images, bool reasoning) =>
        ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = tools, ImageInput = images, ReasoningOutput = reasoning };

    private static void Authorize(HttpRequestMessage request, string apiKey)
    {
        if (apiKey.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }
}
