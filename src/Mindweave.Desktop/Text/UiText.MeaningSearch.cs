using System.Globalization;
using Mindweave.Application.MeaningSearch;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Desktop.Text;

// Search by meaning (requirements v0.34 §10.11.3; design ask-anywhere.md §7, D2): the model kind, the setting and the index.
public static partial class UiText
{
    public static string ModelKindLabel => T("Kind", "类型");
    public static string ChatModelKind => T("Chat model", "对话模型");
    public static string EmbeddingModelKind => T("Embedding model", "向量模型");
    public static string ModelKindHint => T(
        "An embedding model turns text into vectors for search by meaning; it never answers questions. The kind can’t be changed once the model is saved.",
        "向量模型把文字转成向量，用于语义检索，不回答问题。模型保存后类型不能再改。");

    /// <summary>Under an embedding model's name in the list, in place of its capabilities.</summary>
    public static string EmbeddingModelSummary => T("embedding model", "向量模型");
    public static string EmbeddingModelSaved => T(
        "Saved. To use it, choose it under Search by meaning on this page.",
        "已保存。要使用它，请在本页的“语义检索”中选择它。");

    public static string MeaningSearchLabel => T("Search by meaning", "语义检索");
    public static string MeaningSearchOff => T("Off: by keyword only", "关闭：只按关键词");
    public static string MeaningSearchHint => T(
        "With an embedding model, searching summaries, conversations and attachments also finds what matches in meaning, not only in words. Choose one that handles both Chinese and English; add it with Add model, as an embedding model.",
        "选了向量模型后，检索总结、会话和附件时也会找出意思相近、用词不同的内容。请选择能同时处理中文和英文的模型；用“添加模型”添加，类型选“向量模型”。");
    /// <summary>
    /// A stored model for search by meaning on a Messages connection (requirements §10.11.3, item 1): shown as what is stored,
    /// marked, since search by meaning fails with it. Settings no longer offer such a model.
    /// </summary>
    public static string MeaningSearchOnMessages(string connection, string model) => T(
        $"{BackgroundModelEntry(connection, model)} (the Messages protocol has no embeddings)",
        $"{BackgroundModelEntry(connection, model)}（Messages 协议没有向量接口）");

    /// <summary>On the embedding kind in the model form, while the connection speaks Messages.</summary>
    public static string EmbeddingKindOnMessages => T(
        "The Messages protocol has no embeddings. Add an embedding model on a connection that speaks Chat Completions or Responses.",
        "Messages 协议没有向量接口。请在使用 Chat Completions 或 Responses 协议的连接上添加向量模型。");

    /// <summary>On Messages in a connection's protocol picker, while the connection holds an embedding model.</summary>
    public static string MessagesOnEmbeddingConnection => T(
        "This connection holds an embedding model, and the Messages protocol has no embeddings. To use Messages, remove the embedding model first, or add another connection.",
        "这个连接上有向量模型，而 Messages 协议没有向量接口。要使用 Messages，请先移除向量模型，或添加另一个连接。");

    public static string MeaningSearchSaveFailed => T("The model for search by meaning couldn’t be saved.", "语义检索的模型未能保存。");

    /// <summary>
    /// What turning it on with a model elsewhere sends, asked before anything is sent (requirements §10.11.3, items 2 and 3):
    /// everything the index holds, which is summaries, conversations and attachments.
    /// </summary>
    public static string MeaningSearchConsent(string connection, string host, long characters) => T(
        $"{connection} ({host}) is not on this computer. To build the index, the text of all summaries, conversations and attachments in every workspace, about {Characters(characters)}, is sent there once. After that, each new piece of content and the words of each search are sent there.",
        $"{connection}（{host}）不在这台电脑上。建立索引时，所有工作区的总结、会话和附件的文字（约 {Characters(characters)}）会发送到那里一次；之后发送每段新内容和每次检索的词。");
    public static string MeaningSearchTurnOn => T("Turn on", "开启");
    public static string MeaningSearchKeepOff => T("Cancel", "取消");

    /// <summary>
    /// Before a save moves the connection of the model for search by meaning to another service elsewhere (requirements
    /// §10.11.3, item 2; health check P8-3): the statement for the new address.
    /// </summary>
    public static string MeaningSearchMoveConsent(string model, string connection, string host, long characters) =>
        T($"Search by meaning uses {model} on this connection. ", $"语义检索使用这个连接上的 {model}。") + MeaningSearchConsent(connection, host, characters);
    public static string SaveKeepingMeaningSearch => T("Save and keep it on", "保存并保持开启");
    public static string SaveTurningMeaningSearchOff => T("Save and turn it off", "保存并关闭语义检索");

    /// <summary>After a save that moved the model for search by meaning to <paramref name="host"/> without the user's yes.</summary>
    public static string MeaningSearchTurnedOff(string host) => T(
        $"Saved. Search by meaning is off, since its model is now at {host}, not on this computer. To turn it on there, choose it again under Search by meaning on this page.",
        $"已保存。语义检索已关闭，因为它的模型现在在 {host}，不在这台电脑上。要在那里开启，请在本页的“语义检索”中再次选择它。");

    /// <summary>The index's state under the setting.</summary>
    public static string? MeaningIndexStatus(MeaningIndexState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var progress = T(
            string.Create(CultureInfo.InvariantCulture, $"{state.Done:N0} of {state.Total:N0} pieces"),
            string.Create(CultureInfo.InvariantCulture, $"{state.Done:N0} / {state.Total:N0} 段"));

        // Content whose text the service refused (health check P8-5): set aside until the next start, found by keyword.
        var setAside = state.SetAside > 0
            ? T(
                string.Create(CultureInfo.InvariantCulture, $" The service refused {state.SetAside:N0} of them; until Mindweave starts again they are found by keyword only."),
                string.Create(CultureInfo.InvariantCulture, $"其中 {state.SetAside:N0} 段服务不接受；在 Mindweave 下次启动前，它们只按关键词查找。"))
            : string.Empty;
        return state.Phase switch
        {
            MeaningIndexPhase.Building => T($"Building the index: {progress}.", $"正在建立索引：{progress}。") + setAside,
            MeaningIndexPhase.Waiting => T(
                $"The service asked to slow down; building waits and goes on by itself. {progress}.",
                $"服务要求放慢，建立索引会等待后自动继续。{progress}。") + setAside,
            MeaningIndexPhase.Paused => T(
                $"Building paused: {(state.Error is { } e ? ErrorKind(e) : "unknown error")}. It goes on by itself later; until then search uses what is indexed, and keywords for the rest. {progress}.",
                $"建立索引已暂停：{(state.Error is { } c ? ErrorKind(c) : "未知错误")}。稍后会自动继续；在此之前，检索使用已建立的部分，其余按关键词。{progress}。") + setAside,
            MeaningIndexPhase.Ready when state.SetAside > 0 => T(
                $"The index is ready: {progress}.{setAside} New content is added once it is saved.",
                $"索引已就绪：{progress}。{setAside}新内容保存后会加入。"),
            MeaningIndexPhase.Ready => T(
                string.Create(CultureInfo.InvariantCulture, $"The index is ready: {state.Total:N0} pieces. New content is added once it is saved."),
                string.Create(CultureInfo.InvariantCulture, $"索引已就绪：共 {state.Total:N0} 段。新内容保存后会加入。")),
            _ => null,
        };
    }

    private static string Characters(long count) => count >= 1_000_000
        ? T(string.Create(CultureInfo.InvariantCulture, $"{count / 1_000_000.0:0.#} million characters"), string.Create(CultureInfo.InvariantCulture, $"{count / 10_000.0:0} 万字"))
        : count >= 10_000
            ? T(string.Create(CultureInfo.InvariantCulture, $"{count:N0} characters"), string.Create(CultureInfo.InvariantCulture, $"{count / 10_000.0:0.#} 万字"))
            : T(string.Create(CultureInfo.InvariantCulture, $"{count:N0} characters"), string.Create(CultureInfo.InvariantCulture, $"{count:N0} 字"));

    // The user's search (requirements §10.11.3, item 6; prototypes/passage-search, direction A).
    public static string FindTitlesAndPassagesWatermark => T("Find titles and passages", "查找标题与内容");
    public static string SearchTitlesHeading => T("Titles", "标题");
    public static string SearchPassagesHeading => T("Passages", "段落");
    public static string NoTitleMatches => T("No title matches.", "没有匹配的标题。");
    public static string PressEnterForPassages => T("Press Enter to find passages too.", "按回车，在内容中查找段落。");
    public static string SearchingByMeaning => T("Searching by meaning…", "正在按语义查找…");
    public static string NoPassagesFound => T("No passages found.", "没有找到段落。");
    public static string FoundByKeywordAndMeaning => T("Found by keyword and meaning.", "按关键词与语义找到。");
    public static string MeaningUnavailableKeywordOnly => T(
        "Search by meaning was not available; these were found by keyword.",
        "语义检索不可用，以上按关键词找到。");

    /// <summary>Where a passage is: "火箭号速度 · 回答".</summary>
    public static string PassagePlace(string name, PassageKind kind) => $"{name} · {kind switch
    {
        PassageKind.Question => T("Question", "提问"),
        PassageKind.Answer => T("Answer", "回答"),
        PassageKind.Summary => T("Summary", "总结"),
        _ => T("Attachment", "附件"),
    }}";
}
