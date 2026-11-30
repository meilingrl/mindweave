using System.Globalization;
using Mindweave.Core.Models;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Several model connections and the current model (requirements v0.34 §10.11.2; design ask-anywhere.md).
public static partial class UiText
{
    public static string ProviderAnthropic => T("Anthropic (Claude)", "Anthropic（Claude）");
    public static string ProtocolLabel => T("Protocol", "协议");
    public static string ProtocolHint => T(
        "Messages is Anthropic’s own protocol: with it Claude shows its reasoning and reuses cached input. Responses is OpenAI’s newer protocol; Mindweave sends the whole conversation each time and keeps nothing on the service. Chat Completions is the compatible one most services speak.",
        "Messages 是 Anthropic 自己的协议，用它时 Claude 会显示推理，也能复用缓存的输入；Responses 是 OpenAI 较新的协议，Mindweave 每次发送完整对话，不在服务上保存任何内容；Chat Completions 是大多数服务都支持的兼容协议。");
    public static string AddConnection => T("Add connection", "添加连接");
    public static string AddModel => T("Add model", "添加模型");
    public static string UseModel => T("Use", "使用");
    public static string UseModelTip(string model) => T($"Make {model} the current model for new questions", $"把 {model} 设为新提问的当前模型");
    public static string CurrentModelBadge => T("Current", "当前");
    public static string EditModel => T("Edit", "编辑");
    public static string EditModelName(string model) => T($"Edit {model}", $"编辑 {model}");
    public static string RemoveConnection => T("Remove connection", "移除连接");
    public static string RemoveModel => T("Remove model", "移除模型");
    public static string ConnectionsListName => T("Saved connections", "已保存的连接");

    /// <summary>What goes where (requirements §10.11.2, item 10).</summary>
    public static string ModelRolesHint => T(
        "Questions go to the connection of the current model, which you choose beside the input box or with Use here. Background work goes to the connection of its own model, chosen below.",
        "提问发送到当前模型所在的连接，当前模型在输入框旁选择，也可以在这里点“使用”。后台任务发送到它自己的模型所在的连接，在下方选择。");

    /// <summary>The heading over the form: what it edits.</summary>
    public static string NewConnectionHeading => T("New connection", "新连接");
    public static string NewModelHeading(string connection) => T($"New model on {connection}", $"为“{connection}”添加模型");
    public static string EditingHeading(string connection, string model) => $"{connection} › {model}";

    /// <summary>A model's capabilities in a few words, under its name in the list.</summary>
    public static string CapabilitySummary(ModelCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var parts = new List<string>();
        if (capabilities.ToolCalls)
        {
            parts.Add(T("tools", "工具"));
        }

        if (capabilities.ImageInput)
        {
            parts.Add(T("images", "图片"));
        }

        if (capabilities.ReasoningOutput)
        {
            parts.Add(T("reasoning", "推理"));
        }

        if (capabilities.ContextWindowTokens is { } window)
        {
            parts.Add(T($"{CompactTokens(window)} context", $"上下文 {CompactTokens(window)}"));
        }

        return parts.Count == 0 ? T("text only", "仅文字") : string.Join(" · ", parts);
    }

    public static string ProtocolName(ChatProtocol protocol) => protocol switch
    {
        ChatProtocol.ChatCompletions => "Chat Completions",
        ChatProtocol.Messages => "Messages",
        ChatProtocol.Responses => "Responses",
        _ => protocol.ToString(),
    };

    /// <summary>The picker's tooltip: which model and where the next question goes.</summary>
    public static string ModelPickerTip(string connection, string host) => T(
        $"Current model. Questions go to {connection} ({host}).",
        $"当前模型。提问发送到 {connection}（{host}）。");
    public static string ModelPickerName(string? model) => T($"Current model: {model}", $"当前模型：{model}");

    /// <summary>Under an answer: the model that wrote it; the tooltip names the connection, or says it was removed.</summary>
    public static string AnsweredByTip(string model, string? connection, string host) => connection is null
        ? T($"Answered by {model} at {host}; that connection has been removed.", $"由 {model} 回答（{host}），这个连接已移除。")
        : T($"Answered by {model} on {connection} ({host}).", $"由 {connection}（{host}）的 {model} 回答。");

    public static string RemoveConnectionQuestion(string connection, int models) => T(
        $"Remove “{connection}” and its {Plural(models, "model", "models")}? Its key is deleted from the system’s key store. Answers keep the name of the model that wrote them.",
        string.Format(CultureInfo.CurrentCulture, "移除“{0}”及其 {1} 个模型？它的密钥会从系统的密钥存储中删除。已有的回答仍保留写下它们的模型名称。", connection, models));
    public static string RemoveModelQuestion(string model) => T(
        $"Remove the model {model} from this connection? Answers keep the name of the model that wrote them.",
        $"从这个连接中移除模型 {model}？已有的回答仍保留写下它们的模型名称。");
    public static string ConfirmRemove => T("Remove", "移除");
    public static string ConnectionKeyInUse(int count) => T(
        Plural(count, "request is", "requests are") + " using this connection’s key. Removing the connection stops " + (count == 1 ? "it" : "them") + "; what has arrived is kept.",
        string.Format(CultureInfo.CurrentCulture, "有 {0} 个请求正在使用这个连接的密钥。移除会停止它们，已收到的内容保留。", count));
    public static string ConnectionHoldsCurrentModel => T(
        "This connection holds the current model. Choose another model first, beside the input box or with Use in the list.",
        "当前模型在这个连接里。请先选择另一个模型（在输入框旁，或在列表中点“使用”）。");
    public static string ModelIsCurrent => T(
        "This is the current model. Choose another model first, beside the input box or with Use in the list.",
        "这是当前模型。请先选择另一个模型（在输入框旁，或在列表中点“使用”）。");
    public static string ConnectionRemoved => T("Connection removed.", "连接已移除。");
    public static string ModelRemoved => T("Model removed.", "模型已移除。");
    public static string ModelSaved => T(
        "Saved. It is listed beside the input box; the current model is unchanged.",
        "已保存，可在输入框旁选用；当前模型没有改变。");

    // A server on this machine and the model for background work (requirements §10.11.2, items 3, 5 and 10).
    public static string KeyNotNeededPlaceholder => T("Not needed for a server on this computer", "本机服务无需密钥");
    public static string AddLocalServer => T("Add a server on this computer", "添加本机模型服务");
    public static string LocalServerHint => T(
        "Answers from a model on this computer stay on this computer. Mindweave doesn’t install or start the server, and doesn’t download models.",
        "本机模型的回答不离开这台电脑。Mindweave 不安装、不启动服务，也不下载模型。");
    public static string LocalServerHowTo => T("How to set up Ollama", "如何安装 Ollama");
    public static string BackgroundModelLabel => T("Background work", "后台任务");
    public static string BackgroundModelSame => T("Same as the current model", "与当前模型相同");
    public static string BackgroundModelHint => T(
        "Titles, names, compressing long conversations, attachment digests, recommended questions and link suggestions go to this model’s connection. Summaries use the current model. A weaker model gives weaker titles and suggestions.",
        "标题、名称、长对话的压缩、附件摘要、推荐问题与关联建议发送到这个模型所在的连接；总结使用当前模型。较弱的模型给出的标题和建议也较弱。");
    public static string BackgroundModelSaveFailed => T("The model for background work couldn’t be saved.", "后台任务的模型未能保存。");
    public static string BackgroundModelEntry(string connection, string model) => $"{model} · {connection}";
    public static string LocalDetailsRead(ModelCapabilities capabilities) => T(
        $"Read from the server: {CapabilitySummary(capabilities)}.",
        $"已从服务读取：{CapabilitySummary(capabilities)}。");

    // Prompt caching, step 3 (requirements §10.11.4, item 3): how long a Messages connection's cache is kept.
    public static string CacheLifetimeLabel => T("Prompt cache", "提示缓存");
    public static string CacheLifetimeName(CacheLifetime lifetime) => lifetime switch
    {
        CacheLifetime.FiveMinutes => T("5 minutes", "5 分钟"),
        CacheLifetime.Off => T("Off", "关闭"),
        _ => T("1 hour", "1 小时"),
    };
    public static string CacheLifetimeHint => T(
        "The service keeps the start of each request for this long, so a later question or branch reads it at about a tenth of the input price. Writing it costs more than plain input: about 1.25 times for 5 minutes, 2 times for an hour. Mindweave sends nothing just to keep it.",
        "服务把每次请求的开头保留这么久，之后的提问或分支读取它时，大约只按输入价格的十分之一计费。写入比普通输入贵：保留 5 分钟约 1.25 倍，保留 1 小时约 2 倍。Mindweave 不会为保留缓存额外发送请求。");
}
