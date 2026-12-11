using Mindweave.Application.Ai;
using Mindweave.Core.Context;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Conversations;

/// <summary>
/// Local finding 1 (local servers review, 2026-12-10): a reasoning model can spend a request's whole output limit on
/// reasoning and come back cut off with no text. Qwen3.5-4B on llama.cpp and LM Studio did so for every title at 1,024
/// tokens and for half the context summaries. A request of the app's own (<see cref="ChatRequest.ForBackgroundWork"/>)
/// to a server on this computer that ends so is asked once more with more room; an answer and a summary are never
/// changed. A service elsewhere is as before: it may bill each request, and the user did not ask for a second one (V05,
/// the owner's answer of 2026-12-11).
/// </summary>
internal static class ReasoningRoom
{
    /// <summary>How much more the second request may ask for than the first.</summary>
    internal const int Factor = 4;

    /// <summary>The reason a request ended with nothing but reasoning, cut off at its limit.</summary>
    internal static string Problem => T(
        "The model spent its whole output limit on reasoning and wrote nothing; nothing was saved.",
        "模型把输出上限全部用于思考，没有写出内容，未保存。");

    /// <summary>
    /// Whether a reply was cut off at its output limit (not filtered) with reasoning and no usable text: reasoning came in
    /// its own field, or the text held only an unfinished inline <c>&lt;think&gt;</c> block.
    /// </summary>
    internal static bool SpentOnReasoning(ChatStreamEvent.Completed? completed, bool reasoned, string text, string output) =>
        completed is { Truncated: true, Filtered: false } && output.Length == 0 && (reasoned || !string.IsNullOrWhiteSpace(text));

    /// <summary>
    /// The request again with a larger output limit: <see cref="Factor"/> times its limit and at least the
    /// <see cref="ContextCompressor.SummaryOutputTokens"/> the summaries keep for reasoning models, within what the window
    /// leaves beside the request's input. Null when the request is not background work, goes to a service elsewhere
    /// (<see cref="Models.ServiceAddress.IsOnThisMachine"/>), has no limit, or the window leaves no more room than it had.
    /// For a caller that asks once more in any case (compression, digests): for a service elsewhere it asks with the room
    /// it had.
    /// </summary>
    internal static ChatRequest? WithMoreRoom(ChatRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.ForBackgroundWork || !Models.ServiceAddress.IsOnThisMachine(request.Model.BaseUrl) || request.Model.MaxOutputTokens is not { } limit)
        {
            return null;
        }

        var budget = ContextBudget.For(request.Model with { MaxOutputTokens = null });
        var room = budget.Capacity - budget.Margin - budget.Predict(ChatTurns.Estimate(request));
        var larger = (int)Math.Min(room, Math.Max((long)limit * Factor, ContextCompressor.SummaryOutputTokens));
        return larger > limit ? request with { Model = request.Model with { MaxOutputTokens = larger } } : null;
    }

    /// <summary>
    /// <see cref="WithMoreRoom"/> for a request sent only for the room: null unless the window leaves at least twice what
    /// the first had. Reasoning that used up the first limit would use up a little more the same way: in a 4,096 window a
    /// title was asked again with 1,068 against its 1,024 (review of V05, 2026-12-11).
    /// </summary>
    internal static ChatRequest? WorthAnotherRequest(ChatRequest request) =>
        WithMoreRoom(request) is { } larger && larger.Model.MaxOutputTokens >= 2L * request.Model.MaxOutputTokens ? larger : null;
}
