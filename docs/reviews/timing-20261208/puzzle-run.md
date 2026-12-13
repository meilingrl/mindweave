# Puzzle RUN: verdict

2026-12-08, worktree `task/timing-puzzles` at 905dfce. A reading task: nothing was built or run. I read the three reports (`run-storage.md`, `run-ui-thread.md`, `run-windows.md`), then checked their main claims against the code and against the two CI logs myself.

**Outcome: diagnostic needed.** One part has a cause (why `RunEndingTests` waited a full minute). Why the runs crawled at all is not found.

## What is known

Checked in the log of run 47343728882, attempt 1, job 145077877291 (5f7cc1f, 2026-12-04), and of run 47874794921, attempt 1, job 146823485738 (d45e565, 2026-12-07).

1. **Three tests failed on 5f7cc1f, not four.** "Answer … is Streaming" is the message of all three (`ChatHarness.cs:276`), not a test (log lines 273-298).
2. **The times.** The answer ids are version 7, so they carry the time the answer was made. With the log's end time and duration of each test:

   | Test | Started | Answer made | Wait ended | Reported |
   | --- | --- | --- | --- | --- |
   | WebRunFlow `…(mode: On)` | 13:34:04.4 | 13:34:05.0 | 13:34:20 | 13:34:33.2 |
   | RunEnding `An_answering_round_cut_off…` | 13:34:07.7 | 13:34:24.4 | 13:35:24.4 | 13:35:25.5 |
   | WebRunFlow `…(mode: Auto)` | 13:34:33.2 | 13:34:46.3 | 13:35:01.3 | 13:35:10.2 |

   On d45e565: answers made 17:16:11.7 and 17:16:42.3, setup under 1 s both times, reported 10 s and 5 s after the wait ended.
3. **The runs moved, slowly.** On d45e565 the timeout line says `storage taking writes` and lists five and six completed steps in 15 s. The On case on 5f7cc1f had stored its whole final text. Model, search and pages are in-process fakes.
4. **It was not only the run.** Setup took 0.5 s (On), then 16.6 s (RunEnding) and 13 s (Auto) a moment later. Closing the harness after the timeout took 5 to 13 s. Tests of other classes that passed took 15 to 40 s in the same job (`McpRunFlowTests` 40.2 s and 25.3 s, `UnexpectedFailureTests` 30.7 s, 19.4 s, 15.1 s; on d45e565 `SummaryLinkFlowTests`, `RunEvalTests`, `ResourceStoreTests`). So one process had a bad stretch of about a minute; each test has its own database and folder.
5. **Windows only so far.** The reader of the Windows report compared the Ubuntu job of the same commit: 560.9 s summed against 2189.3 s, slowest test 6.0 s. I did not recheck the Ubuntu numbers.
6. **No log has step times yet.** The 0.8.23 diagnostic (`ChatHarness.cs:353-372`) has not fired: no such failure since 908f519.

## Hypotheses

### Storage (`run-storage.md`): paused and locked refuted; slow disk unlikely as told

- **Paused storage: refuted.** I agree. `AnswerRunner.Run.cs:160-163` ends a run as Failed when storage refuses, which is a finished answer, so the wait would return. The d45e565 line says "taking writes".
- **A lock, backup or upkeep: refuted.** I agree. The writer is one thread running synchronous items (`SqliteWriteQueue.cs:56-66`); nothing in these tests makes a backup.
- **Slow disk commits: possible, but two things speak against it.**
  - The report says every migration is its own synced transaction. It is not: all migrations run in one transaction (`SqliteDatabase.cs:721-733`). So the slow setups are not "many synced commits".
  - In both d45e565 failures and in the On case, setup (create the database, three or four queued writes) took under 1 s, and the run that followed directly needed more than 15 s for about twenty writes. A disk that slow would have slowed the setup writes too. A burst that began just then cannot be excluded.
- **What the report did not see:** a write is not only disk. The writer thread sleeps in `reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult()` (`SqliteWriteQueue.cs:59`) on a channel with `SingleReader = true` and the default asynchronous continuations (line 13). As far as I know the runtime, the wake-up then goes through the thread pool. The caller's continuation does too (`RunContinuationsAsynchronously`, line 75). So an idle writer needs two pool hops per write, and "writes were slow" does not show a slow disk.
- Would it fail on macOS or Linux: not shown. Why a rerun passes: the stretch is rare and short.

### UI thread and real-clock deadlines (`run-ui-thread.md`): UI part refuted; RunEnding part confirmed by reading

- **Starved UI thread, unpumped dispatcher: refuted.** The tests are in `Mindweave.Infrastructure.Tests`, which has no Avalonia and no dispatcher. The wait polls the database every 20 ms (`ChatHarness.cs:266-280`); there is no event to miss.
- **RunEnding's one-minute wait: cause found, as a consequence.** I checked each link:
  - the limit is 3 real seconds (`RunEndingTests.cs:39`), measured by a `Stopwatch` (`AnswerRunner.Run.cs:84`);
  - the limit is tested before each request (line 132); once reached, the next request is the last one (line 141);
  - the last request is allowed `Duration + FinalRequestGrace` (line 175), and the grace is one minute (`Runs.cs:82`);
  - so when the first request and its tool step take over 3 s, the held request is cut 63 s after the run began; the test waits 20 000 ms × 3 = 60 s.
  - The times fit: wait ended 13:35:24.4, failure reported 1.1 s later, text is the held text.
  - This needs only two steps slower than 3 s together. It can happen on any slow machine, also macOS under load. It does not explain why the steps were slow.
- **The report's repro (`Duration = 1 ms`) is doubtful.** The limit is then reached before the first request, so the first scripted reply, a tool call, answers the last request, and that case takes another branch (`AnswerRunner.Run.cs:292`, `calling && !final`). A safer repro is below.
- **WebRunFlow: no deadline outside `TestWaits` on the path.** I agree.

### Windows runner (`run-windows.md`): the frame holds; no mechanism shown

- **Timer resolution: refuted.** 15 ms against 15 to 60 s.
- **Child process start: refuted for the failing tests.** They start none. Tests that do start one (`McpRunFlowTests`, `TransactionKillTests`) ran in or near both bad stretches; that is a lead, not a finding.
- **"3 shards": refuted as worded.** The `rest` job has a machine of its own.
- **A stretch that hits the whole test process on Windows: supported** by point 4 above. Disk or antivirus, pool starvation, or a paused machine: the logs cannot tell.
- A rerun passes because the stretch is short and a test fails only when its whole wait lies inside it. The passing attempt 2 had such stretches too (the report's numbers; I did not recheck them).

## The hypothesis nobody followed: a starved thread pool in the test process

Two reports name it in passing; none followed it. The evidence points to it more than to the disk:

- Everything on the run path goes through the pool: each read is a `Task.Run` (`SqliteDatabase.cs:347`), each write needs the two hops above, plus the 20 ms poll and the 50 ms checkpoint timer (`AnswerRunner.cs:289`).
- A starved .NET pool adds a thread only about every half second. A step is two or three writes, so four to six hops: 2 to 3 s a step. The logs show about 2.5 s a step on both days. This fit is suggestive, not proof.
- It explains fast setup next to a slow run in the same test (setup is one `Task.Run` and a few writes; a run is dozens of hops).
- It explains why unrelated classes in the same process stall together while each has its own database.
- What I could not find by reading: what blocks the pool threads. Candidates are the blocking reads themselves (open, read and close a file per call, slower on Windows), and tests that block a thread on purpose (`ExitStopTests.cs:142`, `WindowsSelectionTests.cs:298`, `WindowsSelectionReader.cs:173`, the child-process tests). Which tests ran in the stretch is not in the log.

## Outcome: diagnostic needed

Two things, both in tests only.

1. **Measure pool, disk and clock when a wait runs out.** Where: `ChatHarness.WaitForAnswerAsync` and `WhereItStoodAsync` (`tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs:261-281, 353-372`).
   - During the wait keep the worst seen: the longest overrun of the 20 ms `Task.Delay`, and the slowest `GetMessageAsync`.
   - At the timeout print: `ThreadPool.ThreadCount`, `ThreadPool.PendingWorkItemCount`, how long an empty queued work item took to start, how long one empty `Database.WriteAsync` took, and the processor time the process used during the wait.
   - What it settles: queued item slow and many pending, commit fast: the pool is starved. Commit or read slow, queued item fast: disk or antivirus. Almost no processor time and everything late: the machine paused the process. All fast: the cause is inside one step, and the 0.8.23 step times name it.
   - The counters in `SqliteWriteQueue` that the storage report asks for are not needed for this.
2. **Find which tests ran in the stretch.** No code: the TRX of run 47874794921 (`test-results-windows-latest-rest`, not expired on 2026-12-08) has every test's start and end. List the tests that span 17:16:11 to 17:17:02. I did not download it in this reading task. If the pool is starved, this names the tests that hold its threads.

Separate from the diagnostic, the RunEnding part can be shown on a quiet machine. Add a test tool (through `ChatHarness.StartAsync(tools: …)`) that waits 3.5 s before it returns, let the first request call it, then `Hold(Opening, "这使得")` as in the failing test, with `runLimits: ShortRun` and `timeoutMs: 20_000`. Expected without CI scaling: `TimeoutException` after 20 s, `is Streaming: '瓦特改良了蒸汽机，这使得'`, and the line ends with `limit Duration`. If the answer ends Stopped within a few seconds, this part is refuted. The fix is the report's: reach the limit only after the held request has started.

## What I could not see

- Step times of any failure, and what the runner's processor, disk and antivirus were doing.
- The order and overlap of tests inside the bad stretch.
- Whether the channel wake-up really takes a pool hop in this runtime version: read from memory of the runtime, not from its source.
- Any failure of this kind on macOS, Linux or the real Windows machine.
