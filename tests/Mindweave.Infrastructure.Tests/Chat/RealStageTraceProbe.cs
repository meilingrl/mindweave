using System.Diagnostics;
using System.Text.Json;
using Mindweave.Application.Conversations;
using Mindweave.Application.Tools;
using Mindweave.Core.Conversations;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items model-1 and model-2 (real-plan.md step 1): every stage change of a live answer from a real reasoning model, with
/// its time. A long answer, then a run with one tool call. Reported: the wait for the first reasoning and the first text,
/// each stage and how long it lasted, stages shorter than the indicator's 0.3-second transition, and the longest pause
/// between text updates. About five requests: <c>scripts/real-api.sh test default RealStageTraceProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public class RealStageTraceProbe
{
    private static readonly TimeSpan Transition = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task A_long_answer_passes_through_its_stages()
    {
        await using var h = await RealProbe.StartAsync();
        var trace = await TraceAsync(h, "请用大约 800 字讲讲蒸汽机车是怎样一步步取代马拉轨道车的，分几段写。");
        RealProbe.Report($"long answer: {trace}");
        await RealProbe.UsageAsync(h, "stage trace, long answer");
        Assert.Contains(AnswerStage.Writing, trace.Stages);
    }

    [Fact]
    public async Task A_run_with_one_tool_call_passes_through_its_stages()
    {
        var tool = new SlowYearTool();
        await using var h = await RealProbe.StartAsync(tools: [tool]);
        var trace = await TraceAsync(h, "请用 lookup_year 工具查一下第一台蒸汽机车第一次运行是哪一年，然后用一句话回答。");
        RealProbe.Report($"tool run: {trace}; tool calls {tool.Calls}");
        await RealProbe.UsageAsync(h, "stage trace, tool run");
        Assert.True(tool.Calls > 0, "The tool was not called.");
        Assert.Contains(AnswerStage.Tool, trace.Stages);
    }

    private static async Task<Trace> TraceAsync(ChatHarness h, string question)
    {
        var clock = Stopwatch.StartNew();
        var sent = await h.Conversations.StartAsync(h.Workspace, question, RealProbe.Ct);
        Assert.True(sent.Accepted, sent.Rejection?.ToString());
        var id = sent.Answer!.Value;
        var live = h.Conversations.Observe(id);
        Assert.NotNull(live);

        var gate = new Lock();
        var changes = new List<(TimeSpan At, AnswerStage Stage)>();
        TimeSpan? firstReasoning = null, firstText = null, lastText = null, longestPause = TimeSpan.Zero;
        var lastLength = 0;
        void Look()
        {
            var s = live.Snapshot();
            lock (gate)
            {
                var now = clock.Elapsed;
                if (changes.Count == 0 || changes[^1].Stage != s.Stage)
                {
                    changes.Add((now, s.Stage));
                }

                if (firstReasoning is null && s.Reasoning.Length > 0)
                {
                    firstReasoning = now;
                }

                if (s.Text.Length > lastLength)
                {
                    firstText ??= now;
                    if (lastText is { } previous && now - previous > longestPause)
                    {
                        longestPause = now - previous;
                    }

                    lastText = now;
                    lastLength = s.Text.Length;
                }
            }
        }

        live.Changed += (_, _) => Look();
        Look();
        var answer = await h.WaitForAnswerAsync(id, timeoutMs: 240_000);
        Look();
        Assert.True(answer.State == MessageState.Complete, $"{answer.State}: {answer.ErrorKind} {answer.ErrorDetail}");

        lock (gate)
        {
            var spans = changes.Select((c, i) => (c.Stage, Took: (i + 1 < changes.Count ? changes[i + 1].At : clock.Elapsed) - c.At)).ToList();
            return new Trace(
                [.. changes.Select(c => c.Stage)],
                string.Join(" → ", spans.Select(s => $"{s.Stage} {S(s.Took)}")),
                spans.Count(s => s.Stage != AnswerStage.Done && s.Took < Transition),
                firstReasoning, firstText, longestPause!.Value, answer.Text.Length);
        }
    }

    private static string S(TimeSpan t) => $"{t.TotalSeconds:0.000}s";

    private sealed record Trace(IReadOnlyList<AnswerStage> Stages, string Path, int ShorterThanTransition, TimeSpan? FirstReasoning, TimeSpan? FirstText, TimeSpan LongestPause, int Characters)
    {
        public override string ToString() =>
            $"first reasoning {(FirstReasoning is { } r ? S(r) : "none")}, first text {(FirstText is { } t ? S(t) : "none")}, "
            + $"longest pause between text updates {S(LongestPause)}, {Characters} chars; stages shorter than 0.3 s: {ShorterThanTransition}; path: {Path}";
    }

    /// <summary>A lookup that takes a second, as a real tool would, so the tool stage is long enough to see.</summary>
    private sealed class SlowYearTool : ITool
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public string Name => "lookup_year";

        public string DisplayName => "lookup_year";

        public string Description => "Looks up the year of a railway event.";

        public string ParametersSchema => """{"type":"object","properties":{"event":{"type":"string"}},"required":["event"]}""";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromSeconds(20);

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => arguments.TryGetProperty("event", out var e) ? e.ToString() : string.Empty;

        public async Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            await Task.Delay(1_000, cancellationToken);
            return new ToolOutput("The first steam locomotive ran in 1804 (Trevithick, Penydarren).", "1804", ResourceProvenance.Workspace, []);
        }
    }
}
