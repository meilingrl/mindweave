# Puzzle SMOKE: a wait without a time limit in the restart or start path

Date: 2026-12-08. Worktree `timing-puzzles`, commit 905dfce. Reading only: nothing was built or run.

## Hypothesis

`WorkspacePerformanceTests.Smoke` hung because the restart or start path (`ExitForRestartAsync`, `StartAsync` and
everything they await) holds a wait without a time limit, and that wait never ended.

## What I read

- `tests/Mindweave.Desktop.Tests/Performance/WorkspacePerformanceTests.cs` (whole file)
- `tests/Mindweave.Desktop.Tests/Support/DesktopHarness.cs` (whole file), `Support/UiWait.cs` (start)
- `tests/Mindweave.Desktop.Tests/TestApp.cs`
- `src/Mindweave.Desktop/AppHost.cs` (`AppSession.EndAsync`, lines 303-344)
- `src/Mindweave.Desktop/Services/AppStartup.cs` (`RunAsync` and what it applies)
- `src/Mindweave.Desktop/ViewModels/ExitCoordinator.cs`, `src/Mindweave.Desktop/Views/MainWindow.axaml.cs` (`OnClosing`)
- `src/Mindweave.Desktop/Navigation/Workbench.cs` (`LastLocationSave`, `FlushAsync`)
- `src/Mindweave.Application/Conversations/GenerationCoordinator.cs` (`StopForExitAsync`, `ShutdownAsync`), `BackgroundTasks.cs`
- `src/Mindweave.Application/Storage/StorageHealth.cs`, `SaveBeforeClose.cs`
- `src/Mindweave.Application/Recaps/RecapService.cs`, `MeaningSearch/MeaningIndex.cs` (stop and loop)
- `src/Mindweave.Application/Startup/StartupCoordinator.cs` (`StartAsync`), `Workspaces/WorkspaceService.cs`
- `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs` (read gate, `CloseAsync`, `CloseCoreAsync`), `SqliteWriteQueue.cs`
- `scripts/test-shards.py` (`watch`), `docs/design/testing.md`, `STATUS.md` line 35, `docs/changes.md` (0.7.19, 0.8.23)
- Avalonia's `HeadlessUnitTestSession.cs` at the tag `12.1.4`, from GitHub (the version in `Directory.Packages.props`)

Not seen:

- The shard log of the hang. It is outside the repository; a search of the project folders found no copy.
- Any CI log of it. No CI run has shown it. The `ci` run of 0.8.23 (run 47898589511) ended as `startup_failure`, so
  no test ran there; I did not open that run further. CI runs macOS only when asked (`ci.yml` line 28).
- Not read to the end: `GenerationWrites.FlushAsync`, `LoadAfterOpenAsync`, the summary, reading and marks flushes,
  the disposal of each view service, `FakeChatClient`.

## Evidence for

1. The path does hold waits without a limit, and the test reaches all of them three times (twice in the loop at
   `WorkspacePerformanceTests.cs:68`, once in `DisposeAsync`).
   - `DesktopHarness.cs:153-154`: `await Root.Exit.Running` and `await Workbench.LastLocationSave`, no limit.
   - `DesktopHarness.cs:176`: `EndAsync(..., Timeout.InfiniteTimeSpan, uiLoopRunning: true)`. Its comment says
     "no time limit here".
   - `AppHost.cs:308`: `GenerationCoordinator.ShutdownAsync(wait)`. With an infinite wait,
     `GenerationCoordinator.cs:524-525` waits for every running task and every queued cancellation without end.
   - `AppHost.cs:314-317`: `StorageHealth.StopAsync` awaits its loop (`StorageHealth.cs:180-204`);
     `RecapService.StopAsync` and `MeaningIndex.StopAsync` await `BackgroundTasks.SettledAsync`
     (`BackgroundTasks.cs:50-67`); `SaveBeforeClose.SaveAsync` bounds the file writes (10 s, 20 s) but not the
     flushes and the drain after them.
   - `AppHost.cs:323`: `SqliteDatabase.CloseAsync` waits for the lifecycle gate, for the writer thread to drain
     (`SqliteWriteQueue.cs:49-54`) and for every admitted read (`SqliteDatabase.cs:463-483`), all without a limit.
   - `AppHost.cs:331`: `Dispatcher.UIThread.InvokeAsync(...)` needs the UI thread to run a job; `AppHost.cs:340`
     disposes the root.
   - `DesktopHarness.cs:107` and `AppStartup.cs:160-173`: `StartAsync` passes `CancellationToken.None` to the open,
     the preference reads and the page reads.
2. The symptom fits a wait that never ends. Each Avalonia test is one item on the session thread, which pumps a
   nested frame until the test's task ends (`HeadlessUnitTestSession.cs` 93-134 and 310-326 at 12.1.4). A test whose
   await never completes holds that thread for good; the other classes' tests queue behind it and none finishes.
   That is what `test-shards.py --hang 300` reports (`watch`, lines 135-170).
3. The test is new: it was added on 2026-12-07 (cdb4227), one day before the hang. Few full suites have run it, so
   one hang is not a small rate.
4. Smoke does one thing no other test does. It closes the window after the session has ended
   (`WorkspacePerformanceTests.cs:68-69`). The window still shows the ended session's root, whose exit stage is
   idle, so `MainWindow.OnClosing` (`MainWindow.axaml.cs:72`) cancels the close and starts the exit sequence of the
   ended session (`ExitCoordinator.cs:145-168`, `Begin`, `StopAndReleaseAsync`). That sequence runs unobserved on
   closed services while the next session starts on the same data folder, and the old window stays open. No other
   test closes a window after `ExitForRestartAsync` (search of `tests/`).

## Evidence against

1. I found no way for any of these waits to stay open in Smoke. No answer, summary or title is asked for, so
   `ShutdownAsync` has nothing to wait for. The recap loop and the index loop both sit in a `Task.Delay` that takes
   the stop token, and both exit on it (`RecapService.cs:439-471`, `MeaningIndex.cs:311-349`). The read count is
   lowered in a `finally` (`SqliteDatabase.cs:327-345`). The storage health loop exists only while storage is paused.
2. The same path runs in about 35 other places in the desktop tests (`RestartAsync`, `ExitForRestartAsync`), many
   times per full suite, and `STATUS.md` records no other hang of this kind.
3. The orphaned exit sequence of point 4 touches only the ended session's own objects. Its writes fail fast on the
   closed database (`SqliteDatabase.cs:257`, `WorkspaceService.cs:57-73`). I found nothing it shares with the next
   session that could block it.
4. Two waits without a limit sit right beside the path and are not part of it. They fit "only in a full suite" at
   least as well:
   - `Settle()` calls `GC.WaitForPendingFinalizers()` on the UI thread (`WorkspacePerformanceTests.cs:188-193`,
     called at line 70, between `ExitForRestartAsync` and `StartAsync`). Alone, the process has almost nothing to
     finalize; late in a shard it has the windows, drawings and connections of every earlier test.
   - `Pump` checks its 30 s limit only between calls of `Dispatcher.UIThread.RunJobs()` (lines 168-186). If the
     job queue never empties, the limit is never read.
5. "Smoke ran 300 s" does not prove Smoke held the UI thread. xUnit prints STARTING before the test gets the
   session thread, so a test queued behind another hung test is also listed. Only the shard log's other `HUNG`
   lines can tell.
6. A machine under heavy load is not excluded (two suites at once nearly locked this Mac on 2026-12-04).

## Verdict

**Possible.** The waits without a limit exist and Smoke reaches them. Nothing I read shows one of them failing to
end, and the evidence does not separate this path from the two waits beside it or from a hang in another test.

## Diagnostic to add

Where: `WorkspacePerformanceTests.RunAsync`, plus two step marks in `DesktopHarness.ExitForRestartAsync`. Test code
only.

What: a step name, set before each wait, and a watchdog on a `System.Threading.Timer` (a pool thread, since the UI
thread may be the one that is stuck). The shard is killed from outside, so the line must be written before the
300 s are over: when the step has not changed for 60 s, and again every 60 s, the watchdog writes one line to
standard error and appends it to `<temp>/mindweave-desktop-tests/smoke-stall.log`.

Steps to mark: `seed`; per loop run `exit: exit.Running`, `exit: last-location save`, `exit: end session`,
`window.Close`, `Settle`, `ShowWindow`, `StartAsync`, `Pump: sidebar rows`; then the later `Pump` and `Settle`
calls by name; `dispose`.

The line prints:

- `SMOKE STALL`, the step, the run number, seconds in the step, seconds since the test body began;
- whether the UI thread answers: the watchdog posts an empty job to `Dispatcher.UIThread` and reports whether it
  ran within 5 s;
- for the session being ended: the status of `Root.Exit.Running`, of `Workbench.LastLocationSave` and of the
  `EndAsync` task; `SqliteDatabase.IsOpen`; the generation coordinator's unfinished work
  (`IGenerationExit.UnfinishedUserWork`); whether storage health is paused;
- the exit stage of the previous session's coordinator (the one the cancelled close started).

How to read the next failure:

- Step `exit: …` or `StartAsync`, UI thread answering: this hypothesis is confirmed. `IsOpen` true means the wait
  is before the close (generation, storage health, recaps, index, save); false means the close or the disposals.
- Step `Settle` or a `Pump`, UI thread not answering: refuted; the wait is the finalizer wait or `RunJobs`.
- `HUNG: …Smoke` in the shard log and no `SMOKE STALL` line: refuted; Smoke never got the UI thread, and another
  test in the shard is the one that hung.

A fix, if confirmed: give the harness's end of session a time limit that fails the test with the step's name.
