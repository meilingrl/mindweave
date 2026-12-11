# Test organization and health

Settled after the test health check on 2026-11-15 (at the time 1,157 tests, about 106 seconds for the full suite locally). This file covers only how the tests are run and what to do when they get slow or unstable; what each stage tests is in that stage's design.

## How to run

| Command | What it runs | When to use it |
| --- | --- | --- |
| `scripts/test.sh quick [NAME…]` | Core, Architecture, Infrastructure (without fault injection), plus the desktop tests whose full name contains any of the names | The loop while changing code, about 15–30 seconds |
| `scripts/test.sh suite [DIR]` | The tests that block CI, with desktop tests run in parallel shards (see below); writes TRX when given a directory | Full suite locally |
| `scripts/test.sh full` | `suite`, then the format check CI runs (`dotnet format --verify-no-changes`), then the quarantined tests run separately, report only; on macOS the real Keychain test runs too. Like `suite`, it waits while another run on the machine holds the shared lock | Before merging back into `main`; must pass |
| `scripts/test.sh repeat N FILTER [PROJECT] [--load]` | Runs the same filter N times in a row and counts failures; `--load` also keeps all cores busy | Hunting intermittent failures |
| `scripts/test.sh timings [DIR]` | Full suite with TRX recorded; lists the slowest projects, classes and tests, and the tests over budget; also refreshes the per-class timings used for sharding | When things feel slower; after desktop test classes are noticeably added or removed |
| `scripts/test.sh quarantined` | Lists the quarantined tests | At the start of a fix batch |

The categories (the `Category` trait), what each holds and what turns it on. By default all but `FaultInjection` and the smoke size of `Performance` do not run or do not block. A test that is turned off says so: it calls `Assert.SkipWhen` or `Assert.SkipUnless` and is reported as not executed, never as passed.

| Category | What it holds | What turns it on |
| --- | --- | --- |
| `FaultInjection` | Storage killed or failing on purpose (the `Faults` folder) | Runs in `suite` and on CI; `quick` leaves it out |
| `Performance` | Measured cases (D-051) | The smoke size runs in `suite`; the full size runs with `MINDWEAVE_PERF=1` (`scripts/perf.sh`) |
| `Gallery` | Screenshots for looking at: every page and state, and the shots of a design being tried | `MINDWEAVE_SCREENSHOT_DIR` names the folder; run with `--filter Category=Gallery` |
| `RealApi` | Calls to real model services, within the owner's budget | `scripts/real-api.sh test`, which supplies the keys |
| `Trial` | A migration or a view tried on a copy of real data | `MINDWEAVE_UPGRADE_TRIAL_DIR` or `MINDWEAVE_TRIAL_DATA` names the copy |
| `Quarantine` | Intermittent failures not fixed yet, marked `[Quarantined]` | A separate step that reports without blocking (`full`, CI) |

Measurements taken by hand have no category; each is skipped unless its variable is set (`MINDWEAVE_PERF_ROWS=1`, `MINDWEAVE_SQL_AUDIT=FILE`).

- **Performance** (`scripts/perf.sh`, see "Performance" below) also runs in the `performance` workflow on every push to `main`. It is a workflow of its own and never blocks: "CI passes on `main`" means the `ci` workflow. A red run there is a slowdown to look at. The gallery stays manual.
- **The real key store** (`PlatformCredentialStoreTests`, `MINDWEAVE_CREDENTIAL_TESTS=1`) runs on Windows CI and in `full` on macOS, where the Keychain raised no prompt (tried 2026-11-27). Each run makes and deletes its own items under a throw-away name.

## Shared steps

A step that more than one test class uses lives in a shared file, never in a test class: `Chat/ChatFlow.cs` and `ManualBackup/ManualBackupFlow.cs` in the Infrastructure tests, the `Support` folder of the desktop tests (`UiWait`, `ConversationScenario`, `SettingsScenario`, `SummaryNetworkScenario`, and `Scenes` for what the gallery and `CutOffPagesTests` both start from), and `Mindweave.Testing` for what several test projects use. A copy that waits for something different stays where it is. The files in the two `Support` folders use their project's root namespace, not `….Support`: an exception to "folders are namespaces" (AGENTS.md) that keeps a `using` line out of every test file.

## Desktop test shards

Avalonia headless tests have only one UI thread per process, so desktop tests in the same process can only run one after another; projects such as Infrastructure run in parallel within the process. So `suite` splits the desktop test assembly into several shards by class and runs several processes at once (`scripts/test-shards.py`). On 2026-11-16 locally (10 cores): desktop tests went from about 100 seconds to about 33 seconds, with no failures in consecutive runs with 4, 6 and 8 shards; beyond 4 shards the gain is small, and the floor is the slowest class plus process startup.

- The number of shards defaults to half the number of cores, between 2 and 4; `MINDWEAVE_TEST_SHARDS` can change it.
- **CI gives each desktop shard a machine of its own.** Each system runs four jobs at once: three desktop shards (`test-shards.py run … --shards 3 --only I`) and one job for Core, Architecture, Infrastructure, the package check and the quarantined tests. Every job restores and builds for itself. The same commit lists the same classes and reads the same timings in every job of one system, so the three shards together run every class once. On 2026-11-23 (895 desktop tests) one run took 6 min 30 s, against 12–15 min for the single job before it; the Windows desktop shards took 4.0–4.5 min each, and the slowest job was Windows "rest" (Infrastructure, 3 min 37 s of tests). The number of shards is the `part` list and `DESKTOP_SHARDS` in `ci.yml`; more desktop shards gain nothing until the "rest" job is shorter.
- Shards inside one CI job do not pay: on 2026-11-16, 2 shards in the one job (522 desktop tests) took Linux desktop from 4 min 10 s to 3 min 30 s and Windows from 7 min 44 s to 6 min 48 s, the whole step barely changed because Infrastructure then ran after the desktop tests and not beside them, and Windows had one extra double-click timing failure.
- Classes are listed at run time, so newly added classes are never skipped; `tests/Mindweave.Desktop.Tests/shard-timings.json` is used only to balance the shards (classes without a record count as the median). Outdated records only make the shards uneven; they never cause tests to be missed. `timings` refreshes them.
- The test scripts write their reports as UTF-8 when their output is redirected, and read the runner's output as UTF-8. Test names and failure messages hold Chinese, and on Windows a redirected Python otherwise uses the ANSI code page: on 2026-11-24 a failing shard on Windows CI stopped with `UnicodeEncodeError` while printing its failure, and the message was lost. `scripts/script-checks.py` runs both scripts with that code page forced and Chinese in every name and message; `suite` and CI run it.
- Sharding requires that tests share no resources outside the process: each test uses its own data directory, and the single-instance lock is also keyed by data directory. A new test that uses a fixed file path, pipe name or port will interfere with others when sharded, and must be changed to be per test.
- When debugging a single desktop test locally, still use `quick NAME` or `dotnet test --filter`, which do not go through sharding.

## Time budget

- **CI ends a hanging test after 5 minutes and names it**: `dotnet test --blame-hang-timeout 5m` reports "The test running when the crash occurred", and a desktop shard (`test-shards.py --hang 300`, which `suite` uses too) in which no test has finished for 5 minutes is ended, prints `HUNG: <test>` for the tests it was running, longest first, and fails. Not the time one test has run: a shard's classes take turns on the one UI thread, so under load a test that only waits runs long while the others finish. No coverage figure is kept.

- A single test over 3 seconds (except in the `Faults` and `Performance` namespaces) is recorded as a warning on CI, not a failure: runner speeds vary too much, and failing on time would itself be intermittent.
- A new test over budget must have a reason (a real child process, a real lock wait, and so on); where `ManualTime` can advance time, do not use real waits.
- Data rules go in Infrastructure tests (fast, can run in parallel); desktop tests only verify what is seen in the UI and how it is wired, and do not verify storage behavior again.
- A new page, form or menu gets a scene in `CutOffPagesTests`, which checks in both languages, at the first and at the smallest window size, that nothing is cut off and no controls lie over each other. A name that comes from a person, a model, a web page or a tool server is also shown there at its longest, and a scene sets the names it shows instead of waiting for generated ones.

## Performance

D-051 (2026-12-02) sets what a performance limit is: something a person would notice, or a slowdown against a measured baseline. The fixed budgets chosen when each test was written are gone.

- **Each measured moment is a case with a class** (`PerfCase`, `PerfMoment` in `Mindweave.Testing`). A direct reaction (a click, typing, a streamed chunk) is about 0.1 s; opening a page, a conversation or the network is about 1 s; anything longer shows a visible progress state and has no time limit. A step inside a moment takes the moment's class: the storage read of a conversation is part of opening it. A case past its class fails its test. On a CI runner the classes are three times as long (`PerfBudget.Scale`; `MINDWEAVE_PERF_BUDGET_SCALE` sets it anywhere), a coarse guard only. A case is a typical value: the median of a few runs after a warm-up, and where one run repeats a moment many times (the render steps after a conversation opens), its 95th percentile. The single longest of many repeats is the machine's worst pause, not the code's, and is reported but not checked.
- **Each case is compared with a baseline recorded on the same machine.** `tests/perf-baselines/<machine>.json` holds one time per case; the machine is the system, the architecture, the processor and its count (`scripts/perf-baseline.py machine`). A case more than 25% and more than 2 ms slower than its baseline is flagged and `scripts/perf.sh` fails. A flagged run is measured once more and each case keeps its faster time, so one slow moment of a shared machine is not a slowdown. On a machine with no baseline only the classes apply.
- **A slower time accepted on purpose updates the baseline in the same commit, with the reason**: `scripts/perf.sh record "REASON"` measures every case and writes the file; each case it records as more than 25% slower carries the reason and the date. A new case, or a new machine, is recorded the same way. For a CI runner the `performance` workflow's step summary holds the results of its run; they are recorded with `scripts/perf-baseline.py record --reason "REASON" FILE` and committed.
- **The cases run one at a time**, never beside each other or beside other work: on 2026-12-02 the 1,000-dot spatial layout took about 210 ms alone and 480–550 ms beside the other cases (health check M-1). Measure on a quiet machine; a baseline recorded under load hides the next slowdown.
- **Sizes come from real use, with a stated margin.** The sizes in the cases (1,000 conversations, a conversation of 200 turns, 60 and 200 turns of 2,500 characters, answers of 30,000 and 100,000 characters, 2,000 conversations and 20,000 requests for the statistics, a workspace of 1,000 conversations with a ten-level chain and 200 direct branches beside 20 workspaces of 50, and search by meaning over 1,000 conversations of 16,000 characters at 1,024 dimensions) were set when the tests were written and are not yet checked against real use. When they are, each case states its real size and the margin.
- **Times accepted on 2026-12-02** (health check M-1, profiled): opening 60 turns takes about 0.75 s on the development Mac, inside the 1 s class. Nearly all of it is building the 120 rows' controls while the answers wait to render (a question row is 74 controls); making rows lighter is code finding C3-1. Since 2026-12-07 a row builds each part only when it first shows, and the sidebar builds only the rows in view ([perf-20261207](../reviews/perf-20261207/README.md)). The 1,000-dot spatial layout takes about 0.2 s alone, inside its class; most of it is the force settling and packing, which decide where dots land, so a faster version changes the look and is not a cheap gain.

## Intermittent failures

- No automatic retries: retries only hide the problem.
- As soon as an intermittent failure is found (on CI or locally), record it in `STATUS.md`. If the cause can be found on the spot, fix it; if not, add `[Quarantined("date", "reason")]` (`Mindweave.Testing`). Quarantined tests still run on CI, but in a separate step that does not block, so a red CI only means a real problem.
- Quarantine is temporary: the next fix batch fixes these tests first, and the attribute is removed once they are fixed. The standard for fixed is `scripts/test.sh repeat 30 … --load` with no failures.
- Common causes and the matching fixes:
  - A wait sets a deadline on the real clock (`UiWait` defaults to 5 seconds) and a slow machine cannot make it → wait for the actual event or state, and widen the deadline if needed;
  - A wait's deadline is written as a plain `TimeSpan` or number of seconds, so it does not get CI's longer waits (`TestWaits`, three times as long) → a test passes `TestWaits.Seconds(n)` to `WaitAsync` and to a child process's `WaitForLineAsync`, and builds a hand-written deadline from it; `TestWaitTests` finds the rest (CI 2026-12-03, a 5-second wait for a tool to start on a Windows runner);
  - A real timer (pulse, toast auto-dismiss) ends before the check → use `ManualTime` instead, or count starts instead of looking at the momentary state;
  - Layout measurements depend on the font (the runner's fallback font is wider) → assert relationships (no overlap, inside the track) instead of pixel values, or leave a margin for font differences;
  - A wait on one state, then an assert on another that lands in a later step (a dialog's count, then the notice a later recount sets; a page showing an answer's end, then a summary that needs the stored write and the free slot) → wait for everything that is asserted: `UiWait.SettledAsync(() => { Assert…; })` retries the assertions together and reports the last failure; a helper that hands a conversation to a service call waits until the answers are stored (`UiWait.AnswersStoredAsync`), not for the page or the running flag, which turn a moment before the write;
  - A wait's condition looks up what is not on screen yet (`Last` over the answer views before the first exists, an index into a list still filling) and throws → nothing to change in the test: `UiWait.UntilAsync` and `SettledAsync` treat such failures (`UiWait.IsNotThereYet`: assertion failures, `InvalidOperationException`, out-of-range indexes, missing keys, null reads) as not yet and report the last one on timeout; any other exception still ends the wait at once (CI 2026-12-02, `A_single_line_answer_can_be_branched_from`);
  - Something that arrives late moves a control between press and release ("the release did not reach …"): new-answer hints come up a moment after the answers, and in Settings the page ends above them → a test that seeds answers and then clicks starts from seen ones (`SummaryNetworkScenario.SeedSeenAsync`).
  - A double click made of two clicks: the headless window stamps a press after it has run the work queued before it, so the work the first click starts (opening a page) can push the second press past the double-click time, and it is a click of its own → `UiInput.DoubleClick`, whose second press says it is the second (`UiInput.SecondPress`);
  - A motion read while under way: motion runs on the real clock, and the frames a test delivers run the work queued with them (a new page being built), so under load the motion has ended before the test looks → lengthen it while looking (`MotionTests.UnderWay`, `Motion.DurationScale`) and see its end at its own length;
  - A background step waited for by its first effect (a cleanup that deletes a key, then writes the shorter list) → wait for the step itself (`RetiredCredentials.Latest`).
