# The "Not verified yet" items and their groups, 2026-12-08

Source: the "Not verified yet" section of `STATUS.md` at `0bb7a90` (version 0.9.0). Each bullet and sub-bullet is split
into items that can each be checked on their own. The id is the feature's short name, the version where the line has
one, and a number. Every item is in exactly one group:

1. **An automated test on the Mac can cover it**: headless Avalonia tests in `tests/Mindweave.Desktop.Tests`, flow
   tests in `tests/Mindweave.Infrastructure.Tests`, or a script check. This includes items an existing test already
   covers. The headless window draws with Skia and the app's own fonts (`TestApp.cs`: `UseSkia().WithInterfaceFonts()`,
   no headless drawing), so text extents, sizes and overlap are checked there by relations.
2. **A real macOS window can show it**: the real app on screen, with real panels, a drag from Finder, the Dock, the real
   clipboard, a real browser, or real scrolling.
3. **A real AI or embedding service can show it**: a real model's behaviour, or a provider accepting a request.
4. **Only you or Windows/Linux hardware can**: Windows, Linux, an Intel Mac, your real data and migrations on it, daily
   use, feel, two screens, AltGr.

"Likely met" in a reason points to evidence in `STATUS.md` itself (the roadmap or the "Last verified" table) or in a
review batch. Such a line may leave the list once you agree.

| Id | Item | Group | Why this group |
| --- | --- | --- | --- |
| windows-1 | Attachments (phase 1) on Windows | 4 | Windows hardware. |
| windows-2 | The bilingual product on Windows | 4 | Windows hardware. The Windows hand test of `018dab4` saw only that the interface's Chinese matches the answers'. |
| windows-3 | Coloured Medium bold, which draws at regular weight in Microsoft YaHei | 4 | A Windows font: YaHei has no Medium face. |
| model-1 | The generating indicator with a real model | 3 | The stages follow a real stream's timing: a slow first token and pauses. |
| model-2 | Reasoning and run status with a reasoning model | 3 | `RealChatCompletionsTests` saw reasoning from three services on 2026-12-07, at the request level only; the status during a real run was not looked at. |
| model-3 | The answer output limit with a real model | 3 | Whether a provider takes the set limit and how a real answer stops at it. The transport tests cover a refused limit. |
| model-4 | The English prompts with a real model | 3 | A real model's answers to the English prompts. D-031: you chose daily use over a paid run, so a run needs your word. |
| icon-0.6.11-1 | The application icon on Windows (taskbar, title bar, program file) | 4 | Windows hardware. |
| icon-0.6.11-2 | The icon's small sizes in daily use | 4 | Your eye, over time. |
| share-0.6.13-1 | Sharing on Windows | 4 | Windows hardware. |
| share-0.6.13-2 | The shared page in Safari | 2 | Safari is on this Mac; the page's script, folds and KaTeX fonts run only in a real browser. |
| share-0.6.13-3 | The shared page in Firefox | 2 | A real browser window on the Mac. Firefox is not installed here; installing it needs your OK. |
| share-0.6.13-4 | The share dialog's opening time on a large workspace (about 1.2 s on 1,000 conversations in a debug build) | 1 | A timed headless case on a generated workspace of 1,000 conversations. No such case exists yet. |
| share-0.6.13-5 | The share dialog's speed with content chosen, on a large workspace | 1 | The same timed case, with content ticked. |
| share-0.6.13-6 | The share dialog's new list in a real window | 2 | Headless pictures exist; what is left is the real app on screen. |
| share-0.6.13-7 | The foot of the shared page says the file can be opened in Mindweave | 1 | Already true since import (0.6.19), whose tests read shared pages. Nothing is left to check. |
| backup-0.6.26-1 | Manual backup on Windows | 4 | Windows hardware. |
| backup-0.6.26-2 | Manual backup in a real window | 2 | The real app on screen. |
| backup-0.6.26-3 | Manual backup's save panel | 2 | The native macOS save panel; headless tests stub it. |
| backup-0.6.26-4 | A backup file dropped from Finder | 2 | A real Finder drag; headless tests raise the drop event only. |
| backup-0.6.26-5 | Real data from two devices | 4 | Needs the data of your two devices. |
| backup-0.6.26-6 | A very large backup package | 1 | A flow test saves and imports a generated large package and times it. |
| import-0.6.18-1 | Import of a file dropped from Finder | 2 | A real Finder drag; `ImportUiTests` raise the drop event only. |
| import-0.6.18-2 | Import through the open panel | 2 | The native macOS open panel. |
| import-0.6.18-3 | Import on Windows | 4 | Windows hardware. |
| import-0.6.18-4 | An imported conversation continued with a real model | 3 | How a real model reads the imported turns. |
| import-0.6.18-5 | The shared page with a continuation, in a browser | 2 | A real browser on this Mac (Safari). |
| import-0.6.18-6 | Import of a very large file | 1 | A flow test with a generated file just under the limit; files over it are already refused (`SharedFileReaderTests`). |
| import-0.6.18-7 | A summary's coverage taken from a file is not bounded, so a crafted file can hide that a summary has later content | 1 | A known gap: a flow test with a crafted file shows it, and the fix is in the import rules. |
| panels-0.6.13-1 | Picking real attachments through the macOS file panel | 2 | The native panel. |
| panels-0.6.13-2 | Quitting from the Dock while a panel is open | 2 | The Dock and a native panel. |
| panels-0.6.13-3 | The macOS file panels on an Intel Mac | 4 | There is no Intel Mac here. |
| 0.6.10-1 | A real model reading the rest of a long result | 3 | A real model has to choose to read further. |
| 0.6.10-2 | A real MCP server stopped during a call | 1 | Already covered: `McpRunFlowTests` run the fake server as a real child process that exits during a call. `RealMcpTests` could stop `server-everything` the same way. |
| 0.6.10-3 | All of 0.6.10 on Windows | 4 | Windows hardware. |
| uipoints-0.5.11-1 | The UI points of 0.5.11 to 0.5.14, 0.6.2, 0.6.4, 0.6.6 and 0.6.7 (D-037) on Windows | 4 | Windows hardware. |
| uipoints-0.5.11-2 | A real model's tool steps while the page stays | 3 | The steps come from a real model's run. |
| hints-0.5.14-1 | Many new-answer hints at once in a very small window, which can lie over the page | 1 | Overlap of hints and page is a bounds check in a headless window. A test already keeps hints to a third of the height. |
| bilingual-1 | The language switch in a real window | 2 | The window's own text is covered headlessly (`Every_visible_text_is_English_after_switch`). The menu-bar icon's menu exists only in a real window. |
| bilingual-2 | English short names on the summary network canvas | 1 | The names are capped in words. The headless window draws them with the same Inter face, so fit and overlap are relations; `SummaryNetworkShots` already draw English. |
| network-0.6.0-1 | The network's quiet links on Windows | 4 | Windows hardware. |
| network-0.6.0-2 | The new link suggestions on Windows | 4 | Windows hardware. |
| network-0.6.0-3 | Link suggestions with a real model (the prompts changed) | 3 | Likely met: `RealApiTests` passed its link-suggestion case on Claude's API on 2026-11-27, after the prompts last changed (2026-11-23). |
| network-0.6.0-4 | Recommended nodes counted by conversations, with a real model | 3 | The recommended-node case passed in the same run. The extra request when a workspace moves up a tier was not looked at. |
| places-1 | Exploration places (option C) on Windows | 4 | Windows hardware; title sizes come from Windows fonts. |
| places-2 | An extremely spread-out workspace, where a coarse packing grid can still push an untouched exploration | 1 | `SpatialLayout` is pure computation; `SpatialLayoutTests` can grow a generated spread-out workspace and check untouched explorations stay. |
| places-3 | A title made very long can push an untouched exploration (1 of 660 tried) | 1 | The same layout test with long titles. Keeping it out needs a migration, which is yours. |
| responses-0.6.52-1 | Images over Responses | 3 | Your relay strips images; it needs a service that takes them over Responses. |
| responses-0.6.52-2 | Tool calls over Responses on a local Ollama | 3 | Needs a local model that makes tool calls; deepseek-r1:1.5b makes none. Ollama is not on this Mac; installing it needs your OK. |
| responses-0.6.52-3 | OpenAI's own service | 3 | A real service; there is no OpenAI key. |
| eraseall-0.6.50-1 | Erase all data and its two pages on Windows | 4 | Windows hardware. |
| eraseall-0.6.50-2 | Erase all data on a very large data folder | 1 | A flow test on a generated large folder times the reset. |
| keysweep-0.6.48-1 | The key sweep's fixes after `286d7f8` on Windows | 4 | Windows hardware. The Windows full run of 0.8.17 ran the key store tests with the real Credential Manager; the sweep in a real window was not repeated. |
| keysweep-0.6.48-2 | The key sweep on Linux | 4 | Linux hardware with a real secret service. |
| cache-0.6.47-1 | Cache points in a long run against the real service | 3 | Only the provider reports what it read from the cache. |
| cache-0.6.47-2 | The 5-minute cache lifetime against the real service | 3 | The provider's own lifetime. |
| cache-0.6.47-3 | Cache points on Windows | 4 | Windows hardware; the request tests already run on Windows CI. |
| erase-0.6.43-1 | Erasing for good on Windows | 4 | Windows hardware. |
| erase-0.6.43-2 | Erasing for good in a real window | 2 | The real app on screen. |
| erase-0.6.43-3 | Erasing for good on a nearly full disk | 1 | `ErasureTests` refuse on too little free space and `DiskFullTests` fill the disk through SQLite's `max_page_count`; a small disk image on the Mac gives a real full volume. |
| erase-0.6.43-4 | The rewrite's time on large data | 1 | A timed flow test on a generated large database. |
| connections-0.6.42-1 | Several connections on Windows | 4 | Windows hardware. |
| connections-0.6.42-2 | A real local server (Ollama or LM Studio) on this Mac | 3 | Only recorded responses so far. Installing one needs your OK. |
| connections-0.6.42-3 | Ollama on Windows, which you try | 4 | Your Windows laptop. |
| connections-0.6.42-4 | Messages beyond three real checks | 3 | A real Anthropic service or relay. |
| connections-0.6.42-5 | Several connections in a real window | 2 | The real app on screen. |
| diagnostics-0.6.40-1 | The diagnostics page on Windows | 4 | Windows hardware. |
| diagnostics-0.6.40-2 | The diagnostics page in a real window | 2 | The real app on screen. |
| diagnostics-0.6.40-3 | The diagnostic package's save panel | 2 | The native macOS save panel. |
| diagnostics-0.6.40-4 | A log of 14 days on the diagnostics page | 1 | The concern is volume: 14 days of requests, the newest 200 drawn at once. A generated log at a heavy day's rate is timed headlessly. |
| passages-0.6.39-1 | Long-page passages on real web pages | 1 | Passages are picked by local keyword ranking with no model (`PagePassages`). Saved real pages with known answers give numbers. |
| passages-0.6.39-2 | Long-page passages on English pages | 1 | The same, on English pages. |
| passages-0.6.39-3 | Long-page passages on PDFs | 1 | The same; the text comes from the app's own PDF extractor. |
| passages-0.6.39-4 | Long-page passages with models other than deepseek-flash | 3 | Real models reading the passages. |
| note-0.6.38-1 | The personal note and summary titles in a real window | 2 | The real app on screen. |
| note-0.6.38-2 | A real model reading the personal note and the summary titles | 3 | A real model's use of them. |
| note-0.6.38-3 | The match quality of summary titles on your real workspaces | 4 | Your data and your judgment. |
| note-0.6.38-4 | The summary-title search's time on a large workspace | 1 | A local keyword search, timed on a generated large workspace. |
| quoting-0.8.5-1 | Quoting from outside on Windows: two screens with different scales | 4 | Two real screens on Windows. |
| quoting-0.8.5-2 | Quoting from outside on Windows: an AltGr keyboard layout | 4 | A real Windows keyboard layout. |
| quoting-0.8.5-3 | How many applications give their selection through UI Automation, in daily use | 4 | Your daily use on Windows. |
| reasoning-0.8.21-1 | The thinking fold with a real Ollama model | 3 | A real local model. Ollama is not on this Mac. |
| reasoning-0.8.21-2 | Whether Ollama accepts reasoning sent back with tool calls | 3 | A provider accepting a request. |
| reasoning-0.8.21-3 | Whether OpenRouter accepts reasoning sent back with tool calls | 3 | A provider accepting a request. |
| font-0.8.19-1 | The interface's Chinese on Linux | 4 | Linux hardware and its fonts. |
| font-0.8.19-2 | The interface's Chinese on Windows in another display language | 4 | Windows hardware. |
| font-0.8.19-3 | The placeholders' contrast in daily use | 4 | Your eye, over time. |
| agent-0.8.18-1 | A strict local server, llama.cpp with `--jinja`, with a long branch | 3 | A real server's chat template; ai-client-8 is checked on the request body only. |
| agent-0.8.18-2 | A strict local server, LM Studio, with a long branch | 3 | The same, with LM Studio's templates. |
| agent-0.8.18-3 | The format check on Windows | 4 | Windows hardware. Likely met: the Windows run of `018dab4` (0.8.19) passed the format check. |
| perf-0.8.16-1 | The sidebar of a large workspace in a real window | 2 | Headless timings exist (`WorkspacePerformanceTests`); real scrolling and drawing need the real app. |
| perf-0.8.16-2 | A long conversation in a real window | 2 | The same, for the conversation page. |
| perf-0.8.16-3 | Page Up and Page Down in the sidebar move the focus to a row in view | 1 | Already covered by `SidebarKeyboardTests`; you settled the behaviour on 2026-12-07. |
| anchors-0.8.15-1 | A branch made from a code block highlights the right range on Windows | 4 | Windows hardware. Likely met: the Windows hand test of `018dab4`. |
| anchors-0.8.15-2 | A branch made from a paragraph with a line break highlights the right range on Windows | 4 | Windows hardware. Likely met: the same hand test highlighted inside a poem. |
| anchors-0.8.15-3 | A branch made on the Mac restores on Windows | 4 | Windows hardware. Likely met: the same hand test. |
| anchors-0.8.15-4 | A branch made on Windows restores on the Mac | 4 | Needs a branch made on Windows hardware; once such a file exists, the Mac side is a test. |
| extend-0.8.14-1 | Migration v32 on your data | 4 | Your data. Likely met: your daily build 0.8.25 runs on your data at v32 since 2026-12-08. |
| extend-0.8.14-2 | 延伸 (Extend) with a real model | 3 | A real model's answer. |
| sweeps-0.8.13-1 | Migration v31 on your data | 4 | Your data. Likely met, as extend-0.8.14-1. |
| sweeps-0.8.13-2 | The PowerShell mailbox fixes on Windows hardware | 4 | Windows hardware. |
| sweeps-0.8.13-3 | A second launch on Windows hardware | 4 | Windows hardware. Likely met: the Windows hand test of `018dab4`. |
| sweeps-0.8.13-4 | A real `daily.sh rollback` | 4 | It acts on your daily build and data. |
| charts-0.8.12-1 | Charts in a real window on macOS | 2 | Only headless renders so far. |
| charts-0.8.12-2 | Charts in a real window on Windows | 4 | Windows hardware. |
| charts-0.8.12-3 | A real model writing Mermaid | 3 | A real model's output. |
| charts-0.8.12-4 | A chart's picture on the real clipboard | 2 | The headless clipboard stays in the process; pasting into another app needs the real pasteboard. |
| charts-0.8.12-5 | A chart's save panel | 2 | The native macOS save panel. |
| sumbranches-0.8.11-1 | Migration v30 on your data | 4 | Your data. Likely met, as extend-0.8.14-1. |
| sumbranches-0.8.11-2 | An open summary page does not refresh when a covered branch gets a new answer | 1 | A known gap a headless test shows: answer in a covered branch while the summary page is open. |
| sumbranches-0.8.11-3 | A backup import that joins lines and renumbers branch rows | 1 | A flow test like `ManualBackupJoinFlowTests` with a summary made with branches. The plain import is covered; the join is not. |
| nodelayout-0.8.9-1 | Migration v29 on your data | 4 | Your data. Likely met, as extend-0.8.14-1. |
| nodelayout-0.8.9-2 | Dropping `node_layout` on Windows | 4 | Windows. Likely met: Windows CI has passed on `main` since. |
| zoom-0.8.8-1 | Zoom on Windows, where Ctrl takes the place of ⌘ | 4 | The key is chosen by the system. Windows CI runs `ViewSizesUiTests` with Ctrl; a person on Windows is left. |
| zoom-0.8.8-2 | Zoom on a real second screen with another scale | 4 | Two real screens. |
| zoom-0.8.8-3 | Every page at 200 percent in a small window | 1 | `CutOffPagesTests` check every page in both languages at the smallest window; 200 percent is one more size. |
| zoom-0.8.8-4 | The ten small UI fixes in daily use | 4 | Your daily use. |
| meaning2-0.8.6-1 | Search by meaning step 2 with a real embedding service | 3 | A real embedding service. |
| meaning2-0.8.6-2 | How the passages read on your own workspaces | 4 | Your data and your judgment. |
| meaning2-0.8.6-3 | Search by meaning step 2 on a very large workspace | 1 | `MeaningSearchPerformanceTests` time search over 14,000 parts (0.8.16); the passages on that index are timed the same way. |
| meaning1-0.8.3-1 | Search by meaning step 1 with a real embedding service | 3 | A real embedding service. |
| meaning1-0.8.3-2 | The quality of a real embedding service's matches | 3 | Measured as numbers on a fixed set with known relevant parts. |
| meaning1-0.8.3-3 | Providers' batch limits | 3 | A provider accepting a request. |
| meaning1-0.8.3-4 | With no similarity threshold, results nearly always fill 8 hits | 3 | Whether weak hits fill the 8 depends on a real service's spread of scores; fake vectors cannot show it. |
| meaning1-0.8.3-5 | Migration v28 on your data | 4 | Your data. Likely met, as extend-0.8.14-1. |
| meaning1-0.8.3-6 | Search by meaning on Windows | 4 | Windows hardware. |
| recaps-0.7.13-1 | The hand test of answers that build on recaps | 4 | A hand test is yours. |
| recaps-0.7.13-2 | A real model using the key points | 3 | A real model's answer. |
| ctxnotes-0.7.15-1 | The context notes in the context details in a real window | 2 | You passed the look on headless pictures; the real app on screen is left. |
| ctxnotes-0.7.15-2 | The context notes on real data | 4 | Your data. |
| ctxnotes-0.7.15-3 | The context notes on Windows | 4 | Windows hardware. |
| dot-0.7.24-1 | The details of a dot on Windows, where Microsoft YaHei has other line metrics | 4 | Windows fonts. |
| dot-0.7.24-2 | The details of a dot in English | 1 | Text fit in the details panel is checked by extents with the same Inter face as a real window. |
| dot-0.7.24-3 | The hand test of a dot's details | 4 | A hand test is yours. |
| replyq-0.6.37-1 | Reply quality step 1 and the stable start with providers other than DeepSeek | 3 | Other real services. |
| replyq-0.6.37-2 | How answers read in daily use | 4 | Your daily use. |
| failures-0.6.36-1 | Failures you can read on Windows | 4 | Windows hardware. |
| failures-0.6.36-2 | Failures you can read in a real window | 2 | The real app on screen. |
| failures-0.6.36-3 | A real service's error responses | 3 | Tested with a fake client only. |
| keys-0.6.35-1 | Removing keys and the drawing guard on Windows | 4 | Windows hardware. |
| keys-0.6.35-2 | Removing keys and the drawing guard in a real window | 2 | The real app on screen. |
| keys-0.6.35-3 | A real locked keychain | 2 | Tested with a fake store. A locked login keychain brings up the system's unlock prompt in a real session; locking it is yours to allow. |
| keys-0.6.35-4 | A real model's malformed output | 3 | 348 malformed formulas and about 90 Markdown fragments are tested; a real model's own output is left. |
| upkeep-0.6.34-1 | Upkeep of data and exit on Windows | 4 | Windows hardware. |
| upkeep-0.6.34-2 | Upkeep of data and exit in a real window | 2 | The real app on screen. |
| upkeep-0.6.34-3 | The upgrade page on your real data | 4 | Your data. Likely met: your daily build took your data to v32. |
| upkeep-0.6.34-4 | The delete progress bar on data whose backup takes over a second | 1 | A headless test with a slow or large backup shows whether the bar appears. |
| newbranch-0.6.32-1 | New branch and renaming by double click in a real window | 2 | Real double clicks and focus. |
| newbranch-0.6.32-2 | New branch and renaming on Windows | 4 | Windows hardware. |
| newbranch-0.6.32-3 | A real model answering in a branch made with 新建分支 (New branch) | 3 | A real model's answer. |
| molecule-1 | The network's molecule layout on Windows | 4 | Windows hardware. |
| molecule-2 | Two or more explorations with hundreds of direct branches each (about 4.5 s for two of 500) | 1 | A spatial layout performance case; the existing one has one exploration of 1,000 branches. |
| molecule-3 | The title of a root with many branches can lie over one of its branch lines | 1 | Label and line geometry are relations, as `SpatialLayoutTests` already check for lines and dots. |

## Counts

| Group | Items |
| --- | --- |
| 1, an automated test on the Mac | 28 |
| 2, a real macOS window | 28 |
| 3, a real AI or embedding service | 35 |
| 4, only you or Windows/Linux hardware | 62 |
| All | 153 |

Of the 62 in group 4, 12 are likely met by evidence already in `STATUS.md`; of the 35 in group 3, one is
(network-0.6.0-3). Of the 28 in group 1, 3 are already covered by an existing test (0.6.10-2, perf-0.8.16-3,
share-0.6.13-7).
