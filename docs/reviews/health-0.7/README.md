# Health check before 0.7.0

Audited commit: `f8b0463` (tag `health-0.7-audited`, version 0.6.53). Design: [health-check-0.7.md](../../history/design/health-check-0.7.md). Run 2026-12-01 to 12-02.

## Verdict

The database itself holds: opening, all 23 migrations, verified backups, the restore swap, erasing and the reset were read end to end and found sound. Layering holds between the projects except in one Desktop class (C1-3, P6-1), view models touch no store and no Avalonia type, and CI runs what the local suite runs.

The promise defects sit at the edges of that core, in seven classes. In all: 21 promise findings, two mechanical findings and 23 code findings. Every promise finding was reproduced by a failing test, or for P6 by a mutation the safety net let through. Every code finding survived a challenger, though 22 of 23 only with a different shape than first proposed. The session read every finding against the code at the audited commit; each finding's file says what was read.

## Promise findings, by class

Each has a reproduction in [repro/](repro/), with its command and output, whose test the fix task starts from.

**1. Attachment originals live outside the database, and two flows lose them.**
- [P1-1](p1-stored-data.md): restoring a backup from the storage page deletes, within a second, the original of every attachment added since; the "Before restore" backup cannot bring them back.
- [P1-2](p1-stored-data.md): after restoring a pre-delete backup, originals of conversations not yet opened live only in that backup's folder; deleting the backup or erasing deleted content removes them.

**2. The app writes files its own reader calls damaged.**
- [P2-1](p2-in-and-out.md): a manual backup is refused whole on import once a branch's answer cites the parent's attachment or page. Nothing warns at save time.
- [P2-2](p2-in-and-out.md): a share with content is refused whole when a 新建分支 branch left from an answer with no text.

**3. How a run ends.**
- [P4-1](p4-runs.md): on Messages (the Anthropic preset), a run that used tools and reaches a limit sends tool history without tools; the service refuses it and the answer fails, also on retry.
- [P4-2](p4-runs.md): a request cut by the run's time limit while writing leaves half an answer, then a second answer after it, which can be marked complete.
- [P4-3](p4-runs.md): an empty reply after tool results ends the run as complete when an earlier round wrote one line.
- [P4-4](p4-runs.md): the "cut off while calling a tool" half of L6 cannot happen in the app; its test passes on a stream shape only the fake produces.

**4. Text goes to a party the user did not choose.**
- [P3-1](p3-keys.md): an MCP server's secret, printed by the server when it fails to start, is kept unscrubbed in its start error: always in Settings and "Copy details", and in about 2 of 8 runs sent to the model as the tool result. (The reproducer corrected the path: only one of the SDK's two exit paths carries it.)
- [P3-3](p3-keys.md): an MCP server's header is sent over plain `http://` to any host, with the same confirmation as https; a model connection refuses this.
- [P3-5](p3-keys.md): with a proxy variable set, a local model server's key and questions go to the proxy in plain http; `no_proxy` does not help for `[::1]`.
- [P2-3](p2-in-and-out.md): with "model names and hosts" unticked, the diagnostic package's logs still name them, and a failed MCP command.
- [P5-2](p5-model-input.md): an attachment-only question with web search On sends the first 400 characters of the attachment to the search service as the query.

**5. Keys outlive or lose their owner.**
- [P3-2](p3-keys.md): starting any build on another data folder deletes every key of that channel the other folder does not name. Every preview from a task worktree does this to `dev` keys.
- [P3-4](p3-keys.md): 移除所有密钥 leaves a connected MCP server running with the removed secret until quit.

**6. What the model gets differs from what the user sees, silently.**
- [P5-1](p5-model-input.md): on default settings a summary of a conversation past about 12,000 characters is written from compressed digests, and says nothing; on a model with a capacity of 18,204 or less every 总结 is refused.
- [P5-3](p5-model-input.md): an answer that failed or was interrupted with text on screen is not sent with the next question; after a failed regenerate, neither is the complete answer before it.
- [P5-4](p5-model-input.md): a current attachment larger than the budget turns the whole earlier conversation into summaries first, even three short turns.

**7. The way back from an upgrade.**
- [P1-3](p1-stored-data.md): `scripts/daily.sh rollback` and `daily-build.md` name a route that cannot work, because the in-app restore upgrades the restored backup again.

**The safety net** ([mechanical.md](mechanical.md), [p6-safety-net.md](p6-safety-net.md)):
- M-1: the `performance` workflow is red on `main` (14 of the last 24 pushes). Run alone: two budgets are real misses (1,000-dot layout about 480 ms against 300; 60 turns about 745 ms against 500), the third sits at 92–95%.
- M-2: `dotnet format` fails with 146 errors and no CI step checks it.
- P6-1: the layering rule searches text for `Mindweave.Infrastructure`, so `Desktop/Services/AppStartup.cs` has used `Infrastructure.Hosting.AppPaths` unseen since 2026-11-13.
- P6-2: the test clock fires a one-shot timer again on every later advance, and fires a turned-off one. No test passes falsely on it today.

## Code findings

Each finding ends with the challenger's strongest objection and a settled part: the shape that stands, its size, its class and what the session read. The full challenge is in [repro/](repro/). In most cases the settled shape is smaller than the first proposal.

**Architectural** (each breaks a rule written in `architecture.md`; under D-042 fixed before 0.7.0 unless you reclassify):

| | Problem | Rule | Size |
| --- | --- | --- | --- |
| [C1-3](c1-structure.md) | `AppStartup` takes concrete Application services and an Infrastructure type, unseen because the boundary tests skip its folder; one fix with P6-1 | §2 | S |
| [C2-1](c2-hotspots-core.md) | Inside a run a failed request and its step are recorded as completed. Only this half is architectural (the reviewer judged none); the four copies of one request are ranked with the rest | §15.10 | S, then M |
| [C3-4](c3-hotspots-desktop.md) | A network dot is keyed by a summary node id that most dots do not have | §2.3 | M |
| [C4-2](c4-redundancy.md) | A value kept per workspace is hand-built four times; two copies break when a workspace comes back by import. The challenger notes §3.4 does not name these values as workspace state | §3.4 | S to M |

**Ranked** (you pick which come before 0.7.0). Most costly first:

1. [C4-3](c4-redundancy.md): one exchange document, two readers with two rule sets; the cause of P2-1 and P2-2. Fix the two defects first, then read each written file back before it is kept, and share only the kernel of the readers. **Needs your choice** of what a failed read-back does.
2. [C2-2](c2-hotspots-core.md): accepting a question is written three times in `ConversationService`; every 0.7.x input (quotes, recaps) would pay three times. Surviving shape: one prepare and one accept step inside the service (S).
3. [C2-3](c2-hotspots-core.md): the Messages and Responses adapters copied the Chat Completions skeleton and missed three pieces of its hardening.
4. [C1-1](c1-structure.md): change events are raised by hand, most unguarded; one throwing handler can lose an answer's final write. The only finding that stands as proposed (S).
5. [C1-6](c1-structure.md) with [C4-4](c4-redundancy.md): the titler and summary naming can leave a task row behind when the queue closes; `EnqueueOrCancelAsync` already fixes it. Then EXC-3 closes without a generation exception (C4-1 gives the callers a result value) and with one storage exception.
6. [C4-6](c4-redundancy.md): deleting with a backup first is written twice and the copies disagree on whether to keep the backup after a storage error. **Needs your choice** of the rule.
7. [C3-7](c3-hotspots-desktop.md): the model form's "unchanged" snapshot is listed by hand five times and already misses the cache lifetime. A snapshot record closes it (S).
8. [C3-6](c3-hotspots-desktop.md): the network page's selection is one fact in five fields; two stale-selection cases found by reading.
9. [C1-4](c1-structure.md): who holds a key is listed three times in `Application.Credentials`. Surviving shape: one explicit list, not an interface.
10. [C4-5](c4-redundancy.md) with [C3-3](c3-hotspots-desktop.md): a setting has no type; first move the settings markup that already has a view model into its own views.
11. [C1-5](c1-structure.md): the window's dialogs are named in five places; the language switch's busy check can miss a new one.
12. [C3-1](c3-hotspots-desktop.md): one row template builds every part of any message; measure first (it is M-1's 60-turn budget).
13. [C3-2](c3-hotspots-desktop.md): the sidebar rebuilds the tree from its rows; matters when folding is built in 0.7.x.
14. [C3-5](c3-hotspots-desktop.md): the network canvas works out each frame in six passes.
15. [C1-2](c1-structure.md): three hand-kept composition lists. The challenger replayed the merges: one real conflict source, `PageFactory`.
16. [C4-1](c4-redundancy.md): three background AI helpers each build their own scheduling shell. Surviving part: `TryRequestTransientAsync` and one small in-flight tracker (S).
17. [C3-8](c3-hotspots-desktop.md): page view models take optional services that are always passed.

## Where the code findings stand (2026-12-07)

| | Where | Commits |
| --- | --- | --- |
| C1-3 | Done | 57a1d6c |
| C2-1 | Done: the failed request, then the composing state | aa162c3, 3a8fdd7 |
| C3-4 | Done | 1730c9a |
| C4-2 | Done | d1c6b88 |
| C4-3 | Done: P2-1 and P2-2, the read-back (D-050), the checked JSON values once, the shared rules once (`ExchangeRules`). Left: architecture §16 still says "one importer", a wording for you | 45f2747, 95260ae, 19d62b6 |
| C2-2 | Done | f1760bf, 8aa6d89 |
| C2-3 | Open, with the agent line (2026-12-07) | |
| C1-1 | Done | d8f59a7, 37225bd |
| C1-6, C4-4 | Done | 3ce1483 |
| C4-6 | Done (D-050) | cd03fbe |
| C3-7 | Done | 8aa2ca7 |
| C3-6 | Done | c4d4833 |
| C1-4 | Done | 0f3fe5d |
| C4-5, C3-3 | Done | 42dbeb9 |
| C1-5 | Step 1 done: one list of the window's dialogs, which the language switch asks. Step 2, the four inline dialogs as views of their own, changes no behaviour and waits for your look | 220d8b0 |
| C3-1 | Open, with the performance line | |
| C3-2 | Done | 6727a48 |
| C3-5 | Done | a24d926, a536559 |
| C1-2, C3-8 | Done | 9f33a9b |
| C4-1 | Done | 3ce1483 |

## What was reviewed and found sound

Each file ends with "Found sound". In short: the database core and migrations (P1); the shared page, the reader's limits and that a share only adds (P2); keys in the store, scrubbing of logs and the diagnostic package by key value (P3); every end of the run loop reaches a final state, approvals, parallel calls, MCP calls (P4); branch context assembly and caching points (P5); CI against the local suite, the shards, every skipped test, the other architecture rules (P6); layering, `Workbench`, `GenerationCoordinator` after its split, the SQLite stores and `SqlNames` (C1 to C4).

## What was not looked at

- Windows: every Windows claim is read from code. The full Windows run at the candidate commit is part of the fixes (design §8).
- Real services: P4-1 and P4-3 rest on Anthropic's documented behaviour, not a real run. No paid call was made.
- The views as seen: nothing was judged on screen.
- P6 was reviewed at medium effort on Opus 5.5 after the model switch, so it is shallower than the other promise reviews; P3-1, P3-3 and P3-5 were reproduced on the same model.
- No fresh reviewer read this report. The session that ran the check wrote it and checked it against the code.
- Each file's "Not looked at" lists the rest.

## How this was done

Facts first ([facts/](facts/): hotspots, namespace dependencies and cycles, large types, duplicated blocks; [scope.md](scope.md): where each reviewer started). Six promise reviewers and four code reviewers, then one reproducer per promise finding in a throwaway worktree and one challenger per code finding, given the finding but not the reviewer's reasoning. The session read every finding against the code, and settled each code finding's shape between the reviewer and the challenger. Eight reproducers were cut off before they saved their reports; the session put those files together from their tests and, on 2026-12-02, ran the eight tests again and quoted the output. Usage limits cut the run four times. The first launch of all ten reviewers at once saved nothing; later runs saved findings as they went and resumed from them.
