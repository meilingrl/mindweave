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
