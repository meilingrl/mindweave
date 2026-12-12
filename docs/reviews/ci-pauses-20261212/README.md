# Waits that outlast a paused runner (2026-12-12)

Windows CI failed twice on 2026-12-12 with a test wait that ran out, and both runs passed when only the failed job was
rerun. The owner wants merges not to depend on reruns. This change makes every test wait count only the time the test
process runs, so a runner that pauses the process makes the wait longer instead of failing it. A wait whose work really
hangs still fails at its timeout, with the same report.

## The evidence

Both failures were on the `windows-latest` "rest" job (Core, Architecture and Infrastructure tests).

| Version | Test | What the wait said |
| --- | --- | --- |
| 0.9.14 (787bcbb) | `RunLoopTests.A_middle_round_cut_off…` | timed out after 15 s; each step took about 4 s |
| 0.9.18 (e4c427f, run 48857811290) | `RunEndingTests.When_the_last_request_is_empty_too_the_line_before_the_call_is_kept_but_the_answer_is_not_complete` | `Answer … is Streaming: '我先查一下附件。'`; 8 polls in 15.7 s, longest gap 4.73 s, 0 items queued, 0.703 s of processor time |

A wait polls every 10 to 20 ms. Eight polls in 15.7 s, with 0.7 s of processor time and an empty thread pool queue, mean
the machine did not run the process: the polls and the work they wait for were both stopped. The wait measured that
pause on the real clock and failed.

## The change

**`WaitWatch` is now the deadline, not only the report** (`tests/Mindweave.Testing/WaitWatch.cs`). A wait creates one
with its scaled timeout, calls `Poll()` on each check and `IsOver` for the deadline.

- A gap of more than one second between two polls (`WaitWatch.StandStill`) counts only its first second. The rest is
  "stood still" and is not counted against the wait. A healthy wait polls every 10 to 100 ms, so a longer gap means the
  process was not running.
- A wait that keeps polling runs out at its timeout, exactly as before. That is what a real hang looks like: the awaited
  work never ends, but the polling loop runs on.
- A process that stands still for good still fails: once the real clock passes the timeout plus an allowance of twice
  the timeout (two minutes at most). A 15-second CI wait therefore ends within 45 s, well inside CI's five-minute hang
  limit.
- The report adds "stood still N s (not counted)" beside the polls, the longest gap, the thread pool and the processor
  time.

Polls were chosen over processor time as the measure. Processor time is shared by the whole test process, and the test
classes run in parallel: another class's work would count as this wait's progress. A gap between this wait's own polls
belongs to this wait alone. Processor time stays in the report, where it tells a paused machine from slow work.

**Every wait built on `TestWaits` uses it.** Timeouts are not raised; only time the process stood still is left out.

| Wait | Sites | Change |
| --- | --- | --- |
| `ChatHarness.WaitForAnswerAsync`, `UntilAsync` (both), `SettleAsync` | helpers used across the Infrastructure tests | `WaitWatch` deadline; `SettleAsync` now adds the report too |
| `UiWait.UntilAsync`, `UiWait.SettledAsync` (and the helpers built on them) | the Desktop tests | `WaitWatch` deadline; their timeouts now add the report |
| `task.WaitAsync(TestWaits.Seconds(n)…)` | 160 calls in 63 files, plus 4 in `SqliteDatabaseCloseTests` | `task.WithinAsync(TestWaits.Seconds(n)…)`: a new extension in `TestWaits` that looks every 100 ms through a `WaitWatch`, and names the task, the file and the line when it runs out. Results, faults and cancellation behave as with `WaitAsync` |
| `ChildProcess.WaitForLineAsync` | the kill and lock tests | reads through `WithinAsync`; a paused machine pauses the child too |
| Hand-written deadline loops | `SingleInstanceTests` (2), `StorageHealthTests`, `StreamingSelectionTests`, `AppHostLifecycleTests.PumpUntil` | `ChatHarness.UntilAsync` or a `WaitWatch` |

One wait did not scale before: `SingleInstanceTests.Another_process_holds_the_lock_until_it_is_killed` passed
`TimeSpan.FromSeconds(5)` to its own helper. It now passes `TestWaits.Seconds(5)`.

**The rule.** `TestWaitTests.Waits_in_tests_count_only_the_time_the_process_runs` fails on `WaitAsync` given a
`TestWaits` time, a deadline built from one or from `timeoutMs`, and a cancellation that fires after one. The existing
scaling rule now also covers `WithinAsync` given a written `TimeSpan`. `docs/design/testing.md` names the cause and the
fix under "Intermittent failures".

### Left as they are

- **"Nothing happens for this long" checks** (`ChatHarness.StaysAsync`): a pause there makes the check more lenient, not
  failed.
- **Upper limits on the product's own timing** (`ErrorBodyFirstByteTests`, the performance cases' budgets): they measure
  time on purpose; a pause there would fail them, and stretching them would hide a slow product. None has failed on a
  runner pause so far.
- **Real-service probes and the run evaluation** (`RealMcpTests`, `EvalRunner`): run by hand, with minutes of room.
- **`WaitAsync(Ct)` without a time**, in test doubles that hold a request until the test lets it go: they have no
  deadline.

## The tests

In `tests/Mindweave.Infrastructure.Tests/Support/WaitWatchTests.cs`:

| Test | What it shows |
| --- | --- |
| `A_pause_of_the_process_is_not_counted_against_the_wait` | a stepped clock: 3 s of polls, a gap of 8 s, then polls again. 11 s have passed and the 5 s wait is not over; it runs out once 5 s are counted |
| `A_wait_that_keeps_polling_runs_out_at_its_timeout` | a real hang: polls every 20 ms, over between 4.9 s and 5.1 s |
| `A_process_that_stands_still_for_good_runs_out_after_the_allowance` | no poll after the first: over between 14.9 s and 15.1 s (5 s and twice 5 s), even inside the gap; the allowance stops at two minutes |
| `A_polling_wait_outlasts_a_stall_longer_than_its_timeout` | the real clock and the real `ChatHarness.UntilAsync`: a check holds the polling thread for 2.6 s without the processor, as a paused runner does, inside a 1.5 s wait (at any scale). The wait goes on and is met |
| `A_task_wait_returns_the_result_and_one_that_does_not_end_names_the_task` | `WithinAsync` returns the result, names the task, file and line when it runs out, and honours cancellation |
| `A_wait_that_runs_out_reports_its_polls_its_longest_gap_and_the_thread_pool` (existing) | the report's format, now with "stood still" |

With the stand-still exclusion turned off (`Still` returning zero), the first, third and fourth fail; the other two
pass. So the tests fail without the change, and a real hang is caught with or without it.

## Verified

- Targeted runs on the Mac: Architecture 50/50; `WaitWatchTests`, `SingleInstanceTests`, `StorageHealthTests`,
  `SqliteDatabaseCloseTests`, `RunEndingTests` and `BackupKillTests` 29/29. `dotnet format --verify-no-changes` clean.
- `scripts/test.sh full` on the Mac, below.

## Not verified

- **A real runner pause.** No pause was reproduced on a Windows runner; the stepped clock and the held thread stand in
  for it. Whether a given pause is survived depends on its length: a pause up to twice the wait's timeout is.
- **CI on the merge.** The eight CI jobs run after the dispatcher merges and pushes.

## Full suite

`scripts/test.sh full` on the Mac, Debug, load about 2 at the start and 8 at the end, 2026-12-12: script checks 32 ok,
Core 976, Architecture 50, Infrastructure 2113 + 75 skipped, Desktop 4 shards 1556 / 190 skipped (125 s), format
clean, no quarantined tests; 0 failed.
