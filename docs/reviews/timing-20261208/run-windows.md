# Puzzle RUN, hypothesis "Windows runner"

Date: 2026-12-08. Reading only: no build, no test run. Worktree `task/timing-puzzles` at 905dfce.

## Hypothesis

The run-path timeouts on Windows CI come from something specific to the Windows runner: timer resolution, slow start of a child process (fake MCP server, test host), file locking or antivirus on the data directory, or the thread pool starting slowly under 3 shards.

## What I read

CI (with `gh`, read-only):

- Run 47343728882 (commit 5f7cc1f, 2026-12-04), attempt 1, job `test (windows-latest, rest)` 145077877291: full log. This is the failure the puzzle names. It is older than the 0.7.19 diagnostic, so the messages carry only the answer's state and text.
- Run 47874794921 (commit d45e565, 0.8.21, 2026-12-07), attempt 1: the same job failed again in `WebRunFlowTests`, with the 0.7.19 diagnostic. Also its attempt 2 (passed) and the Ubuntu `rest` job of attempt 1, for comparison.
- The failed-step logs of 13 other failed or rerun `ci` runs between 2026-12-03 and 2026-12-07, to look for more run-path timeouts. Found one more of this kind: `VeryLongConversationTests` on 6b81329 (already in STATUS.md).

Code:

- `tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs` (`WaitForAnswerAsync` 261-281, `WhereItStoodAsync` 353-372, `GetMessageAsync` 376-386)
- `tests/Mindweave.Infrastructure.Tests/Chat/WebRunFlowTests.cs` and `RunEndingTests.cs`, as of 5f7cc1f and now
- `tests/Mindweave.Testing/TestWaits.cs`, `tests/Mindweave.Testing/FakeChatClient.cs` (the held reply, 427-451), `tests/Mindweave.Infrastructure.Tests/TempDataDirectory.cs`
- `src/Mindweave.Application/Conversations/AnswerRunner.Run.cs` (the request loop 128-320, the tool steps 471-476, 628-865), `TerminalWrites.cs`
- `src/Mindweave.Infrastructure/Sqlite/SqliteWriteQueue.cs`, `SqliteConnections.cs` (18-44), `SqliteDatabase.cs` (`WriteAsync` 268, `ReadAsync` 311-380, `CreateNew` 687)
- `.github/workflows/ci.yml`, `Directory.Packages.props` (xunit.v3 3.2.2; there is no `xunit.runner.json`)

## What the logs say

The three failures on 5f7cc1f (log lines 273-303 of the job):

| Test | Ended (UTC) | Took | Its wait | Message |
| --- | --- | --- | --- | --- |
| `WebRunFlowTests.The_rest_of_a_long_page…(mode: On)` | 13:34:33 | 28.8 s | 15 s | `Answer … is Streaming: '瓦特在 1769 年取得了分离冷凝器的专利。'` |
| `WebRunFlowTests.The_rest_of_a_long_page…(mode: Auto)` | 13:35:10 | 37.0 s | 15 s | `Answer … is Streaming: ''` |
| `RunEndingTests.An_answering_round_cut_off_at_the_run_duration…` | 13:35:25 | 77.8 s | 60 s | `Answer … is Streaming: '瓦特改良了蒸汽机，这使得'` |

The test "whose name contains Answer and is Streaming" is not a fourth test: "Answer … is Streaming" is the text of the `TimeoutException` of these three (`ChatHarness.cs:276`).

All three ran in one process (`Mindweave.Infrastructure.Tests.dll`) and overlap in one window, about 13:34:04 to 13:35:25.

The two failures on d45e565 (0.8.21), same job, with the diagnostic:

- `Search_and_page_calls_are_counted_per_tool_in_statistics`, 25.3 s: `storage taking writes, 1 unfinished, steps: Model Completed, Tool Completed, Model Completed, Tool Completed, Model Completed, Tool Running`
- `A_page_from_the_results_is_read_without_asking…`, 21.1 s: `… steps: Model Completed, Tool Completed, Model Completed, Tool Completed, Model Completed, Tool Completed, Model Running`

No failure of this kind has happened since 0.8.23, so no log has the per-step times yet.

## Evidence for

1. **The run was moving, slowly.** On d45e565 the run had finished five and six steps when the 15 s ran out, and storage was taking writes. It was not stuck at one await. On Ubuntu the same tests are not in the over-budget list at all (under 3 s).
2. **The time outside the wait was slow too.** The tests took 13.8 s, 22 s and 17.8 s more than their wait. That part is building the harness, creating the database, sending the question and closing. None of it is the run loop.
3. **Other tests in the same process stalled at the same time, and passed.** In the 5f7cc1f job (test timings step): `McpRunFlowTests.A_tool_turned_off…` 40.2 s, `McpRunFlowTests.Huge_output…` 25.3 s, `UnexpectedFailureTests` 30.7 s, 19.4 s and 15.1 s. With the two failing classes these are four classes, which is how many xUnit runs at once on a 4-core runner. In the d45e565 job: `SummaryLinkFlowTests` 25.6 s and 19.9 s, `RunEvalTests` 25.0 s and 20.1 s, `ResourceStoreTests.A_backup_made_before_deleting_a_workspace…` 21.4 s, beside the two `WebRunFlowTests` failures at 25.3 s and 21.1 s. `ResourceStoreTests` has no run loop and no model.
4. **The stall also happens in a Windows run that passes.** Attempt 2 of the same run: `ManualBackupJoinFlowTests` seeds 40 and 38 took 21.3 s and 19.1 s, `LinkSuggestionTests` 19.8 s and 18.9 s, `RecapTests` 16.0 s and 14.3 s. It passed because no 15-second wait was under the stall.
5. **Ubuntu has no such stall.** Same commit, same tests: the Infrastructure tests sum to 560.9 s on Ubuntu and to 2189.3 s (failed) and 1801.1 s (passed) on Windows. The slowest Ubuntu test took 6.0 s. Tests over the 3 s budget: 16 on Ubuntu, 167 and 106 on Windows.
6. **The code has two costs that are much higher on Windows.** Every commit syncs the log to the disk (`PRAGMA synchronous = FULL`, `SqliteConnections.cs:31`); on Windows that is a real flush per commit. Every read opens a new connection to the file and closes it, on a pool thread, blocking (`SqliteDatabase.cs:347-380`); the wait loop does two such reads every 20 ms (`ChatHarness.cs:268, 376-386`). A run step is at least two commits (`AnswerRunner.Run.cs:172, 313, 317`). The data folder is under the system temp folder (`TempDataDirectory.cs`), on the runner's system drive.

So a stall of 15 to 25 s (once about 60 s) hits everything the test process is doing on the Windows runner, and a test fails when its 15-second wait lies inside one.

## Evidence against

Three of the four named mechanisms do not fit:

- **Timer resolution: refuted.** Windows timers are coarse by about 15 ms. The waits lost 15 to 60 s. The only real timers on the path are the 20 ms poll (`ChatHarness.cs:279`) and the run's duration limit (`AnswerRunner.Run.cs:176`).
- **Slow start of a child process: refuted for these tests.** `WebRunFlowTests` and `RunEndingTests` start no child process: the search service, the page reader and the model are in-process fakes. The test host was already 4 minutes into the run. (`McpRunFlowTests`, which does start a fake server, stalled in the same window on 5f7cc1f, but no MCP class ran in the stall on d45e565.)
- **The thread pool under 3 shards: refuted as stated.** These tests are not in a desktop shard. They run in the `rest` job, on a machine of its own (`ci.yml` 30-33); `DESKTOP_SHARDS` is only an environment value there.
- `RunEndingTests` does not look like plain slowness. Its run has a 3-second limit, and 60 s later the answer was still Streaming with the held text. The cut needs a timer callback on the pool, then two or three commits. Either the pool or the disk gave it almost nothing for a minute.

What is left is disk and file work on the data folder (sync per commit, open and close per read, antivirus), or the thread pool of the one test process being starved by those blocking reads, or the runner's machine itself pausing. The logs cannot tell these apart.

## What I could not see

- No per-step times: 0.8.23's diagnostic has not fired yet.
- What the machine was doing in the stall: processor, disk, antivirus. The log has no such data. I do not know whether Defender's real-time scanning is on in the runner image.
- Which tests ran at which second. The test results (TRX) of 5f7cc1f are gone (no artifact listed). Those of run 47874794921 are still there (`test-results-windows-latest-rest`, 768 KB, not expired). I did not download them; they hold each test's start and end time and would show the stall window exactly.
- Whether the Windows hardware machine shows the same stall. The evidence is only from hosted runners.

## Verdict

**Possible.** That the cause is on the Windows runner and outside the run loop is well supported: the stall hits unrelated tests in the same process, also in passing runs, and never on Ubuntu. Which mechanism it is cannot be told. Timer resolution, child process start and "3 shards" are refuted. Disk or antivirus on the data folder, pool starvation inside the test process, and a pause of the whole machine all remain.

## (b) The diagnostic to add

Where: `ChatHarness.WaitForAnswerAsync` and `WhereItStoodAsync` (`tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs:261-281, 353-372`). Tests only.

During the wait, keep the worst value seen, since the stall may be over when the wait ends:

1. The slowest single `GetMessageAsync` (a read: open, two selects, close).
2. The largest overrun of the 20 ms `Task.Delay` (asked 20 ms, came back after how long).
3. `Process.TotalProcessorTime` and `GC.GetTotalPauseDuration()` at the start of the wait.

When the wait runs out, measure once and print one more part of the message:

4. Pool: `ThreadPool.ThreadCount`, `ThreadPool.PendingWorkItemCount`, and how long a queued `Task.Run(() => { })` took to start.
5. Disk: how long one empty `Database.WriteAsync` took (one commit, one sync), and how long it took to create, flush to disk and delete a 4 KB file in `DataDirectory`.
6. Clock: how long `Thread.Sleep(20)` took on the current thread.
7. Processor time used by the process during the wait, and the total GC pause during the wait.

Printed like: `slowest read 6.210 s, slowest 20 ms delay 4.870 s; pool 11 threads, 240 queued, a queued item started after 3.900 s; commit 0.004 s, file flush 0.006 s; sleep 20 ms took 0.021 s; process used 9.8 s of processor in 15.0 s, GC paused 0.110 s`.

How the next failure reads:

- Queued item slow, commit and file flush fast: the pool of the test process is starved. Not the disk.
- Commit, file flush or read slow, queued item fast: disk or antivirus on the data folder.
- `Thread.Sleep(20)` itself takes seconds, or processor time is near zero with everything slow: the machine paused the process.
- All of it fast, and 0.8.23's step times show one long step: the cause is in the run, not the runner. The hypothesis is refuted.

Cheap check before that: read the TRX of run 47874794921 and list the tests whose time spans 17:16:11 to 17:17:01. If every class running then lost about 20 s, the stall is of the process or the machine, not of a test.

No fix is proposed beyond this: once the diagnostic names the mechanism, the fix is on that side (where the test data lives and how it syncs, or the pool's minimum threads in the test process), not a longer wait.
