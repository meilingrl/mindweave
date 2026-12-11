using Mindweave.Application.Ai;
using Mindweave.Application.Storage;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;

namespace Mindweave.Application.Conversations;

public sealed class GenerationOptions
{
    /// <summary>
    /// Global limit on work running at once (architecture §6, §15.5): two execution slots. A run holds one slot from start to
    /// end and makes its model requests one after another, so no more than two AI requests are ever in flight.
    /// </summary>
    public int Slots { get; init; } = 2;

    /// <summary>Minimum gap between partial-answer writes; only the newest text is written.</summary>
    public TimeSpan CheckpointInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long a run waits before retrying a request that failed by chance (docs/design/agent-loop.md L5).</summary>
    public TimeSpan RetryPause { get; init; } = TimeSpan.FromSeconds(2);
}

public enum GenerationPriority
{
    User,
    Background,

    /// <summary>
    /// Prepared in advance, never asked for (a workspace's names, 2026-11-11): starts only when no user or background work
    /// waits, and gives its slot up as soon as such work would otherwise wait for it.
    /// </summary>
    Idle,
}

/// <summary>Work accepted for generation; the request (model snapshot and turns) is already frozen.</summary>
public abstract record GenerationWork(ChatRequest Request, GenerationPriority Priority)
{
    /// <summary>The work's identity in the scheduler: its task row's id, or one held in memory only.</summary>
    public abstract GenerationTaskId Id { get; }

    /// <summary>The model the work was accepted with; its key is what removing a key stops.</summary>
    public virtual Core.Models.ModelSnapshot Model => Request.Model;
}

/// <summary>Work with a stored task row (answers, titles, summaries, naming): its final state is written to that row.</summary>
public abstract record TaskWork(GenerationTaskRecord Task, ChatRequest Request, GenerationPriority Priority)
    : GenerationWork(Request, Priority)
{
    public override GenerationTaskId Id => Task.Id;

    public override Core.Models.ModelSnapshot Model => Task.Model;
}

/// <param name="Plan">
/// When the plan summarizes older context, the summaries are produced in this task's slot before the answer
/// request, and <paramref name="Request"/>'s turns are replaced by the prepared ones.
/// </param>
/// <param name="Inputs">What the plan was made from, so the runner can plan again once attachment summaries exist.</param>
/// <param name="Budget">The budget the context was planned in (for a run, with room left for it, L8).</param>
/// <param name="Run">When the answer is a run (requirements §10.4.4): the tools offered, its limits and what its tools may reach.</param>
public sealed record AnswerWork(GenerationTaskRecord Task, ChatRequest Request, LiveAnswer Live, ContextPlan? Plan = null, ContextBudget? Budget = null, ContextInputs? Inputs = null, RunPlan? Run = null)
    : TaskWork(Task, Request, GenerationPriority.User)
{
    /// <summary>The model's whole budget, which a run's requests may fill; null: <see cref="Budget"/>.</summary>
    public ContextBudget? RunBudget { get; init; }
}

/// <summary>A run's frozen tools and limits, and the scope its tools work in.</summary>
public sealed record RunPlan(IReadOnlyList<Tools.ITool> Tools, Core.Runs.RunLimits Limits, Tools.ToolScope Scope)
{
    /// <summary>
    /// 检索附件 when there was nothing for it to find as the question was accepted: offered from the request after a result
    /// of the run was not sent whole, so the rest can be read (requirements §10.4.4). Null when it is among the tools.
    /// </summary>
    public Tools.ITool? Reader { get; init; }
}

/// <summary>The inputs of a context plan: the frozen ancestor chain, the conversation itself, and its attachments' candidates.</summary>
public sealed record ContextInputs(IReadOnlyList<Core.Branches.ContextSegment> Ancestors, Core.Branches.ContextSegment Own, IReadOnlyList<ResourceCandidate> Resources)
{
    /// <summary>
    /// The answer instructions that open the request, the same for every conversation (<see cref="AnswerPrompt.Fixed"/>,
    /// architecture §15.5); empty for none. A run's instructions follow them.
    /// </summary>
    public string Instructions { get; init; } = string.Empty;

    /// <summary>
    /// The part of the answer instructions that belongs to this conversation (<see cref="AnswerPrompt.BranchPart"/>): sent with
    /// the question as the app's own lines (<see cref="RequestNote"/>), not at the start. Empty for none.
    /// </summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>
    /// What <see cref="Instructions"/> and <see cref="Note"/> take of the context budget, in estimated tokens: the context is
    /// planned in the rest.
    /// </summary>
    public int InstructionTokens =>
        (Instructions.Length == 0 ? 0 : Core.Context.TokenEstimator.Message(Instructions))
        + (Note.Length == 0 ? 0 : Core.Context.TokenEstimator.Message(RequestNote.Of(Note)));

    /// <summary>
    /// The context plan of these inputs in <paramref name="budget"/>, after what the instructions and the note take: the one
    /// place an answer's context is planned (health check C2-2). <paramref name="resources"/> replaces the candidates when
    /// their digests were written meanwhile.
    /// </summary>
    public Core.Context.PlanOutcome Plan(
        Core.Context.ContextBudget budget, Func<Core.Context.SummaryKey, int?> known, IReadOnlyList<ResourceCandidate>? resources = null) =>
        Core.Context.ContextPlanner.Plan(Ancestors, Own, budget.Available - InstructionTokens, known, resources ?? Resources, Languages.ModelPhrases.Current);
}

public sealed record TitleWork(GenerationTaskRecord Task, ChatRequest Request)
    : TaskWork(Task, Request, GenerationPriority.Background);

public sealed record AnswerOutcome(ConversationId ConversationId, MessageId MessageId, MessageState State, string Text);

/// <summary>User-started work that has not finished (running or queued): what the exit prompt names, by kind.</summary>
public readonly record struct UnfinishedUserWork(int Answers, int Summaries)
{
    public bool Any => Answers + Summaries > 0;
}

/// <summary>What became of a usable summary output handed to <see cref="SummaryWork.Save"/>.</summary>
public enum SummarySaveResult
{
    /// <summary>Stored together with the task's completion.</summary>
    Saved,

    /// <summary>The output had no usable title and body; nothing was stored.</summary>
    Unusable,

    /// <summary>The task was no longer running (stopped meanwhile); nothing was stored.</summary>
    NotRunning,
}

/// <summary>
/// A summary of a conversation (S4). Like an answer it may first summarize older context in its own slot. The
/// output stays in memory until <paramref name="Save"/> stores it with the task's completion; a failed, stopped or
/// interrupted task leaves no version (MW-C06).
/// </summary>
public sealed record SummaryWork(GenerationTaskRecord Task, ChatRequest Request, ContextPlan? Plan, ContextBudget? Budget, Func<string, Task<SummarySaveResult>> Save)
    : TaskWork(Task, Request, GenerationPriority.User);

/// <summary>Background naming of same-name summary nodes; <paramref name="Apply"/> receives the complete output.</summary>
public sealed record NamingWork(GenerationTaskRecord Task, ChatRequest Request, Func<string, Task> Apply)
    : TaskWork(Task, Request, GenerationPriority.Background);

/// <summary>
/// Who a request without a task row is counted for (2026-11-11): the workspace and the kind of request, so its token use
/// is recorded (<c>ai_request</c> without a task, migration v10) and the statistics page can count it.
/// </summary>
public sealed record RequestAttribution(Core.Workspaces.WorkspaceId Workspace, string Kind)
{
    /// <summary>A workspace's suggested names, asked for while renaming it or prepared in the background.</summary>
    public const string WorkspaceNames = "workspace-name";

    /// <summary>Recommended questions for 新探索 (requirements §10.3.1), asked for with 换一批 or prepared in the background.</summary>
    public const string RecommendQuestions = "recommend-questions";

    /// <summary>Recommended nodes for the summary network (requirements §10.3.2).</summary>
    public const string RecommendNodes = "recommend-nodes";

    /// <summary>Suggested links between summaries (requirements §10.3.4), asked for only with 建议关联.</summary>
    public const string SuggestLinks = "suggest-links";

    /// <summary>A conversation's recap (requirements v0.33 §10.10), written in the background for a rested, heavier conversation.</summary>
    public const string Recap = "recap";

    /// <summary>An embedding request for search by meaning (requirements §10.11.3, item 8): building the index, or a search's words.</summary>
    public const string Embedding = "embedding";

    /// <summary>
    /// Background work inside an answer (compression, attachment digests) sent to the model for background work rather than
    /// the answer's own (architecture §7.5): counted for that model as part of answers. The same word as the task kind, so
    /// the statistics read it alike.
    /// </summary>
    public const string ForAnswer = "answer";

    /// <summary>The same inside a summary task: compressing what the summary covers.</summary>
    public const string ForSummary = "summary";

    /// <summary>Every kind a request without a task may be recorded for; storage refuses any other.</summary>
    public static IReadOnlySet<string> Known { get; } = new HashSet<string>(StringComparer.Ordinal) { WorkspaceNames, RecommendQuestions, RecommendNodes, SuggestLinks, Recap, Embedding, ForAnswer, ForSummary };
}

/// <summary>
/// A request whose output is only shown and never stored as content (a workspace's suggested names, 2026-11-11). It takes a
/// slot like other work (<paramref name="Priority"/>: user when asked for, idle when prepared in the background) and waits
/// while storage is paused, but has no task row: nothing of it survives a restart, so there is nothing to mark interrupted
/// or keep a key for, and the exit prompt does not ask about it (an exit cancels it silently). Its <see cref="Id"/> is held
/// in memory only. The request itself is recorded for <paramref name="Attribution"/> when one is given. The output, or why
/// there is none, arrives through <see cref="Output"/> and is handed to the caller as a <see cref="TransientResult"/>
/// (<see cref="GenerationCoordinator.TryRequestTransientAsync"/>). Idle work that must not be interrupted once it runs
/// (recommendations, architecture §6: "已在运行的不打断") sets <paramref name="Yields"/> false: it still starts only when no
/// user or background work waits, but keeps its slot until it ends. Its second request sent only for room is the exception
/// (architecture §6; V05 B iii): user work for that service cancels it, or it is not sent, and the work ends as its first
/// request ended (<see cref="GenerationRequests.RequestCompleteTextAsync"/>). Work sent because a setting is on (an
/// automatic recap, recommendations and workspace names prepared in advance) gives <paramref name="StillWanted"/>, which
/// reads that setting: it is asked once the work has its slot, after any wait for other work, and again once the key is
/// read, just before the request is sent; false sends nothing, and <see cref="Output"/> ends with null. It is asked once
/// more before a second request with more room for a reasoning model's cut-off reply: false sends none, and the work ends
/// as that failure.
/// </summary>
public sealed record TransientWork(ChatRequest Request, GenerationPriority Priority, RequestAttribution? Attribution = null, bool Yields = true, Func<CancellationToken, Task<bool>>? StillWanted = null)
    : GenerationWork(Request, Priority)
{
    public override GenerationTaskId Id { get; } = GenerationTaskId.New();

    /// <summary>The complete text; null when <see cref="StillWanted"/> said no and nothing was sent.</summary>
    public TaskCompletionSource<string?> Output { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// A request that is not a chat completion, done in a slot by its caller's own <paramref name="Send"/>: an embedding request
/// of the index for search by meaning (architecture §18.4). Like <see cref="TransientWork"/> it has no task row, survives
/// no restart and is not asked about at exit; idle work of this kind gives its slot up like any other. <see cref="Done"/>
/// ends when <paramref name="Send"/> does, with its failure, or cancelled when the work was taken off the queue or
/// preempted (<see cref="GenerationPreemptedException"/>). <see cref="GenerationWork.Request"/> carries only the model.
/// </summary>
public sealed record SlotWork(Core.Models.ModelSnapshot Snapshot, GenerationPriority Priority, Func<CancellationToken, Task> Send)
    : GenerationWork(new ChatRequest(Snapshot, []), Priority)
{
    public override GenerationTaskId Id { get; } = GenerationTaskId.New();

    public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>Why a request without a task row produced no text, though nothing was wrong with it.</summary>
public enum TransientRefusal
{
    /// <summary>New work is refused (an exit is under way), or an exit stopped it.</summary>
    Unavailable,

    /// <summary>Storage paused before it was sent.</summary>
    StoragePaused,

    /// <summary>Idle work gave its slot up to other work; it may be asked again later.</summary>
    Preempted,

    /// <summary>The setting that sends it was turned off while it waited (<see cref="TransientWork.StillWanted"/>); nothing was sent.</summary>
    Withdrawn,
}

/// <summary>
/// The outcome of <see cref="GenerationCoordinator.TryRequestTransientAsync"/> (health check C4-1): the text, a refusal for an
/// expected state, or a failure of the service. Each caller maps it in its own switch; a defect still throws.
/// </summary>
public abstract record TransientResult
{
    private TransientResult()
    {
    }

    public sealed record Done(string Text) : TransientResult;

    public sealed record Refused(TransientRefusal Reason) : TransientResult;

    /// <summary>The service failed, or its output was cut off or empty (<see cref="GenerationErrorKind.InvalidResponse"/>).</summary>
    public sealed record Failed(GenerationErrorKind Kind, string Detail) : TransientResult;

    /// <summary>
    /// Whether a failure of <paramref name="kind"/> is fixed only in the model connection in 设置, so a page offers the way
    /// there and not 重试 (health check C4-3): no model or key set up, a key the service refuses, or a model or address it
    /// does not have. A locked key store is not one of them: unlocked, the same request works. The one rule for every
    /// request asked outside a conversation (recommendations, link suggestions, recaps, workspace names).
    /// </summary>
    public static bool FixedInSettings(GenerationErrorKind kind) =>
        kind is GenerationErrorKind.NotConfigured or GenerationErrorKind.Unauthorized or GenerationErrorKind.ModelNotFound;
}

/// <summary>Idle work gave its slot up to user or background work that would otherwise have waited; it may be asked again later.</summary>
public sealed class GenerationPreemptedException : OperationCanceledException
{
    public GenerationPreemptedException()
        : base("Idle work gave its slot to other work.")
    {
    }

    public GenerationPreemptedException(string message)
        : base(message)
    {
    }

    public GenerationPreemptedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
