# Puzzle LONG: verdict

Reading only, 2026-12-08, on `task/timing-puzzles` at 905dfce. Nothing was built or run. One report was checked: [long.md](long.md) (its own verdict: possible).

**Outcome: diagnostic needed.**

## What is known

- CI run 47388549478, commit 6b81329. Job 145235388924 `test (windows-latest, rest)` failed; its rerun, job 145244775363, passed. The Ubuntu job of the same run (145235389111) passed.
- One test failed: `VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 8000)`, after 55.64 s. The same test took 11.00 s in the rerun and 4.98 s on Ubuntu.
- The message: `Condition not reached within 15000 ms … LatestTaskAsync(conversation, Ct) is { State: GenerationTaskState.Completed } s && s.Id == outcome.Task (ChatFlow.cs:53)`. So `SummaryService.SummarizeAsync` returned an accepted task (`ChatFlow.cs:51–52`), and 15 s later (5 s × 3 on CI, `TestWaits.cs:16`, `:33`) that task was not stored as completed.
- The wait is the plain `ChatHarness.UntilAsync` (`ChatHarness.cs:419–437`). Its message names only the condition (`:478–479`). The diagnostics of 0.7.19 and 0.8.23 are in `WaitForAnswerAsync` (`:276`, `:353`) and did not apply. The log does not say whether the task was queued, running or failed.
- About 40 s of the 55 s went before the wait: the 60 turns of `LongConversationAsync`. That is about 4 times the usual.
- No artifact is listed for the run, so I could not read the TRX (start times of the neighbouring tests).

## Hypotheses

### 1. The summary does too much work for a 15-second wait (long.md) — likely in part, not proved

Checked and confirmed:

- The path is reachable. With capacity 8,000 the plan is compressed, so the summary task first runs `PrepareCompressedAsync` in its own slot (`TaskRunners.cs:60–65`). Runs are joined into larger runs (`ContextPlanner.cs:150–154`, `:219–260`), each joined run is written from the original messages in pieces and merged (`ContextCompressor.cs:176–220`). Every request writes a trace row and every new summary a row of its own (`ContextCompressor.cs:101–102`, `GenerationRequests.cs:223–226`). 8,000 is the capacity with the most pieces, and it is the one that failed.
- It is the only caller of `ChatFlow.SummarizeAsync` whose summary needs many requests, and the wait is the default 5 s.
- macOS and Linux run the same code. Nothing in the path is Windows-only. Ubuntu runs the whole test in 4–5 s and Windows in 10–12 s, so only Windows is near the edge. A rerun passes because the runner is back to its usual speed.

Where the report is wrong or weak:

- Its main objection is that the measured slowdown (4 times) is too small. That number is the average over the 40 s build. The same log shows a much stronger burst: `ImportFlowTests.The_network_shows_every_dot…` 31.28 s, `ConversationDeleteFlowTests.A_cascading_delete…` 29.88 s and `Background_titles…` 26.86 s, `DiskFullTests.A_write_that_does_not_fit…` 19.98 s. None of these is over the 3 s budget in the rerun's list. That is 7 to 10 times or more. The failing job has 171 tests over budget, the rerun 89. So a factor of 10 in the 15 s of the wait is not far-fetched.
- "The summary step takes about a second" rests on comparing the "is summarized" and "can be continued" cases. Both do the same compression (the answer task compresses too), so the comparison says little. By my count from the code, the step makes some tens of requests (roughly 30–60) and as many commits or more, against 300–400 commits for the build. That gives 1–2 s on a normal Windows runner. I could not see the real number: the test prints it only after the wait (`VeryLongConversationTests.cs:41`).
- "A stall could fail the task fast through the key store's 1-second limit" is refuted. The harness's `MemoryCredentialStore.ReadAsync` returns a finished task unless `Hangs` is set (`MemoryCredentialStore.cs:30–34`), so `WaitAsync` in `CredentialStores.cs:124` cannot time out here.
- Layout, rendering and 0.8.16: refuted, as the report says. The test has no window, and 0.8.16 came later.

Verdict: the amount of work alone does not reach 15 s. The amount of work times a burst of the size seen in the same log does. Most likely, not proved.

### 2. The task ended as failed, and the wait could never be met — possible, less likely

`RunTaskAsync` writes `Failed` for several endings (`TaskRunners.cs:154–172`), and the condition accepts only `Completed`. In this test the reachable ones are storage ones: `StorageAdmissionRefusedException` when storage health is blocked (`ContextCompressor.cs:96–99`, `GenerationRequests.cs:173–176`), or a `StorageWriteException` from `summaries.AddAsync` (SQLite busy or I/O error, `StorageFailures.cs:12–20`). There is one writer and readers do not block it, so busy is unlikely; an I/O error from a scanner on a Windows runner cannot be ruled out. The timing fits equally (the wait runs its full 15 s), Windows-only fits, and a rerun passes. Against it: it needs a second accident on top of the slowness that the log proves. Deterministic failures (a context that does not fit, an unusable summary) are out, since the rerun passed on the same code.

### 3. The task stayed queued — unlikely

`Pump` starts queued work when a slot is free and storage admits (`GenerationCoordinator.cs:659`). Work ending calls `Pump` again (`:813–823`). Only a blocked storage health keeps it queued, which is hypothesis 2 in another form. I found no lost wake-up by reading.

### 4. Nobody followed this: the whole test process stalled, whatever the test's own work

The evidence above (unrelated tests at 20–31 s, normally under 3 s) points at the process or the runner, not at this test. The summary step depends on the thread pool at every step: `Task.Run` for the task (`GenerationCoordinator.cs:671`), `Task.Run` and a fresh connection for every read (`SqliteDatabase.cs:347–348`), `Task.Yield` in every fake request (`FakeChatClient.cs:359`). Tests that block pool threads (child processes in `TransactionKillTests`, 32.40 s; `StoragePerformanceTests.Smoke`, 27.25 s) ran in the same job. A starved pool or a frozen runner would stop a one-second step for 15 s. If this is the cause, a longer deadline for this one wait is the wrong fix, and the other Windows timeouts in STATUS.md may share it. I could not see pool numbers or the neighbours' start times.

## Diagnostics to add

Both are test code only.

1. **`ChatFlow.SummarizeAsync`** (`tests/Mindweave.Infrastructure.Tests/Chat/ChatFlow.cs:49–56`): when the wait runs out, add to the message: the latest summary task's `State`, `Error`, `Detail` and seconds since it was made; how many requests the fake client got since the call and how many are context summaries; `h.Health.IsBlocked`; `h.Generation.UnfinishedCount`. It settles hypothesis 1 against 2 and 3: `Running` with requests still coming means slow; `Failed` names its error; `Queued` or no request means not admitted.
2. **`ChatHarness.UntilAsync` and `NotReached`** (`tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs:398–437`, `:478–479`): count the polls and keep the longest gap between two polls, and add them with `ThreadPool.PendingWorkItemCount` and `ThreadPool.ThreadCount` to every timeout message. A healthy 15 s wait polls several hundred times. A few polls with gaps of seconds, or a long pool queue, means the process stalled (hypothesis 4). Hundreds of polls with a task still `Running` and few requests made means the work itself is slow (hypothesis 1). This serves every plain wait, not only this test.

To provoke it later on a quiet machine, with the diagnostics in place:

```
scripts/test.sh repeat 30 "FullyQualifiedName~VeryLongConversationTests" tests/Mindweave.Infrastructure.Tests --load
```

The project is a path from the repository root (`scripts/test.sh:173–182`). Off CI the wait is 5 s, not 15 s (`TestWaits.cs:33`), so a local failure is nearer; `MINDWEAVE_TEST_WAIT_SCALE=3` gives CI's wait. The busy loops of `--load` load the processors, not the disk or the thread pool, so a clean result does not clear hypothesis 4. If the wait is confirmed as too short for the work, the fix is to wait on the requests' progress or give this wait a longer deadline. If the process stalled, the fix belongs to the suite's load, not to this test.
