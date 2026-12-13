# Puzzle LONG: the amount of work in VeryLongConversationTests

Reading only, 2026-12-08, on `task/timing-puzzles` at 905dfce. Nothing was built or run.

## Hypothesis

`VeryLongConversationTests` timed out on Windows CI on 6b81329 because the test does so much work that a slow Windows runner cannot finish it inside a wait's deadline: the work per turn, layout or render passes, or waits that scale with the conversation's length. Compare with the performance work of 0.8.16.

## What I read

- CI run 47388549478 (`ci`, commit 6b81329). Attempt 1, job 145235388924 `test (windows-latest, rest)`: failed. Attempt 2, job 145244775363: passed. Both logs were still there (`gh api repos/…/actions/jobs/<id>/logs`). Also the `ubuntu-latest, rest` job of the same run (145235389111), and the `windows-latest, rest` logs of 13 later `ci` runs for the test's times.
- `tests/Mindweave.Infrastructure.Tests/Chat/VeryLongConversationTests.cs`
- `tests/Mindweave.Infrastructure.Tests/Chat/ChatFlow.cs`, `ChatHarness.cs`; `tests/Mindweave.Testing/TestWaits.cs`, `FakeChatClient.cs`
- `src/Mindweave.Application/Summaries/SummaryService.cs` (`SummarizeAsync`, lines 191–329)
- `src/Mindweave.Application/Conversations/TaskRunners.cs` (`RunSummaryAsync`, `RunTaskAsync`), `GenerationRequests.cs` (`ReadKeyAsync`, `PrepareCompressedAsync`), `GenerationCoordinator.cs` (`Pump`), `ContextCompressor.cs`
- `src/Mindweave.Core/Context/ContextPlanner.cs`, `ContextBudget.cs`; `src/Mindweave.Infrastructure/Sqlite/SqliteConnections.cs`
- The merge of 0.8.16 (01e4a1e), `docs/changes.md` for 0.7.19, 0.8.16 and 0.8.23, `docs/design/testing.md`, `STATUS.md`

## What the failing log says

One test failed, `A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 8000)`, after 55 s:

```
System.TimeoutException : Condition not reached within 15000 ms: async () =>
    await h.SummaryService.LatestTaskAsync(conversation, Ct) is { State: GenerationTaskState.Completed } s && s.Id == outcome.Task (ChatFlow.cs:53).
  at ChatHarness.UntilAsync … ChatHarness.cs:line 375
  at ChatFlow.SummarizeAsync … ChatFlow.cs:line 53
  at VeryLongConversationTests…is_summarized_on_a_small_window … VeryLongConversationTests.cs:line 38
```

That is all it printed. The diagnostics of 0.7.19 and 0.8.23 are in `ChatHarness.WaitForAnswerAsync` (`WhereItStoodAsync`, `ChatHarness.cs:276` and `:353`). This wait is the plain `ChatHarness.UntilAsync` (`ChatHarness.cs:419–437`), which names only the condition (`:478`). So the log does not say whether the summary task was queued, running or failed, how many requests it had made, or whether storage was paused. The same is true at 905dfce.

The test is an Infrastructure test in the `rest` job. It has no window, no layout and no rendering.

## Evidence for

1. **The runner was slow, and this test more than the rest.** Summed test time of the Infrastructure project: 2211.0 s in the failing attempt, 1430.4 s in the passing one, 465.1 s on Ubuntu for the same commit. The project took 9 m 27 s against 6 m 6 s.
2. **The conversation took about four times as long to write as usual.** The failed test ran 55.64 s. The wait took 15 s of it, so the 60 turns before it (`LongConversationAsync`, `VeryLongConversationTests.cs:81–98`) and the two service calls took about 40 s. The whole test normally takes 10–12 s on a Windows runner (13 later runs: mostly 9.5–12.5 s, tail 17.5 s, 23.9 s and 27.7 s in run 47687247848) and 3.7–5.0 s on Ubuntu. In the same failing attempt the 10,000 case took 18.2 s and passed, and the other three took 10.8–11.8 s, so the slowness came in a burst.
3. **Each turn pays for durable writes.** Every connection runs `PRAGMA synchronous = FULL; PRAGMA checkpoint_fullfsync = ON` (`SqliteConnections.cs:31`), and a turn commits several times (question, task, checkpoints, the finished answer, the request record). The test writes 60 turns of 1,000 characters on the real store, then polls storage every 20 ms (`ChatHarness.cs:279`). A Windows runner is 2–3 times slower than Ubuntu on this even on a good day.
4. **The deadline does not grow with the work.** `ChatFlow.SummarizeAsync` waits the default 5,000 ms of `UntilAsync`, three times as long on CI (`TestWaits.cs:16`, `:33`): 15 s. Every other caller summarizes a short conversation with one request. Here the summary task first compresses about 60,000 tokens for an 8,000 window inside its own slot (`TaskRunners.cs:60–65`): older runs are summarized together in larger runs, a run too large for one request is cut into pieces, each piece is one request, and the piece summaries are merged in rounds (`ContextCompressor.cs:176–220`). Each request is recorded with its own commit, each new context summary with another (`ContextCompressor.cs:101–102`, `:428`). The capacity that failed is the smallest of the three, so it has the most pieces.

## Evidence against

1. **Layout and render passes: refuted.** No UI is involved (item above).
2. **The performance work of 0.8.16: unrelated.** Its merge (01e4a1e, 2026-12-07) is two days after the failure and changed only the Desktop sidebar and conversation page, one line group in `SqliteCommands.cs`, and performance tests. Nothing on this test's path.
3. **The summary step is normally a small part of the test.** The two "can be continued" cases write the same 60 turns and then send one question; they take as long as the three "is summarized" cases (10.6–11.4 s against 10.8–11.0 s in the passing attempt). So the summary step normally takes about a second or less, the build about ten. For the step to pass 15 s it must have run at least 15 times slower than usual, while the build before it ran about 4 times slower. A burst can do that, but slowness alone at the measured factor does not reach the deadline.
4. **A summary task that failed looks exactly the same.** The condition waits for `Completed` only. A task that ended `Failed` never meets it, and the wait runs its full 15 s and prints the same message. Under a stall there are ways to fail fast: the harness gives the key store 1 second (`ChatHarness.cs:89`, `:504`; read in `RunTaskAsync`, `TaskRunners.cs:137`, and again for the background model), and work is admitted only while storage health allows (`GenerationCoordinator.cs:659`, `_health.TryAdmit()`; also before each compression request, `ContextCompressor.cs:96`). The log cannot tell a slow task from a failed or never-admitted one.
5. **I could not see** the number of requests the summary makes at capacity 8,000 (the test prints it only after the wait, line 41, and xUnit shows output only for failed tests), the split between build and summary in any run, or what ran beside this class at 05:39 of the failing run.

## Verdict

**Possible.** The slow runner is proved, and the fixed 15 s deadline on the one summary that makes many durable requests is a real weak point. But the measured slowdown (about 4 times) is too small to explain a step of about one second passing 15 s, and a failed or unadmitted task would have printed the same line. Layout, render and 0.8.16 are refuted.

## (b) The diagnostic to add

Where: `ChatFlow.SummarizeAsync` (`tests/Mindweave.Infrastructure.Tests/Chat/ChatFlow.cs:49–56`). Catch the `TimeoutException` of the wait and rethrow it with one more line. It is test code only.

What it prints:

- how long the harness had been up, how long `SummaryService.SummarizeAsync` took to return, and how long the wait ran (the three give the build time, which the log now only implies);
- the latest summary task as stored: `SummaryTaskStatus.Id` (and whether it is `outcome.Task`), `State`, `Error`, `Detail`, and seconds since `CreatedAt`;
- how many requests the fake client got since the call (`h.Client.Requests`), and how many of them are context summaries (`FakeChatClient.IsSummary`);
- how many `ai_request` rows and how many context summaries are stored for the conversation;
- `h.Health.IsBlocked` (storage paused or taking writes) and `h.Generation.UnfinishedCount`.

How to read the next failure:

- `Running`, with requests and stored rows still short of a full set: the task was working and too slow. Hypothesis confirmed.
- `Failed`, with its error and detail (for example a key read past its second): hypothesis refuted; the cause is the named error.
- `Queued`, or `Running` with no request made: the task was not admitted or did not get its slot; look at storage health and the slots, not at the amount of work.

If it is confirmed, the fix is one sentence: give this wait a deadline that fits a summary of many requests, or wait on the requests' progress instead of a fixed time.
