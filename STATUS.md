# Status

What is true now: work in progress, next steps, what needs you, open decisions, and when each platform was last verified. When an item is done, it leaves this file. Each merge raises the version and adds a section for it to [docs/changes.md](docs/changes.md), decisions go into the [decision log](docs/design/decisions.md), and facts about the machines go into [workstation.md](docs/design/workstation.md).

## In progress

- The two main lines of 0.7.x, each in its own session and worktree; small decisions and hand tests reach you through the decisions desk:
  - Ask from anywhere, quoting ([ask-anywhere.md](docs/design/ask-anywhere.md) §7), on `task/quoting`: step 1, the quote list in the input box and quotes from inside a conversation, is in (0.7.5, migration v24, requirements v0.44, D-054); step 2, quoting from other applications with the menu-bar item, the shortcut ⌃⌥Q and the panel, is in on macOS (0.7.8, D-058); step 3, pictures of the screen with recognized text when nothing is selected, is in (0.7.10, migration v26). The Settings section for quoting (the shortcut, start at login, the permissions) is in (0.7.11). Steps 1 to 3 are done on macOS. Then, for 0.8.0, how to go on with Windows and Linux ([docs/ideas](docs/ideas/ask-anywhere-windows-linux.md)) is yours to decide.
  - Return and review ([return-and-review.md](docs/design/return-and-review.md)), on `task/recaps`: increment 1, recaps in the summary network, is in (0.7.7, migration v25, requirements v0.45 to v0.47, D-055 to D-057); increment 2, the recap at the branch entry and the questions left open on the new exploration page (R3, R4), is in (0.7.9); increment 3, answers that build on recaps (R6), is in (0.7.13). Increments 1 to 3 are done; the architecture wording for increment 3 waits for you (Needs you).
- Design discussions on task branches: reply quality is adopted (D-043, [reply-quality.md](docs/design/reply-quality.md)); all three steps are built (0.6.37 to 0.6.39); return and review is adopted (D-044, [return-and-review.md](docs/design/return-and-review.md)); increments 1 to 3 are built (0.7.7 with migration v25, 0.7.9, 0.7.13). Ask from anywhere, several connections, search by meaning and prompt caching are adopted (D-045, [ask-anywhere.md](docs/design/ask-anywhere.md)); prompt caching step 1, measuring, is built (0.6.28, migration v20), and step 2, a stable start, is built (0.6.37). Several connections steps 1 to 4 are built (0.6.42 with migration v21, 0.6.52 with migration v23), the Messages and Responses adapters among them, and caching step 3, cache points for Messages (0.6.47, migration v22).

## Roadmap

Agreed with you on 2026-11-30. Each stage ends when you call the next version ([versioning.md](docs/design/versioning.md) §3).

1. **0.7.0, sharing a thinking path: called by you on 2026-12-03.** Sharing, security, diagnostics and upkeep, and the health check are in ([changes](docs/changes.md)). Your daily build runs it on your data, upgraded to v23.
2. **0.7.x, then 0.8.0: ask from anywhere.** Three lines, each in its own worktree:
   - Ask from anywhere: quoting steps 1 to 3 ([ask-anywhere.md](docs/design/ask-anywhere.md) §7), macOS first. Windows and Linux are put off for now (you, 2026-12-05); you read the estimate in [docs/ideas](docs/ideas/ask-anywhere-windows-linux.md) before deciding. They do not block 0.8.0.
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

Later, with no stage yet: the free trial ([free-trial.md](docs/design/free-trial.md), evolution D9); Windows and Linux for ask from anywhere, put off for now (2026-12-05); two-pane side-by-side reading (D1); map-based exploration, prototype first (D6).

## Next steps

- The two main lines above come first. Everything else in this section is lower priority: it is done while a line waits or between merges, never ahead of a line, and a task for it says which files it changes so it does not cross a line's files.
- Done within 0.7.x, before 0.8.0 (you, 2026-12-05): C3-7; the Windows CI timeouts and the McpRunFlowTests flake; the rest of C3-5 and the `Notify.All` conversion; the two detail to-dos of 2026-12-03. The lines below say who does which.
- Collapsing branches in the sidebar (roadmap stage 2), with C3-2: quoting step 1 and recap increment 1 have merged (0.7.5, 0.7.7); it starts once the questions in [evolution D1](docs/evolution.md) are settled with you on screenshots.
- C3-7, the model form's snapshot record; it also fixes a changed protocol or cache lifetime being lost when Settings is shown again. It no longer waits for the page refactor (0.7.2), so it can be done at any time; it touches only the connection form.
- The Windows CI timeouts seen on 5f7cc1f, in the run path: WebRunFlowTests (two tests), RunEndingTests and "Answer … is Streaming"; VeryLongConversationTests on 6b81329. They passed on rerun; worth a look of their own.
- A flaky test on macOS: McpRunFlowTests' test of a server that cannot start failed once with "Broken pipe" before the handshake (2026-12-05, on `task/quoting`) and passed on rerun; worth a look with the Windows timeouts.
- Next-phase ideas: refine the first drafts in [docs/ideas](docs/ideas/README.md) one by one with you. Nothing in them is agreed.
- Verify in daily use:
  - agent platform phases 2–4;
  - the run loop (L1–L11);
  - the English prompts of bilingual merge 3 (D-031).
- Other candidates:
  - a Release build trial on the Windows hardware;
  - the six minor issues in §13 of [bilingual-ui.md](docs/design/bilingual-ui.md);
  - the [low / info-level to-dos](docs/reviews/claude-auto-health-20261112/low-triage.md) still open.
- Detail to-dos from you (2026-12-03), nothing is designed or started yet; both are done within 0.7.x (you, 2026-12-05):
  - The notes that earlier conversation was sent as a context summary and that only digests of earlier attachments were sent should not show on every question. They belong in the context details (the page behind the context ring).
  - A question whose answer was stopped cannot be clicked, edited and sent again; the only way now is to send a whole new message. Wanted: something like taking the original back, then editing and resending it.
- The ranked code findings of the health check, each with the line of work that will need it. The settled shape of each is at the end of its finding in the [report](docs/reviews/health-0.7/README.md). They replace EXC-3 (C1-6, C4-1), EXC-4 (C1-1), the ConversationService extraction (C2-2) and splitting `AnswerRunner.RunAsync` (C2-1):
  - with quoting: the shared reader kernel of C4-3 (what a failed read-back does is settled, D-050), C1-5 when a dialog is added; C2-2's prepare and accept steps and C2-1's composing state are in (0.7.1), and C2-2's `Question` record is in (0.7.5);
  - with return and review: C4-1 with C1-6 and C4-4, C1-1, C3-6's selection, C3-3 with C4-5 and C3-5's `Reach` are in (0.7.4), and C3-6's `HintRequest` for the two recommendation hosts (0.7.9). Left: the rest of C3-5 (one pass, one hit test); converting `ConversationService` and `LiveAnswer` to `Notify.All`, free to do now that quoting step 1 has merged;
  - with collapsing branches: C3-2;
  - with search by meaning: the transport of C2-3;
  - after the measuring of M-1: C3-1;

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
- Answers that build on recaps (0.7.13): the hand test; a real model using the key points.
- Reply quality step 1 and the stable start (0.6.37): providers other than DeepSeek; how answers read in daily use.
- Failures you can read (0.6.36): on Windows; in a real window; a real service's error responses.
- Removing keys and the drawing guard (0.6.35): on Windows; in a real window; a real locked keychain; a real model's malformed output.
- Upkeep of data and exit (0.6.34): on Windows; in a real window; the upgrade page on your real data (try `scripts/daily.sh trial`); the delete progress bar on data that takes over a second.
- New branch and renaming by double click (0.6.32): in a real window; on Windows; a real model answering in a branch made with 新建分支.
- The network's molecule layout: on Windows, and an exploration with hundreds of direct branches in two or more explorations (about 4.5 s for two of 500). The title of a root with many branches can lie over one of its branch lines.

## Needs you

| Item | Reason | Blocks |
| --- | --- | --- |
| Confirming the architecture §15.5 wording for answers that build on recaps (0.7.13): the answer instructions name the matching recaps with their key points, three matches in all, a conversation with a summary searched by its summary only. On `proposal/recaps-architecture` (6ac404f); it changes wording, not behaviour | Architecture changes merge only after you confirm | Nothing |
| Before the daily publish that brings quoting step 2 (0.7.8): run `scripts/daily.sh signing` once (done 2026-12-04, unless the certificate was removed). After it, remove the old "Mindweave" entry from the Accessibility list with − and allow Mindweave again | The keychain and macOS privacy settings are yours to change | ⌃⌥Q in the daily build |
| In a trial, press Remove all keys or 清除全部数据 only with `--own-keys`: without it a trial copies the data but uses your real keys. The Try line of 0.6.48 in changes.md is wrong about this | A plain trial shares the daily keychain | Nothing |
| The application icon: the tile colour (black nearly disappears on a dark taskbar), and whether the open state with nodes is used | Look and feel is yours to judge | Nothing |
| Look at the icon size in a real window (direction A looks smaller than before; making it bigger is one size in the style) | Look and feel is yours to judge | Nothing |
| Real service checks (paid, optional): DeepSeek images + tools, Kimi K3 base64 images, GPT-6 tool calls, DashScope streaming tools | Only within the budget you give | The capability presets of phases 1–2 |
| Set the GitHub noreply address for commits (D-025) | The repository is public, and every commit so far has your personal address; it changes only new commits | Nothing |

## Open decisions

- The contrast of the “输出” (Output) colour in the statistics chart is below 3:1: deferred, not blocking (you, 2026-11-16).
- How a conversation is chosen for a recap: in your trial it was hard to find which dot had one and why that one (2026-12-04). Options to discuss: write it when you come back to a rested conversation and show it there; judge importance by what you did (summarized, branched, reopened); keep the rule and add a filter and a reason line; only on request. Nothing changes until it is settled ([return-and-review.md](docs/design/return-and-review.md) R2).

## Last verified

| What | Commit | Date | Result |
| --- | --- | --- | --- |
| macOS full run | 5057d94 (0.7.13, before its merge) | 2026-12-05 | Core 954, Architecture 47, Infrastructure 1789 + 33 skipped, Desktop 2 shards 1141 + 156 skipped, the format check; 0 failed |
| Recaps with a real model | RecapRealCheck, cd13c1e | 2026-12-04 | deepseek-flash, your five trial conversations: the first way offered 6 open questions (at least 5 already answered), the current way none; key points state content |
| CI on `main` (Linux + Windows) | see the latest run on GitHub | | |
| Claude's official API, real service | RealApiTests | 2026-11-27 | RealApiTests 11/11, summaries 5/5, web-auto 4/4, follow-up 3/5 (the same misses as DeepSeek); no caching reported through the compatibility layer |
| Windows 11 hardware, full run | b93b7b3 (0.6.68) | 2026-12-03 | passed: Core 954, Architecture 46, Infrastructure 1717 + 35 skipped, Desktop 1084 + 157 skipped, 0 failed; the six Windows checks of the health check passed (backups and restore, erase all three times, a locked file, keys across two data folders, a secret over Credential Manager's limit, Remove all keys stopping an MCP server) |
| Windows 11 hardware, stress and Release start | 08ead83 | 2026-11-16 | passed |
| Daily build | 6bb490d (0.7.11, schema v26) | 2026-12-05 | published by you after the quoting trial on a copy; your data went from v23 to v26 on its first start. The backup from before it is `mindweave-v23-20261205T061724Z-before-publish-6bb490d.db` |

First command: `scripts/test.sh full`.
