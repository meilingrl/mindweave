# Puzzle SMOKE: interference from another test

Read on 2026-12-08 at commit 905dfce (0.8.25). Nothing was built or run.

## Hypothesis

`WorkspacePerformanceTests.Smoke` hung because of something outside itself: another test in the same shard process, or the other shard. The candidates were a shared static, the single-instance lock, a fixed path, pipe or port, and a background task or timer that an earlier class left on the one UI thread.

## What I read

- `STATUS.md` line 35; `docs/design/testing.md` ("Time budget", "Intermittent failures"); `docs/changes.md` 0.7.19 and 0.8.23.
- `tests/Mindweave.Desktop.Tests/Performance/WorkspacePerformanceTests.cs` (all).
- `tests/Mindweave.Desktop.Tests/Support/DesktopHarness.cs` (all); `tests/Mindweave.Desktop.Tests/TestApp.cs`.
- `src/Mindweave.Desktop/AppHost.cs` (`AppSession`, `EndAsync`); `src/Mindweave.Desktop/Services/AppStartup.cs`.
- `src/Mindweave.Desktop/ViewModels/ExitCoordinator.cs` lines 1–415; `src/Mindweave.Desktop/Views/MainWindow.axaml.cs`.
- `src/Mindweave.Desktop/Navigation/Workbench.cs` (`LastLocationSave`).
- `src/Mindweave.Application/Conversations/GenerationCoordinator.cs` lines 480–580.
- `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs` (open, read, close); `SqliteWriteQueue.cs`.
- `src/Mindweave.Application/MeaningSearch/MeaningIndex.cs` (only its awaits, by search); `tests/Mindweave.Testing/FakeEmbeddingClient.cs`.
- `src/Mindweave.Infrastructure/Platform/GlobalShortcuts.cs`; `src/Mindweave.Desktop/Services/QuotingShortcut.cs`; `src/Mindweave.Desktop/Views/Quotes/OutsideQuoting.cs`; `src/Mindweave.Desktop/Services/DesktopLog.cs`; `src/Mindweave.Desktop/Markdown/RenderGuard.cs`.
- A search of `src/` for mutable statics, finalizers, blocking waits and `ClearAllPools`.
- `scripts/test-shards.py` (`run`, `watch`); `scripts/test.sh` (`suite`); `.github/workflows/ci.yml` lines 20–40 and 134–140.
- The suite output of the failing run, kept in another session's scratch folder: `/private/tmp/claude-501/s/210836599353/scratchpad/full-emptybranch-2.log`.
- Four older shard logs (2026-12-03) in `/Users/meilingluo/Developer/Projects/mindweave/tests/Mindweave.Desktop.Tests/bin/Debug/net10.0/shards/`, to see how tests overlap.
- `gh run list --commit 908f519…` and `gh run list --workflow ci`.

## What I could not see

- **The shard log of the hang.** The suite output names it (`…/mindweave/.claude/worktrees/agent-a07728e905a75ce5a/tests/Mindweave.Desktop.Tests/bin/Debug/net10.0/shards/shard-1.log`), but that worktree is gone. So I do not know which tests ran before Smoke, or what Smoke printed.
- **Any CI log.** The `ci` run for 908f519 (0.8.23), run 47898589511, is a `startup_failure`: no job ran, so it has no test log. No timeout diagnostic was printed anywhere for this hang; the 0.7.19 and 0.8.23 diagnostics are in the run-path waits, which Smoke does not use.
- **Which step Smoke stood at, and whether the UI thread was blocked or idle.** No stack was taken.
- **Third-party code.** I did not decompile Avalonia.Headless.XUnit, Avalonia, Skia or Microsoft.Data.Sqlite (`ilspycmd` is installed, but it runs on dotnet, which this task may not start). What I say about them comes from logs and from memory of their source.

## Facts established

1. The only record of the hang is four lines (`full-emptybranch-2.log` lines 137–141):

   ```
   shard 1 (98 classes, ~140 s): FAILED - no summary
       no test finished for 300 s; the shard was ended
       HUNG: Mindweave.Desktop.Tests.Performance.WorkspacePerformanceTests.Smoke (running for 300 s)
   test-shards: 2 shards in 824 s, 1 failed
   ```

   `watch` lists up to three running tests (`scripts/test-shards.py` line 165). It listed one. So Smoke was the only test the runner had started and not finished, and it started at the moment the last test finished.

2. Desktop UI tests never overlap inside a shard. In the four shard logs of 2026-12-03, at most one `[AvaloniaFact]` or `[AvaloniaTheory]` test is between `[STARTING]` and `[FINISHED]` at any time (971 such methods matched by name; plain `[Fact]` tests do overlap with them). `ci.yml` line 29 says the same. So the 300 s are Smoke's own time on the UI thread, not time spent waiting for a turn. The sentence in `testing.md` line 35 ("a test that only waits runs long while the others finish") does not describe these logs.

3. Shard 0 ran at the same time and passed in 822.6 s; the whole run took 824 s. So shard 1 hung while the other shard was still loading the machine.

4. CI runs macOS only when asked (`ci.yml` line 27, `inputs.macos`). "No CI run has shown it" therefore says little about macOS. On CI each shard also has a machine of its own.

5. The waits in Smoke that have no time limit:
   - every `await` in `DesktopHarness`: `StartAsync` (line 107), `ExitForRestartAsync` (lines 151–157), `DisposeAsync` (lines 181–188). `EndSessionAsync` passes `Timeout.InfiniteTimeSpan` (line 176), so `GenerationCoordinator.ShutdownAsync` waits for running work without limit (`GenerationCoordinator.cs` lines 524–525, 569). `SqliteDatabase.CloseCoreAsync` waits for the writer and for every admitted read (lines 463–483). `AppSession.EndAsync` then needs the UI thread to pump (`AppHost.cs` line 331).
   - `SeedAsync`, `ConfigureModelAsync`, and `await reload` (test line 107).
   - `Settle()` (test lines 188–193): `GC.WaitForPendingFinalizers()` is a synchronous wait on the UI thread with no limit. It runs before every measured step. Only one other desktop test calls it (`AnswerRenderPerformanceTests.cs` line 565).
   - `Dispatcher.UIThread.RunJobs()` in `Pump` (test line 176): the 30 s limit is checked only after it returns.

   Every `Pump` has a 30 s limit and fails with "Not done within 30 s". A slow machine alone would have produced that failure, not a hang.

## Evidence for

- The hang appeared only in a full suite. Alone the test passed 6 of 6 in about 1 s.
- All desktop tests of a shard share one process, one Avalonia application and one dispatcher (`TestApp.cs` line 11, `AvaloniaTestIsolationLevel.PerAssembly`). They also share the heap, the finalizer thread and the thread pool.
- Earlier tests leave things alive in that process. A test's `window.Close()` does not close the window: `MainWindow.OnClosing` (lines 72–75) cancels the close and starts the exit sequence, and the harness's shell only counts the shutdown request (`DesktopHarness.RecordingShell.ExitApplication`, line 236). About 700 `Close()` calls are in the desktop tests. So by the time Smoke runs, the shared application may hold many windows of ended sessions, and the heap holds their garbage. I did not find anything in the headless platform that closes them; I could not check this by running.
- Smoke itself adds to this. After `ExitForRestartAsync` it calls `window.Close()` on a window whose data context is the root of the session just ended (test lines 68–69). That starts an exit sequence on disposed services, which nobody awaits, and the old window stays open.
- `Settle()` waits for finalizers of whatever earlier tests left. If one finalizer blocks, or needs the UI thread, the UI thread waits for ever. This is the one place where another test's leftovers meet a wait of Smoke's that has no limit.

## Evidence against

- No other test ran on the UI thread at the time (facts 1 and 2). "Another test took the UI thread" is refuted.
- No shared static is on Smoke's path. The mutable statics in `src/` are `DesktopLog.s_logger` (set only by `App.axaml.cs` line 67), `CurrentLanguage` (text only), `SqliteCommands.Statements` (set only by an Infrastructure test), `Motion`, `RenderGuard.Attached` and `BoldWeight._seen` (Markdown views, which Smoke does not show), and `MacGlobalShortcut._current` (created only when a shortcut is registered; `OutsideQuoting` is made only in `App.axaml.cs` line 110).
- No fixed path, pipe or port. Each harness uses `mindweave-desktop-tests/<guid>` under the temp folder (`DesktopHarness.cs` line 105). The single-instance lock is taken only by tests that call `HandOverToHost`; Smoke does not. So the other shard can reach Smoke only through machine load, and load gives a 30 s failure, not a hang.
- The thread pool is not held by leftovers: each database writer has a thread of its own (`SqliteWriteQueue.cs` line 19, `LongRunning`). SQLite pooling is off, so `ClearAllPools` in another test changes nothing.
- `src/` has no finalizer of its own. A blocking finalizer would have to be in Avalonia, Skia, SQLite or the runtime, and I know of none.
- The hang is equally well explained without any other test: a race inside `EndAsync` or start-up that is lost only when the machine is loaded (fact 3). That is another hypothesis's ground; nothing here tells the two apart.

## Verdict

**Possible.** The usual forms of interference are refuted: no test shared the UI thread, and there is no shared static, lock, path, pipe or port on the path. What remains is narrower: leftovers of earlier tests in the same process (unclosed windows, garbage, posted jobs) meeting one of Smoke's waits without a limit, above all `Settle()` and `RunJobs()`. I found no concrete leftover that blocks. Without the shard log or a stack, this cannot be confirmed or refuted.

## The diagnostic to add

One watchdog in `tests/Mindweave.Desktop.Tests/Performance/WorkspacePerformanceTests.cs`, in `RunAsync`, and one line in `scripts/test-shards.py`.

**In `RunAsync`.** Keep a field `step` and set it before each wait: `start`, `configure`, `seed`, `exit N`, `close N`, `settle`, `start N`, `pump <what>`, `reload N`, `network N`, `dispose`. Start a `System.Threading.Timer` on the pool (not a dispatcher timer: the UI thread may be the one that is stuck) that fires once, 60 s after the test began, and writes to `Console.Error` (the shard log; a killed test's output helper is lost):

- `Smoke stuck: step=<step>, <n> s in this step, <n> s in the test`;
- `UI thread: answers` or `UI thread: blocked`, found by posting an empty job with `Dispatcher.UIThread.Post` and waiting 5 s for it;
- `windows open: <total>, of this test: <n>` (the application's open top levels against the windows this test made);
- `pool: <pending work items>, threads <n>` (`ThreadPool.PendingWorkItemCount`, `ThreadPool.ThreadCount`);
- `generation: <running> running; storage reads admitted: <n>` from the current session, if it can be read without the UI thread.

**In `scripts/test-shards.py`, where it prints `HUNG:`** (line 118): print the last 40 lines of that shard's log, as it already does for `[FAIL]`. They name the tests that finished just before, and carry the watchdog's lines, even when the log file is deleted with its worktree.

How the next failure reads:

- `step=settle` and `UI thread: blocked`: a finalizer of leftover garbage. Interference confirmed; the tests named before Smoke are the suspects.
- `step=pump …` and `UI thread: blocked`: a job that keeps posting itself. Interference confirmed if `windows open` is far above this test's own.
- `step=exit N`, `start N` or `dispose`, `UI thread: answers`, `windows open` equal to this test's own, pool idle: an await inside the session's own end or start never completed. Interference refuted; the cause is in `EndAsync` or start-up.
- `UI thread: answers` with many pending pool items: the pool was starved; the tests before Smoke say by whom.

A fix would give `Settle()` and the harness's end of session a time limit that fails with the step's name instead of hanging.
