using Mindweave.Application.Ai;
using Mindweave.Application.Tools;
using Mindweave.Core.Context;
using Mindweave.Core.Conversations;
using Mindweave.Core.Runs;

namespace Mindweave.Application.Conversations;

internal sealed partial class AnswerRunner
{
    /// <summary>One tool turn as sent, and the line that stands for it once room runs short.</summary>
    private sealed record SentResult(int TurnIndex, string Line)
    {
        public string Tool { get; init; } = string.Empty;

        /// <summary>Failed or refused: nothing in it to answer from.</summary>
        public bool Failed { get; init; }

        public IReadOnlyList<ToolFinding> Findings { get; init; } = [];

        /// <summary>The run's [n] of the sources in it.</summary>
        public IReadOnlyList<int> Numbers { get; init; } = [];

        /// <summary>Only its start was sent.</summary>
        public bool Cut { get; init; }
    }

    /// <summary>
    /// What a run sends next (health check C2-1): the turns so far, the results sent and which of them are shortened, the note
    /// of this question, where the previous request ended, and the tools on offer. The loop decides what happens; this only
    /// composes the request, so a new part of a run's request is added here and nowhere else.
    /// </summary>
    private sealed class RunRequests
    {
        private readonly ChatRequest _request;
        private readonly string _answerInstructions;
        private readonly IReadOnlyList<string?> _opening;
        private readonly int _ancestorTurns;
        private readonly HashSet<string> _withdrawn;
        private readonly List<SentResult> _results = [];
        private readonly HashSet<int> _shortened = [];
        private string _instructions;
        private bool _noted;

        // Where the previous request ended (its last turn): each step begins with it, so it is cached (architecture §18.5).
        private int? _previousEnd;

        /// <param name="request">The first request, as the context plan made it.</param>
        /// <param name="answerInstructions">The answer instructions the run's own follow (L1).</param>
        /// <param name="opening">The parts that belong to this question (the branch part, L10's index), sent with the first request only.</param>
        /// <param name="ancestorTurns">The turns of the frozen chain, for the cache points.</param>
        /// <param name="withdrawn">The tools withdrawn after failures, kept by the tool steps.</param>
        public RunRequests(ChatRequest request, RunPlan run, string answerInstructions, IReadOnlyList<string?> opening, int ancestorTurns, HashSet<string> withdrawn)
        {
            _request = request;
            Run = run;
            _answerInstructions = answerInstructions;
            _opening = opening;
            _ancestorTurns = ancestorTurns;
            _withdrawn = withdrawn;
            _instructions = AnswerPrompt.WithRun(answerInstructions, RunPrompt.For(run.Tools));
            Turns = [.. request.Turns];
        }

        /// <summary>The run's plan as it stands: 检索附件 joins its tools once a result was not sent whole.</summary>
        public RunPlan Run { get; private set; }

        /// <summary>The turns so far, as the model saw them (results whole).</summary>
        public List<ChatTurn> Turns { get; }

        /// <summary>The search made before the first request (decision W1) was sent only in part.</summary>
        public bool PreSearchCut { get; set; }

        /// <summary>The note the last request composed ends with.</summary>
        public string Note { get; private set; } = string.Empty;

        public bool IsShortened(int turnIndex) => _shortened.Contains(turnIndex);

        /// <summary>
        /// The next request: the run's system turn first (its instructions, the same in every step), then the turns so far
        /// (older results shortened as needed), then this step's note ending with <paramref name="line"/>, and the tools; the
        /// last request (<paramref name="final"/>) offers none, and neither does one after every tool was withdrawn, whose note
        /// leaves the line out.
        /// </summary>
        public ChatRequest Next(bool final, string line)
        {
            if (Run.Reader is { } reader && (PreSearchCut || _shortened.Count > 0 || _results.Any(r => r.Cut)))
            {
                // A result not sent whole names 检索附件 for the rest, so it is offered from here on (requirements §10.4.4).
                Run = Run with { Tools = [.. Run.Tools, reader], Reader = null };
                _instructions = AnswerPrompt.WithRun(_answerInstructions, RunPrompt.For(Run.Tools));
            }

            var left = Run.Tools.Where(t => !_withdrawn.Contains(t.Name)).ToList();
            var offered = final ? [] : left;

            // A request that offers none still has the run's calls in its history: the last request, and a middle one after
            // every tool was withdrawn. The run's tools go along as withheld: those not withdrawn, or the whole list once none
            // is left (P4-1, D-052). Those not withdrawn are the list the request before offered, unless a tool was withdrawn
            // or 检索附件 joined since.
            List<ITool> withheld = offered.Count > 0 ? [] : left.Count > 0 ? left : [.. Run.Tools];

            // The run instructions (L1) open the request; it ends with the line, after the question or the latest results. The
            // first request also brings the parts that belong to this question. A middle request that offers no tool has no
            // allowance to state (L2): its note holds only those parts, and there is none when nothing is left.
            var ending = final || offered.Count > 0 ? line : null;
            Note = _noted ? RequestNote.Of([ending]) : RequestNote.Of([.. _opening, ending]);
            var sent = new List<ChatTurn>(Turns);
            foreach (var result in _results.Where(r => _shortened.Contains(r.TurnIndex)))
            {
                sent[result.TurnIndex] = sent[result.TurnIndex] with { Content = result.Line };
            }

            var composed = RequestNote.Append(Opened(sent, _instructions), Note);
            return _request with
            {
                Turns = composed,
                Tools = offered.Count == 0 ? null : [.. offered.Select(ToolRegistry.Definition)],
                WithheldTools = withheld.Count == 0 ? null : [.. withheld.Select(ToolRegistry.Definition)],
                CachePoints = CachePoints.For(composed, _ancestorTurns, _previousEnd),
            };
        }

        /// <summary>
        /// The model replied to a request that ended with <paramref name="sentNote"/> at turn <paramref name="sentEnd"/>: the next
        /// request begins with exactly what this one sent (requirements §10.11.4), so the note stays where it was and the reply
        /// follows it.
        /// </summary>
        public void Replied(string sentNote, int sentEnd, ChatTurn reply)
        {
            RequestNote.AppendTo(Turns, sentNote);
            _noted = true;
            _previousEnd = sentEnd;
            Turns.Add(reply);
        }

        /// <summary>A tool's result, sent whole until room runs short.</summary>
        public void AddResult(ChatToolCall call, ToolOutcome outcome)
        {
            _results.Add(new SentResult(Turns.Count, outcome.Line)
            {
                Tool = call.Name,
                Failed = outcome.Failed,
                Findings = outcome.Findings ?? [],
                Numbers = outcome.Numbers ?? [],
                Cut = outcome.Cut,
            });
            Turns.Add(new ChatTurn(ChatRole.Tool, outcome.Content) { ToolCallId = call.Id });
        }

        /// <summary>
        /// Shortens one result still sent whole to its one line (L7), the least useful first: failed and refused results; search
        /// results the answer does not cite and whose pages were not read; local and other results, and search results whose
        /// pages were read; pages; last, results with a source the answer so far cites ([n]). Oldest first within each. False
        /// when none is left.
        /// </summary>
        public bool Shorten(string answer)
        {
            var cited = CitationMarkers.Find(answer).Select(m => m.Number).ToHashSet();
            var read = _results.Where(r => r.Tool == FetchPageTool.ToolName).SelectMany(r => r.Findings).Select(f => Address(f.Id)).ToHashSet(StringComparer.Ordinal);
            var next = _results.Where(r => !_shortened.Contains(r.TurnIndex)).OrderBy(r => Rank(r, cited, read)).ThenBy(r => r.TurnIndex).FirstOrDefault();
            return next is not null && _shortened.Add(next.TurnIndex);
        }

        private static int Rank(SentResult result, HashSet<int> cited, HashSet<string> read)
        {
            var sources = result.Findings.Where(f => f.Kind == ToolFindingKind.WebSource).ToList();
            return result.Failed ? 0
                : result.Numbers.Any(cited.Contains) || sources.Any(f => f.Part is { } n && cited.Contains(n)) ? 4
                : result.Tool == FetchPageTool.ToolName ? 3
                : result.Tool == WebSearchTool.ToolName && !sources.Any(f => read.Contains(Address(f.Id))) ? 1
                : 2;
        }

        private static string Address(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && WebRun.Normalize(u) is { } key ? key : url;
    }
}
