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
   use, feel, two screens, AltGr, and your decisions. An item where a test would guard nothing goes here too.

"Likely met" in a reason points to evidence in `STATUS.md` itself (the roadmap or the "Last verified" table), in a
decision, or in a review batch. Such a line may leave the list once you agree. "Already covered" names the test.

A second reader challenged every row against the code and tests on 2026-12-09. The column "Challenge" says what that
changed: **kept**; **moved from N** (the group it had); **split** (one part of a row that held two checks; the second
part takes the feature's next number). Reasons were made sharper where the code showed more; such rows say kept.

| Id | Item | Group | Challenge | Why this group |
| --- | --- | --- | --- | --- |
| windows-1 | Attachments (phase 1) on Windows | 4 | kept | Windows hardware. |
| windows-2 | The bilingual product on Windows | 4 | kept | Windows hardware. The Windows hand test of `018dab4` saw only that the interface's Chinese matches the answers'. |
| windows-3 | Coloured Medium bold, which draws at regular weight in Microsoft YaHei | 4 | kept | A Windows font: YaHei has no Medium face. |
| model-1 | The generating indicator with a real model | 3 | kept | The stages follow a real stream's timing: a slow first token and pauses. |
| model-2 | Reasoning in the thinking fold while a reasoning model answers | 3 | split | Split from "reasoning and run status": they show and fail apart. Partly met: `RealChatCompletionsTests` saw reasoning come back through a whole run on three services (agent-tuning-20261207 §1). The fold showing it during a real answer was not looked at. |
| model-5 | The run status line during a real run of a reasoning model | 3 | split | Split from model-2. The status line was passed on pictures of made-up runs; no real run was looked at for it. |
| model-3 | The answer output limit with a real model | 3 | kept | Whether a provider takes the set limit and how a real answer stops at it. The transport tests cover a refused limit. |
| model-4 | The English prompts with a real model | 4 | moved from 3 | D-031: you chose daily use over a paid run (2026-11-22). A real run comes back only if daily use shows worse answers in English. |
| icon-0.6.11-1 | The application icon on Windows (taskbar, title bar, program file) | 4 | kept | Windows hardware. |
| icon-0.6.11-2 | The icon's small sizes in daily use | 4 | kept | Your eye, over time. |
| share-0.6.13-1 | Sharing on Windows | 4 | kept | Windows hardware. |
| share-0.6.13-2 | The shared page in Safari | 2 | kept | Safari is on this Mac; the page's script, folds and KaTeX fonts run only in a real browser. |
| share-0.6.13-3 | The shared page in Firefox | 2 | kept | A real browser window on the Mac. Firefox is not installed here; installing it needs your OK. |
| share-0.6.13-4 | The share dialog's opening time on a large workspace (about 1.2 s on 1,000 conversations in a debug build) | 1 | kept | A timed headless case on a generated workspace of 1,000 conversations, beside those of `WorkspacePerformanceTests`. No such case exists yet; 1.2 s is past the 1 s budget for opening. |
| share-0.6.13-5 | The share dialog's speed with content chosen, on a large workspace | 1 | kept | The same timed case, with content ticked. |
| share-0.6.13-6 | The share dialog's new list in a real window | 2 | kept | Headless pictures exist, and `CutOffPagesTests.Share` checks its fit; what is left is the real app on screen. |
| share-0.6.13-7 | The foot of the shared page says the file can be opened in Mindweave | 1 | kept | Already covered: `ImportFlowTests` import files written by the real share service. Nothing is left to check. |
| backup-0.6.26-1 | Manual backup on Windows | 4 | kept | Windows hardware. |
| backup-0.6.26-2 | Manual backup in a real window | 2 | kept | The real app on screen. |
| backup-0.6.26-3 | Manual backup's save panel | 2 | kept | The native macOS save panel; headless tests stub it. |
| backup-0.6.26-4 | A backup file dropped from Finder | 2 | kept | A real Finder drag; headless tests raise the drop event only. |
| backup-0.6.26-5 | Real data from two devices | 4 | kept | Needs the data of your two devices. |
| backup-0.6.26-6 | A very large backup package | 1 | kept | A flow test saves and imports a generated large package and times it. |
| import-0.6.18-1 | Import of a file dropped from Finder | 2 | kept | A real Finder drag; `ImportUiTests` raise the drop event only. |
| import-0.6.18-2 | Import through the open panel | 2 | kept | The native macOS open panel. |
| import-0.6.18-3 | Import on Windows | 4 | kept | Windows hardware. |
| import-0.6.18-4 | An imported conversation continued with a real model | 3 | kept | How a real model reads the imported turns. |
| import-0.6.18-5 | The shared page with a continuation, in a browser | 2 | kept | A real browser on this Mac (Safari). |
| import-0.6.18-6 | Import of a very large file | 1 | kept | A flow test with a generated file just under the limit; files over it are already refused (`SharedFileReaderTests`). |
| import-0.6.18-7 | A summary's coverage taken from a file is not bounded, so a crafted file can hide that a summary has later content | 1 | kept | A known gap: a flow test with a crafted file shows it, and the fix is in the import rules. |
| panels-0.6.13-1 | Picking real attachments through the macOS file panel | 2 | kept | The native panel. |
| panels-0.6.13-2 | Quitting from the Dock while a panel is open | 2 | kept | The Dock and a native panel. |
| panels-0.6.13-3 | The macOS file panels on an Intel Mac | 4 | kept | There is no Intel Mac here. |
| 0.6.10-1 | A real model reading the rest of a long result | 3 | kept | A real model has to choose to read further. |
| 0.6.10-2 | A real MCP server stopped during a call | 1 | kept | Already covered: `McpRunFlowTests` run the fake server as a real child process that exits during a call, for a read and for a side effect (unknown outcome), and `RunFlowTests` stop a run during a side-effect call. A third-party server ends the same way at the transport. |
| 0.6.10-3 | All of 0.6.10 on Windows | 4 | kept | Windows hardware. |
| uipoints-0.5.11-1 | The UI points of 0.5.11 to 0.5.14, 0.6.2, 0.6.4, 0.6.6 and 0.6.7 (D-037) on Windows | 4 | kept | Windows hardware. |
| uipoints-0.5.11-2 | A real model's tool steps while the page stays | 3 | kept | The steps come from a real model's run. |
| hints-0.5.14-1 | Many new-answer hints at once in a very small window, which can lie over the page | 1 | kept | Already covered: since 0.8.8 the hints keep to a third of the content area, in Settings too (`ConversationNewsHintTests.In_a_small_window_the_hints_keep_to_a_third_of_its_height_and_the_oldest_go`). Lying over that third is the design. |
| bilingual-1 | The language switch in a real window | 2 | kept | The window's own text is covered headlessly (`Every_visible_text_is_English_after_switch`). The menu-bar icon's menu exists only in a real window. |
| bilingual-2 | English short names on the summary network canvas | 1 | kept | Already covered for fit: `SummaryNetworkCanvasTests` measure Latin labels (`Stephenson`, `MW-C12 ↻`) in Inter against the reserved width at every zoom, and no label overlaps another at the fitted zoom. `SummaryNetworkShots` draw English pictures with the same fonts as a real window; what is left is your eye on them. |
| network-0.6.0-1 | The summary network's quiet links on Windows | 4 | kept | Windows hardware. |
| network-0.6.0-2 | The new link suggestions on Windows | 4 | kept | Windows hardware. |
| network-0.6.0-3 | Link suggestions with a real model (the prompts changed) | 3 | kept | Likely met: `RealApiTests` passed its link-suggestion case on Claude's API on 2026-11-27, after the prompts last changed (2026-11-23). |
| network-0.6.0-4 | Recommended nodes counted by conversations, with a real model | 3 | kept | The recommended-node case passed in the same run. The extra request when a workspace moves up a tier is covered with a fake client (`RecommendedNodeTests`); a real model's answer to it was not looked at. |
| places-1 | Exploration places (option C) on Windows | 4 | kept | Windows hardware; title sizes come from Windows fonts. |
| places-2 | An extremely spread-out workspace, where a coarse packing grid can still push an untouched exploration | 1 | kept | `SpatialLayout` is pure computation; `SpatialLayoutTests` can grow a generated spread-out workspace and count how often an untouched exploration moves. Not measured yet. |
| places-3 | A title made very long can push an untouched exploration (1 of 660 tried) | 4 | moved from 1 | Already measured: 1 of 660 tried. A test would only show it again. Keeping it out needs a migration, which is yours to decide. |
| responses-0.6.52-1 | Images over Responses | 3 | kept | Your relay strips images; it needs a service that takes them over Responses. |
| responses-0.6.52-2 | Tool calls over Responses on a local Ollama | 3 | kept | Needs a local model that makes tool calls; deepseek-r1:1.5b makes none. 0.6.52 put the check on your Windows laptop; Ollama is not on this Mac, and installing it needs your OK. |
| responses-0.6.52-3 | OpenAI's own service | 3 | kept | A real service; there is no OpenAI key. |
| eraseall-0.6.50-1 | Erase all data and its two pages on Windows | 4 | kept | Windows hardware. |
| eraseall-0.6.50-2 | Erase all data on a very large data folder | 1 | kept | One timed run on a generated folder with many attachment files closes it. The reset renames the data aside in a few steps whatever its size, then deletes the files, so the time is the file system's: a measurement, not a suite test. |
| keysweep-0.6.48-1 | The key sweep's fixes after `286d7f8` on Windows | 4 | kept | Windows hardware. The Windows full run of 0.8.17 ran the key store tests with the real Credential Manager; the sweep in a real window was not repeated. |
| keysweep-0.6.48-2 | The key sweep on Linux | 4 | kept | Linux hardware with a real secret service. |
| cache-0.6.47-1 | Cache points in a long run against the real service | 3 | kept | Only the provider reports what it read from the cache. |
| cache-0.6.47-2 | The 5-minute cache lifetime against the real service | 3 | kept | The provider's own lifetime. |
| cache-0.6.47-3 | Cache points on Windows | 4 | kept | Windows hardware. Likely met: cache points are request content with nothing drawn, and the Windows full run of 0.8.17 on your hardware passed their tests. |
| erase-0.6.43-1 | Erasing for good on Windows | 4 | kept | Windows hardware. |
| erase-0.6.43-2 | Erasing for good in a real window | 2 | kept | The real app on screen. |
| erase-0.6.43-3 | Erasing for good on a nearly full disk | 1 | kept | `ErasureTests` refuse on too little free space with a stand-in store, and `DiskFullTests` fill the database through SQLite's `max_page_count`. Not covered: the rewrite itself running out of room on a real volume. A small disk image (`hdiutil`, no admin rights) gives one for a flow test. |
| erase-0.6.43-4 | The rewrite's time on large data | 1 | kept | One timed run on a generated large database. The rewrite merges the search indexes and runs SQLite's own `VACUUM`: a measurement, not a suite test. |
| connections-0.6.42-1 | Several connections on Windows | 4 | kept | Windows hardware. |
| connections-0.6.42-2 | A real local server (Ollama or LM Studio) on this Mac | 3 | kept | Only recorded responses so far. `STATUS.md` names your Ollama try on Windows (connections-0.6.42-3); this is the same check on this Mac, and installing a server needs your OK. |
| connections-0.6.42-3 | Ollama on Windows, which you try | 4 | kept | Your Windows laptop. |
| connections-0.6.42-4 | Messages beyond three real checks | 3 | kept | A real Anthropic service or relay. |
| connections-0.6.42-5 | Several connections in a real window | 2 | kept | The real app on screen. |
| diagnostics-0.6.40-1 | The diagnostics page on Windows | 4 | kept | Windows hardware. |
| diagnostics-0.6.40-2 | The diagnostics page in a real window | 2 | kept | The real app on screen. |
| diagnostics-0.6.40-3 | The diagnostic package's save panel | 2 | kept | The native macOS save panel. |
| diagnostics-0.6.40-4 | A log of 14 days on the diagnostics page | 1 | kept | The concern is volume: 14 days of requests, the newest 200 drawn at once (0.6.40). A generated log at a heavy day's rate is timed headlessly. |
| passages-0.6.39-1 | Long-page passages on real web pages | 1 | kept | Passages are picked by local keyword ranking with no model (`PagePassages`). Saved real pages, each with a question and the paragraph that answers it, give a hit rate. Fetching them once needs the web, not a paid service. |
| passages-0.6.39-2 | Long-page passages on English pages | 1 | kept | The same, on English pages. |
| passages-0.6.39-3 | Long-page passages on PDFs | 1 | kept | The same, on real PDFs through the app's own PDF extractor. |
| passages-0.6.39-4 | Long-page passages with models other than deepseek-flash | 3 | kept | Real models reading the passages. |
| note-0.6.38-1 | The personal note and summary titles in a real window | 2 | kept | The real app on screen. |
| note-0.6.38-2 | A real model reading the personal note and the summary titles | 3 | kept | A real model's use of them. |
| note-0.6.38-3 | The match quality of summary titles on your real workspaces | 4 | kept | Your data and your judgment. |
| note-0.6.38-4 | The summary-title search's time on a large workspace | 1 | kept | One local keyword search of the workspace's summaries runs before every answer request; a case on a generated workspace of many summaries times it. |
| quoting-0.8.5-1 | Quoting from outside on Windows: two screens with different scales | 4 | kept | Two real screens on Windows. |
| quoting-0.8.5-2 | Quoting from outside on Windows: an AltGr keyboard layout | 4 | kept | A real Windows keyboard layout. |
| quoting-0.8.5-3 | How many applications give their selection through UI Automation, in daily use | 4 | kept | Your daily use on Windows. |
| reasoning-0.8.21-1 | The thinking fold with a real Ollama model | 3 | kept | A real local model. Ollama is not on this Mac. |
| reasoning-0.8.21-2 | Whether Ollama accepts reasoning sent back with tool calls | 3 | kept | A provider accepting a request. |
| reasoning-0.8.21-3 | Whether OpenRouter accepts reasoning sent back with tool calls | 3 | kept | A provider accepting a request. |
| font-0.8.19-1 | The interface's Chinese on Linux | 4 | kept | Linux hardware and its fonts. Linux CI runs `InterfaceFontsTests` with Noto Sans CJK SC; the look is left. |
| font-0.8.19-2 | The interface's Chinese on Windows in another display language | 4 | kept | Windows hardware. |
| font-0.8.19-3 | The placeholders' contrast in daily use | 4 | kept | Your eye, over time. |
| agent-0.8.18-1 | A strict local server, llama.cpp with `--jinja`, with a long branch | 3 | kept | A real server's chat template; ai-client-8 is checked on the request body only. |
| agent-0.8.18-2 | A strict local server, LM Studio, with a long branch | 3 | kept | The same, with LM Studio's templates. |
| agent-0.8.18-3 | The format check on Windows | 4 | kept | Windows hardware. Likely met: the Windows run of `018dab4` (0.8.19) passed the format check. |
| perf-0.8.16-1 | The sidebar of a large workspace in a real window | 2 | kept | Headless timings exist (`WorkspacePerformanceTests`); real scrolling and drawing need the real app. |
| perf-0.8.16-2 | A long conversation in a real window | 2 | kept | The same, for the conversation page. |
| perf-0.8.16-3 | Page Up and Page Down in the sidebar move the focus to a row in view | 1 | kept | Already covered by `SidebarKeyboardTests.Arrow_keys_keep_the_focus_and_page_keys_scroll_a_page`; you settled the behaviour on 2026-12-07. |
| anchors-0.8.15-1 | A branch made from a code block highlights the right range on Windows | 4 | kept | Windows hardware. Likely met: the Windows hand test of `018dab4`. |
| anchors-0.8.15-2 | A branch made from a paragraph with a line break highlights the right range on Windows | 4 | kept | Windows hardware. Likely met: the same hand test highlighted inside a poem. |
| anchors-0.8.15-3 | A branch made on the Mac restores on Windows | 4 | kept | Windows hardware. Likely met: the same hand test. |
| anchors-0.8.15-4 | A branch made on Windows restores on the Mac | 4 | kept | Needs a branch made on Windows hardware; once such a file exists, the Mac side is a test. |
| extend-0.8.14-1 | Migration v32 on your data | 4 | kept | Your data. Likely met: your daily build 0.8.25 runs on your data at v32 since 2026-12-08. |
| extend-0.8.14-2 | 延伸 (Extend) with a real model | 3 | kept | A real model's answer. |
| sweeps-0.8.13-1 | Migration v31 on your data | 4 | kept | Your data. Likely met, as extend-0.8.14-1. |
| sweeps-0.8.13-2 | The PowerShell mailbox fixes on Windows hardware | 4 | kept | Windows hardware. |
| sweeps-0.8.13-3 | A second launch on Windows hardware | 4 | kept | Windows hardware. Likely met: the Windows hand test of `018dab4`. |
| sweeps-0.8.13-4 | A real `daily.sh rollback` | 4 | kept | It swaps your daily build, its signature and its LaunchServices entry. Its steps are already checked with made-up builds by `scripts/script-checks.py` (`DailyBuildTests`, also after an upgrade). |
| charts-0.8.12-1 | Charts in a real window on macOS | 2 | kept | Only headless renders so far. |
| charts-0.8.12-2 | Charts in a real window on Windows | 4 | kept | Windows hardware. |
| charts-0.8.12-3 | A real model writing Mermaid | 3 | kept | A real model's output. |
| charts-0.8.12-4 | A chart's picture on the real clipboard | 2 | kept | The headless clipboard stays in the process; pasting into another app needs the real pasteboard. |
| charts-0.8.12-5 | A chart's save panel | 2 | kept | The native macOS save panel. |
| sumbranches-0.8.11-1 | Migration v30 on your data | 4 | kept | Your data. Likely met, as extend-0.8.14-1. |
| sumbranches-0.8.11-2 | An open summary page does not refresh when a covered branch gets a new answer | 1 | kept | A known gap a headless test shows: answer in a covered branch while the summary page is open. |
| sumbranches-0.8.11-3 | A backup import that joins lines and renumbers branch rows | 1 | kept | A flow test like `ManualBackupJoinFlowTests` with a summary made with branches. The plain import is covered; the join is not. |
| nodelayout-0.8.9-1 | Migration v29 on your data | 4 | kept | Your data. Likely met, as extend-0.8.14-1. |
| nodelayout-0.8.9-2 | Dropping `node_layout` on Windows | 4 | kept | Windows. Likely met: the Windows full run of 0.8.17 on your hardware came after it, and Windows CI has passed on `main` since. |
| zoom-0.8.8-1 | Zoom on Windows, where Ctrl takes the place of ⌘ | 4 | kept | The key is chosen by the system. Windows CI runs `ViewSizesUiTests` with Ctrl; a person on Windows is left. |
| zoom-0.8.8-2 | Zoom on a real second screen with another scale | 4 | kept | Two real screens. |
| zoom-0.8.8-3 | Every page at 200 percent in a small window | 1 | kept | `CutOffPagesTests` check every page in both languages at 1100×720 and 720×480; zoom raises the smallest window with it, so 200 percent alone changes nothing they see. What differs: the smallest window stops at the screen's working area, so on a small screen the page gets less than 720×480 (720×437 on a 1440×875 area). A headless pass at such a size checks it. |
| zoom-0.8.8-4 | The ten small UI fixes in daily use | 4 | kept | Your daily use. |
| meaning2-0.8.6-1 | Search by meaning step 2 with a real embedding service | 3 | kept | A real embedding service. |
| meaning2-0.8.6-2 | How the passages read on your own workspaces | 4 | kept | Your data and your judgment. |
| meaning2-0.8.6-3 | Search by meaning step 2 on a very large workspace | 1 | kept | Already covered: `MeaningSearchPerformanceTests` (0.8.16) index the answers of 1,000 long conversations, about 14,000 parts, and time the passage search within budget (`scripts/perf.sh`). |
| meaning1-0.8.3-1 | Search by meaning step 1 with a real embedding service | 3 | kept | A real embedding service. |
| meaning1-0.8.3-2 | The quality of a real embedding service's matches | 3 | kept | Measured as numbers on a fixed set with known relevant parts. |
| meaning1-0.8.3-3 | Providers' batch limits | 3 | kept | A provider accepting a request. |
| meaning1-0.8.3-4 | With no similarity threshold, results nearly always fill 8 hits | 3 | kept | Whether weak hits fill the 8 depends on a real service's spread of scores; made-up vectors cannot show it. |
| meaning1-0.8.3-5 | Migration v28 on your data | 4 | kept | Your data. Likely met, as extend-0.8.14-1. |
| meaning1-0.8.3-6 | Search by meaning on Windows | 4 | kept | Windows hardware. |
| recaps-0.7.13-1 | The hand test of answers that build on recaps | 4 | kept | A hand test is yours. |
| recaps-0.7.13-2 | A real model using the key points | 3 | kept | A real model's answer. `RecapRealCheck` (2026-12-04) checked the recaps a real model writes, not answers that use them. |
| ctxnotes-0.7.15-1 | The context notes in the context details in a real window | 2 | kept | You passed the look on headless pictures; the real app on screen is left. |
| ctxnotes-0.7.15-2 | The context notes on real data | 4 | kept | Your data. |
| ctxnotes-0.7.15-3 | The context notes on Windows | 4 | kept | Windows hardware. |
| dot-0.7.24-1 | The details of a dot on Windows, where Microsoft YaHei has other line metrics | 4 | kept | Windows fonts. Partly met: Windows CI runs `CutOffPagesTests`, whose summary network scene opens a dot's details, so text cut off in YaHei would fail there. The look is left. |
| dot-0.7.24-2 | The details of a dot in English | 1 | kept | Already covered for fit: `CutOffPagesTests.Network` opens a dot's details in English at 1100×720 and 720×480, at 14 and 24 px, with the same Inter face as a real window. The look is yours, on pictures. |
| dot-0.7.24-3 | The hand test of a dot's details | 4 | kept | A hand test is yours. |
| replyq-0.6.37-1 | Reply quality step 1 and the stable start with providers other than DeepSeek | 3 | kept | Other real services. |
| replyq-0.6.37-2 | How answers read in daily use | 4 | kept | Your daily use. |
| failures-0.6.36-1 | Failures you can read on Windows | 4 | kept | Windows hardware. |
| failures-0.6.36-2 | Failures you can read in a real window | 2 | kept | The real app on screen. |
| failures-0.6.36-3 | A real service's error responses | 3 | kept | Tested with a fake client only. |
| keys-0.6.35-1 | Removing keys and the drawing guard on Windows | 4 | kept | Windows hardware. |
| keys-0.6.35-2 | Removing keys in a real window | 2 | split | Split from "removing keys and the drawing guard in a real window": two features that fail apart. The real app on screen: the question when requests use the key, and stopping them. |
| keys-0.6.35-5 | The drawing guard in a real window | 1 | split | Split from keys-0.6.35-2. Already covered: the guard catches what throws while a message is built and laid out, which the headless window does with the same code and Skia drawing (`MalformedContentTests`: 348 formulas and about 90 Markdown fragments, none threw). A real window would show the guard only for a real model's output that throws (keys-0.6.35-4). |
| keys-0.6.35-3 | A real locked keychain | 2 | kept | Tested with a fake store. The key store uses your login keychain through the SecItem API, so a locked one brings up the system's unlock prompt in a real session; locking it is yours to allow. |
| keys-0.6.35-4 | A real model's malformed output | 3 | kept | 348 malformed formulas and about 90 Markdown fragments are tested; a real model's own output is left. |
| upkeep-0.6.34-1 | Upkeep of data and exit on Windows | 4 | kept | Windows hardware. |
| upkeep-0.6.34-2 | Upkeep of data and exit in a real window | 2 | kept | The real app on screen: the replaced databases in Settings › Data and storage, and Quit without saving. The upgrade page is upkeep-0.6.34-3. |
| upkeep-0.6.34-3 | The upgrade page on your real data | 4 | kept | Your data. Likely met: your daily build took your data to v32. |
| upkeep-0.6.34-4 | The delete progress bar on data whose backup takes over a second | 1 | kept | The second's wait and the bar's values are covered with a stand-in backup (`BackupProgressTests`), and the dialogs bind them with compiled bindings. Left: the real backup's progress rising while it writes; a flow test on the large database of `StoragePerformanceTests` can sample it. |
| newbranch-0.6.32-1 | Renaming by double click in a real window | 2 | split | Split from "new branch and renaming by double click in a real window": two features that fail apart. Real double clicks and focus. |
| newbranch-0.6.32-4 | 新建分支 (New branch) in a real window | 2 | split | Split from newbranch-0.6.32-1. The real app on screen. |
| newbranch-0.6.32-2 | New branch and renaming on Windows | 4 | kept | Windows hardware. |
| newbranch-0.6.32-3 | A real model answering in a branch made with 新建分支 (New branch) | 3 | kept | A real model's answer. |
| molecule-1 | The summary network's molecule layout on Windows | 4 | kept | Windows hardware. |
| molecule-2 | Two or more explorations with hundreds of direct branches each (about 4.5 s for two of 500) | 1 | kept | A spatial layout performance case beside the one of a single exploration with 1,000 branches (`SpatialLayoutTests`, `scripts/perf.sh`). It fails today, so it comes with a faster layout. |
| molecule-3 | The title of a root with many branches can lie over one of its branch lines | 1 | kept | A known gap a layout test shows. `SpatialLayout.Measure` counts lines through labels only of other dots, so a root's title over its own branch line is not counted yet. |

## Counts

| Group | Items |
| --- | --- |
| 1, an automated test on the Mac | 28 |
| 2, a real macOS window | 29 |
| 3, a real AI or embedding service | 35 |
| 4, only you or Windows/Linux hardware | 64 |
| All | 156 |

Of the 64 in group 4, 13 are likely met by evidence already in `STATUS.md`; of the 35 in group 3, one is
(network-0.6.0-3). Of the 28 in group 1, 8 are already covered by an existing test (0.6.10-2, share-0.6.13-7,
hints-0.5.14-1, bilingual-2, perf-0.8.16-3, meaning2-0.8.6-3, dot-0.7.24-2, keys-0.6.35-5). The other 20 need a new test
or one timed run; two of them are measurements only, not suite tests (eraseall-0.6.50-2, erase-0.6.43-4).

## What the challenge changed

- No line of the section was missing. Three rows held two checks and were split: model-2 (reasoning, run status),
  keys-0.6.35-2 (removing keys, the drawing guard) and newbranch-0.6.32-1 (renaming, 新建分支).
- Moved: model-4 from 3 to 4, by D-031; places-3 from 1 to 4, since it is measured and its fix is your migration.
- Found already covered, so they need no new test: hints-0.5.14-1 (fixed in 0.8.8), bilingual-2, meaning2-0.8.6-3,
  dot-0.7.24-2 and the new keys-0.6.35-5.
- New evidence: cache-0.6.47-3 is likely met; nodelayout-0.8.9-2, dot-0.7.24-1 and font-0.8.19-1 have more.
- Checked and kept outside group 1: keys-0.6.35-3 (the login keychain), sweeps-0.8.13-4 (its script steps are already
  checked), anchors-0.8.15-4 (needs a file made on Windows), and every real-window, panel, Finder and browser row.
