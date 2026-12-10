# The open timing puzzles, 2026-12-08

Read at commit 905dfce (0.8.25). Six readers each followed one hypothesis; one challenger per puzzle checked their claims against the code. Nothing was built or run by them. The session that ran the batch read the three outcomes and added the last section of this file.

| Puzzle | Outcome | File |
| --- | --- | --- |
| RUN: Windows CI timeouts in the run path (5f7cc1f) | Diagnostic needed. Three tests failed, not four: "is Streaming" is their message. One test process crawled for about a minute and unrelated classes stalled with it. Paused storage, locks, the UI thread, timer resolution and child-process start are refuted. The `RunEndingTests` failure is explained as a consequence: the held request gets 63 s against a 60 s wait. Thread-pool starvation fits best and nobody measured it. | [puzzle-run.md](puzzle-run.md) |
| LONG: `VeryLongConversationTests` on Windows CI (6b81329) | Diagnostic needed. The plain 15 s wait in `ChatFlow.SummarizeAsync` ran out and prints nothing about the task. Unrelated tests in the same job took 20–31 s, so a whole-process stall is likely here too. | [puzzle-long.md](puzzle-long.md) |
| SMOKE: the 300 s hang on macOS | Diagnostic needed by reading alone; see below for what a second hang adds. | [puzzle-smoke.md](puzzle-smoke.md) |

The hypothesis reports: [run-storage.md](run-storage.md), [run-ui-thread.md](run-ui-thread.md), [run-windows.md](run-windows.md), [long.md](long.md), [smoke-unbounded.md](smoke-unbounded.md), [smoke-shared.md](smoke-shared.md).

RUN and LONG point the same way: a Windows runner on which one test process stalls as a whole for tens of seconds. One diagnostic serves both: thread-pool counts, the delay of a queued item and processor time, printed by `ChatHarness` when a wait runs out.

## What the second hang adds to SMOKE

While the readers worked, a full suite on the same Mac hung again, in another test: `AnswerRenderPerformanceTests.Smoke`, 301 s ([evidence-second-hang.md](evidence-second-hang.md)). The challenger did not have this, and had counted that test as one with "no recorded hang".

- The two hung tests are the only two in the desktop tests that call `GC.WaitForPendingFinalizers()`: each has the same private `Settle()`. No other file under `tests/Mindweave.Desktop.Tests` or `tests/Mindweave.Testing` calls it.
- `AnswerRenderPerformanceTests.Smoke` never ends and restarts a session. So the exit and start path (hypothesis 1) and the window closed after `ExitForRestartAsync` ("What only Smoke does") cannot be what the two hangs share.
- `Settle()` runs on the UI thread and has no time limit. A finalizer that needs the UI thread, or that never returns, would hold it for good. This is the challenger's "finalizer form" of hypothesis 2, and it is now the leading one. It is not shown: no stack was taken, and the finalizer is not named.
- Both hangs came in a full suite, deep into a shard. The second came with the machine under load (load average about 10); the first did not.

What to do next, in this order:

1. Add the first diagnostic of [puzzle-smoke.md](puzzle-smoke.md): `scripts/test-shards.py` takes the stacks of the shard's process (`/usr/bin/sample <pid> 3`) before it ends it, and prints the log's last 40 lines with `HUNG:`. The next hang then names the finalizer.
2. On a quiet machine, try to bring it back: a desktop shard's classes followed by `AnswerRenderPerformanceTests`, repeated with `--load`. Not run yet.
3. Only when the blocker is named: give `Settle()` a time limit that fails the test with its step, or drop the wait for finalizers if the measurement does not need it.
