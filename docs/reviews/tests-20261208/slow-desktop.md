# The slow desktop tests

2026-12-09, commit 905dfce (0.8.25), the development Mac (10 cores, 16 GB). Companion to [timings.md](timings.md).

## Result in short

The five classes are not slow. They are slowed by the windows of earlier tests, which never close.

- In a test, `window.Close()` does not close the window. `MainWindow.OnClosing` hands the close to the exit coordinator and cancels it. The exit ends in `ISystemShell.ExitApplication()`, and the tests' `RecordingShell` only counts that call. In the product the shutdown then closes the window; in a test nothing does.
- `DesktopHarness.DisposeAsync` ends the session and leaves the window. So every test that shows a window leaves it open, with its whole view and view models alive: about 27 MB each (measured: 4,050 MB after 150 such windows).
- Most tests never notice. The ones that do are those that change something for the whole application: the text size and zoom resources (`TextSize.Apply`, `Zoom.Apply`), which every open window answers by reading its resources and laying itself out again. A language switch and an in-app restore do this too (`MainWindow.Follow`, `ViewReplaced` → `ViewSizesInEffect.Apply`). A forced full garbage collection pays for the leftover heap in the same way.
- In the full run `CutOffPagesTests` started after 659 other tests of its shard and `LanguageSwitchTests` after 578. Both shards together hold far more than the machine's 16 GB by then, so each such change also pages the old windows back in.

Closing the harness's windows when it is disposed removes all of it. Measured on single classes: `CutOffPagesTests` 54 s (1,212 s in the full run), `LanguageSwitchTests` 11 s (641 s), the performance smoke test 2.5 s (72 s).

No test needs to be removed, split or rewritten for speed. No product change is needed.

## How this was measured

Single classes only, one `dotnet test` at a time, as `MSBUILDDISABLENODEREUSE=1 dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~Class"`, with a TRX file for the per-test times. Temporary code, removed again:

- a stopwatch around each phase of `CutOffPagesTests.InAsync` (set the text size, resize, cut-off check, dispose, reset the text size), with heap size and collection counts;
- "leftover windows": before the first test of a run, N harnesses are created, each shows a window, opens one conversation, calls `window.Close()` and is disposed, exactly as an ordinary test does;
- "really closed": `DesktopHarness.DisposeAsync` sets `Content = null` and `DataContext = null` on each window it showed and closes it.

The order of the full run comes from the TRX files of the timings run of 2026-12-08 (start and end time of every test).

## Where the time goes

### The full run, by the clock

| Shard | Tests | What happened |
| --- | --- | --- |
| 0 | 637 | The first 578 tests finished in 314 s. Then `LanguageSwitchTests`: 21 tests, 641 s. |
| 1 | 736 | The first 659 tests finished in 237 s. Then `CutOffPagesTests`: 66 tests, 1,212 s. Then `LanguageChoiceUiTests`: 8 tests, 74 s. |

`ViewSizesUiTests` ran 15th in its shard and took 8.5 s. `AnswerRenderPerformanceTests.Smoke` ran 217th and took 72 s.

### CutOffPagesTests (66 tests, 1,212 s in the full run)

| Run | Sum of the tests | Heap at the end |
| --- | --- | --- |
| Alone | 76.2 s | 2,563 MB, growing about 35 MB a test |
| Alone, windows really closed | 54.2 s | 147 MB, flat |

Alone, the 64 scene cases split like this (seconds, summed):

| Phase | Alone | Really closed |
| --- | --- | --- |
| Set the largest text size (32 cases) | 7.3 | 0.0 |
| Reset the text size (all 64 cases, also those that never changed it) | 15.1 | 0.0 |
| Cut-off check (`CutOff.In`, 408 checks) | 7.6 | 7.6 |
| Resize and settle | 2.0 | 2.0 |
| Dispose the harness | 0.7 | 1.3 |
| The rest: start the application, seed the scene, open the pages | about 43 | about 43 |

The two text-size phases grow with every window left behind: the reset costs 0.13 s in the first case and 0.57 s in the last, with only the class's own 66 windows. After 150 leftover windows the four `Share` cases took 1.3 to 2.6 s (0.8 to 0.9 s alone), and setting and resetting the size took 0.6 to 1.1 s each. In the full run, after 659 tests, the same four cases took 17 to 67 s.

The slowest scenes with windows really closed, for all four looks together: Settings 6.9 s, Statistics 6.8 s, Longest source and tool 5.6 s, Summary 5.5 s, Menus and tips 4.8 s. No single case is over 2.4 s.

### LanguageSwitchTests (21 tests, 641 s in the full run)

| Leftover windows before the class | Heap before the class | Sum of the 21 tests | A test with one switch | `Leaving_settings_drops_a_waiting_switch` (no switch) |
| --- | --- | --- | --- | --- |
| 0 | small | 15.5 s | 0.3 to 1.0 s | 0.61 s |
| 150 | 4,050 MB | 28.5 s | 1.0 to 1.4 s | 0.52 s |
| 300 | 7,738 MB | 149 s | 5.8 to 7.2 s | 0.56 s |
| 578 tests (the full run) | not measured | 641 s | mostly 18 to 27 s | 1.12 s |
| 150, really closed | 134 MB | 11.4 s | 0.3 to 0.9 s | 0.52 s |

The one test that never rebuilds the view stays at half a second whatever came before. The tests with two switches (`Failed_rebuild…`, `Failed_detach…`, `Switch_keeps_draft_reading_position…`) take twice as long as those with one: 12 to 14 s at 300 windows, 41 to 98 s in the full run. So the cost is per switch and per leftover window.

From 150 to 300 windows the cost per switch grows ninefold, not twofold. At 300 the process held 7.7 GB of live objects but only 3.8 GB in memory, and the system's swap was in use: the old windows are paged out, and each switch pages them in again. The full run has twice as many windows in each of two processes.

### LanguageChoiceUiTests (8 tests, 74.4 s in the full run)

Alone: 5.2 s, the slowest test 1.3 s. Six of the eight tests switch the language; the two that took under 1 s in the full run are the two that do not (`First_start_is_English`, `Back_to_the_language_in_use_during_a_write_rebuilds_nothing`). Same cause; it ran last in its shard, after `CutOffPagesTests`.

### ViewSizesUiTests (7 tests, 8.5 s in the full run)

Alone: 5.9 s, of which about 1.5 s is the first test of a process warming up. It changes zoom and text size, so it would be as slow as the others had it run late. It ran 15th. It is not slow; its place in the order hides the cause.

### AnswerRenderPerformanceTests (1 test run, 72.2 s in the full run)

Only `Smoke` runs in the suite; the six measured cases are skipped without `MINDWEAVE_PERF=1`.

| Run | `Smoke` |
| --- | --- |
| Alone | 4.9 s |
| After 150 leftover windows | 21.5 s |
| After 150 windows really closed | 2.5 s |

`Smoke` calls `Settle()` between its paths: two forced full collections and a wait for finalizers, six call sites. Each one walks the whole heap of the leftover windows. In the full run 216 tests had run before it.

### Other tests with the same mark

Not measured one by one. `ChartRenderingTests.A_larger_text_size_lays_the_chart_out_again_with_larger_text` calls `TextSize.Apply` twice and took 28.3 s in the full run, as the 537th test of its shard; its whole class takes 3.0 s alone. The restore tests (`BackupRestoreUiTests`, `UpgradeUiTests`, 8 to 11 s for one test) replace the session, which applies the sizes again. Outside the four classes above, 49 desktop tests took 1 s or more in the full run, 186 s together. How much of that is the same cause, the next timings run will show.

## Proposals, by seconds saved

### 1. Harness: a disposed harness closes the windows it showed (about 1,950 s of 2,500 s)

- **The change.** `DesktopHarness.ShowWindow` remembers each window. `DisposeAsync`, after the session has ended, takes the view out of each (`Content = null`, `DataContext = null`) and closes it. With no root view model the window's `OnClosing` lets the close through. Nothing changes in any test.
- **What it must not lose.** A test's own `window.Close()` must still go through the exit coordinator as it does now (it does: the harness closes only at disposal). The check for failed subscribers at the end of `DisposeAsync` stays. A harness handed over to the real `AppHost` still lets the host tear the services down.
- **How to check.** `scripts/test.sh full` passes with the same counts as before (1,547 desktop results on 2026-12-08). Then `scripts/test.sh timings`: the five classes should be near their times alone, and the two shards near each other. To see that no window is left, log the heap in `DisposeAsync` for one run: it stays near 150 MB instead of growing by about 27 MB a test.
- **Expected saving.** `CutOffPagesTests` 1,212 → about 55 s. `LanguageSwitchTests` 641 → about 12 s. `LanguageChoiceUiTests` 74 → about 5 s. `Smoke` 72 → about 3 s. `ChartRenderingTests` 30 → about 3 s. Together about 1,950 s of test time. By the clock, the two local shards (968 s and 1,578 s) should come to roughly 5 to 6 minutes each; that is an estimate from the times above, not a measurement. Each shard also stops growing to many GB, which is the likeliest reason a full run weighs so heavily on this Mac.
- **Risk.** Low to medium. The view leaves its window after the services are gone, so a page that saves something on leaving could fail there. With this change in place, 153 tests in 11 classes passed: `CutOffPagesTests`, `LanguageSwitchTests`, `LanguageChoiceUiTests`, `ViewSizesUiTests`, `AnswerRenderPerformanceTests`, `ChartRenderingTests`, `ExitPromptTests`, `ExitSavingTests`, `DraftLossTests`, `AppHostLifecycleTests`, `ConversationUiTests`. The other 1,400 desktop tests were not run with it. A problem would show as a failing test at disposal, not as a silent loss.

Considered and not chosen: let `RecordingShell.ExitApplication` close the window, as the real shell's shutdown does. It is closer to the product, but it only helps tests that call `window.Close()` and reach that line; disposal covers every test, also a failing one.

### 2. Harness: the windows the harness does not show (saving unknown, likely small)

- **The change.** Three tests build `new MainWindow` themselves (`ViewTests` twice, `ConversationUiTests` once), and 36 places show a bare `new Window` around one control. Do this only if the timings run after proposal 1 still shows a heap that grows or late classes that are slower than alone. Then: the three use `ShowWindow`, and the bare windows are closed where they are made.
- **What it must not lose.** Nothing: the windows are closed after the last assertion.
- **How to check.** The same heap log as in proposal 1.
- **Expected saving.** Unknown. A bare window holds one control, not a whole workbench.
- **Risk.** Low.

### After proposal 1: two things that follow from it

- `tests/Mindweave.Desktop.Tests/shard-timings.json` holds 1,212 s and 641 s for the two classes and balances the shards around them. The timings run that checks proposal 1 refreshes it; commit the refreshed file with the change.
- The 30-minute limit of a CI test job (0.8.25, set because the Windows desktop-2 shard reached 20 minutes) was most likely raised for this cause. Once CI has run with the change, the shard times will say whether 20 minutes is enough again.

## Changes to the tests

None proposed.

- With the windows closed, the 66 cases of `CutOffPagesTests` take 54 s, 0.8 s a case, and four fifths of that is building each scene. Every case stands for something the rule in testing.md names: both languages, the first and the smallest size, the largest text size (requirements §10.12), the longest names. None is redundant.
- The 21 tests of `LanguageSwitchTests` take 11 to 15 s, the slowest 2.0 s. The 8 of `LanguageChoiceUiTests` take 5 s. The 7 of `ViewSizesUiTests` take 6 s. All inside the 3 s budget.
- `Smoke` takes 3 to 5 s and keeps every measured path working. It stays as it is.

Looked at and left alone:

- `InAsync` resets the text size after every case, also after the 32 cases that never changed it. With the windows closed this costs nothing (0.0 s measured), so there is nothing to gain.
- `CutOff.In` takes 7.6 s over the class, most of it in three scenes: Settings (about 0.07 s a check), Menus and tips, Longest tool server. Its overlap check compares every pair of controls. A faster version could save perhaps 5 s; I did not profile it further and would not touch a checker this central for that.

## Changes to the product

None proposed.

- The leftover windows exist only in tests: the product's shutdown closes its one window.
- `TextSize.Apply` and `Zoom.Apply` write the application's resources even when the value is the same, and a language switch applies both again. With one window this costs nothing a person would notice. It only became visible through hundreds of leftover windows.

## Not verified

- The full suite with proposal 1 in place. Only the 11 classes above were run with it.
- The heap of a full shard at the moment the slow classes start. The 27 MB a window comes from windows holding one short conversation; the 150 and 300 window runs stand in for the 578 and 659 tests of the real shards.
- Windows and Linux. The cause is in the harness and in Avalonia's resource handling, not in the platform, so the same gain is expected there.
