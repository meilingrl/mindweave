# Status

What is true now: work in progress, next steps, what needs you, open decisions, and when each platform was last verified. When an item is done, it leaves this file. Each merge raises the version and adds a section for it to [docs/changes.md](docs/changes.md), decisions go into the [decision log](docs/design/decisions.md), and facts about the machines go into [workstation.md](docs/design/workstation.md).

## In progress

- The compute day's branches merge one at a time through the 0.9.x dispatcher, in the order you approved on 2026-12-11 (question 49 a). A branch that changes only `docs/` is checked with the Architecture tests and `scripts/script-checks.py`, every other branch with `scripts/test.sh full` first (question 50 b). Merged: the run sheet (0.9.2), the timing puzzles (0.9.3), the requirements trace (0.9.4), the health check before 1.0.0 (0.9.5), the test suite tidied (0.9.6), the unverified sweep (0.9.7), the local server checks (0.9.8), the source package (0.9.9), the release script (0.9.10), the real-service checks (0.9.11), the owner's test answers (0.9.12), the summary page's room on a short page (0.9.13), the fixes of the compute day's findings (0.9.14), a Windows test fix after it (0.9.15), the Windows test's findings (0.9.16), round 2 of the real-service checks (0.9.17), the fix for F13 (0.9.18), the cache checked after it (0.9.19), test waits that outlast a paused runner (0.9.20), the 100k answer's opening and the global styles (0.9.21), the wider Desktop slowdown (0.9.22), SDK 10.0.405 (0.9.23), the connection check's /v1 suggestion (0.9.24), the 1.0.0 release material (0.9.25). From 0.9.7 to 0.9.12 CI on `main` failed on Linux: `CutOffPagesTests.Summary` in Chinese found the summary page's history panel cut off at 720 × 437.5, the size of 200 percent on a small screen; 0.9.13 gives the page its room. Waiting: `task/prototypes-directions` (the map-form session builds on it).
- 0.9.0 was called by you on 2026-12-08. The handover from the 0.8.x dispatcher:
  - Done in 0.8.x: search by meaning, ask from anywhere on Windows, return and review increments 4 and 5, charts drawn from Mermaid, zoom and text size, and the three tuning lines (performance, the agent with real services, maintainability), with migrations v28 to v32 and requirements v0.56 to v0.59; one line per merge in [changes](docs/changes.md), 0.8.1 to 0.8.25.
  - Open from 0.8.x: the three test items at the top of "Next steps" (the Windows CI timeouts, the shard timings, the one-time `Smoke` hang) and the not-verified lines of 0.8.3 to 0.8.25 below.
  - The compute day you planned on 2026-12-08 in its own session: the run sheet is [compute-day-plan.md](docs/design/compute-day-plan.md), and its lines work in `../mindweave.worktrees/`. They read code at their frozen commit.
  - Tags v0.8.1 to v0.9.0 are pushed. No other worktree or unmerged branch is left from 0.8.x.
  - What 0.8.x taught: a worktree reused for a full suite after a merge can hold stale build output, which failed a test that passed on a clean build, so clear its `bin` and `obj` first; a push to `main` cancels the CI run of the push before it, so the last run covers both; CI keeps test results only of a failed run; check the review documents before saying a check is still to do (the real-service checks had run on 2026-12-07 while this file still listed them).
- All tags up to v1.0.0 are pushed (2026-12-14), with the 1.0.0 release (question 51 b).
- How lines run in parallel (learnt in 0.7.x): a session asks the dispatcher for a merge slot before its full suite, and the dispatcher tells each session the merge order. The version, migration, decision and requirements numbers are taken only when merging; whoever merges later renumbers, and a renumbered migration needs a new trial. Twice two sessions took the same number when this was skipped.
- Design discussions on task branches: reply quality is adopted (D-043, [reply-quality.md](docs/design/reply-quality.md)); all three steps are built (0.6.37 to 0.6.39); return and review is adopted (D-044, [return-and-review.md](docs/design/return-and-review.md)); increments 1 to 3 are built (0.7.7 with migration v25, 0.7.9, 0.7.13), R2 by actions (0.7.20) with its filter and 写回顾 (0.7.21, 0.7.22). Ask from anywhere, several connections, search by meaning and prompt caching are adopted (D-045, [ask-anywhere.md](docs/design/ask-anywhere.md)); prompt caching step 1, measuring, is built (0.6.28, migration v20), and step 2, a stable start, is built (0.6.37). Several connections steps 1 to 4 are built (0.6.42 with migration v21, 0.6.52 with migration v23), the Messages and Responses adapters among them, and caching step 3, cache points for Messages (0.6.47, migration v22).

## Roadmap

Agreed with you on 2026-11-30. Each stage ends when you call the next version ([versioning.md](docs/design/versioning.md) §3).

1. **0.7.0, sharing a thinking path: called by you on 2026-12-03.** Sharing, security, diagnostics and upkeep, and the health check are in ([changes](docs/changes.md)). Your daily build runs it on your data, upgraded to v23.
2. **0.8.0, ask from anywhere: called by you on 2026-12-06.** Quoting steps 1 to 3 on macOS ([ask-anywhere.md](docs/design/ask-anywhere.md) §7), return and review increments 1 to 3 with recaps for the conversations you acted on ([return-and-review.md](docs/design/return-and-review.md)), and collapsing branches in the sidebar are in ([changes](docs/changes.md)). Windows and Linux for ask from anywhere are put off (you, 2026-12-05); you read the estimate in [docs/ideas](docs/ideas/ask-anywhere-windows-linux.md) before deciding.
3. **0.9.0, the first stable, complete and optimized version: called by you on 2026-12-08.** Search by meaning ([ask-anywhere.md](docs/design/ask-anywhere.md)), ask from anywhere on Windows (D-065), return and review increments 4 (延伸, Extend) and 5 (a summary with branches), charts drawn from Mermaid (phase 5; audio is phase 6, later), zoom and text size, and the tuning (MCP and the agent with real services, measured performance, maintainability, dropping `node_layout`) are in ([changes](docs/changes.md)). Your daily build is 1.0.1, published 2026-12-14 with your data at schema v32. You test and publish the daily build yourself (2026-12-07).
4. **0.9.x: build and release only, kept clean; it ends in 1.0.0** (you, 2026-12-07). Known steps: `global.json` names the current SDK patch, 10.0.405 (0.9.23, done); 1.0.0 has no notarized macOS build: other people install it through GitHub (you, 2026-12-07; D-066).
5. **1.0.0, the first official release, given to other people: called by you on 2026-12-14**, after the trial packages passed ([release notes](docs/release-notes-1.0.0.md)). Small, rarely used features wait for it, so day-to-day use shows whether they are wanted: an imported share's conversation searches as their own kind, and the like (you, 2026-12-07).

Later, with no stage yet: the free trial ([free-trial.md](docs/design/free-trial.md), evolution D9); Linux for ask from anywhere, put off for now (2026-12-05; Windows came in 0.8.5); two-pane side-by-side reading (D1); map-based exploration, prototype first (D6).

## Next steps

- What 0.9.x takes first is yours to choose: the known steps of stage 4 of the roadmap, and the compute day's results as you read them. Everything else in this section is lower priority, and a task for it says which files it changes so it does not cross a line's files.
- The Windows laptop's home address is now 192.168.2.2, not the 192.168.2.6 the `win-lan` alias names: fix it with a router reservation or by changing the alias (your choice).
- The Windows hardware needs SDK 10.0.405 or a later 4xx patch before its next `scripts/windows.sh` run, since `global.json` names 10.0.405 (0.9.23).
- The Windows CI timeouts seen on 5f7cc1f, in the run path: WebRunFlowTests (two tests), RunEndingTests and "Answer … is Streaming"; VeryLongConversationTests on 6b81329. They passed on rerun. No cause was found from their logs; since 0.7.19 such a timeout says whether storage was paused, how many tasks were unfinished and the run's steps, and since 0.8.23 when each step started and how long it took. When one fails again with enough to pin the cause, fix it (you, 2026-12-06). On 0.9.14 (run 48840796693), `RunLoopTests.A_middle_round_cut_off_while_calling_a_tool…` timed out the same way, and the wait's own report (0.9.12) names the cause: 0.359 s of processor time in 17.8 s, 7 polls with a longest gap of 4.4 s, an empty pool queue, and the fake model's steps taking about 4 s each. The runner paused the process; the code did not wait. 0.9.18's `RunEndingTests` timeout on Windows was the same (0.70 s of processor time in 15.7 s). Since 0.9.20 every test wait counts only the time the process runs ([review](docs/reviews/ci-pauses-20261212/README.md)); whether that ends these failures shows in the next CI runs.
- The desktop shard timings (`tests/Mindweave.Desktop.Tests/shard-timings.json`) list all 188 test classes since 0.9.6, recorded on the Mac after the harness began closing its windows. Whether they even out the Windows CI shards is not yet seen.
- A one-time hang on macOS: `WorkspacePerformanceTests.Smoke` ran 300 s in a full suite of 0.8.23 before the script ended its shard; alone it passed 6 of 6 in about 1 s, and no CI run has shown it. The shard log is kept outside the repository with the dispatcher's notes. If it comes back, look at where `ExitForRestartAsync` or `StartAsync` can wait without a time limit; since 0.9.12 a hung shard keeps its log and the process's stacks in `mindweave-hung-shards` under the temporary folder ([testing.md](docs/design/testing.md), "Time budget"). It came back on 2026-12-09 in three full suites of 0.9.1 with the Mac at load 17 to 32, in a different test each time (`AnswerRenderPerformanceTests.Smoke`, `ViewSizesUiTests.Settings_change_zoom_and_text_size…`, `CutOffPagesTests.Settings(en-14px)`); each passes alone, and a fourth suite at load 4 passed.
- Known, not failed, found by the unverified sweep (0.9.7, [report](docs/reviews/unverified-20261208/README.md)):
  - the first summary-title search in each workspace after a start, a restore or an erase takes about 165 to 210 ms on 1,000 summaries, past the Direct class; later searches take about 20 ms (0.9.14);
  - after erasing a 3.5 GB data folder, the next start waits about 2.5 s for the file system's delete;
  - erasing for good rewrites at about 5.5 ms per MB, so a 500 MB database takes about 5 s, during which writes wait;
  - a chain of conversations with one branch each is laid out about 1.7 times wider for every two more conversations;
  - blocked: real pages and PDFs need your leave to download (passages-0.6.39-1); a busy dot's title lies over its own lines from 5 branches on (molecule-3).
- Next-phase ideas: refine the first drafts in [docs/ideas](docs/ideas/README.md) one by one with you. Nothing in them is agreed.
- Verify in daily use:
  - agent platform phases 2–4;
  - the run loop (L1–L11);
  - the English prompts of bilingual merge 3 (D-031).
- Other candidates:
  - a Release build trial on the Windows hardware;
  - the six minor issues in §13 of [bilingual-ui.md](docs/design/bilingual-ui.md);
  - the [low / info-level to-dos](docs/reviews/claude-auto-health-20261112/low-triage.md) still open.
- The ranked code findings of the health check, each with the line of work that will need it. The settled shape of each is at the end of its finding in the [report](docs/reviews/health-0.7/README.md). They replace EXC-3 (C1-6, C4-1), EXC-4 (C1-1), the ConversationService extraction (C2-2) and splitting `AnswerRunner.RunAsync` (C2-1):
  - with quoting: the shared reader kernel of C4-3 (what a failed read-back does is settled, D-050), C1-5 when a dialog is added; C2-2's prepare and accept steps and C2-1's composing state are in (0.7.1), and C2-2's `Question` record is in (0.7.5);
  - with return and review: C4-1 with C1-6 and C4-4, C1-1, C3-6's selection, C3-3 with C4-5 and C3-5's `Reach` are in (0.7.4), and C3-6's `HintRequest` for the two recommendation hosts (0.7.9). Converting `ConversationService` and `LiveAnswer` to `Notify.All` is in (0.7.17), and the rest of C3-5, one pass and one hit test (0.7.18);
  - with search by meaning: the transport of C2-3;
  - after the measuring of M-1: C3-1;

## Not verified yet

None of these blocks anything (you, 2026-12-06); you look for problems in daily use.

- Reading and appearance (1.0.3) still need a check on Windows hardware and with the desktop's reduced motion setting changed while the app is open. The local preview used synthetic conversations.
- The connection check's /v1 suggestion (0.9.24): the English look, the dark theme, the running app; Windows.
- The wider Desktop slowdown (0.9.22): the timings on Windows; `FoldGalleryTests` failed once on `main` and passed after.
- The 100k answer's opening and the global styles (0.9.21): two pop-ups that no screenshot shows (the sidebar row notice's close tooltip now at 12 px instead of 12.5 px; the Copy menu's shortcut colour in a notice); the look in the running app; Windows.
- The Windows test's findings (0.9.16): the provider and protocol pickers on Windows and in the running app; a fetched model chosen with a real mouse click on Windows.
- The fixes of the compute day's findings (0.9.14): in the running app, since each unit was checked by its tests; on Windows hardware, the protocol picker going back from Messages with its tooltip and the window label of a quote (for the Windows tester); with real services, the F7 margin on the real question and OpenRouter's and Mistral's refusals.
- On Windows:
  - attachments (phase 1);
  - the bilingual product;
  - coloured Medium bold, which draws at regular weight in Microsoft YaHei.
- With a real model:
  - the answer output limit over Messages;
  - the English prompts.
- The application icon (0.6.11): on Windows; the small sizes in daily use.
- Sharing (0.6.13, 0.6.15): on Windows; the page in Safari and Firefox; the dialog's new list in a real window.
- Manual backup (0.6.26, 0.6.27): Windows; a real window and save panel; a file dropped from Finder; real data from two devices.
- Import (0.6.18, 0.6.19): in a real window (a file dropped from Finder, the open panel); on Windows; the shared page with a continuation in a browser. A summary's coverage taken from a file is not bounded, so a crafted file can hide that a summary has later content.
- macOS file panels (0.6.13): picking real attachments; quitting from the Dock while a panel is open; an Intel Mac.
- 0.6.10: on Windows.
- The UI points of 0.5.11 to 0.5.14, 0.6.2, 0.6.4, 0.6.6 and 0.6.7 (D-037): on Windows; a real model's tool steps while the page stays.
- In a real window: the language switch.
- The network's quiet links and the new link suggestions: on Windows.
- Exploration places (option C): on Windows; a workspace past about 46,000 units across, where a coarse packing grid moves untouched explorations (measured in 0.9.7; a chain of 24 to 26 conversations with one branch each already gets that wide); a title made very long can do the same (rare: 1 of 660 tried). Keeping it out needs a migration.
- Responses (0.6.52): images; OpenAI's own service.
- Erase all data and the two pages (0.6.50): on Windows.
- The key sweep (0.6.48): the fixes after 286d7f8 on Windows; Linux.
- Cache points (0.6.47): Windows.
- Erasing for good (0.6.43): on Windows; a real window.
- Several connections (0.6.42): on Windows, including your Ollama try there; Messages on the relay beyond one answer; a real window.
- The diagnostics page (0.6.40): on Windows; a real window and save panel.
- Long-page passages (0.6.39): real pages, English pages and PDFs; models other than deepseek-flash.
- The personal note and summary titles (0.6.38): a real window; match quality on real workspaces.
- Quoting from outside on Windows (0.8.5, D-065): two screens with different scales; an AltGr keyboard layout, where Ctrl+Alt+Q takes AltGr+Q from typing; how many applications give their selection through UI Automation in daily use.
- Reasoning field (0.8.21): the thinking fold with a real Ollama model (a real Ollama stream reached it in 0.9.8; its look was not seen); whether OpenRouter accepts reasoning sent back with tool calls.
- Contrast and font (0.8.19): the interface's Chinese on Linux, and on Windows in another display language; the placeholders in daily use.
- Agent tuning (0.8.18): the format check on Windows. A strict local server (llama.cpp, LM Studio) with a long branch takes 0.8.18's fix (0.9.8); with reasoning on, the branch still stops (see Next steps).
- Performance (0.8.16): the sidebar of a large workspace and a long conversation in a real window.
- Anchors (0.8.15): a branch made from a code block, or from a paragraph with a line break, highlights the right range on Windows hardware; a branch made on the Mac restores on Windows and the other way round.
- Extend (0.8.14): migration v32 on your data (`scripts/daily.sh trial`).
- The patch sweeps (0.8.13): migration v31 on your data (`scripts/daily.sh trial`); the PowerShell mailbox fixes and a second launch on Windows hardware; a real `daily.sh rollback`.
- Charts (0.8.12): a real window on macOS and Windows (headless renders only); a real model writing a Gantt chart; the picture on a real clipboard; the save panel.
- A summary with branches (0.8.11): migration v30 on your data (`scripts/daily.sh trial`).
- Dropping `node_layout` (0.8.9): migration v29 on your data (`scripts/daily.sh trial`); Windows, until CI runs on this push.
- Zoom and text size (0.8.8): on Windows, where Ctrl takes the place of ⌘; a real second screen with another scale; the ten small UI fixes in daily use.
- Search by meaning step 2 (0.8.6): how the passages read on your own workspaces.
- Search by meaning step 1 (0.8.3): migration v28 on your data (`scripts/daily.sh trial`); Windows.
- Answers that build on recaps (0.7.13): the hand test.
- The context notes in the context details (0.7.15): a real window and real data; Windows.
- The details of a dot in the summary network (0.7.24, D-063): on Windows, where Microsoft YaHei has other line metrics; the hand test, which you passed over after approving the look.
- Reply quality step 1 and the stable start (0.6.37): providers other than DeepSeek, beyond five scenarios on Claude Opus 5.5 (0.9.17); how answers read in daily use.
- Failures you can read (0.6.36): on Windows; in a real window.
- Removing keys and the drawing guard (0.6.35): on Windows; removing keys in a real window; a real locked keychain.
- Upkeep of data and exit (0.6.34): on Windows; in a real window; the upgrade page on your real data (try `scripts/daily.sh trial`).
- New branch and renaming by double click (0.6.32): in a real window; on Windows.
- The network's molecule layout: on Windows, and an exploration with hundreds of direct branches in two or more explorations (about 4.5 s for two of 500). The title of a root with many branches can lie over one of its branch lines.

## Needs you

| Item | Reason | Blocks |
| --- | --- | --- |
| After round 2 of the real-service checks (0.9.17): keep the relay profile's address ending in `/v1` or restore its backup (F12). The remaining relay checks are not needed (you, 2026-12-14) | Profiles are yours | Nothing |
| Look at round 5 of the fixes (0.9.14): the share dialog's "Not in it" line with both names, and the protocol picker on a connection with an embedding model, in both languages; the command that draws them is in the [report](docs/reviews/fixes-20261209/README.md), round 5 | Look and feel are yours | Nothing |
| The unverified sweep's lists (0.9.7): 33 hand checks on this Mac, a budget for the real-service items, your yes to send the Windows task, 28 items of your own | Each needs a real window, a paid service, the Windows hardware or your judgment ([report](docs/reviews/unverified-20261208/README.md), "What is left") | Nothing |
| Before the daily publish that brings quoting step 2 (0.7.8): run `scripts/daily.sh signing` once (done 2026-12-04, unless the certificate was removed). After it, remove the old "Mindweave" entry from the Accessibility list with − and allow Mindweave again | The keychain and macOS privacy settings are yours to change | ⌃⌥Q in the daily build |
| In a trial, press Remove all keys or 清除全部数据 only with `--own-keys`: without it a trial copies the data but uses your real keys. The Try line of 0.6.48 in changes.md is wrong about this | A plain trial shares the daily keychain | Nothing |

## Open decisions

- From the wider Desktop slowdown (0.9.22, [review](docs/reviews/perf-wide-20261213/README.md), "For the owner"): in "show 100k" the test process's heap after a full collection grows by about 130 MB with each answer window shown and closed, and holds 300 to 700 MB by the streaming cases; whether the product or the test holds the closed windows is not found yet. And 0.9.6's closing of shown windows gives the opening cases a colder start than their baselines (about 250 ms on "open 200 turns"); left as it is.
- `Styles/Charts.axaml` has never applied since charts came in (2026-12-06). Its selectors name `Border`, but `ChartView`'s style key is `ChartView`, so charts are drawn with no background, border, padding or margin. Fixing it changes their look; your call, with screenshots ([review](docs/reviews/perf-100k-20261212/README.md), "Charts").
- From the real-service checks (0.9.11): F4, DeepSeek echoing a refused key's last four characters (masking possible, not needed).
- From the local server checks (0.9.8): may "the thinking fold with a real Ollama model" leave the list; keep `RealLocalServerTests` as it is or tighten its long-branch probe; keep Ollama, llama.cpp, LM Studio and their models (about 12 GB) or remove them with the commands in the review, with the three `~/.zshrc` lines the `lms` installer added.
- Settled on 2026-12-07: the eight questions before 1.0.0 (the contrast of four colours and the Chinese font across the interface: yes, and you passed the comparison sheets; no notarized macOS build for 1.0.0, D-066; the inline dialogs become views of their own; architecture §16 reworded; a follow-up opens pages an earlier search found without a card and a local MCP command gets 2 minutes to start, requirements v0.59; Page Up and Page Down in the sidebar move the focus to a row in view); the application icon stays as it is; the “输出” (Output) colour of the statistics chart stays, after you compared a deep blue; new commits use your GitHub noreply address (D-025).

## Last verified

| What | Commit | Date | Result |
| --- | --- | --- | --- |
| macOS full run | d10cda1 (before the 1.0.3 merge, SDK 10.0.405) | 2026-12-17 | Release passed 4,568 .NET tests with 265 skipped and 0 failed. All 32 script checks and formatting passed. |
| Reading and appearance | [PR #1](https://github.com/meilingrl/mindweave/pull/1) | 2026-12-17 | The [Windows and Linux checks](https://github.com/meilingrl/mindweave/actions/runs/50052872351) passed on d10cda1. On macOS the preview at 7e26dd2 covered both themes, branch navigation, drafts and large text. All 46 performance comparisons passed after the automatic repeat. |
| Release 1.0.0 on GitHub | 5f21adc (v1.0.0) | 2026-12-14 | [published](https://github.com/meilingrl/mindweave/releases/tag/v1.0.0) at 09:29 UTC, marked latest; built by `scripts/release.sh build` from the tag, every check passed; `Mindweave-1.0.0-macos-arm64.zip` (56,405,517 bytes, signed by "Mindweave Release Signing"), `Mindweave-1.0.0-windows-x64.zip` (84,947,461 bytes) and `SHA256SUMS.txt`; both zips downloaded back from GitHub, checksums matching |
| Release packages, trial | 741de56 (0.9.25) | 2026-12-14 | `scripts/release.sh build --unsigned` passed its checks; the macOS app started on a scratch data folder at schema 32; the Windows zip, copied to the laptop with a matching checksum, started in the signed-in session at schema 32 and showed its window (you) |
| Recaps with a real model | RecapRealCheck, cd13c1e | 2026-12-04 | deepseek-flash, your five trial conversations: the first way offered 6 open questions (at least 5 already answered), the current way none; key points state content |
| CI on `main` (Linux + Windows) | see the latest run on GitHub | | |
| Claude's official API, real service | RealApiTests | 2026-11-27 | RealApiTests 11/11, summaries 5/5, web-auto 4/4, follow-up 3/5 (the same misses as DeepSeek); no caching reported through the compatibility layer |
| Windows 11 hardware, the tester's check | 68e9f5b (0.9.13) | 2026-12-11 | one failure, a manual backup after its own share left an empty workspace and the conversations read-only, fixed in 0.9.16; three points by design or not reproduced ([review](docs/reviews/windows-20261211/README.md)) |
| Windows 11 hardware, quoting from outside | 2781f16 | 2026-12-06 | passed: your 12 hand tests ("ALL PASS") and the Windows-only tests |
| Windows 11 hardware, hand test | 018dab4 (0.8.19) | 2026-12-07 | passed: a second start brings the window to the front from behind Edge and from minimized; branch highlights inside a code block and a poem, after a restart, and from a branch made on the Mac and imported; the interface's Chinese matches the answers'; the format check and the font tests pass there |
| Windows 11 hardware, full run | 58f7bb6 (0.8.17) | 2026-12-07 | passed: Core 969, Architecture 48, Infrastructure 2011 + 42 skipped, Desktop 4 shards 1356 + 171 skipped, 0 failed, with the real Credential Manager tests; the format check failed only on line ends, fixed in 0.8.18 |
| Windows 11 hardware, stress and Release start | 08ead83 | 2026-11-16 | passed |
| Daily build | e4f1ece (1.0.1, schema v32) | 2026-12-14 | published by you after a trial on a copy; no data upgrade. The backup from before it is `mindweave-v32-20261214T093613Z-before-publish-e4f1ece.db` in `~/Documents/Mindweave-daily-backups` |

First command: `scripts/test.sh full`.
