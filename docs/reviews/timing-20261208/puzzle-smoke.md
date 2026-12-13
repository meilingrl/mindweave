# Puzzle SMOKE: verdicts and outcome

Date: 2026-12-08. Worktree `timing-puzzles`, commit 905dfce. Reading only: nothing was built or run.
Inputs: `smoke-unbounded.md`, `smoke-shared.md`, the code, the kept suite output, and CI logs read with `gh`.

**Outcome: diagnostic needed.** No reading of the code shows a wait that fails to end. Two diagnostics are named at the end.

## What is known

1. The whole record is four lines of suite output
   (`/private/tmp/claude-501/s/210836599353/scratchpad/full-emptybranch-2.log` lines 137-141):
   shard 1 had no summary, no test finished for 300 s, and one test was listed:
   `HUNG: …WorkspacePerformanceTests.Smoke (running for 300 s)`.
2. The shard log is gone. Its path was inside a worktree that no longer exists. A search of both project folders
   found only shard logs of 2026-11-24 and 2026-12-03, older than the test (added 2026-12-07, cdb4227).
3. "Running for 300 s" equals the limit. In `scripts/test-shards.py` lines 157-165 that means Smoke's `STARTING`
   and the last `FINISHED` were read in the same one-second poll. Nothing finished after Smoke started.
4. `watch` lists up to three unfinished tests (line 164) and listed one. No other test was between `STARTING` and
   `FINISHED`.
5. The machine was not unusually slow. Shard 0 of that run took 822.6 s. In the four other suite outputs in the
   same folder it took 906, 932, 1056 and 1232 s. Shard 1 normally runs 1,400 to 2,000 s; it was ended at about
   824 s, so Smoke started about 520 s in, a third of the way through.
6. The two full suites after it (`full-emptybranch-3.log`, `full-recap.log`) passed shard 1 with 859 tests.
7. CI: the test has run on Linux and Windows in about eleven `ci` runs since it was added. Five of them failed. I
   searched their failed logs (runs 47699682826, 47703319416, 47707057751, 47711307934, 47791588008) for `HUNG`,
   `Hung test` and `WorkspacePerformanceTests`: nothing. macOS runs on CI only when asked (`ci.yml` line 28).
8. Every `Pump` in the test has a 30 s limit that fails with "Not done within 30 s"
   (`WorkspacePerformanceTests.cs:183`). A slow step would have failed, not hung. So the 300 s were spent in one of:
   an `await` without a limit, `Settle()` (line 191), a `RunJobs()` that did not return (line 175), or before the
   test body got the UI thread.

Not seen by anyone: the step Smoke stood at, any stack, the tests that ran before it.

## Hypothesis 1: a wait without a limit in the exit or start path (`smoke-unbounded.md`)

Report's verdict: possible. **Mine: possible, not supported. No wait on the path was found that can stay open.**

Checked myself:

- The waits exist and Smoke reaches them three times: `DesktopHarness.cs:153-155` and `:176`
  (`Timeout.InfiniteTimeSpan`), `AppHost.cs:308-340`, `AppStartup.cs:168` (`CancellationToken.None`). True.
- "Nothing is asked for, so `ShutdownAsync` has nothing to wait for." Mostly true. The harness holds recaps,
  background names and recommendations on a clock that stands still (`DesktopHarness.cs:49-55`). With nothing
  running, `StopForExitAsync` waits on an empty set (`GenerationCoordinator.cs:524-525`).
- One thing does run: the meaning index starts with every session (`AppStartup.cs:322-333`) and makes a pass
  through the database on pool threads. Its stop is sound: the loop leaves on the stop token
  (`MeaningIndex.cs:311-349`), and the pass's reads and writes take that token (lines 179-206).
- A write cannot lose its completion. The queue refuses work after completion (`SqliteWriteQueue.cs:25-28`) and
  every item run sets its result, its failure or its cancellation (lines 77-106).
- A read cannot leak its count: it is lowered in a `finally` (`SqliteDatabase.cs:332-344`), and reads are refused
  once the writer is gone (lines 313-318).
- Not checked: whether Smoke's model becomes the embedding model. If it does, the index also goes through
  `RunInSlotAsync` (`MeaningIndex.cs:259-264`), which I did not read. Also not read: `SaveBeforeClose.SaveAsync`,
  `StorageHealth.StopAsync`, the disposal of each view service.

Refutation attempts:

- Reachable: yes.
- Timing: fits any never-ending wait. It does not fit a slow one (fact 8).
- Other platforms: nothing on the path is macOS-only. If the cause were here, Linux and Windows should show it
  too; in about eleven CI runs they did not. One local hang against eleven clean CI runs proves nothing either way.
- A rerun passing: needs a race. The only race candidate is an exit arriving while the index's first pass is in
  flight, and the code handles that.
- The same exit and start run in about 35 other places per suite with no recorded hang.

The report's point 5 against itself ("Smoke may only have queued behind another hung test") is wrong as written:
another test in flight would have been listed (fact 4). A weaker form survives; see hypothesis B below.

## Hypothesis 2: interference from another test (`smoke-shared.md`)

Report's verdict: possible. **Mine: the common forms are refuted; one narrow form stays possible, with no known blocker.**

Checked myself:

- No other test was in flight (facts 3 and 4). Refuted: "another test held the UI thread".
- No fixed path: each harness uses its own folder (`DesktopHarness.cs:104-105`). The other shard can reach Smoke
  only through load, and load gives a 30 s failure (fact 8). Fact 5 says the load was not high.
- Windows of ended sessions do stay open. `MainWindow.OnClosing` cancels the close (`MainWindow.axaml.cs:72-75`)
  and the test shell only counts the shutdown (`DesktopHarness.cs:236`). So a shard builds up open windows.
- `Settle()` is a synchronous wait on the UI thread with no limit (`WorkspacePerformanceTests.cs:188-193`). True.
  But `AnswerRenderPerformanceTests` calls the same three lines six times (`:65` to `:499`, body at `:562-567`)
  and has no recorded hang. `src/` has no finalizer. A blocking finalizer would have to be in Avalonia, Skia or
  SQLite; nobody has named one.
- The report says shard 1 "hung while the other shard was still loading the machine". Fact 5 points the other way:
  shard 0 was at its fastest.

Refutation attempts:

- Reachable: `Settle()` runs between every exit and start, so yes.
- Timing: a blocked finalizer fits 300 s. A `RunJobs()` that never returns also fits, but would keep one core busy;
  the record cannot tell these apart.
- Other platforms: leftovers build up the same way on Linux and Windows. Same weak answer as above.
- A rerun passing: fits, since what is left over depends on which tests ran before, and the order changes.

## What only Smoke does

Both reports note it; neither followed it to the end. After `ExitForRestartAsync`, line 69 closes a window whose
root belongs to the session just ended. I confirmed the path: `InterceptClose` finds the stage idle and calls
`Begin` (`ExitCoordinator.cs:145-168`), which starts `StopAndReleaseAsync` (lines 290-304, 360-378) on services
that are already closed and disposed. Nobody awaits it: the next `Root.Exit.Running` belongs to the new session.
Smoke does this twice. It runs on the UI thread while the next session starts on the same data folder.

It cannot hold the test through an `await`. It can only do so through the UI thread: a job that blocks, or jobs
that keep posting. I did not read `SaveEverythingAsync` or `UnsaveableSummariesAsync`, which it reaches. This is
the first place to look once the step is known. Changing line 69 now would hide the puzzle, not explain it.

## Hypotheses nobody followed

- **A. The thread pool.** Session end depends on the pool at every step. `EndAsync` continues on pool threads
  (`ConfigureAwait(false)` throughout). Reads run on `Task.Run` (`SqliteDatabase.cs:347-348`). The writer thread
  blocks on `WaitToReadAsync().AsTask().GetAwaiter().GetResult()` (`SqliteWriteQueue.cs:59`); from memory of the
  channel's default, that task completes through a pool continuation. If the pool's threads were all blocked, the
  close would never end, and the UI thread would sit idle in its loop. I found nothing that blocks the pool. It
  fits "only deep in a full suite" and fact 5.
- **B. The body never ran.** `STARTING` may be printed before the test gets the UI thread. A job left on the UI
  thread by a finished test, blocking for good, would show exactly these four lines. No candidate job is known.

## Outcome: diagnostic needed

Two diagnostics. Together they separate every hypothesis above on the next occurrence. The first also serves any
other hung test.

### 1. Stacks and the log's end, taken by the script before it kills the shard

Where: `scripts/test-shards.py`, in `watch`, just before `proc.kill()` (line 166), and where `HUNG:` is printed
(line 118).

What:

- Before the kill, take the stacks of all threads of `proc.pid` and append them to the shard log.
  `dotnet-stack report -p <pid>` gives managed stacks; it is not installed on this Mac (`~/.dotnet/tools` holds
  only `ilspycmd`). `/usr/bin/sample <pid> 3` is installed and gives native stacks, which is enough to tell a
  thread waiting in the collector from one idle or busy. Give the capture its own limit (30 s) so it cannot hang
  the script.
- With `HUNG:`, print the last 40 lines of the shard log, as is done for `[FAIL]`.
- Keep a copy of the hung shard's log outside the build folder, so it survives its worktree.

What it settles:

- UI thread inside `GC.WaitForPendingFinalizers`: the `Settle()` form of hypothesis 2. The finalizer thread's stack
  names the blocker.
- UI thread busy in `RunJobs`: a job that keeps posting; the stack names it.
- UI thread idle in the dispatcher loop: an `await` never completed (hypothesis 1 or A). Pool threads all blocked
  means A, and their stacks say by what.
- The last 40 lines name the tests that ran before Smoke, which hypothesis 2 and B need.

### 2. A step mark and a watchdog in the test

Where: `tests/Mindweave.Desktop.Tests/Performance/WorkspacePerformanceTests.cs`, in `RunAsync`. Test code only.
Both reports propose it; this is the smaller common form.

What: a field holding the step name, set before each wait: `entered`, `seed`, then per run `exit`, `close`,
`settle`, `show`, `start`, `pump rows`, then the later pumps and settles by name, and `dispose`. A
`System.Threading.Timer` (a pool thread, not a dispatcher timer) writes one line to standard error when the step
has not changed for 60 s, and again every 60 s:

`SMOKE STALL step=<step> run=<n> in-step=<s> in-test=<s> ui=<answers|blocked> pool-pending=<n> pool-threads=<n>`

`ui` comes from posting an empty job to `Dispatcher.UIThread` and waiting 5 s. The pool numbers are
`ThreadPool.PendingWorkItemCount` and `ThreadPool.ThreadCount`.

What it settles:

- `step=exit`, `start` or `dispose` with `ui=answers`: hypothesis 1. A high `pool-pending` means A.
- `step=settle` with `ui=blocked`: hypothesis 2, the finalizer form.
- `step=pump …` with `ui=blocked`: a job that keeps posting. After a `close` step, look at the orphaned exit
  sequence first.
- `HUNG` printed and no `SMOKE STALL` line at all: the timer itself needs a pool thread, so either the body never
  ran (B) or the pool was dead (A). Diagnostic 1 tells which.

If only one can be added, add the first: it needs no guess about where the wait is.

A fix, once the step is known: give the harness's end of session and `Settle()` a time limit that fails the test
with the step's name.
