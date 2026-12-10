# Puzzle RUN, hypothesis: a starved UI thread or an unpumped dispatcher, and real-clock deadlines

Written 2026-12-08 on `task/timing-puzzles` (905dfce). Reading only: nothing was built or run.

## Hypothesis

The single headless UI thread is starved, or a continuation is posted to a dispatcher nobody pumps, so the test waits on
a state that is already true or is never observed. Included: real-clock deadlines that are not built from `TestWaits`.

## What I read

- CI: run 47343728882 on 5f7cc1f, attempt 1, job `test (windows-latest, rest)` (145077877291), with
  `gh run view 47343728882 --attempt 1 --log-failed`. The log had not expired.
- CI: run 47874794921 on d45e565 (0.8.21), attempt 1, job `test (windows-latest, rest)` (146823485738). Same kind of
  failure, with the 0.7.19 diagnostic.
- CI: the failed logs of ten other `ci` runs from 2026-12-04 to 2026-12-07, searched for the same tests. None had them.
- `tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs` (wait at 261–281, diagnostic at 353–372, read at 376–385)
- `tests/Mindweave.Infrastructure.Tests/Chat/WebRunFlowTests.cs` (48–53, 139, 235, 533)
- `tests/Mindweave.Infrastructure.Tests/Chat/RunEndingTests.cs` (39, 143–157, 161–185, 189–195), also as of 5f7cc1f
- `tests/Mindweave.Testing/FakeChatClient.cs` (the held reply, 431–452), `tests/Mindweave.Testing/TestWaits.cs`
- `tests/Mindweave.Infrastructure.Tests/Mindweave.Infrastructure.Tests.csproj`
- `src/Mindweave.Application/Conversations/AnswerRunner.Run.cs` (78–300, 518–700), `AnswerRunner.cs` (283–295),
  `TerminalWrites.cs` (50–80), `GenerationWork.cs` (17–20)
- `src/Mindweave.Core/Runs/Runs.cs` (82)
- `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs` (311–380), `SqliteWriteQueue.cs`, `SqliteConnections.cs` (18–44)
- `STATUS.md` line 33, `docs/design/testing.md`, `docs/changes.md` (0.7.19, 0.8.21, 0.8.23)

## What the logs say

5f7cc1f, Windows, `Mindweave.Infrastructure.Tests` (7 m 31 s, 3 failed of 1785). All three failures are the same
exception from `ChatHarness.WaitForAnswerAsync`. "Answer … is Streaming" is that exception's message, not a fourth test.

| Ended (UTC) | Test | Took | Message |
| --- | --- | --- | --- |
| 13:34:33 | `WebRunFlowTests.The_rest_of_a_long_page_can_be_read_in_a_conversation_without_attachments(mode: On)` | 28 s | `is Streaming: '瓦特在 1769 年取得了分离冷凝器的专利。'` |
| 13:35:10 | the same test, `mode: Auto` | 37 s | `is Streaming: ''` |
| 13:35:25 | `RunEndingTests.An_answering_round_cut_off_at_the_run_duration_leaves_one_answer_not_a_broken_one_and_then_another` | 1 m 17 s | `is Streaming: '瓦特改良了蒸汽机，这使得'` |

The 0.7.19 diagnostic did not exist yet on 5f7cc1f, so these lines say nothing about steps.

d45e565 (0.8.21), Windows, the same project (9 m 18 s, 2 failed of 2096), with the 0.7.19 diagnostic:

- `WebRunFlowTests.Search_and_page_calls_are_counted_per_tool_in_statistics` [25 s]: `is Streaming: ''; storage taking
  writes, 1 unfinished, steps: Model Completed, Tool Completed, Model Completed, Tool Completed, Model Completed, Tool Running`
- `WebRunFlowTests.A_page_from_the_results_is_read_without_asking_and_its_citation_points_at_the_cited_passage` [21 s]:
  `… steps: Model Completed, Tool Completed, Model Completed, Tool Completed, Model Completed, Tool Completed, Model Running`

No failure of these tests has happened since 0.8.23, so its step times have not been printed yet.

## Evidence for

1. A real-clock limit that is not built from `TestWaits` explains the `RunEndingTests` failure exactly.
   - The test sets the run's duration to 3 real seconds (`RunEndingTests.cs:39`). The run measures it with a
     `Stopwatch` started before the first request (`AnswerRunner.Run.cs:84`).
   - The script is: request 1 calls `search_attachments`, request 2 is held after writing `瓦特改良了蒸汽机，` and
     `这使得` (`RunEndingTests.cs:146–147`). The test expects the 3-second limit to cut request 2.
   - At the top of each round the run checks `elapsed.Elapsed >= limits.Duration` (`AnswerRunner.Run.cs:132`). If
     request 1 and its tool step together took 3 s or more, the limit is already reached, and request 2 is sent as the
     last request. The last request is given `Duration + FinalRequestGrace` (`AnswerRunner.Run.cs:175`), and the grace
     is one minute on the real clock (`Runs.cs:82`).
   - So the held reply is cancelled about 63 s after the run began. The test waits `20_000 ms × 3 = 60 s` on CI
     (`RunEndingTests.cs:150`, `ChatHarness.cs:264`). The wait runs out first, with the answer still `Streaming` and
     the held text stored. That is the logged message, and 1 m 17 s is the 60 s wait plus 17 s before it.
   - The other path, where request 2 starts in time, cuts it at 3 s. For the logged message it would need a stall of
     about 57 s, while the other failing tests kept moving.
2. The runner was slow enough for that. On d45e565 six or seven steps had not finished in 15 s, so a step took 2 s or
   more on average. The 5f7cc1f failures overlap in time (13:34:05 to 13:35:25), and the tests spent 6 to 22 s outside
   their waits (28 s and 37 s against a 15 s wait, 77 s against 60 s).
3. The step lists on d45e565 show a run that moves and is not yet done. That fits "a deadline too short for a slow
   runner". The wait itself is scaled (`5000 ms × 3`).

## Evidence against

1. There is no UI thread on this path. All failing tests are in `Mindweave.Infrastructure.Tests`, in the CI step
   "Test (all but desktop)". The project references no Avalonia package, and neither it nor
   `src/Mindweave.Application`, `src/Mindweave.Core` or the storage code uses a dispatcher or a
   `SynchronizationContext`. The awaits in the run loop use `ConfigureAwait(false)`.
2. The state was not "already true and unobserved". The wait polls the database every 20 ms and reads the state fresh
   each time (`ChatHarness.cs:266–280`); it waits on no event that could be missed. The timeout message is a fresh read,
   and it says `Streaming`.
3. Nothing was posted and left unrun: on d45e565 the steps completed one after another up to the timeout.
4. For the `WebRunFlowTests` failures I found no real-clock deadline on the path that could end or stretch the wait.
   The run's own limits are the defaults (minutes), the tools' timeouts are 20 and 30 s (`WebTools.cs:77`, `216`) and
   are not reached with the fake search and page reader, and the retry pause (`AnswerRunner.Run.cs:331`) needs a failed
   request, which the script has none of.
5. Against point 1 of the evidence for: the sibling test
   `A_round_cut_off_at_the_run_duration_before_it_wrote_anything_still_goes_to_the_last_request` (`RunEndingTests.cs:174`)
   has the same exposure and did not fail in that run. It runs at a different moment of the same class, so this is weak.

## What I could not see

- The step times of any of these failures. The 5f7cc1f log has no steps, and the d45e565 log has states without times.
- Why the steps were slow on the Windows runner. Candidates I read but could not weigh: every commit syncs the file
  (`synchronous = FULL`, `SqliteConnections.cs:31`), every read opens a new connection on a pool thread
  (`SqliteDatabase.cs:347–350`, twice per 20 ms poll), tool results are stored as resources, and test classes run in
  parallel. A starved thread pool would look the same in the step list. The 0.8.23 line gives step starts and
  durations; it does not tell a late thread from a slow disk.
- Passing runs print no test durations, so I could not compare a normal Windows run.

## Verdict

Possible, in two parts:

- **Refuted** for the starved UI thread and the unpumped dispatcher. These tests have neither.
- **Likely cause** of the `RunEndingTests` failure for the included part: a 3-second real-clock run limit, reached
  before the held request starts on a slow runner, turns the held request into the last request, which is given one
  more real minute, as long as the whole wait.
- **Cannot tell** for the two `WebRunFlowTests` failures beyond "the run was moving and slow": no deadline outside
  `TestWaits` is involved.

## (a) The cause, and how to show it

Cause (`RunEndingTests` only): `ShortRun` (`RunEndingTests.cs:39`) assumes the first request and its tool step finish
within 3 real seconds. When they do not, `AnswerRunner.Run.cs:132` sets the limit before the held request, line 175
gives that request `3 s + 1 min` (`Runs.cs:82`), and the 60 s wait ends first.

Smallest test that should show it without a slow machine: a copy of
`An_answering_round_cut_off_at_the_run_duration_leaves_one_answer_not_a_broken_one_and_then_another` with the limit
already passed when the held request starts:

```csharp
await using var h = await ChatHarness.StartAsync(model: ToolModel, runLimits: RunLimits.Default with { Duration = TimeSpan.FromMilliseconds(1) });
h.Client.CallTool(SearchAttachmentsTool.ToolName, Query("蒸汽机"));
h.Client.Hold(Opening, "这使得");
var (_, answer) = await AskWithAttachmentAsync(h, "蒸汽机是谁改良的？", timeoutMs: 20_000);
```

Expected: `TimeoutException` after the full wait, `Answer … is Streaming: '瓦特改良了蒸汽机，这使得'`, and since 0.8.23
the line ends with `limit Duration` and a `Model Running` step that has run for nearly the whole wait. If the answer
instead ends `Stopped` within a few seconds, this cause is refuted. (If request 1 itself is cut at 1 ms, the tool is
not run, and the held request is still the last one.)

Under load, on the unchanged test (it fails only if two steps take 3 s, which a fast machine may never reach):

```
scripts/test.sh repeat 30 "FullyQualifiedName~RunEndingTests.An_answering_round_cut_off_at_the_run_duration" tests/Mindweave.Infrastructure.Tests --load
```

On the next CI failure of this test, the 0.8.23 line confirms it if it shows `limit Duration` with the Model step of
the held request started 3 s or more after the answer was made, and refutes it if that step started before 3 s.

Fix, one sentence: let the test reach the duration limit only after the held request has started (for example by
holding on a clock the test advances), so it no longer depends on two steps finishing within 3 real seconds.
