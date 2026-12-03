# Status

What is true now: work in progress, next steps, what needs you, open decisions, and when each platform was last verified. When an item is done, it leaves this file. Each merge raises the version and adds a section for it to [docs/changes.md](docs/changes.md), decisions go into the [decision log](docs/design/decisions.md), and facts about the machines go into [workstation.md](docs/design/workstation.md).

## In progress

- The health check before 0.7.0 ([health-check-0.7.md](docs/design/health-check-0.7.md)): the review is done (0.6.54, [report](docs/reviews/health-0.7/README.md)): 21 promise findings, two mechanical findings and 23 code findings, each reproduced or challenged and read against the code. The fixes run in five batches, each started from its reproduction tests and closed by one hand test by you:
  1. data and keys: P1-1, P1-2, P3-2 with C1-4, P2-1, P2-2 with the read-back of C4-3 and C4-6 are fixed (0.6.58, D-050, your hand test passed);
  2. what leaves the machine: P2-3, P3-1, P3-3 and P6-2 are fixed (0.6.56), and P3-4 (0.6.60); your hand tests passed;
  3. how a run ends: the record half of C2-1, P4-1 to P4-4, the first-byte slip of C2-3, P5-2 and P3-5 are fixed (0.6.57, your hand test passed; P3-5 with a local model server not tried by hand);
  4. what the model receives: P5-1, P5-3 (D-051) and P5-4 are fixed (0.6.61 and 0.6.63, D-053); your hand tests found two faults of P5-1 on a small context capacity, each fixed with tests that rebuild it;
  5. the safety net and the structure D-042 requires: P6-1 with C1-3, C4-2, C3-4 and M-1 (D-051) are fixed (0.6.62; you ended the hand test after the network and the import showed nothing wrong); M-2, which reformats files every batch touched, comes last.

  All five batches are merged except M-2. Then the candidate runs: macOS, CI, and one Windows run for all five batches.
- Sharing (evolution D8, [sharing.md](docs/design/sharing.md)), the theme of 0.6.x towards 0.7: the design is adopted (D-039) and step 1 is built: the structure-only share (0.6.13) and the share with content (0.6.15). The import design is adopted (D-041, [sharing-import.md](docs/design/sharing-import.md)); step 2 is built: importing a structure-only share (0.6.18, migration v19) and a share with content (0.6.19). Step 3, the manual backup, is built: saving (0.6.26) and importing with joining by time (0.6.27) (D-046, D-047, [sharing-backup.md](docs/design/sharing-backup.md)). The three steps of sharing are all in.
- Security, diagnostics and upkeep (evolution D2, [diagnostics-and-upkeep.md](docs/design/diagnostics-and-upkeep.md)): adopted (D-042). The four code fixes are built: performance-5 and -9 (0.6.21), architecture-4 and -5 (0.6.29). The upkeep of data, upgrades, backups and exit is built (0.6.34); two of its rules were settled while building it (D-048). Removing keys and the guard on drawing model output are built (0.6.35). Failures you can read, the log lines and the code of the diagnostic package are built (0.6.36), and the diagnostics page (0.6.40). Erasing for good is built (0.6.43). Keys nothing refers to and Remove all keys are built (0.6.48), and 清除全部数据, a reset to first launch, with 诊断 for diagnosing only (0.6.50). All of D2 is built.
- Design discussions on task branches: reply quality is adopted (D-043, [reply-quality.md](docs/design/reply-quality.md)); all three steps are built (0.6.37 to 0.6.39); return and review is adopted (D-044, [return-and-review.md](docs/design/return-and-review.md)); its first increment, recaps in the network, brings a migration. Ask from anywhere, several connections, search by meaning and prompt caching are adopted (D-045, [ask-anywhere.md](docs/design/ask-anywhere.md)); prompt caching step 1, measuring, is built (0.6.28, migration v20), and step 2, a stable start, is built (0.6.37). Several connections steps 1 to 4 are built (0.6.42 with migration v21, 0.6.52 with migration v23), the Messages and Responses adapters among them, and caching step 3, cache points for Messages (0.6.47, migration v22).

## Roadmap

Agreed with you on 2026-11-30. Each stage ends when you call the next version ([versioning.md](docs/design/versioning.md) §3).

1. **Finish 0.6.x, then 0.7.0: sharing a thinking path.**
   - A full health check ([health-check-0.7.md](docs/design/health-check-0.7.md), [plan](docs/design/health-check-0.7-plan.md); you approved the design on 2026-11-30): six promises each traced through all layers, the code judged from above the features, each finding reproduced or challenged, fixes by class of defect, and a full Windows run at the candidate commit. The review is done; the fixes are under In progress. What does not block 0.7.0 is listed in this file.
   - Tidy-up: the daily trial of migrations v21 to v23 and a daily build you use; finished designs moved to `docs/history/design/`; merged worktrees removed.
2. **0.7.x, then 0.8.0: ask from anywhere.** Three lines, each in its own worktree:
   - Ask from anywhere: quoting steps 1 to 3 ([ask-anywhere.md](docs/design/ask-anywhere.md) §7), macOS first. How hard Windows and Linux are is judged from the macOS work; they do not block 0.8.0, and they are put off if clearly hard.
   - Return and review, increments 1 to 3 ([return-and-review.md](docs/design/return-and-review.md)): recaps in the summary network (a migration), recaps at the branch entry and on the new exploration page, answers that build on recaps.
   - Collapsing branches in the sidebar. The questions in [evolution D1](docs/evolution.md) are settled with you on screenshots first.
3. **0.8.x, then 0.9.0: the first stable, complete and optimized version.**
   - Search by meaning ([ask-anywhere.md](docs/design/ask-anywhere.md)).
   - Return and review, increments 4 (延伸, Extend) and 5 (a summary with branches).
   - Zoom, font size and other UI details. They are new requirements, so the requirements change comes first, for you to confirm.
   - Deferred tuning: MCP; the agent, from the to-dos in section 8 of [agent-loop.md](docs/design/agent-loop.md), with `scripts/real-api.sh eval`; measured performance (evolution D4); the maintainability items below; dropping `node_layout`, the positions of the earlier summary-only view (D-038).
   - Charts (phase 5, requirements §10.4.7) if 0.8.x stays under control; otherwise later.
   - What 0.9.0 requires is written down and agreed with you before it is called.
4. **Then 1.0.0, the first build given to other people.**

Later, with no stage yet: the free trial ([free-trial.md](docs/design/free-trial.md), evolution D9); Windows and Linux for ask from anywhere, if put off; two-pane side-by-side reading (D1); map-based exploration, prototype first (D6).

## Next steps

- The first stage of the roadmap.
- Next-phase ideas: refine the first drafts in [docs/ideas](docs/ideas/README.md) one by one with you. Nothing in them is agreed.
- Verify in daily use:
  - agent platform phases 2–4;
  - the run loop (L1–L11);
  - the English prompts of bilingual merge 3 (D-031).
- Other candidates:
  - a full run and a Release build trial on the Windows hardware;
  - the six minor issues in §13 of [bilingual-ui.md](docs/design/bilingual-ui.md);
  - the [low / info-level to-dos](docs/reviews/claude-auto-health-20261112/low-triage.md) still open.
- Detail to-dos from you (2026-12-03), recorded only; nothing is designed or started, and when each is done is yours to say:
  - The notes that earlier conversation was sent as a context summary and that only digests of earlier attachments were sent should not show on every question. They belong in the context details (the page behind the context ring).
  - A question whose answer was stopped cannot be clicked, edited and sent again; the only way now is to send a whole new message. Wanted: something like taking the original back, then editing and resending it.
- The ranked code findings of the health check, each with the line of work that will need it. The settled shape of each is at the end of its finding in the [report](docs/reviews/health-0.7/README.md). They replace EXC-3 (C1-6, C4-1), EXC-4 (C1-1), the ConversationService extraction (C2-2) and splitting `AnswerRunner.RunAsync` (C2-1):
  - before the three 0.7.x lines start: C3-8 (required page services), step 1 of C1-2;
  - with quoting: C2-2, the request-composing state of C2-1, the shared reader kernel of C4-3, C1-5 when a dialog is added;
  - with return and review: C4-1 with C1-6 and C4-4, C1-1, C3-6, C3-3 with C4-5 (before the recap switch), C3-5 (its `Reach` before the dashed ring);
  - with collapsing branches: C3-2;
  - with search by meaning: the transport of C2-3;
  - after the measuring of M-1: C3-1;
  - at the next change to the connection form: C3-7, which also fixes a changed protocol or cache lifetime being lost when Settings is shown again.

## Not verified yet

- On Windows:
  - attachments (phase 1);
  - the bilingual product;
  - coloured Medium bold, which draws at regular weight in Microsoft YaHei.
- With a real model:
  - the generating indicator;
  - reasoning and run status (with a reasoning model);
  - the answer output limit;
  - the English prompts.
- The application icon (0.6.11): on Windows; the small sizes in daily use.
- Sharing (0.6.13, 0.6.15): on Windows; the page in Safari and Firefox; on 1,000 conversations the dialog took about 1.2 s to open in a debug build, and its speed with content was not measured; the dialog's new list in a real window. The foot of the page says the file can be opened in Mindweave, which is true since 0.6.19.
- Manual backup (0.6.26, 0.6.27): Windows; a real window and save panel; a file dropped from Finder; real data from two devices; a very large package.
- Import (0.6.18, 0.6.19): in a real window (a file dropped from Finder, the open panel); on Windows; with a real model; the shared page with a continuation in a browser; a very large file. A summary's coverage taken from a file is not bounded, so a crafted file can hide that a summary has later content.
- macOS file panels (0.6.13): picking real attachments; quitting from the Dock while a panel is open; an Intel Mac.
- 0.6.10: a real model reading the rest of a long result; a real MCP server stopped during a call. On Windows: all of it.
- The UI points of 0.5.11 to 0.5.14, 0.6.2, 0.6.4, 0.6.6 and 0.6.7 (D-037): on Windows; a real model's tool steps while the page stays.
- Many new-answer hints at once in a very small window, which can lie over the page.
- In a real window: the language switch, and English short names on the summary network canvas.
- The network's quiet links and the new link suggestions: on Windows; the suggestions with a real model (the prompts changed). Recommended nodes counted by conversations (0.6.0): with a real model.
- Exploration places (option C): on Windows; an extremely spread-out workspace, where a coarse packing grid can still push an untouched exploration; a title made very long can do the same (rare: 1 of 660 tried). Keeping it out needs a migration.
- Responses (0.6.52): images; tool calls on a local Ollama (deepseek-r1:1.5b makes none; answers and reasoning streamed there, 0.6.53 fixed the small-context refusal it found); OpenAI's own service.
- Erase all data and the two pages (0.6.50): on Windows; a very large data folder.
- The key sweep (0.6.48): the fixes after 286d7f8 on Windows; Linux.
- Cache points (0.6.47): a long run and the 5-minute lifetime against the real service; Windows.
- Erasing for good (0.6.43): on Windows; a real window; a nearly full disk; large data.
- Several connections (0.6.42): on Windows; a real local server (you try Ollama on Windows); Messages beyond three real checks; a real window.
- The diagnostics page (0.6.40): on Windows; a real window and save panel; a real log of 14 days.
- Long-page passages (0.6.39): real pages, English pages and PDFs; models other than deepseek-flash.
- The personal note and summary titles (0.6.38): a real window; a real model; match quality and speed on real workspaces.
- Reply quality step 1 and the stable start (0.6.37): providers other than DeepSeek; how answers read in daily use.
- Failures you can read (0.6.36): on Windows; in a real window; a real service's error responses.
- Removing keys and the drawing guard (0.6.35): on Windows; in a real window; a real locked keychain; a real model's malformed output.
- Upkeep of data and exit (0.6.34): on Windows; in a real window; the upgrade page on your real data (try `scripts/daily.sh trial`); the delete progress bar on data that takes over a second.
- New branch and renaming by double click (0.6.32): in a real window; on Windows; a real model answering in a branch made with 新建分支.
- The network's molecule layout: on Windows, and an exploration with hundreds of direct branches in two or more explorations (about 4.5 s for two of 500). The title of a root with many branches can lie over one of its branch lines.

## Needs you

| Item | Reason | Blocks |
| --- | --- | --- |
| Before you publish a daily build of 0.6.42 or later: `scripts/daily.sh trial` on a copy of your data | Migrations v21 to v23 upgrade your real data; a build before v23 cannot open it afterwards | Several connections in daily use |
| In a trial, press Remove all keys or 清除全部数据 only with `--own-keys`: without it a trial copies the data but uses your real keys. The Try line of 0.6.48 in changes.md is wrong about this | A plain trial shares the daily keychain | Nothing |
| The application icon: the tile colour (black nearly disappears on a dark taskbar), and whether the open state with nodes is used | Look and feel is yours to judge | Nothing |
| Look at the icon size in a real window (direction A looks smaller than before; making it bigger is one size in the style) | Look and feel is yours to judge | Nothing |
| Real service checks (paid, optional): DeepSeek images + tools, Kimi K3 base64 images, GPT-6 tool calls, DashScope streaming tools | Only within the budget you give | The capability presets of phases 1–2 |
| Set the GitHub noreply address for commits (D-025) | The repository is public, and every commit so far has your personal address; it changes only new commits | Nothing |

## Open decisions

- The contrast of the “输出” (Output) colour in the statistics chart is below 3:1: deferred, not blocking (you, 2026-11-16).

## Last verified

| What | Commit | Date | Result |
| --- | --- | --- | --- |
| macOS full run | the small-context fix, 0.6.53 | 2026-12-01 | passed: Core 946, Architecture 41, Infrastructure 1622 + 30 skipped, Desktop 4 shards 0 failed |
| CI on `main` (Linux + Windows) | see the latest run on GitHub | | |
| Claude's official API, real service | RealApiTests | 2026-11-27 | RealApiTests 11/11, summaries 5/5, web-auto 4/4, follow-up 3/5 (the same misses as DeepSeek); no caching reported through the compatibility layer |
| Windows 11 hardware, full run | 3e90875 (0.6.29) | 2026-11-27 | passed: 3329 passed, 0 failed, 128 skipped of 3457; Credential Manager test ran |
| Windows 11 hardware, stress and Release start | 08ead83 | 2026-11-16 | passed |
| Daily build | 599fd19 (0.6.32, schema v20) | 2026-11-28 | published by you; the backup taken before it is `mindweave-v20-20261127T200932Z-before-publish-599fd19.db`. No migration since v20, so a later publish needs no upgrade |

First command: `scripts/test.sh full`.
