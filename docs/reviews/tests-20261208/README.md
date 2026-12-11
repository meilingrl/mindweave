# The test suite, tidied: 2026-12-08 to 2026-12-09

The aim was a suite that is restrained and sharply targeted: remove the redundant and the stale, add only the tests a rule needs, and make the slow ones fast. Nothing in `src/` changed. The work is on `task/test-tuning`, from commit 905dfce (the code of version 0.9.0).

## Result

All runs: the development Mac, 2 desktop shards, nothing else running.

| | Before (905dfce) | After |
| --- | --- | --- |
| Results | 4,661 | 4,596 |
| Passed / not executed / failed | 4,436 / 225 / 0 | 4,371 / 225 / 0 |
| Desktop shard 0, wall time | 968 s | 202 s |
| Desktop shard 1, wall time | 1,578 s | 191 s |
| Desktop tests, summed | 2,499.8 s | 403.7 s |
| Infrastructure tests, summed | 1,276.8 s | 1,164.3 s |
| `CutOffPagesTests` | 1,211.7 s | 55.0 s |
| Tests over the 3 s budget | 158 | 48 |

The 225 not executed are the opt-in tests (other platforms, real services, full-size performance cases, gallery scenes), before and after.

## What was done

1. **The harness closes its windows** (63adbf8). `DesktopHarness.DisposeAsync` never closed the windows it showed, so every desktop test left about 27 MB behind and later tests ran slower and slower. Closing them took the desktop tests from 2,500 s to 387 s. Details: [slow-desktop.md](slow-desktop.md), [timings-after.md](timings-after.md).
2. **43 prunes.** Each candidate came from a reader's inventory and was checked by a second reader, who named the test that still guards the rule. Before each removal or merge, the product code was broken as the second reader specified and the surviving test was shown to fail; then `src/` was restored. All 43 passed that check and were applied. Checks that only the removed test held were moved into the survivor.
3. **12 additions** from the health check and the requirements trace ([fill.md](fill.md), section 1): 10 new tests, 2 extended tests and 1 script check. Each was shown to fail with its rule broken before it was committed.

Every one of the 55 changes has a row in [applied.md](applied.md): what changed, the break made, and the line that went red.

The net change in the test projects is 612 lines added and 988 removed over 51 files.

## Kinds of test

Counted at 905dfce, before the changes; the full table is in [structure.md](structure.md), section 1.

| Kind | Tests | Where |
| --- | ---: | --- |
| Unit | 1,999 | Core, and the classes of Infrastructure and Desktop that open no database and no window |
| Functional | 2,384 | Flows on real storage, fault injection, and the headless desktop tests |
| Rules on source | 48 | Architecture |
| Performance, smoke size | 5 | The `Performance` folders; the full-size cases run through `scripts/perf.sh` |

## Left for the owner

Not applied, because each is a choice and not a redundancy:

- `ManualBackupJoinFlowTests` runs 40 seeds; about 12 would cover the same cases ([slow-infrastructure.md](slow-infrastructure.md)).
- Building a seeded folder once per class and copying it, for the import and backup flows ([slow-infrastructure.md](slow-infrastructure.md)).
- The structure proposals ([structure.md](structure.md), section 2).
- The 4 entries of [fill.md](fill.md), section 3, where a rule or a product choice must be settled before a test can pin it.
- 5 prune candidates the second readers did not clear; the reasons are in the `check-*.md` files.

## Not verified

- Windows and Linux: the changed suite ran only on the Mac. CI runs it on all three once the branch is pushed.
- The 300 s hang of the two Performance smoke tests (batch `timing-20261208`, on its own branch) did not occur in the three full runs here, and these runs do not explain it.

## Owner's answers built (2026-12-11)

On 2026-12-11 the owner answered questions 29 to 36 on the items under "Left for the owner" and on the hang puzzles of `timing-20261208`. This round built 29, 30, 31, 32, 35 and 36; 33 and 34 are not test-suite work and are not part of it. The work is on `task/test-answers`, from 2bf955c (0.9.11). Each answer has a row in [answers.md](answers.md): what changed, the breaks that turned its tests red, and the times. A second reader then checked each answer in a scratch copy, with breaks of their own.

| Question | Answer built | Second reader |
| --- | --- | --- |
| 29 (a) | `ManualBackupJoinFlowTests` runs 12 seeds, chosen by what they draw, instead of 40. | Problems, fixed: seed 23 is the only seed that guards the numbering of arriving summary versions, and the comment now says to keep it; the review's 129.7 s came from full-suite runs, not from a slower harness. Every break that failed one of the 40 seeds fails one of the 12. |
| 30 (a) | Seeded folders are built once per run by the real services and copied per test, for eight flow classes. All 76 tests kept. | Sound. Ten product breaks made the old tests and the new ones fail the same tests, so no test lost a failure. |
| 31 (a) | Structure proposals 2 to 7: shared steps, opt-in tests skip with `Assert.SkipWhen`, one HTTP fake, `Migrations/` and `Support/` folders. Proposal 1 dropped, 8 left. | Problems, fixed: test classes still used steps held by other test classes. Those steps moved to shared files, and the new `SharedStepTests` fails when it happens again. The counts in the row were corrected. |
| 32 (a) | Jint 4.18.2 (BSD-2-Clause, with Acornima, BSD-3-Clause) in the Infrastructure test project only, so `THIRD-PARTY-NOTICES.txt` is unchanged. `SharePageTests` runs the share page's script on a stand-in document, one row per kind of share. | Problems, fixed: the stand-in's lists are now a browser's (`HTMLCollection`, `NodeList`), its selectors take comma lists, and the content row draws a citation link and a branch mark. Clicks still run no code; they stay hand checks. |
| 35 (a) | As the second readers said: `PassageSearchShots`, the zoom keys and quitting after the network are kept; the zoomed-out date test is merged into its neighbour; ten failed-upgrade tests are removed and the V10 one kept. | Sound. Both runner breaks for infra-root-2 turn the kept tests red. Left: nine migration test files keep an unused `using Mindweave.Application.Startup;`. |
| 36 (b) | `scripts/test-shards.py` takes the stacks of a hung shard, prints its log's last 40 lines and keeps both. `ChatHarness` waits that run out print the polls, the longest poll gap, the thread pool's counts and the processor time (`WaitWatch`). | Sound, with gaps left open: see below. |

**Time saved**, summed test time from filtered runs on the shared Mac: 29 about 11 s (14.9 s → 3.9 s; about 70 to 90 s in a full suite, where classes run side by side); 30 about 68 s (122.2 s → 54.6 s; wall time 22 s → 9 s); 35 about 4 s (wall time under 1 s, since the tests run in parallel). That is about 83 s in all. Added: 32 about 0.4 s (Jint's first start), 36 about 0.2 s (`WaitWatchTests`). 31 is not a speed item.

**Corrections the readers made to the rows, not to the work.** 30: the "ignored pairs" break failed 2 `LinkSuggestionTests`, and the "last page" break both conversation kill tests, not 1 each. 35: the 4 s is summed time. 36: `sample <pid> 3` takes about 3 s, not 0.5 s, and leaves a copy of its report in `/tmp`.

**Gaps left open in 36.** The hanging case of the script check passes if the stacks are taken after the shard is ended, or if the log's first 40 lines are printed instead of its last. No test guards the report of `WaitForAnswerAsync` or of the async `UntilAsync`. `WaitForAnswerAsync` builds its report after a database read, which adds to the last gap. The private waits of `ImportFlowTests`, `ExtendTests`, `ConversationDeleteFlowTests` and the desktop `UiWait` print no report. `puzzle-run.md` also asked for the time of an empty `Database.WriteAsync` and the slowest `GetMessageAsync`, and `puzzle-long.md` for the summary task's state; neither was added.

**Gaps the join flow had before 29 and still has.** No seed has both sides retry one answer, so the rule that their retries form one chain is not checked by `ManualBackupJoinFlowTests`. Nor are held `summary_version_branch` coverage, the generation task's `summary_to_seq` or `context_summary` on renumbering, or `_addedVersions`.

**Not verified.** No full suite ran after these changes; only filtered runs of the changed classes, the Architecture tests and `scripts/script-checks.py`. The Windows-side diagnostics of 36 did not run on Windows, and no hang occurred to show what they print. Linux ran nothing; CI covers it once the branch is pushed.

## Files

| File | Holds |
| --- | --- |
| [timings.md](timings.md), [timings-after.md](timings-after.md) | Full-run numbers before, and after the harness fix |
| [class-times.csv](class-times.csv), [slow-tests.csv](slow-tests.csv) | Time per class and per slow test, before |
| `inventory-*.md` | The seven readers' lists of candidates |
| `check-*.md` | The second readers' verdicts and break checks |
| [slow-desktop.md](slow-desktop.md), [slow-infrastructure.md](slow-infrastructure.md) | Why the slow tests were slow |
| [structure.md](structure.md) | Kinds of test, and structure proposals |
| [fill.md](fill.md) | Rules with no failing test, and which to add |
| [applied.md](applied.md) | The 55 changes applied |
| [answers.md](answers.md) | The owner's answers of 2026-12-11, as built |
