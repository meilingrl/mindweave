using System.Text;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Ai;
using Mindweave.Application.Diagnostics;
using Mindweave.Application.Languages;
using Mindweave.Application.Prompts;
using Mindweave.Application.Storage;
using Mindweave.Core.Branches;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Models;
using static Mindweave.Application.Languages.Bilingual;

namespace Mindweave.Application.Conversations;

/// <summary>What an answer request finally sends, and which stored summaries it used.</summary>
public sealed record PreparedContext(IReadOnlyList<ChatTurn> Turns, IReadOnlyList<Guid> SummaryIds);

/// <summary>Summarizing older context failed; the answer fails and can be retried. The message is safe to show.</summary>
public sealed class ContextCompressionException : Exception
{
    public ContextCompressionException()
    {
    }

    public ContextCompressionException(string message)
        : base(message)
    {
    }

    public ContextCompressionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Turns a <see cref="ContextPlan"/> into the turns of an answer request (architecture §6.1–6.3). Runs inside the
/// answer task's own slot, before the answer request: stored summaries are reused, missing ones are written from
/// the original messages (never from stored summaries; a run too large for one request is summarized in pieces and merged) with the task's frozen model and key. Every summary request
/// is traced under the answer task.
/// </summary>
public sealed partial class ContextCompressor(IContextSummaryStore summaries, IChatClient client, IClock clock, ILogger<ContextCompressor> logger)
{
    /// <summary>
    /// Room for reasoning models, which spend part of the output limit before writing anything. With 4,096 a real
    /// reasoning model replaying the same summary request reasoned 718–4,096 tokens: 2 of 8 runs hit the limit, one
    /// with no text and one cut off after 179 characters (development findings, 2026-10-27).
    /// </summary>
    public const int SummaryOutputTokens = 16_384;

    /// <summary>The least output a chunk summary asks for, however full the window already is (600 characters or 400 words of summary, and some reasoning).</summary>
    public const int MinimumSummaryOutputTokens = 2_048;

    /// <summary>Input a background summary request keeps beside the full output allowance; a smaller window splits evenly.</summary>
    public const int BackgroundInputFloor = 4_000;

    /// <summary>A run that leaves its summary this much output or more is never cut into pieces.</summary>
    public const int RunOutputCeiling = 8_192;

    /// <summary>The least input a piece holds, however small the window.</summary>
    private const int MinimumPieceTokens = 1_000;

    /// <summary>A summary that comes back cut off or empty is requested again once, within the same answer task.</summary>
    public const int SummaryAttempts = 2;

    private static string FilteredProblem => T("stopped by the service's content moderation", "被服务的内容审核中止");

    public static PreparedContext Unsummarized(ContextPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new PreparedContext([.. plan.RawItems.Select(Turn)], []);
    }

    /// <param name="admit">Asked before each summarizing request; when it refuses, nothing more is sent.</param>
    /// <param name="materials">The attachments' material per message (architecture §15.4), put before that message's text.</param>
    internal async Task<PreparedContext> PrepareAsync(
        GenerationTaskRecord task,
        ContextPlan plan,
        ContextBudget budget,
        string apiKey,
        Func<AiRequestRecord, Task> record,
        CancellationToken stop,
        Func<bool>? admit = null,
        IReadOnlyDictionary<MessageId, TurnMaterials>? materials = null,
        RequestAttribution? attribution = null)
    {
        materials ??= new Dictionary<MessageId, TurnMaterials>();
        var known = (await summaries.ListAsync([.. plan.Summaries.Select(c => c.Key.Conversation)], CancellationToken.None).ConfigureAwait(false))
            .ToDictionary(s => s.Key);
        var used = new Dictionary<SummaryKey, ContextSummary>();
        foreach (var chunk in plan.Summaries)
        {
            if (!known.TryGetValue(chunk.Key, out var summary))
            {
                if (admit is not null && !admit())
                {
                    throw new StorageAdmissionRefusedException();
                }

                var text = await SummarizeAsync(task, chunk, apiKey, record, attribution, stop).ConfigureAwait(false);
                summary = await summaries.AddAsync(new ContextSummary(Guid.CreateVersion7(), chunk.Key, task.Model.Model, text, clock.UtcNow), CancellationToken.None).ConfigureAwait(false);
            }

            used[chunk.Key] = summary;
        }

        var phrases = ModelPhrases.Current;
        var turns = plan.Parts.Select(part => part switch
        {
            RawPart raw => Turn(raw.Item, materials),
            SummaryPart s => new ChatTurn(ChatRole.System, WithMaterials(ContextPlanner.SummaryMessage(s.Chunk.Key, used[s.Chunk.Key].Text, phrases), s.Chunk.Items, materials)),
            _ => throw new InvalidOperationException("Unknown context part."),
        }).ToArray();

        // Summaries were budgeted at an assumed size; a much longer one may still not fit. The margin absorbs small
        // overruns, but the output reserve is never given up.
        var estimate = ChatTurns.Estimate(turns);
        if (!budget.Fits(estimate))
        {
            throw new ContextCompressionException(T(
                $"After compression the context is about {budget.Predict(estimate)} tokens, still more than the model can take.",
                $"压缩后的上下文约 {budget.Predict(estimate)} token，仍超出模型可用容量。"));
        }

        return new PreparedContext(turns, [.. used.Values.Select(s => s.Id).Distinct()]);
    }

    /// <summary>The sizes of the stored summaries of these conversations, for planning again.</summary>
    internal async Task<Func<SummaryKey, int?>> KnownSummaryTokensAsync(IReadOnlyList<ConversationId> conversations)
    {
        var stored = await summaries.ListAsync(conversations, CancellationToken.None).ConfigureAwait(false);
        var known = stored.ToDictionary(s => s.Key, s => ContextPlanner.SummaryTokens(s.Key, s.Text, ModelPhrases.Current));
        return key => known.TryGetValue(key, out var tokens) ? tokens : null;
    }

    /// <summary>Records which summaries the task sent. Diagnostic and for the "compressed" notice: a failed write is only logged.</summary>
    internal async Task RecordTaskInputAsync(GenerationTaskId task, IReadOnlyList<Guid> ids)
    {
        try
        {
            await summaries.RecordTaskInputAsync(task, ids, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Losing the record must not fail an answer whose context is ready.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogInputNotRecorded(logger, ex, task);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Summary inputs of task {TaskId} were not recorded")]
    private static partial void LogInputNotRecorded(ILogger logger, Exception exception, GenerationTaskId taskId);

    private static ChatTurn Turn(ContextItem item) =>
        new(item.Message.Role == MessageRole.User ? ChatRole.User : ChatRole.Assistant, item.Text);

    /// <summary>A question with attachments: their material first, then the question; images as parts of the same turn.</summary>
    private static ChatTurn Turn(ContextItem item, IReadOnlyDictionary<MessageId, TurnMaterials> materials) =>
        item.Message.Role == MessageRole.User && materials.TryGetValue(item.Message.Id, out var m)
            ? new ChatTurn(ChatRole.User, m.Text + "\n\n" + item.Text, m.Images.Count > 0 ? m.Images : null)
            : Turn(item);

    /// <summary>Attachments of messages a summary stands in for still go out (as text; their images only as their names).</summary>
    private static string WithMaterials(string summary, IReadOnlyList<ContextItem> items, IReadOnlyDictionary<MessageId, TurnMaterials> materials)
    {
        var texts = items.Select(i => materials.TryGetValue(i.Message.Id, out var m) ? m.Text : null).OfType<string>().ToList();
        return texts.Count == 0 ? summary : summary + "\n\n" + string.Join("\n\n", texts);
    }

    /// <summary>
    /// A run's summary. A run whose transcript leaves its request less output than <see cref="RunOutputFloor"/> is cut into
    /// pieces at messages (a message larger than a piece at paragraphs), each summarized, and the piece summaries merged into
    /// one, in rounds while they are too many for one request (health check P5-1, hand test 2026-12-03).
    /// </summary>
    private async Task<string> SummarizeAsync(
        GenerationTaskRecord task, ContextChunk chunk, string apiKey, Func<AiRequestRecord, Task> record, RequestAttribution? attribution, CancellationToken stop)
    {
        var messages = chunk.Items
            .Select(item => (Label: item.Message.Role == MessageRole.User ? T("User: ", "用户：") : T("Assistant: ", "助手："), item.Text))
            .ToList();
        var instructions = PromptLibrary.Get("compression");
        var pieces = Pieces(messages, InputRoom(task.Model, instructions, RunOutputFloor(task.Model)));
        if (pieces.Count == 1)
        {
            return await OneSummaryAsync(task, instructions, pieces[0], apiKey, record, attribution, stop).ConfigureAwait(false);
        }

        var parts = new List<string>();
        for (var i = 0; i < pieces.Count; i++)
        {
            var header = T($"Part {i + 1} of {pieces.Count} of the conversation:\n\n", $"对话的第 {i + 1}/{pieces.Count} 部分：\n\n");
            parts.Add(await OneSummaryAsync(task, instructions, header + pieces[i], apiKey, record, attribution, stop).ConfigureAwait(false));
        }

        var merge = PromptLibrary.Get("compression-merge");
        var mergeRoom = InputRoom(task.Model, merge, RunOutputFloor(task.Model));
        while (true)
        {
            var groups = Groups(parts, mergeRoom);
            var merged = new List<string>();
            foreach (var group in groups)
            {
                var joined = new StringBuilder();
                foreach (var (part, number) in group)
                {
                    joined.Append(T($"Summary of part {number}:\n{part}\n\n", $"第 {number} 部分的摘要：\n{part}\n\n"));
                }

                merged.Add(await OneSummaryAsync(task, merge, joined.ToString(), apiKey, record, attribution, stop).ConfigureAwait(false));
            }

            if (merged.Count == 1)
            {
                return merged[0];
            }

            parts = merged;
        }
    }

    /// <summary>
    /// The output an attachment digest request keeps: the usual allowance beside
    /// <see cref="BackgroundInputFloor"/> of input, or, in a window too small for that, half of what the window allows. A
    /// reasoning model spends part of it before writing; in a 7,000 window the 2,048 once left was all spent (2026-12-03).
    /// </summary>
    internal static int BackgroundOutput(ModelSnapshot model)
    {
        var budget = ContextBudget.For(model with { MaxOutputTokens = null });
        var usable = budget.Capacity - budget.Margin;
        return Math.Clamp(usable - Math.Min(BackgroundInputFloor, usable / 2), MinimumSummaryOutputTokens, SummaryOutputTokens);
    }

    /// <summary>
    /// The least output a run's summary request keeps: half of what the window allows, at most <see cref="RunOutputCeiling"/>.
    /// A run that leaves more goes in one request, with all the room it leaves (<see cref="SummaryOutputCap"/>); only a larger
    /// one is cut into pieces.
    /// </summary>
    internal static int RunOutputFloor(ModelSnapshot model)
    {
        var budget = ContextBudget.For(model with { MaxOutputTokens = null });
        return Math.Max(MinimumSummaryOutputTokens, Math.Min(RunOutputCeiling, (budget.Capacity - budget.Margin) / 2));
    }

    /// <summary>Input a summary request may hold beside its instructions while keeping <paramref name="output"/>.</summary>
    internal static int InputRoom(ModelSnapshot model, string instructions, int output)
    {
        var budget = ContextBudget.For(model with { MaxOutputTokens = null });
        budget = budget with { OutputReserve = output };
        return Math.Max(MinimumPieceTokens, budget.Available - TokenEstimator.Request([instructions, string.Empty]));
    }

    /// <summary>
    /// The transcript in pieces of at most <paramref name="room"/> estimated tokens, cut between messages; a message larger
    /// than a piece is cut at paragraphs or sentences (<see cref="Core.Resources.ResourceChunker"/>), each part with its label.
    /// </summary>
    internal static List<string> Pieces(IReadOnlyList<(string Label, string Text)> messages, int room)
    {
        var lines = new List<string>();
        foreach (var (label, text) in messages)
        {
            var line = label + text + "\n\n";
            if (TokenEstimator.Estimate(line) <= room)
            {
                lines.Add(line);
                continue;
            }

            var start = 0;
            var size = 0;
            var chunks = Core.Resources.ResourceChunker.Split(text);
            for (var i = 0; i < chunks.Count; i++)
            {
                if (size > 0 && size + chunks[i].EstimatedTokens > room - TokenEstimator.Estimate(label) - 1)
                {
                    lines.Add(label + text[start..chunks[i].Start] + "\n\n");
                    start = chunks[i].Start;
                    size = 0;
                }

                size += chunks[i].EstimatedTokens;
            }

            lines.Add(label + text[start..] + "\n\n");
        }

        var pieces = new List<string>();
        var current = new StringBuilder();
        var used = 0;
        foreach (var line in lines)
        {
            var cost = TokenEstimator.Estimate(line);
            if (used > 0 && used + cost > room)
            {
                pieces.Add(current.ToString());
                current.Clear();
                used = 0;
            }

            current.Append(line);
            used += cost;
        }

        pieces.Add(current.ToString());
        return pieces;
    }

    /// <summary>Piece summaries in groups that fit one merge request, numbered from 1; always at least two to a group, so each round shrinks.</summary>
    private static List<List<(string Part, int Number)>> Groups(List<string> parts, int room)
    {
        var groups = new List<List<(string, int)>>();
        var current = new List<(string, int)>();
        var used = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var cost = TokenEstimator.Estimate(parts[i]) + 20;
            if (current.Count >= 2 && used + cost > room)
            {
                groups.Add(current);
                current = [];
                used = 0;
            }

            current.Add((parts[i], i + 1));
            used += cost;
        }

        if (current.Count == 1 && groups.Count > 0)
        {
            groups[^1].Add(current[0]);
        }
        else
        {
            groups.Add(current);
        }

        return groups;
    }

    private async Task<string> OneSummaryAsync(
        GenerationTaskRecord task, string instructions, string material, string apiKey, Func<AiRequestRecord, Task> record, RequestAttribution? attribution, CancellationToken stop)
    {
        var turns = new[] { new ChatTurn(ChatRole.System, instructions), new ChatTurn(ChatRole.User, material) };
        var request = new ChatRequest(task.Model with { MaxOutputTokens = SummaryOutputCap(task.Model, TokenEstimator.Request(turns.Select(t => t.Content))) }, turns)
        {
            ForBackgroundWork = true,
        };

        // A summary is used only when the service says it finished normally: a cut-off summary would silently stand in
        // for the conversation it was meant to keep. Such a result is requested once more; this re-sends an internal
        // step of the running task, never the user's question. One that reasoning used up is asked with more room, when
        // the window has it.
        string? problem = null;
        for (var attempt = 1; attempt <= SummaryAttempts; attempt++)
        {
            var (summary, outcome, spentOnReasoning) = await RequestSummaryAsync(task, request, apiKey, record, attribution, stop).ConfigureAwait(false);
            if (summary is not null)
            {
                return summary;
            }

            problem = outcome;
            if (spentOnReasoning)
            {
                request = ReasoningRoom.WithMoreRoom(request) ?? request;
            }

            if (outcome == FilteredProblem)
            {
                // The same chunk would be filtered again: asking once more only costs another request.
                break;
            }
        }

        throw new ContextCompressionException(problem == FilteredProblem
            ? T($"While compressing the earlier conversation, the service did not return a complete summary ({problem}).", $"压缩较早的对话时服务没有返回完整摘要（{problem}）。")
            : T(
                $"While compressing the earlier conversation, the service did not return a complete summary ({problem}), after {Plural(SummaryAttempts, "attempt", "attempts")}.",
                $"压缩较早的对话时服务没有返回完整摘要（{problem}），已尝试 {SummaryAttempts} 次。"));
    }

    /// <summary>
    /// The output a summary request asks for (health check 2026-11-12, item 8): the usual allowance, or less when its input
    /// leaves less room in the model's window. Input is cut to <see cref="InputRoom"/>, so this is at least about
    /// <see cref="BackgroundOutput"/>. Never below <see cref="MinimumSummaryOutputTokens"/>.
    /// </summary>
    internal static int SummaryOutputCap(ModelSnapshot model, int inputEstimate)
    {
        var budget = ContextBudget.For(model);
        var room = budget.Capacity - budget.Margin - budget.Predict(inputEstimate);
        return Math.Clamp(room, MinimumSummaryOutputTokens, SummaryOutputTokens);
    }

    /// <summary>
    /// One summary request; returns the summary, or null with the reason it cannot be used, and whether it was cut off with
    /// nothing but reasoning.
    /// </summary>
    private async Task<(string? Summary, string Problem, bool SpentOnReasoning)> RequestSummaryAsync(
        GenerationTaskRecord task, ChatRequest request, string apiKey, Func<AiRequestRecord, Task> record, RequestAttribution? attribution, CancellationToken stop)
    {
        // Sent to the model for background work, a request is counted for that model, outside the task (architecture §7.5).
        var trace = attribution is not null
            ? new RequestTrace(attribution, clock, request, RequestPurpose.Compression)
            : new RequestTrace(task.Id, clock, request, RequestPurpose.Compression);
        var text = new StringBuilder();
        var reasoned = false;
        ChatStreamEvent.Completed? completed = null;
        try
        {
            await foreach (var item in client.StreamAsync(request, apiKey, stop).ConfigureAwait(false))
            {
                trace.Observe(item);
                if (item is ChatStreamEvent.TextDelta delta)
                {
                    text.Append(delta.Text);
                }
                else if (item is ChatStreamEvent.ReasoningDelta)
                {
                    reasoned = true;
                }
                else if (item is ChatStreamEvent.Completed done)
                {
                    completed = done;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            await record(trace.Finish(stopped: true, null, null)).ConfigureAwait(false);
            throw;
        }
        catch (ChatClientException ex)
        {
            trace.Fail(ex);
            await record(trace.Finish(stopped: false, ex.Kind, ex.Message)).ConfigureAwait(false);
            throw new ContextCompressionException(T($"While compressing the earlier conversation, the request failed: {ex.Message}", $"压缩较早的对话时请求失败：{ex.Message}"), ex);
        }

        var summary = ConversationRules.WithoutInlineReasoning(text.ToString());
        var spentOnReasoning = ReasoningRoom.SpentOnReasoning(completed, reasoned, text.ToString(), summary);
        var problem = completed is null ? T("the answer stream did not end normally", "回答流未正常结束")
            : completed.Filtered ? FilteredProblem
            : spentOnReasoning ? T("the model spent the whole output limit on reasoning", "模型把输出上限全部用于思考")
            : completed.Truncated ? T("cut off at the output limit", "达到输出上限被截断")
            : summary.Length == 0 ? T("it was empty", "内容为空")
            : null;
        await record(trace.Finish(stopped: false, problem is null ? null : GenerationErrorKind.InvalidResponse, problem is null ? null : $"Summary unusable: {problem}."))
            .ConfigureAwait(false);
        return problem is null ? (summary, string.Empty, false) : (null, problem, spentOnReasoning);
    }
}
