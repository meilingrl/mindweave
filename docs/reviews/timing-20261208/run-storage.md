# Puzzle RUN, hypothesis "storage": the run waits for storage

2026-12-08. A reading task: nothing was built or run. Sources are the code at `905dfce`, the code at `5f7cc1f`, and CI logs read with `gh`.

## Hypothesis

Storage is paused, or a storage write waits (the SQLite writer, a pause for backup or upkeep, a lock held across an await), while the run waits for it. That is why the run-path tests timed out on Windows CI.

It has three parts. They get different answers below:

1. Storage was paused (`StorageHealth.IsBlocked`).
2. A lock, a backup or upkeep held the writer.
3. Storage calls were simply slow (commits, reads, file flushes), and the run waited for each one.

## What I read

CI logs (all still available on 2026-12-08):

- Run 47343728882 attempt 1, commit `5f7cc1f`, job `test (windows-latest, rest)`, 2026-12-04. Attempt 2 was cancelled.
- Run 47874794921 attempt 1, commit `d45e565`, same job, 2026-12-07. The same kind of failure, after the 0.7.19 diagnostic.
- Run 47388549478 attempt 1, commit `6b81329` (VeryLongConversationTests), for the order of tests only.
- All failed `ci` runs from 2026-12-06 to 2026-12-08, searched for "taking writes" and "paused": only run 47874794921 has them.

Tests:

- `tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs` (at `5f7cc1f` and now): `StartAsync` 236-259, `WaitForAnswerAsync` 261-281, `WhereItStoodAsync` 353-372, `GetMessageAsync` 376-386, options 521-531.
- `tests/Mindweave.Infrastructure.Tests/Chat/WebRunFlowTests.cs` at `5f7cc1f`: `AskAsync` 48-53, the failing theory 135-159.
- `tests/Mindweave.Infrastructure.Tests/Chat/RunEndingTests.cs` at `5f7cc1f`: 38, 141-157, 188-194.
- `tests/Mindweave.Infrastructure.Tests/TempDataDirectory.cs`, `tests/Mindweave.Testing/FakeChatClient.cs` (`Hold`).

Source:

- `src/Mindweave.Infrastructure/Sqlite/SqliteWriteQueue.cs` (all), `SqliteDatabase.cs` 255-440 and 714, `SqliteConnections.cs` 18-44.
- `src/Mindweave.Application/Storage/StorageHealth.cs` (all), `Conversations/TerminalWrites.cs` (all).
- `src/Mindweave.Application/Conversations/AnswerRunner.cs` 140-306, `AnswerRunner.Run.cs` 76-200 and every `await` in it (lines 83-947), `GenerationCoordinator.cs` 645-675 and 822-845, `GenerationRequests.cs` 118-185.
- `src/Mindweave.Infrastructure/Resources/FileResourceBlobStore.cs` 43-90, `src/Mindweave.Core/Runs/Runs.cs` 82.

## What the logs say

The failing log of `5f7cc1f` has no diagnostic: it is from 2026-12-04, one day before 0.7.19 added it. It prints only the answer's state and text.

Three tests failed there, not four. "Answer … is Streaming" is the message of all three, not a test of its own:

| Test | Answer made (from its id) | Failure printed | Test time | Message |
| --- | --- | --- | --- | --- |
| WebRunFlowTests `The_rest_of_a_long_page…(mode: On)` | 13:34:04.96 | 13:34:33.2 | 28 s | Streaming, the whole final text |
| RunEndingTests `An_answering_round_cut_off…` | 13:34:24.35 | 13:35:25.5 | 1 m 17 s | Streaming, the held text |
| WebRunFlowTests `…(mode: Auto)` | 13:34:46.32 | 13:35:10.2 | 37 s | Streaming, no text |

The answer ids are time-ordered (version 7), so their first 48 bits give the time the answer was made.

What follows from the times:

- All three overlap one window, 13:34:05 to 13:35:25. They use three separate databases in three temp folders. So the whole test process was slow, not one database.
- Setup was slow too. RunEnding started at about 13:34:08 and made its answer at 13:34:24: 16 s for opening a database, one attachment and one question. The Auto case took 13 s for the same.
- The On case did all seven steps (three tool steps, four model steps) and stored the full final text within 15 s. Only the last writes were missing. It was slow, not stuck.
- Run 47874794921 (2026-12-07) says the same with the diagnostic: `storage taking writes, 1 unfinished, steps: Model Completed, Tool Completed, Model Completed, Tool Completed, Model Completed, Tool Running`, and in the second test six completed steps and `Model Running`. Five or six steps in 15 s, with a fake model and fake tools, is about 2.5 s a step.

RunEnding is a consequence, not a second cause. The run's duration limit is 3 s (`RunEndingTests.cs:38`). The limit is checked before each request (`AnswerRunner.Run.cs:132`; line 126 at `5f7cc1f`). If the first model step and the tool step together take more than 3 s, the held request becomes the last request, and the last request is allowed the duration plus `FinalRequestGrace`, one minute (`AnswerRunner.Run.cs:175`, `Runs.cs:82`). The cut then comes 63 s after the run started. The test waits 60 s (20 000 ms, three times on CI). The log fits exactly: 60 s of "Streaming" with the held text.

## Evidence for

- Every step of a run waits for storage several times: `AddStepAsync` (`AnswerRunner.Run.cs:172, 471, 628`), the request record (313), `FinishStepAsync` (317, 476, 865), the tool result (802), checkpoints every 50 ms (`AnswerRunner.cs:289-297`), and `FinishAnswerAsync` (`AnswerRunner.cs:266`). None has a time limit.
- Every commit is synced to the disk: the writer opens with `PRAGMA synchronous = FULL` (`SqliteConnections.cs:31`) in WAL mode (`SqliteDatabase.cs:714`). A slow disk flush is paid on each write.
- A tool result is flushed to the disk synchronously on a pool thread (`FileResourceBlobStore.cs:65`).
- Every read opens a new connection on a pool thread (`SqliteDatabase.cs:347-380`; pooling is off, `SqliteConnections.cs:40`). The test's own wait does two such reads every 20 ms (`ChatHarness.cs:376-386`).
- The slow setups (13 s and 16 s) are mostly storage work: a new database with every migration, each in its own synced transaction.
- The temp folders are under `Path.GetTempPath()` (`TempDataDirectory.cs:14`), which on the runner is the system drive, and about 1 800 tests each make a database there.

## Evidence against

- Not paused. The 2026-12-07 failures print "storage taking writes" at the moment of the timeout, with steps still completing. A pause also cannot look like these failures: the next model request ends the run as Failed, StorageUnavailable (`AnswerRunner.Run.cs:160-163`), which is a finished answer, so the test would fail on an assertion, not time out. And the harness retries kept writes every 50 ms (`ChatHarness.cs:521`).
- No lock across an await. The writer is one dedicated thread that runs synchronous work items (`SqliteWriteQueue.cs:56-66`). `_readGate` is held for a few lines with no await (`SqliteDatabase.cs:313-322, 335-341`). `_lifecycleGate` is taken only to open, close and restore. `TerminalWrites._flushGate` is taken only after a write has failed.
- No backup or upkeep on this path. `BackupAsync` is called only before deleting a conversation or a workspace and before a restore. Nothing in these tests does that.
- No lock between databases. Each test has its own file, writer thread and connections. Readers do not block the writer in WAL mode.
- The steady 2 to 2.5 s a step, on two different days, reads more like a fixed scheduling delay than like disk noise. Every storage call comes back through the thread pool: reads run in `Task.Run`, and a write's completion uses `RunContinuationsAsynchronously` (`SqliteWriteQueue.cs:75`). A starved pool delays each of them by about the same amount while the disk is idle. The logs cannot tell the two apart.

## What I could not see

- How long any single write, read or flush took. The 0.7.19 diagnostic prints the pause flag and the steps; the 0.8.23 one adds step times. Neither splits a step into storage time and waiting time. No failure has happened since 0.8.23 (`908f519`), so its output has not been seen yet.
- Which other tests ran in the same window. The log lists only failed and skipped tests.
- The runner's disk and CPU load.

## Verdict

**Possible**, in its third part only.

- Paused storage: refuted.
- A lock, a backup or upkeep: refuted.
- Slow storage calls: possible, not shown. The runs were slow in every part, storage is the largest part of what they do, and nothing measured it.

## The diagnostic to add

One line more in the timeout message, so the next failure says where the seconds went.

Where:

1. `src/Mindweave.Infrastructure/Sqlite/SqliteWriteQueue.cs`. Stamp each work item when it is queued, when `Run` starts and when it ends (`Stopwatch.GetTimestamp`). Keep four numbers: writes run, total and longest time waiting in the queue, total and longest time running (work plus commit).
2. `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs`, `ReadCoreAsync` (347). Keep: reads run, total and longest time from the call until the work starts on a pool thread, total and longest time running (open, read, close).
3. Expose both as one internal value on `SqliteDatabase`.
4. `tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs`, `WhereItStoodAsync` (353). Print that value, and two probes timed at that moment: an empty `Database.WriteAsync`, and an empty `Task.Run`. Print `ThreadPool.ThreadCount` and `ThreadPool.PendingWorkItemCount` too.

What it prints, for example:

`writes 41: queued 0.020 s (longest 0.004), ran 11.300 s (longest 0.900); reads 310: waited 0.400 s (longest 0.030), ran 2.100 s (longest 0.050); now: empty write 0.700 s, empty Task.Run 0.002 s; pool 12 threads, 0 pending`

How to read it:

- Writes or reads "ran" for most of the wait, and the empty write is slow while the empty `Task.Run` is fast: storage is the cause. Confirmed.
- "Ran" totals are small, and reads "waited" long or the empty `Task.Run` is slow or many items are pending: storage was idle and the thread pool was the bottleneck. Refuted.
- Both small: the time went somewhere else in the step. Refuted.

If it is confirmed, the fix is one of: fewer synced commits per step, or test databases that do not sync to the disk.
