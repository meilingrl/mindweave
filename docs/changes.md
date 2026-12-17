# Changes

One section per merge into `main`, newest first, headed by the version and the date. Each has one line per change, then how to try it and what was not verified ([versioning.md](design/versioning.md) §5); sections are added when merging and are not edited afterwards, so they stay true. What is in progress now is in [STATUS.md](../STATUS.md); the reasons behind choices are in the [decision log](design/decisions.md).

## Versions

The second number rises when a capability is finished and on by default, and the third with every merge.

| Version | Dates | What the phase delivered | Where to read |
| --- | --- | --- | --- |
| 1.0.0 | 2026-12-08 to 12-14 | The first release given to other people: 0.9.x built and released only, kept clean for it (the release script and the source package, the tests, performance, the SDK patch, the release material) | The sections below and the [release notes](release-notes-1.0.0.md) |
| 0.9.0 | 2026-12-06 to 12-08 | The first stable, complete and optimized version: search by meaning; ask from anywhere on Windows; return and review increments 4 and 5 (Extend, a summary with branches); charts drawn from Mermaid; zoom and text size; tuning with measured performance, the agent with real services, contrast, the interface's Chinese font and dialogs as views of their own | The sections below |
| 0.8.0 | 2026-12-03 to 12-06 | Ask from anywhere on macOS: quotes in the input box, quoting from other applications with ⌃⌥Q, pictures of the screen with recognized text; return and review increments 1 to 3 and recaps for the conversations you acted on; collapsing branches in the sidebar; taking a question back; the details of a dot; message actions on hover | The sections below |
| 0.7.0 | 2026-11-23 to 12-03 | Sharing a thinking path: shares with structure only or with content, importing them, the manual backup that joins two folders by time; security, diagnostics and upkeep; reply quality; several connections and prompt caching; the health check before 0.7.0 | The sections below |
| 0.6.0 | 2026-11-22 to 11-23 | The network of every conversation: every conversation a dot, the spatial view and the timeline, places kept | The sections below and the dated entries |
| 0.5.0 | 2026-11-20 to 11-22 | The bilingual product: English interface, prompts in the interface language, the reasoning fold, answer typography, living documents in English | The dated entries below |
| 0.4.0 | 2026-11-17 to 11-20 | The agent platform: attachments, the run loop and local tools, web search, MCP; onboarding, icons, the context ring, the daily build | The dated entries below |
| 0.3.0 | 2026-11-04 to 11-16 | The original requirements completed (items 3–8b): delete rules, workspace management, new-answer hints, suggested names, restore from backup, statistics, recommended questions, links; the structure refactor | [Stage reports](history/design/stage-reports.md) (frozen, in Chinese) |
| 0.2.0 | 2026-10-29 to 11-04 | S7: four rounds of interface polish, the architecture remediation, the owner's Windows acceptance | [Stage reports](history/design/stage-reports.md) and [track-claude-auto.md](history/track-claude-auto.md) (frozen, in Chinese) |
| 0.1.0 | 2026-10-25 to 10-28 | The core product, stages S0–S6: storage, real chat, branching and return, context budget and compression, summaries and versions, the summary network | [Stage reports](history/design/stage-reports.md) |

The nine merges after 0.5.0, on 2026-11-22 and 2026-11-23, are 0.5.1 to 0.5.9 in order. They keep their dated entries below.

## 1.0.3 · 2026-12-17

- Added focused reading in conversations. Following a branch keeps the layout, and folding the editor keeps the draft
- Added margin links beside the passages that started a branch and a source preview inside a branch. Narrow windows keep branch links below the answer
- Added a comparison of the current summary and its candidate. Readers can inspect title and text changes without adopting the candidate or changing their reading position
- Added an accent colour for all workspaces, with four presets, the system accent and a custom colour picker with light and dark previews
- Added up to five recently updated topics to the workspace start page
- Changed the list in the summary network to group conversations by date. Each title can reveal its dot on the last canvas the reader used
- Changed the conversation toolbar to group Rename, Archive and Delete under More conversation actions. The sidebar highlights the open conversation
- Changed the light and dark reading surfaces and the input area. The interface follows the desktop preference for reduced motion on macOS and Windows
- Changed the [user guide](user-guide.md) to cover the new controls and shortcuts
- Try: in a conversation, press ⌘⇧R on macOS or Ctrl+Shift+R on Windows, follow a branch created from a passage, choose See in context and press Esc twice. Try a custom colour in Settings › Appearance and choose Compare on a summary with a candidate
- Not verified: the new controls on physical Windows hardware, changes to the operating system's accessibility setting during a session, and live model services for this update

## 1.0.2 · 2026-12-14

- Documents: STATUS.md names the daily build e4f1ece (1.0.1), published by you on 2026-12-14 after a trial on a copy, schema v32 with no data upgrade, and its backup
- Try: nothing on screen changed
- Not verified: Windows and Linux, until CI runs on this push

## 1.0.1 · 2026-12-14

- Documents: 1.0.0 is published on GitHub; the release notes lose their draft note; run-guide.md, "Release downloads", and workstation.md say how to upload a large release zip with curl over HTTP/1.1 when `gh` times out behind a proxy (HTTP 408)
- Try: nothing on screen changed
- Not verified: Windows and Linux, until CI runs on this push

## 1.0.0 · 2026-12-14

Mindweave 1.0.0 is the first release given to other people, called by you on 2026-12-14 after the trial packages passed; what it holds is in the [release notes](release-notes-1.0.0.md), and its code is that of 0.9.25.

- Documents: the version is 1.0.0, called by you; STATUS.md's roadmap reaches its fifth stage, and the trial packaging is a Last verified row
- Try: the downloads on the GitHub release, macOS 15 on Apple silicon and Windows 11 x64, by the [install page](install.md)
- Not verified: the signed macOS build across two releases (permissions kept, the keychain asking); the full suite was not run again, since only the version and documents changed (0.9.24's full run and 0.9.25's CI cover the same code); the not-verified lines in STATUS.md

## 0.9.25 · 2026-12-14

- Added the 1.0.0 release material: the release notes ([release-notes-1.0.0.md](release-notes-1.0.0.md)), the install page ([install.md](install.md)), the user guide ([user-guide.md](user-guide.md)) and the Chinese README ([README.zh-CN.md](../README.zh-CN.md)), as of 0.9.24
- Changed README.md to catch up with README.zh-CN.md and link the install page and the user guide; both READMEs and the run guide name SDK 10.0.405 or a later 10.0.4xx patch; evolution.md drops the development agent and the old parallel tracks
- Changed the source package to carry the install page and the user guide, so README's links to them work there (`.gitattributes`)
- Documents: [release-material-20261209](reviews/release-material-20261209/README.md), the review of the material with the owner's answers and the refresh for 0.9.22 and the second pass after 0.9.23; item 14, the README drafts, is done by your condition of 2026-12-14
- Try: read README.md, then follow the install page and the user guide
- Not verified: the steps of the install page against the real 1.0.0 downloads, which do not exist yet; Windows and Linux, until CI runs on this push

## 0.9.24 · 2026-12-14

- Changed the connection check's advice (test connection and the model list, every protocol, onboarding too): when it gets HTTP 404 from an address whose last segment is not a version, the advice adds "Many services need the address to end in /v1." (很多服务要求地址以 /v1 结尾。); the address is never changed (F12, agreed by you on 2026-12-14)
- Try: in Settings, Models, give a connection an address without `/v1` on a service that serves only under `/v1`, and test it: the failure's advice suggests `/v1`
- Not verified: the English look, the dark theme, the running app; Windows and Linux, until CI runs on this push

## 0.9.23 · 2026-12-14

- Changed `global.json` to name SDK 10.0.405, the current .NET 10 patch, before 1.0.0 (stage 4 of the roadmap)
- Documents: workstation.md, how the Mac's .NET SDKs are installed, and the fix when the installer leaves the `dotnet` host killed on start (exit 137)
- Try: `dotnet --version` in the repository prints 10.0.405
- Not verified: the Windows hardware, which needs SDK 10.0.405 or a later 4xx patch before its next `windows.sh` run; Windows and Linux, until CI runs on this push

## 0.9.22 · 2026-12-14

- Changed 201 area styles that only some views use (sidebar, dialogs, pages, settings, workspace switcher) to live in `Styles/Scoped/`, included by those views, so they are no longer tried on every control of every window; a 100k answer opens about 300 ms faster, and every Desktop perf case is at or under its baseline; all 1,471 UI-test screenshots are the same to the pixel
- Changed the conversation list to find each conversation's first question by walking the index instead of sorting every question: "storage: list 1,000 conversations" 48–54 ms → 34.6 ms
- Changed the performance cases to measure optimized code: `scripts/perf.sh` sets `DOTNET_TC_CallCountingDelayMs=0`, the sidebar reload case warms up, and a gen0 collection runs before each streamed chunk (testing.md)
- Documents: [perf-wide-20261213](reviews/perf-wide-20261213/README.md), why many Desktop cases read 1.2–3.6× their baselines (the harness and the global styles, not the machine), the fixes and the timings; no baseline changed
- Try: `scripts/perf.sh`: all 46 cases pass, none flagged
- Not verified: Windows timings; the memory the test process holds across cases (about 130 MB per closed answer window), not resolved; `FoldGalleryTests` failed once on `main` and passed after; Windows and Linux, until CI runs on this push

## 0.9.21 · 2026-12-13

- Changed how an answer hides its actions and time until the pointer is over it: the two rows (`QuestionMeta`, `AnswerActions`) are reached by name, so the style is no longer tried on each of an answer's controls; a 100k answer opens in about 970 ms on this Mac instead of about 1,004 ms, back under its 1 s class, and draws the same
- Changed 55 global style selectors in 11 style files that reached any `TextBlock`, `Border`, `Button` or `StackPanel` below an ancestor: each now names its class alone, ends on a name, or goes through `>`; all 1,469 UI-test screenshots are the same to the pixel; a new Architecture test (`StyleSelectorTests`) keeps global styles in this shape
- Changed the perf baseline of "conversation: open one answer of 100k" on darwin-arm64 from 764.71 to 959.95 ms, accepted with the reason: the earlier figure was not reachable by the code of its own day on this machine now
- Documents: [perf-100k-20261212](reviews/perf-100k-20261212/README.md), the bisection to the hover styles of 0.7.26, the fix, the rewrite, the screenshots and the timings; also found that `Styles/Charts.axaml` has never applied
- Try: open a conversation with a very long answer, move the pointer over a question and an answer: their actions and time appear and fade as before
- Not verified: two pop-ups change slightly, and no screenshot shows them (the sidebar row notice's close tooltip draws its text at 12 px instead of 12.5 px; the Copy menu of selectable text in a notice draws its shortcut in the menu's own colour); the look in the running app; Windows and Linux, until CI runs on this push

## 0.9.20 · 2026-12-12

- Changed every test wait built on `TestWaits` to count only the time the test process runs: a gap of more than a second between two polls is left out, so a CI runner that pauses the process makes the wait longer instead of failing it; a real hang still fails at its timeout, and a process paused for good fails at three times the timeout (`WaitWatch`, `TestWaits.WithinAsync` in place of 160 `WaitAsync` calls)
- Documents: [ci-pauses-20261212](reviews/ci-pauses-20261212/README.md), the two Windows CI failures of 0.9.14 and 0.9.18 and the change; testing.md, "Intermittent failures"
- Try: nothing on screen changed
- Not verified: a real runner pause; Windows and Linux, until CI runs on this push

## 0.9.19 · 2026-12-12

- Documents: step 9 of the real-service checks after the F13 fix, in [real-README.md](reviews/unverified-20261208/real-README.md), "Step 9 after the F13 fix": the cache points move along a whole run on Claude's own service, and after 6 minutes nothing is read and the start is written again (cache-0.6.47-1 and -2 covered); 0.39 USD in two runs, 1.46 of the 2 USD approved
- Try: nothing on screen changed
- Not verified: the three scenarios of the evaluation and the flows on the relay, about 0.45 USD; the cache on Windows; Windows and Linux, until CI runs on this push

## 0.9.18 · 2026-12-12

- Fixed a tool run on a Messages connection with reasoning, refused at the request after its tools, instructions or earlier results changed, for example when 检索附件 (search_attachments) joins after a cut result or a failing tool is withdrawn (F13): thinking written before such a change is no longer sent back; later thinking still is
- Documents: [f13-20261212](reviews/f13-20261212/README.md), the cause (Claude binds each thinking block to the conversation before it; caching was not the cause), the fix, the tests and the spend, 0.29 USD, 1.07 of the 2 USD approved; runs-and-tools.md §3 and ask-anywhere.md describe the rule
- Try: on a Claude connection over Messages with reasoning on, ask a question whose tool result is too long to send whole: the answer arrives
- Not verified: a withdrawn tool and a shortened result against the real service (checked offline only); the cache along a whole run and its 5-minute expiry, which need one more paid run; Windows and Linux, until CI runs on this push

## 0.9.17 · 2026-12-12

- Documents: round 2 of the real-service checks, steps 8 to 10, in [real-README.md](reviews/unverified-20261208/real-README.md), "Round 2 (2026-12-12)", with the re-entered keys: 0.64 USD, 0.78 of the 2 USD approved. Covered: the summary-title search with a real model, and the Messages flows on Claude's own service; in part, reply quality (5 of 8 scenarios on Claude Opus 5.5 through the relay, every check passed). Found: a tool run over Messages with reasoning and prompt caching fails at its second request with an invalid thinking signature (F13); a relay may serve Messages only under `/v1` (F12)
- Try: nothing on screen changed
- Not verified: the cache's 5-minute lifetime and a long cached run (blocked by F13); three scenarios of the evaluation and the relay's flows, past the round's cap; Windows and Linux, until CI runs on this push

## 0.9.16 · 2026-12-12

- Changed a manual backup imported after a share of the same conversations: a conversation the backup holds as your own, which this folder holds only as received, becomes your own where it is and is no longer read-only (requirements v0.82, D-067)
- Changed the manual backup import dialog: a conversation in another workspace is counted once, in a line that names that workspace; a new workspace that nothing comes into is said to be empty; the conversations that become your own have a line of their own; all three are said again after the import
- Changed the provider picker: the Anthropic preset is not enabled on a connection that holds an embedding model, with the protocol picker's tooltip; Up, Down and the wheel on a closed provider or protocol picker skip what cannot be chosen
- Changed the perf cases of the share dialog's content tick and the summary-title search to fail past their class, and recorded three baselines again: 275.8 ms, 22.9 ms and 134.3 ms for 220 roots
- Documents: the Windows test of 0.9.13, [windows-20261211](reviews/windows-20261211/README.md): one failure, built as above; the version line, the fetched model and the received input text are by design or not reproduced; requirements v0.82, architecture §16.4, D-067 and sharing-backup.md V6, agreed by you
- Try: in an empty data folder, import a share of a workspace, then drop the manual backup of the same workspace: the dialog names the workspace that holds its conversations and says the new one will be empty, and after the import they are no longer read-only
- Not verified: the pickers on Windows and in the running app, and the Anthropic item's tooltip, seen only by its test; a fetched model chosen with a real mouse click on Windows; Windows and Linux, until CI runs on this push

## 0.9.15 · 2026-12-12

- Fixed a test that failed on Windows CI since 0.9.14: `DiagnosticPackageLeftOutTests` read the day's log while the logger still held it; it now opens it with full sharing through `OpenFile` in Mindweave.Testing, which the desktop tests' read of a live file also uses
- Documents: STATUS.md names the runner as the cause of the Windows CI timeout in `RunLoopTests` on 0.9.14, from the wait's own report
- Try: nothing on screen changed
- Not verified: the fix itself, until Windows CI runs on this push

## 0.9.14 · 2026-12-12

- Added “复制参数” (Copy arguments) on every third-party tool card: it copies the whole formatted arguments, while the card keeps its 4,000-character cut and says the whole length (requirements v0.77)
- Added each third-party tool's inputs to Settings; a tool's input schema reaches the model under the server's note, its descriptions and titles cut to 1,000 characters in all (v0.65)
- Changed sharing: a summary written with an unticked branch stays home (v0.60); a conversation whose summary stays home goes by its own title or "Untitled conversation", and with content the "Not in it" line names it by both names (v0.76); a quote anchor over the readers' limit is left out of shares and manual backups
- Changed a question taken back: it stops acting in a new branch, the run's scope, search, recaps and a summary's later content (v0.67); an older recap's open questions stay listed with "May have been answered since" (v0.66)
- Changed background work on a server on this computer: a reasoning model cut off with no text is asked once more with more room and asked not to reason, and any user work for that server cancels such a retry (architecture §6)
- Changed search: a clear winner by meaning comes before weak keyword matches; the search tools take the user's terms, lone Chinese keywords included; search by meaning offers only embedding models on Chat Completions or Responses connections, and the model form's protocol picker follows (v0.70)
- Changed fetch_page: an address longer than 4,000 characters is never read and gets no card; the model gets the reason (v0.81)
- Changed removing a key or a connection: the order stays, and the page says when the system's key store kept the key, which goes at a later cleanup
- Changed the PDF reader: a paragraph's wrapped lines are joined; new attachments store their text as `pdfpig/2`, older ones keep theirs
- Changed the longest link a flowchart may draw to length 3; an older answer with a longer link shows as text
- Changed speed: ticking content in the share dialog on 1,000 conversations takes about 0.28 s instead of 1.2 s, with a flat heap; the summary-title search before an answer about 20 ms instead of 180 ms, except the first in each workspace; two explorations of 500 branches are laid out in about 0.19 s instead of about 4 s
- Changed the erase notice in builds made by `scripts/daily.sh`: it names "the copies the script that made this build keeps", since `scripts/release.sh` refuses "daily build" in the libraries
- Fixed reasons that showed the prompts' labels such as "S2" (F1), titles that kept "標題：" (F2), and an unknown model on DeepSeek or GLM read as an invalid response (F3)
- Fixed privacy and keys: a third-party tool's result loses its server's stored secrets; the diagnostic package leaves out what local MCP servers wrote to standard error; a key dropped in the run it was saved in leaves the key store; moving or turning off search by meaning sends nothing more unstated
- Fixed conversations and files: a join that renumbers a conversation moves its recap; a received summary never covers past the messages its file holds; a file naming something its reader does not know reads as from a newer version, not as damaged; a 新建分支 (New branch) continuation of a quoted branch carries the quote; a quote or note cut at its limit ends with a line saying so
- Documents: [fixes-20261209](reviews/fixes-20261209/README.md), five rounds, 82 units, each reviewed with a test that fails without it; requirements v0.59 → v0.81, architecture §6, §8, §15.5, §15.7 and §16.2, decisions D-029, D-049 and D-052, each marked agreed by you, with before and after in [requirements-diff.md](reviews/fixes-20261209/requirements-diff.md)
- Try: `scripts/daily.sh trial main --rebuild`, a build of `main` on a copy of your daily data
- Not verified: the units in the running app (each was checked by its tests); the looks of round 5 (the share dialog with both names, the protocol picker), not seen by you; real services (no paid call: the F7 margin on the real question, OpenRouter's and Mistral's refusals, the cache claim of D-052); Windows hardware (the protocol picker and the window label go to the Windows tester); continuations made by older builds are not repaired; Windows and Linux, until CI runs on this push

## 0.9.13 · 2026-12-11

- Fixed the summary page in a short window (720 × 437.5, 200 percent zoom on a small screen): the open history kept only its header and the summary text got no room. Now the text keeps at least 120 px and the history its header and about a row and a half; when that does not fit, the page scrolls as a whole. When everything fits, it draws as before. This is the Linux CI failure in `CutOffPagesTests.Summary` (Chinese) since 0.9.7
- Try: `MINDWEAVE_DATA_DIR=/tmp/mw-try dotnet run --project src/Mindweave.Desktop`, zoom to 200 percent in a small window, and open a summary with its history open: the text and at least one history row show, and the page scrolls
- Not verified: by your eye in a real window; Windows and Linux, until CI runs on this push

## 0.9.12 · 2026-12-11

- Added hang diagnostics for the tests (question 36 b): a desktop shard that hangs keeps its log and the process's stacks in `mindweave-hung-shards` under the temporary folder and prints the log's last 40 lines; a `ChatHarness` wait that runs out says how often it polled, its longest gap, how the thread pool stood and the processor time used (`WaitWatch`)
- Added `SharePageTests` rows that run the share page's own script on a stand-in document under Jint 4.18.2, a test-only dependency, so `THIRD-PARTY-NOTICES.txt` is unchanged (question 32 a)
- Added `SharedStepTests`: it fails when a test class reads what another test class holds
- Added `scripts/release-signing.sha1`, the public fingerprint of the release signing certificate (yours, its own commit 54f6c43)
- Changed the test suite's structure (question 31 a): steps used by more than one class live in shared files, opt-in tests skip with `Assert.SkipWhen` and are reported as not run, one HTTP fake, `Migrations/` and `Support/` folders
- Changed `ManualBackupJoinFlowTests` to 12 seeds chosen by what they draw instead of 40 (question 29 a), and eight flow classes to copy seeded folders built once per run instead of building them per test (question 30 a); every break that failed before still fails
- Removed ten duplicate failed-upgrade migration tests (the V10 one stays) and the zoomed-out date test, whose check moved into its neighbour (question 35 a); with 29 and 30, about 83 s less summed test time
- Documents: the answers as built, with the breaks that turned each answer's tests red, in [tests-20261208/README.md](reviews/tests-20261208/README.md), "Owner's answers built (2026-12-11)", and [answers.md](reviews/tests-20261208/answers.md); [testing.md](design/testing.md) gains a table of the test categories, "Shared steps" and the hang diagnostics
- Try: `scripts/test.sh full`
- Not verified: the hang diagnostics on Windows, and what they print in a real hang, since none occurred; the gaps the README lists for 36 and for the join flow; Windows and Linux, until CI runs on this push (CI on `main` fails on Linux since 0.9.7, in `CutOffPagesTests.Summary`)

## 0.9.11 · 2026-12-11

- Added opt-in probes for real services (category `RealApi`): the stages of a real answer, conversation features, error responses, recommended nodes by tier, embedding services, answers drawn headless, reading further, the cache run and the stable start
- Documents: the real-service checks of the unverified items, [real-README.md](reviews/unverified-20261208/real-README.md), 0.13 USD of the 2 USD approved: 14 items covered, among them search by meaning on two embedding services, a real model writing Mermaid and formulas and reading past the start of a long result; found: reasons that show internal labels (F1), a traditional "標題：" kept in titles (F2), an unknown model read as an invalid response on DeepSeek and GLM (F3), weak keyword matches above a strong meaning match (F7); STATUS.md drops what was covered
- Try: nothing on screen changed
- Not verified: anything over Messages, the cache points and reply quality, since the relay's and Anthropic's keys are refused (F10); the English prompts; Windows and Linux, until CI runs on this push (CI on `main` fails on Linux since 0.9.7, in `CutOffPagesTests.Summary`)

## 0.9.10 · 2026-12-11

- Added `scripts/release.sh`: from a clean tree at the commit tagged `v<version>`, it builds `Mindweave-<version>-macos-arm64.zip` (macOS 15 or later, signed with the self-signed certificate it makes once, not notarized), `Mindweave-<version>-windows-x64.zip` (not signed) and `SHA256SUMS.txt`, then checks both again; it prints the `gh release create … --draft` command and does not run it ([run-guide.md](design/run-guide.md), "Release downloads")
- Changed the erase-all dialog's note: it names copies that other programs or scripts keep, not the daily build's script, since the text ships in release builds
- Try: `scripts/release.sh build --unsigned --version 0.9.10`, which builds both zips from any commit, signed ad hoc and named as not for release
- Not verified: a signed build, which needs `scripts/release.sh signing` first; the Windows zip on Windows hardware; whether saved keys are asked for again after an update without an Apple team ID; Windows and Linux, until CI runs on this push (CI on `main` fails on Linux since 0.9.7, in `CutOffPagesTests.Summary`)

## 0.9.9 · 2026-12-11

- Changed the source package (`scripts/package-source.sh`): it carries only `src/`, `tests/`, the build files, README, the licences and four documents (requirements, architecture, philosophy, the run guide); the rest of `docs/`, `scripts/` and `prototypes/` stay out by a few broad rules, so a new review batch or script needs no line in `.gitattributes`
- Try: `scripts/package-source.sh`; the zip holds 1,298 files under `src/`, `tests/`, four documents and the build files
- Not verified: Windows and Linux, until CI runs on this push (CI on `main` fails on Linux since 0.9.7, in `CutOffPagesTests.Summary`, not from this change); building the app from the unpacked package

## 0.9.8 · 2026-12-11

- Added `RealLocalServerTests`, opt-in checks against a model server on this computer (category `RealApi`, gated to a local address)
- Documents: real local servers checked on this Mac, [local-README.md](reviews/unverified-20261208/local-README.md): an Ollama connection lists, describes and answers with a tool step; tool calls over Responses on Ollama; Ollama takes reasoning sent back with tool calls, and its reasoning reaches the answer in progress without being saved; llama.cpp and LM Studio take 0.8.18's fix for a long branch. Found: a local reasoning model can spend a title's or summary's whole output limit on reasoning, which leaves titles empty and can end an answer with CompressionFailed
- Try: with Ollama running, add a server on this computer in Settings and ask a question
- Not verified: Windows and Linux, until CI runs on this push; the thinking fold's look in a real window; LM Studio with reasoning off; OpenRouter

## 0.9.7 · 2026-12-11

- Added 13 tests and timed cases for lines of "Not verified yet", each shown to catch a break made in the product code: among them many new-answer hints in a very small window, every page at 200 percent in a small window, a very large manual backup and import, a nearly full disk while erasing for good, and the share dialog on 1,000 conversations; 10 more lines were found covered by existing tests
- Documents: the unverified sweep, [unverified-20261208](reviews/unverified-20261208/README.md): the 156 items of "Not verified yet" in four groups, with the lists for a real macOS window, real services, the Windows tester and you; STATUS.md drops what the tests now cover and records what they found
- Try: nothing on screen changed
- Not verified: Windows and Linux, until CI runs on this push; the timed baselines were taken with other worktrees busy; five items are blocked (import coverage, PDF lines, real pages, a faster molecule layout, a title over its own lines); groups 2 to 4 were listed, not run

## 0.9.6 · 2026-12-11

- Added 12 tests and one script check from the health check and the requirements trace, among them the real start path (P6-1), licence notices for every package (P6-4) and the CI desktop shards (P6-5); each was shown to fail with its rule broken
- Changed the desktop shard timings to list all 188 test classes
- Fixed the desktop test harness, which never closed the windows it showed: each test left about 27 MB behind and later ones ran slower. The desktop tests take about 400 s in all instead of 2,500 s, and two shards end in about 200 s each
- Removed or merged 43 redundant tests; for each, the product code was broken and the surviving test was shown to fail first ([tests-20261208](reviews/tests-20261208/README.md), applied.md)
- Try: `scripts/test.sh full`; the desktop shards end in about 200 s each
- Not verified: Windows and Linux, until CI runs on this push; the choices left to you in the batch report (fewer seeds in `ManualBackupJoinFlowTests`, a seeded folder per class, the structure proposals)

## 0.9.5 · 2026-12-11

- Documents: the health check before 1.0.0, [health-1.0](reviews/health-1.0/README.md), at 0.9.0: eleven promises and four code lenses, 51 findings of which 50 stand after a second reader, and 36 of 36 testable promise findings reproduced; first to look at: loss of data or privacy (P1-1, P2-1, P3-1, P2-4), what blocks giving 1.0.0 to others (P10-1, P10-2, P6-1, P2-3), hangs from content (P11-1, P11-2)
- Try: nothing on screen changed
- Not verified: only the Architecture tests and the script checks ran, since only documents changed (question 50 b); the reproductions' failing tests are not part of this merge; most findings rest on the reviewer, the second reader and the recorded reproduction

## 0.9.4 · 2026-12-11

- Documents: requirements chapters 4 to 11 traced to code and tests, [requirements-trace-20261208](reviews/requirements-trace-20261208/README.md): 685 rows, nothing promised found unbuilt; 45 gaps stand after a second read: two code differences in quoting (§10.11.1) for you to choose, about seventeen documents to reword, about twenty-five rules with no test that would fail
- Try: nothing on screen changed
- Not verified: only the Architecture tests and the script checks ran, since only documents changed (question 50 b); most standing gaps rest on the two readers alone

## 0.9.3 · 2026-12-11

- Documents: the open timing puzzles read by hypothesis, [timing-20261208](reviews/timing-20261208/README.md): the Windows CI run-path and long-conversation timeouts point to one test process stalling as a whole, and the macOS smoke hangs to `Settle()` waiting for finalizers on the UI thread with no time limit; each needs a diagnostic before a fix
- Try: nothing on screen changed
- Not verified: only the Architecture tests and the script checks ran, since only documents changed (question 50 b); none of the hypotheses was run or measured

## 0.9.2 · 2026-12-11

- Documents: the compute day's run sheet, [compute-day-plan.md](design/compute-day-plan.md): seven lines for one day of large quota, the rules for the machine and the models, the order, what needs you
- Try: nothing on screen changed
- Not verified: only the Architecture tests and the script checks ran, since only documents changed (question 50 b); its index row still says the day has not run

## 0.9.1 · 2026-12-10

- Fixed tables whose rows showed one column to the right: after a cell with an unmatched `[`, as `[26][27]` leaves one, every later row got an empty first cell. The cause was in Markdig 1.1.2, which LiveMarkdown asks for; Markdig is now 1.3.0, the first version without it. Streaming and finished answers, summaries and the share page all read tables through it
- Try: ask for a table in which one cell cites two sources side by side, such as `[1][2]`; the rows below it stay in their columns
- Not verified: the table was not looked at in the running app, only its parsed cells in tests; a reading position or highlight saved inside a table that used to be shifted may not restore; Linux and Windows, until CI runs on this push. Three full suites on 2026-12-09 each ended on a hung desktop test, a different one each time, with the Mac at load 17 to 32; the fourth, on 2026-12-10 from a clean build, passed

## 0.9.0 · 2026-12-08

0.8.x is finished: search by meaning, ask from anywhere on Windows, return and review increments 4 and 5 (Extend, and a summary with its branches), charts drawn from Mermaid, zoom and text size, and the tuning (measured performance on large data, the agent tuned with real services, contrast, the interface's Chinese font, dialogs as views of their own). 0.9.x builds and releases only, and ends in 1.0.0.

- Documents: the version is 0.9.0, called by you; STATUS.md's roadmap moves to its fourth stage, build and release, with the 0.8.x dispatcher's handover
- Try: Settings shows 0.9.0
- Not verified: the full suite was not run again, since only documents and the version changed (0.8.24's full run covers the same code); the not-verified lines of 0.8.3 to 0.8.25 in STATUS.md

## 0.8.25 · 2026-12-08

- Changed the CI test jobs' time limit from 20 to 30 minutes: the Windows desktop-2 shard took 15 to 19 minutes and was cancelled on 0.8.23 with no test failing; its class timings predate most classes, so the three shards are uneven
- Try: nothing to try; CI shows it
- Not verified: the full suite was not run again, since only the CI workflow changed (0.8.24's full run covers the same code); Linux and Windows, until CI runs on this push

## 0.8.24 · 2026-12-08

- Fixed a recap test that archived a conversation while its branch's answer was still being written, which the archive refuses; it failed once on Linux CI on 0.8.22 and passed on rerun
- Documents: STATUS.md corrected: the real-service checks ran on 2026-12-07 with the agent tuning (0.8.18), and your daily build is 0.8.17
- Try: nothing to try; CI shows it
- Not verified: Linux and Windows, until CI runs on this push

## 0.8.23 · 2026-12-08

- Changed an imported branch that arrives with no messages of its own: it shows its branch header and “返回来源” (Return to source), like a branch you make yourself, and a structure-only share shows the path in the header (you chose it and passed the screenshots); an empty imported root still shows only its input box
- Changed the run-path tests: a wait that runs out says how long the test had run and when each step started and how long it took, to pin the Windows CI timeouts of 0.8.21
- Documents: [sharing-import.md](design/sharing-import.md) §5 and §10 (2a point 12)
- Try: `scripts/daily.sh trial`, import a share whose branch has no messages of its own, then open that branch: its header and “返回来源” show
- Not verified: Windows, until CI runs on this push

## 0.8.22 · 2026-12-08

- Fixed an open summary page not marking later content: “有后续” now shows as soon as the conversation, or a branch the summary covers, gets a new answer, without reopening the page; the conversation page's summary panel does the same for a covered branch of a branch
- Try: `scripts/daily.sh trial`, open a summary of a conversation with branches, then ask something in a covered branch: the open summary page shows “有后续”
- Not verified: Windows, until CI runs on this push

## 0.8.21 · 2026-12-08

- Fixed reasoning from Ollama and OpenRouter being dropped: Chat Completions reads the `reasoning` field when `reasoning_content` is absent, never both, so the reasoning fold shows for a local deepseek-r1; reasoning goes back with tool calls in the field it came in
- Documents: architecture §15.12 and the run, reasoning and capability designs name both fields (confirmed by you); the Windows hand test of 0.8.19 passed
- Try: on a machine with Ollama, ask a thinking model such as deepseek-r1 a question: the reasoning fold shows
- Not verified: a real Ollama run; whether Ollama and OpenRouter accept reasoning sent back with tool calls; Windows, until CI runs on this push

## 0.8.20 · 2026-12-07

- Fixed the interface font test, which expected the Mac's PingFang SC on every machine; CI on 0.8.19 showed the app choosing Microsoft YaHei UI on Windows and Noto Sans CJK SC on Linux, as intended
- Try: nothing to try; CI on Linux and Windows shows it
- Not verified: Linux and Windows, until CI runs on this push

## 0.8.19 · 2026-12-07

- Changed four faint colours to at least 4.5:1 contrast: placeholders now draw at full opacity in their own colour, the recommended question in an empty input is darker in dark mode, and the dark primary button's hover is darker than at rest (health check a11y-i18n-5; you passed the comparison sheets)
- Changed the interface to draw Chinese in the answers' Simplified-Chinese faces, so a system in another display language no longer picks a Japanese or Traditional-Chinese face; Latin text stays Inter (cross-platform-9)
- Changed the four dialogs drawn inside the main window into views of their own, with no change to the look (C1-5, step 2)
- Documents: architecture §16 says one writer, one reading and shared rules, not "one importer" (confirmed by you); the review lists record your answers of 2026-12-07
- Try: `scripts/daily.sh trial`, then look at the input box's placeholder in light and dark
- Not verified: the interface's Chinese on Windows and Linux; Windows, until CI runs on this push

## 0.8.18 · 2026-12-07

- Changed a follow-up to open pages an earlier search in the conversation found, without a card: addresses in an earlier answer's citation list, or in material the model reads again, are free; an address the model writes itself still asks (requirements v0.59 §10.4.5; confirmed by you)
- Changed a local MCP command to have 2 minutes to start, since a first `npx` start may download the server; an address keeps 30 seconds (requirements v0.59 §10.4.6; confirmed by you)
- Changed the capability presets: a Model Studio workspace or regional address gets the DashScope prefill, so tools and images are on there
- Changed the run instructions to version 6: naming an attachment sent with the question is a line of its own
- Changed the AI clients' transport to one place for the three protocols, with tests for refusals, redirects and stalls (health check C2-3)
- Fixed a long branch stopping on strict local servers (llama.cpp with `--jinja`, LM Studio, some vLLM templates): the conversation sends one system message, first (ai-client-8)
- Fixed a tight context budget summarizing a branch's newest exchange while older background was still sent whole: background is summarized first (requirements-6)
- Fixed Messages and Responses: a whole JSON error body fails with its message, and a refused output limit is sent once more (C2-3)
- Fixed the code format check failing on a Windows checkout, which asked for Windows line ends
- Documents: the agent tuning review with real services (the agent evaluation 86 of 86 checks, MCP with real servers); D-066, no notarized macOS build for 1.0.0
- Try: `scripts/daily.sh trial`, then ask a question that searches the web, and a follow-up about the same pages
- Not verified: a strict local server with a long branch; a real first `npx` start in the app; Windows, until CI runs on this push

## 0.8.17 · 2026-12-07

- Fixed two tests that failed only on Windows CI: the anchor tests compare a restored range with its quote in the stored form, since Windows lays out line breaks as "\r\n" (the app restored the right range); and tests that read an answer's request record wait for it, since a failed answer is stored a moment before its record
- Try: nothing to try; CI on Windows shows it
- Not verified: Windows, until CI runs on this push

## 0.8.16 · 2026-12-07

- Added performance cases for large data: start-up, a workspace switch, a sidebar reload and the summary network page on 1,210 rows; opening 200 stored turns; a 100k answer at a new width; search by meaning over 14,000 parts; and an audit of how SQLite runs every statement the app issues
- Changed the sidebar to build only the rows in view: on 1,210 rows start-up fell from 5.2 s to 0.4 s and a workspace switch from 3.8 s to 0.3 s under load (health check performance-3); Page Up and Page Down now move the focus to a row in view
- Changed the conversation page to build a message's parts only when they first show: opening 200 stored turns fell from 6.0 s to 1.8 s (C3-1)
- Fixed a page refresh that met closed storage as the session ended being reported as a failed read (seen in CI on 0.8.14)
- Documents: the measured-performance review, with the baselines recorded on a quiet machine and two known misses: a 100k answer at a new width (about 127 ms) and the render step after opening 200 turns (about 116 ms)
- Try: `scripts/daily.sh trial`, then switch between workspaces and open your longest conversation
- Not verified: a real window with a large workspace; whether Page Up and Page Down should keep the focus on the row scrolled away (your decision); Windows, until CI runs on this push

## 0.8.15 · 2026-12-07

- Fixed a branch's stored anchor differing between Windows and macOS: Windows lays out a code block's lines and a paragraph's line breaks with "\r\n", so an anchor saved on one platform did not restore on the other; anchors now keep "\n" on every platform, and those a Windows build stored before still restore there
- Documents: the 44 parked rows of the low-level health check are sorted for 1.0.0, with the questions for you ([decision-rows-for-owner.md](reviews/claude-auto-health-20261112/decision-rows-for-owner.md))
- Try: on Windows, make a branch from a line inside a code block and reopen the conversation: the same lines are highlighted
- Not verified: Windows hardware, and a branch made on one platform restored on the other; a reading position saved by an earlier Windows build may land a few lines off once; Windows, until CI runs on this push

## 0.8.14 · 2026-12-07

- Added return and review increment 4, 延伸 (Extend): a selected dot with a summary or a recap offers “延伸” in the summary network's details; one click asks for up to 3 recommended nodes beside the dot, based on its summary or recap and avoiding its open questions; a second click replaces them (requirements §10.10.5; migration v32 lets a recommendation record its dot)
- Changed the legend's dotted line to name a summary or a conversation as a recommended node's basis
- Documents: architecture §11 places nodes asked for with 延伸 near their dot (confirmed by you)
- Try: `scripts/daily.sh trial`, then in the summary network select a dot with a summary or recap and click “延伸”
- Not verified: migration v32 on your data, until your trial; 延伸 with a real model; Windows, until CI runs on this push

## 0.8.13 · 2026-12-07

- Added a refusal of a chat model whose context window is below 4,096 tokens, with the reason in the model settings (requirements v0.58 §9.6; confirmed by you)
- Added a failure of its own for a model name or address the service does not know (HTTP 404 and the services' own codes), on every protocol, streaming or not; migration v31 lets it be stored
- Changed `scripts/daily.sh rollback` to go back to the older build, whose own page restores the backup (health check P1-3); your first real rollback is yours to run
- Changed the scripts and CI: the mailbox wait reads failures correctly (PowerShell side not yet run on Windows), `windows.sh` stops on a failed clean-up and stamps the commit on publish, `package-source.sh` keeps a package only when every check passes, builds record the .NET runtime they carry, and CI keeps a failed run's test results
- Changed the structure, with no change in behaviour: the import rules a share and a manual backup share live once (C4-3), the window's dialogs are one list the language switch asks (C1-5), a session's HTTP clients and file log end with it
- Fixed an answer that could stay shown as streaming, with no text, after it had finished, when the page read it at the moment its live state was let go
- Fixed exit: running work stops first, a file write that does not finish no longer holds the exit, a closing sequence inside a close hook posts its shutdown, a relaunch while the app quits waits and starts, and a stop while the key store waits ends the task at once
- Fixed runs: one language from a run's first request to its last, English follow-ups that refer back search with their context, and refusals and stream errors are classified by the service's own code
- Fixed smaller points from the health checks: finished answers are let go from memory, one unfinished summary task per conversation is checked in the write, a selection's anchor is stored compactly, the conversation list reads only the start of the first question, exports escape Markdown in titles, statistics count days in the machine's zone, a data-folder override ending in a separator is the same folder, and on Windows a second launch brings the running window to the front
- Documents: the low-level health check's rows all carry their true status; the run guide, the data model's tables up to v31 and notes under D-016 and D-024 are current
- Try: `scripts/daily.sh trial`, then in Settings change a model's name to one that does not exist and ask something: the answer says the model or address was not found
- Not verified: migration v31 on your data, until your trial; the PowerShell mailbox fixes and the second launch on Windows hardware; a real rollback; Windows, until CI runs on this push

## 0.8.12 · 2026-12-07

- Added charts in answers: a `mermaid` block is drawn by the app itself, in the app's font and colours, for flowcharts, sequence diagrams, mind maps, timelines, pie, bar and line charts; nothing in it runs and nothing remote is loaded; a block it cannot draw shows its text with one quiet line (requirements v0.57 §10.4.7, architecture §15.15; confirmed by you)
- Added Copy (the picture and the text), Save as image (PNG) and Show text on a drawn chart; a wide chart scrolls sideways inside the answer
- Changed the answer instructions to version 4: the model may write a Mermaid block when a diagram or chart helps
- Documents: requirements §10.4.8 keeps audio as phase 6, for later
- Try: `scripts/daily.sh trial`, then ask for a flowchart or a pie chart, or paste a ```mermaid block into a question
- Not verified: a real window on macOS and Windows (headless renders only); a real model writing Mermaid; the picture on a real clipboard; the save panel; Windows, until CI runs on this push

## 0.8.11 · 2026-12-07

- Added return and review increment 5, a summary with branches: on a conversation with branches, “总结” (Summarize) offers this conversation only or with all its branches, and a sidebar row offers “连同分支一起总结”; branches with a summary or recap are shortened when the whole does not fit, and a refusal says why (requirements §10.10.6, R8; migration v30 records the branches each version covers)
- Changed a summary version's coverage line to name the branches it covers, and its later-content note to say newer content may be in a branch
- Documents: architecture §4.2 says a summary's covered branches are outside the invariant (confirmed by you)
- Try: `scripts/daily.sh trial`, then on a conversation with branches click “总结” and choose the scope with branches
- Not verified: migration v30 on your data, until your trial; an open summary page does not refresh when a covered branch gets a new answer (it shows the note once reopened); Windows, until CI runs on this push

## 0.8.10 · 2026-12-06

- Added links from a 检索会话 (search conversations) step to each passage it found, as its citations have; an older version shows the step without links
- Changed a shared conversation to name its conversation searches; an imported share still keeps them under other tools, since storing them is a migration left for later (you, 2026-12-06)
- Documents: the agent evaluation counts 21 scenarios, with the conversation-search one
- Try: `scripts/daily.sh trial`, ask about an earlier conversation, then open the step's details and click a found passage
- Not verified: an imported share's conversation searches as their own kind; Windows, until CI runs on this push

## 0.8.9 · 2026-12-06

- Removed the `node_layout` table: migration v29 drops the saved positions of the earlier summary-only network view, unread since 0.6.0; deleting a workspace or a conversation no longer clears them (D-038; architecture §11.4 confirmed by you)
- Try: `scripts/daily.sh trial`, then open the summary network of a workspace: dots stand where they stood before
- Not verified: migration v29 on your data, until your trial; Windows, until CI runs on this push

## 0.8.8 · 2026-12-06

- Added zoom: the whole app scales in steps from 80 to 200 percent with ⌘+, ⌘− and ⌘0 (Ctrl on Windows and Linux), also from a row in Settings › Appearance; the percentage shows for a moment, and a window too small for its content grows (requirements v0.56 §10.12; confirmed by you)
- Added text size: the reading text of questions, answers and summaries from 12 to 24 px, set in Settings › Appearance with a sample; both settings are kept on this device and apply from the first screen
- Changed small UI text: shorter copy, long explanations behind icons, English names joined with an en dash, service details in the interface language
- Fixed ten small UI points: a new attempt at a branch clears the last refusal; back to source says it highlights and shows the whole saved passage when it cannot find it; new-answer hints keep the focus, go when turned off and keep to a third of the window; Settings links land on the Settings home; a Statistics reload keeps an open price editor; selected sidebar rows show a tick; archiving several says how many were archived when storage refuses partway; a dot moves out from under the link-picking line
- Try: `scripts/daily.sh trial`, then press ⌘+ a few times and change the text size in Settings › Appearance
- Not verified: Windows, until CI runs on this push; a second screen with another scale; every page at 200 percent in a small window

## 0.8.7 · 2026-12-06

- Added search by meaning, step 3: a third local tool, 检索会话 (search conversations), searches the questions and answers of the workspace's other conversations, by keyword and, with a model for search by meaning, by meaning too; it leaves out what the model already has (requirements v0.55 §10.4.4, §10.11.3 item 7; confirmed by you)
- Added citations of a found passage: a click opens that conversation at the passage, highlighted; the citation list calls it 会话《title》 (requirements §10.4.5)
- Changed the run instructions to version 5, with the new tool's line; the evaluation gains a scenario of a question about an earlier conversation with no summary
- Try: `scripts/daily.sh trial`, then ask about something you explored in another conversation that has no summary, and open the citation
- Not verified: a real model choosing the tool and citing it (no budget was set, so the new evaluation scenario was not run); Windows, until CI runs on this push

## 0.8.6 · 2026-12-06

- Added search by meaning, step 2: with a model for search by meaning chosen, the network's search box finds passages too; titles come as you type, passages after Enter, each with where it is and the words marked, and a line saying how they were found (requirements §10.11.3 item 6; direction A, your choice). With no such model the box finds titles only, as before
- Added jumps from a passage to where it is, highlighted: a question or answer opens its conversation, a summary opens at the passage, an attachment opens in the viewer over the network page
- Added the questions and answers of conversations to the index, long ones in parts, with the text of their quotes
- Try: `scripts/daily.sh trial`, choose an embedding model under "Search by meaning", then type in the network's search box and press Enter
- Not verified: a real embedding service; how the passages read on your own workspaces; a very large workspace; Windows, until CI runs on this push

## 0.8.5 · 2026-12-06

- Windows: Added quoting from outside, as on macOS: Ctrl+Alt+Q quotes the selection of another application, read through UI Automation, into the box near the pointer; the rectangle, Mindweave's own overlay, takes over when nothing can be read or the application runs as administrator; text recognition uses Windows' own ([ask-anywhere-windows.md](design/ask-anywhere-windows.md), D-065, requirements v0.54 §10.11.1, architecture §18)
- Windows: Added the tray icon, light or dark with the taskbar, with the waiting count; closing the window keeps Mindweave running, and the tray icon or a second launch brings it back
- Windows: Added starting at sign-in, one entry per channel; when it was turned off in Task Manager, Settings say so
- Windows: Changed the texts that named macOS, the menu bar or ⌃⌥ to their Windows wording; the macOS texts are unchanged
- Try: on Windows, start a build of this commit, select text in Edge or Notepad and press Ctrl+Alt+Q
- Not verified: two screens with different scales; an AltGr keyboard layout; how many applications give their selection in daily use. You passed the 12 hand tests on the Windows machine at 2781f16

## 0.8.4 · 2026-12-06

- Documents: the three Added lines of 0.8.3 in this file put a colon after "Added", which the change-log check refuses (CI failed on 0b4c851); each now starts with the verb, with the same content
- Try: nothing on screen changed
- Not verified: nothing beyond the above; this changes documents only

## 0.8.3 · 2026-12-06

- Added search by meaning, step 1: the setting "Model for search by meaning" (语义检索), empty by default, which leaves search as it was; each saved model is a chat model or an embedding model ([ask-anywhere.md](design/ask-anywhere.md) §7, D2; migration v28)
- Added an index for search by meaning: with the setting on, summaries and attachment chunks are indexed in the background, and "search summaries" and "search attachments" rank by keyword and meaning; the step details say when meaning was used or was not available
- Added embedding requests to the usage statistics, under "Search by meaning"
- Try: `scripts/daily.sh trial`, then Settings › Model connection › Add connection, kind Embedding model (for example Ollama `bge-m3` on this computer), save it and choose it under "Search by meaning"
- Not verified: a real embedding service and the quality of its matches; providers' batch limits; there is no similarity threshold, so the results nearly always fill 8 hits; migration v28 on your data; Windows; the questions and answers of conversations are not indexed yet (step 2)

## 0.8.2 · 2026-12-06

- Documents: architecture §15.5, the answer instructions carry the matching recaps with their key points, three matches in all, confirmed by you; STATUS.md names the three lines you chose for 0.8.x and says the Windows CI timeouts are fixed when one shows its cause
- Try: nothing on screen changed
- Not verified: nothing beyond the above; this changes documents only

## 0.8.1 · 2026-12-06

- Documents: STATUS.md says the tags v0.7.1 to v0.8.0 are pushed, as you asked
- Try: nothing on screen changed
- Not verified: nothing beyond the above; this changes documents only

## 0.8.0 · 2026-12-06

Ask from anywhere is finished on macOS and on by default: quotes in the input box, quoting from other applications with the menu-bar item and ⌃⌥Q, and pictures of the screen with recognized text. Return and review came with it (recaps in the summary network, at the branch entry and on the exploration page, answers that build on recaps, recaps for the conversations you acted on), and so did collapsing branches in the sidebar, taking a question back, the redesigned details of a dot and message actions on hover.

- Documents: the version is 0.8.0, called by you; STATUS.md's roadmap moves to its third stage, 0.8.x towards 0.9.0, the first stable, complete and optimized version
- Try: Settings shows 0.8.0
- Not verified: Windows and Linux for ask from anywhere, put off by you on 2026-12-05; the hand tests of 0.7.24 and 0.7.26 in the real app; the Windows hardware since 0.6.68 (CI on Windows passed on 0.7.26). Your daily build is 0.7.12 at schema v26; migration v27 (0.7.25) reaches your data at the next `scripts/daily.sh publish --accept-upgrade`

## 0.7.26 · 2026-12-05

- Changed a message's actions and time to show only while the pointer is over the message or focus is within it, so a long conversation reads calmly (D-064). The newest answer keeps them in view; a failure and its 重试 stay shown; an earlier stopped or incomplete answer's 已停止 hides with them, by your choice "(b) Hide it". Hidden, they keep their place and stay in the tab order. You passed the look on screenshots
- Try: `scripts/daily.sh trial`, then open a conversation with several answers and move the pointer over them, or press Tab through the page
- Not verified: a hand test in the real app (how the fade and hover feel with a mouse and a trackpad, and Tab through a long conversation); Windows, until CI runs on this push. No migration: the schema stays v27

## 0.7.25 · 2026-12-05

- Added taking a question back (requirements v0.50 §6.2, D-061): on the last question whose answer did not complete (stopped, failed, interrupted or canceled while queued), a pencil after copy, “撤回并编辑” in its tooltip, puts its text, attachments and quotes back in the input box to edit and send again. A draft already there is replaced only after you confirm. The question and its attempts fold into one quiet line 「已撤回的提问」 that opens to show them dimmed; they are no longer sent as history, summarized, recapped or shared. Sent messages are still never rewritten. You passed the look and the hand test
- Changed the data: migration v27 marks a question taken back. Manual backups and shares carry the mark; a question taken back after its conversation was shared or copied stays as it was in that copy (a known limit you accepted for now)
- Try: `scripts/daily.sh trial`, then stop an answer while it is writing and click the pencil under its question
- Not verified: Windows, until CI runs on this push. Migration v27 opened a copy of your data cleanly in the trial of 4f3a4ee; it reaches your real data at the next `scripts/daily.sh publish --accept-upgrade`

## 0.7.24 · 2026-12-05

- Changed the details of a dot in the summary network (D-063; direction A of three, chosen from the pictures). The title is bold; under it the marks and one line, 开始于 … · 来自「…」; the first question is a two-line quote with 展开; 打开总结 and 回到会话 sit side by side before anything else. Below, sections with real headings split by a hairline: 回顾 (写回顾 or 回顾已是最新 at the right of the heading), 未解决的问题 with its count, 来源 on one line, 关联; 关联到… and 分享… come together at the end. One type scale for the panel: headings in the text colour, body text with room between lines, footnotes small and muted. You passed the pictures
- Changed a question left open to one row: its text asks it, a faint × at the right is 不感兴趣 (it was a line of its own under each question)
- Changed the details' default width from 232 to 280 px. A width you dragged is kept. In a small window (a page under 640 px) the details stay at most 232 px, so the canvas keeps its room
- Try: `scripts/daily.sh trial task/details-polish` before the merge, or `scripts/daily.sh trial` after it, then 探索 › Mindweave: select a dot with a recap, one without, and one without a summary
- Not verified: Windows, where Microsoft YaHei has other line metrics, until CI runs on this push; English in a real window; the hand test, which you passed over after the look was approved. No migration: the schema stays v26

## 0.7.23 · 2026-12-05

- Fixed a session that ends while the window stays (a restore's hand-over, and tests) disposing its view's services on a background thread while the UI thread still ran work posted to it. On CI the hints for other workspaces crashed with "Collection was modified" as a stopped answer added one. The view is now disposed on the UI thread whenever its loop runs; the exit, after the loop has ended, is unchanged
- Try: nothing to try by hand; restoring a backup or erasing all data ends the old session as before
- Not verified: the original failure was intermittent (one CI run in many); a test checks the thread the view is disposed on. Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.22 · 2026-12-05

- Added “写回顾” (Write a recap) on request (return and review R2, requirements §10.10.8): in a dot's details in the summary network, and in a conversation's menu in the sidebar. It writes that conversation's recap now, with 自动写回顾 on or off, outside the limits per check and per day, and queues at a summary's priority. The details show a busy line, then the recap and that it is up to date, or why nothing was written, with 重试 or the way to 设置. The sidebar's notice says it is being written, then written, up to date, or why not. You passed the pictures
- Changed the sidebar's notice under the conversation list: it shows in the error colour only when something went wrong
- Try: `scripts/daily.sh trial`, then 探索 › Mindweave: select a dot without a recap and click 写回顾; or right-click a conversation in the sidebar and choose 写回顾
- Not verified: a recap on request with a real model. Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.21 · 2026-12-05

- Added the 有回顾 filter to the summary network (return and review R2, requirements §10.10.4): “有回顾 (n)” in the canvas's bottom bar beside the legend ⓘ, shown while any dot has a recap, in the spatial view and the timeline. While it is on, the dots without a recap fade with their lines, suggestions and recommendations, as they do outside a search; nothing moves, and with a search a dot must match both. It is off each time the page opens. You chose the bottom bar over the toolbar from the pictures
- Try: `scripts/daily.sh trial`, then 探索 › Mindweave in a workspace with recaps: turn on 有回顾 at the bottom of the canvas, in both views, with and without a search
- Not verified: Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.20 · 2026-12-05

- Changed how a conversation is chosen for a recap (return and review R2, requirements v0.52 and v0.53, D-060): by what you did with it instead of its weight against the workspace average. A summary counts 2; each branch (archived ones too), each question asked 12 hours or more after the message before it, and each quote of it in another conversation count 1. It is due at 2, with more than one question, after 36 hours of rest and with new messages; the highest count goes first, then the most questions, then the most recent. A recap does not say why it was written (you, after the pictures)
- Try: `scripts/daily.sh trial`, then 探索 › Mindweave a day and a half after you summarized, branched from or came back to a conversation: it gets a recap, and one you only asked a few questions in does not. Recaps already written stay
- Not verified: the new choice on a real model with your data; the counts were checked on a copy of it (15 chosen, where the weight rule chose 12). Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.19 · 2026-12-05

- Added to the tests: an answer wait that runs out says whether storage was paused, how many tasks were unfinished and the run's steps, for the run-path timeouts seen on Windows runners
- Fixed starting a local MCP server that exits before the handshake: on macOS it could be reported as a command that cannot run ("Broken pipe"), as the cause of a broken pipe looked like a failed start. It is now reported as a server that did not finish starting and the handshake
- Fixed a flaky test: ArchiveFlowTests archived before the title of the first completed answer was asked for
- Try: nothing to try by hand; the change is in a failure message and in tests
- Not verified: the Windows run-path timeouts are not fixed; their cause was not found from the logs, and the next one will say where the run stood. Windows, until CI runs on this push

## 0.7.18 · 2026-12-05

- Changed (refactor, health check C3-5): the summary network's canvas builds what it draws once per frame, in one order, and keeps nothing between frames; what is under the pointer is found by one hit test that hover and click both read; link notes and suggestion words place their words through one helper
- Removed `SpatialDateOrigin` and the spatial view's path for a dot without a placed label, after a test that every spatial dot has one
- Try: nothing on screen should change; `scripts/daily.sh trial`, open 探索 in both views, hover and click dots, links and suggestions
- Not verified: Windows, until CI runs on this push. The pictures were compared on 111 headless shots, with no change from the canvas. No migration: the schema stays v26

## 0.7.17 · 2026-12-05

- Changed (refactor, health check C1-1): every event of `ConversationService` and `LiveAnswer` is raised through `Notify.All`, so a subscriber that throws is logged and neither silences the others nor reaches the answer, send or save that raised it. `CatchPolicyTests` no longer allows a raise by hand anywhere ([failure-handling.md](design/failure-handling.md) rule 9)
- Try: nothing on screen changed; `scripts/daily.sh trial`, ask a question and branch from the answer: the answer streams and the sidebar follows as before
- Not verified: Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.16 · 2026-12-05

- Changed (refactor C3-7): everything typed in the model form is one record, so "unchanged since read", the input carried over a language switch and a reset cannot miss a field
- Fixed (health check C3-7): in 设置, a changed cache lifetime, or a changed protocol on a saved model whose capabilities were declared, was put back without a word when Settings was shown again, and a language switch dropped a protocol chosen alone. Both now count as an edit and stay until saved or reset
- Try: `scripts/daily.sh trial`, then 设置 › 模型连接, choose another 协议 without saving, go to 探索 and back to 设置: the choice is still there
- Not verified: Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.15 · 2026-12-05

- Changed where the context notes are (requirements §9.6, §10.4.3 v0.51, D-062): that earlier conversation went as a context summary, and how earlier attachments went out, are no longer noted under each answer. The context details behind the context ring say them in their rows: 「上下文摘要 · 完整约 96K」 and 「附件 · 2 个未发原件」, short and muted, with the whole in each row's tooltip
- Changed the note under an answer: it speaks only of its own question's attachments and quoted pictures, and only when one did not go whole
- Changed the context ring's colour: it also warns when an earlier attachment went only as a digest or an image was left out
- Changed 设置 › 引用: each row says a thing once. A permission's ⓘ says only what Mindweave reads or takes and that nothing leaves the Mac; the line under it says what works until it is allowed
- Documents: requirements v0.51 confirmed; the note in [attachments.md](design/attachments.md) follows
- Try: `scripts/daily.sh trial`, open a long conversation whose earlier part was compressed or that has a PDF attached earlier, ask a question, then click the context ring and look at the 上下文摘要 and 附件 rows; hover a row for the whole
- Not verified: a real window and real data (the screenshots are from the headless tests; you passed the look on them, 2026-12-05); Windows, until CI runs on this push. In English, at large sizes such as a million-token model, the details end in "…" by your choice. No migration: the schema stays v26

## 0.7.14 · 2026-12-05

- Added (collapsing branches, requirements §6.1 v0.49, D-059): a row with branches folds and unfolds from a small chevron right after its title, shown on hover, on the focused row, and always on a folded row. ← and → on the focused row fold and unfold it
- Added the folded row's mark: it shows the most urgent mark of itself and what it hides (answering, summarizing, answer incomplete, new answer), and the chevron's tooltip says how many branches it hides and what among them needs you
- Added unfolding on open: opening a conversation from elsewhere (the summary network, a branch entry, 返回来源) unfolds the rows above it; a fold over the open conversation gives the folded row the open look. Nothing folds by itself, and a restart or a workspace switch unfolds nothing
- Added multi-select on visible rows only: folding unticks the rows it hides, and ⇧-click skips them
- Added keeping the folds per workspace across restarts, in the preference `sidebar.folded` (no migration); a deleted conversation drops out of them
- Changed (refactor C3-2): the sidebar keeps its branch tree (`ConversationTree`), and its list has a view of its own (`ConversationListView`)
- Try: `scripts/daily.sh trial`, then hover a row with branches in the sidebar and click the chevron after its title; quit and open the trial again from `~/Applications/Mindweave Trial.app` to see the folds kept
- Not verified: Windows, until CI runs on this push; the keyboard check of the hand test (optional, not run). You passed the look and the hand test on macOS (2026-12-05). No migration: the schema stays v26

## 0.7.13 · 2026-12-05

- Added (return-and-review increment 3, R6, requirements §10.10.7): before an answer, the search for summaries that match the question also searches the key points of recaps, three matches in all. A matching recap goes with the question as its conversation's title and its key points, marked as written by the app and not checked by you. A conversation with a summary is searched by its summary only, and a conversation's own recap never goes with its own questions
- Changed the answer instructions to version 3, with the new part "answer-recaps"; evaluation reports name the version
- Documents: the writer's calls in [return-and-review.md](design/return-and-review.md) R6 and one line in [reply-quality.md](design/reply-quality.md) Q4. You chose to merge without the hand test (2026-12-05). The matching wording for architecture §15.5 waits for your confirmation on `proposal/recaps-architecture`
- Try: `scripts/daily.sh trial`, open a dot in Mindweave (the network) whose details show 回顾 and that has no summary ring, then in 新会话 of the same workspace ask one step further on its topic, using words from its title: the answer builds on its key points
- Not verified: the hand test; how a real model uses the key points (no paid run); Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.12 · 2026-12-05

- Fixed 登录时启动 Mindweave, which could not be ticked in the daily build: macOS reports an app that was never a login item as "not found", and Mindweave read that as a build that cannot start at login. It now counts as off, so the switch can be ticked
- Try: publish the daily build, then 设置 › 引用 › tick 登录时启动 Mindweave, and look in System Settings › 通用 › 登录项
- Not verified: ticking it in a real installed app (macOS's answer was reproduced with a small test app, and the mapping is covered by tests); Windows, until CI runs on this push

## 0.7.11 · 2026-12-05

- Added (quoting, requirements §10.11.1, architecture §18.3): on macOS, 设置 has a section 引用 after 工具, with the shortcut, starting at login and the two permissions quoting from outside needs. It is not shown where quoting from outside does not exist
- Added the shortcut setting: click the key cap (⌃⌥Q) and press a new combination with ⌃, ⌥ or ⌘. A key alone, or one that cannot be global, says why and keeps waiting; Esc or clicking elsewhere keeps the shortcut in use. A combination another application holds is refused and the one before stays. 恢复为 ⌃⌥Q appears once another shortcut is in use. The choice is kept across restarts, and the menu-bar item shows the shortcut in use
- Added starting at login: 登录时启动 Mindweave, off by default, uses macOS's own login items. The row says when macOS waits for your approval, with a button to System Settings, and why a build that is not an installed app cannot start at login
- Added the permissions' state: 读取选中的文字 (Accessibility) and 截取屏幕区域 (Screen Recording) each say 已允许 or 未允许. When not allowed, a line says where to allow it and a button opens System Settings. Both are read again when the window comes forward; Mindweave keeps no copy of them
- Documents: architecture glossary rows for shortcut (快捷键) and start at login (登录时启动), and the §18.3 rule that the login item and the permissions are read from the system, confirmed by you (2026-12-05). You passed the section's look and used it in a trial without problems (2026-12-05)
- Try: `scripts/daily.sh trial`, then 设置 › 引用: click ⌃⌥Q and press ⌃⌥W; select a sentence in Safari and press ⌃⌥W. Tick 登录时启动 Mindweave and look in System Settings › 通用 › 登录项
- Not verified: the steps of the written hand test, which you did not see (a shortcut another application holds, start at login in System Settings and after a login, turning a permission off and on); start at login in the daily app, which is a separate app from the trial and needs it ticked once after the publish; shortcuts with ⌘ that Mindweave's own menus use, which run the menu command instead; Windows, until CI runs on this push. No migration: the schema stays v26

## 0.7.10 · 2026-12-05

- Added (quoting step 3, requirements §10.11.1, architecture §18.2, D-058): on macOS, when the shortcut finds no selected text, macOS's own screenshot selection takes over: drag a rectangle, or press Space to take a whole window (without its shadow); Esc cancels. The picture's text is recognized on the Mac with Vision. The box shows the picture, its text and a note field; Return keeps it. A blank picture is not kept
- Added the Screen Recording explanation: the first time, the box explains the Screen Recording permission before macOS asks for it. Once Accessibility was asked for, the shortcut goes straight to the rectangle when nothing is selected. The panel also takes a pasted screenshot
- Added thumbnails: picture quotes show them in the panel and the composer. A sent question shows the picture as a file chip (屏幕图片 [1] with its size) above its recognized text; the chip opens the picture in the viewer. A model that sees images gets the picture; otherwise it gets the text, and with no text the send is refused, saying why
- Added pictures as resources: a kept picture is a resource of the workspace in use, so it survives a restart while it waits; sent to another workspace or a second conversation, it is copied. Its recognized text is the quote's own text and is not cut into chunks a second time. Migration v26 (empty) records the new stored names
- Added picture quotes to backups and shares: backups carry picture quotes with their pictures, and shared files carry their text. Both now also carry where a quote from outside came from, which step 2 left out
- Changed (scripts): a trial build runs on one fixed data copy (~/Library/Caches/Mindweave Trial/data), written into the trial bundle, so it stays on the copy when macOS reopens it after Screen Recording is turned on. The next trial replaces the copy
- Fixed a race in the composer's quote-offer test, which read the label before both quotes were counted
- Documents: requirements v0.48 (a picture quote's recognized text is searched as part of its question); architecture §18.2, confirmed by you (2026-12-04); your answers on step 3 and step 1 in [ask-anywhere.md](design/ask-anywhere.md) §5 and D-058; a first estimate of ask from anywhere on Windows and Linux in [docs/ideas](ideas/ask-anywhere-windows-linux.md). You passed the look of step 3 (2026-12-04) and used it in a trial without problems (2026-12-05). That trial upgraded a copy of your data from v23 to v26 and opened with nothing wrong, so v24 to v26 may reach your data
- Try: `scripts/daily.sh trial`, then in any application with nothing selected press ⌃⌥Q, allow Mindweave Trial under Screen Recording, press it again and drag a rectangle over some text. Keep it, then ask about it from the menu-bar item's panel
- Not verified: the steps of the written hand test, which you did not see (Space for a whole window, Esc, a second screen, a picture with no text); recognition of Chinese text in daily use; Windows and Linux, which have no quoting from outside; Windows, until CI runs on this push

## 0.7.9 · 2026-12-05

- Added (return-and-review increment 2, R4): 新会话 shows 未解决的问题 above 推荐问题: up to 3 questions left open by the newest recaps in the workspace, each with a line naming its conversation. Clicking one opens that conversation with the question in the input box, unsent; once a question is sent from there, changed or not, it counts as asked and leaves every list. Its × ends it, as 不感兴趣 does in the network
- Added (R4): in the network's details, each question under 未解决的问题（n） is now a button that does the same; 不感兴趣 stays on its own line under it
- Added (R3): a branch's entry under the answer it left from (从这里分出的探索) shows the branch's recap: its key points, each starting with ·, then a line 未解决：… when it has questions left open. It updates when the recap changes or a question ends
- Changed (health check C3-6): recommended questions on 新会话 and recommended nodes in the network share one helper for the busy line, the note, 重试 and the settings button; they look and work as before
- Documents: you passed the hand test and the look of the list and the branch entry (2026-12-05)
- Try: `scripts/daily.sh trial`, leave it open a minute, then click 新会话: the questions left open are above 推荐问题. Click one: its conversation opens with the question in the input box. In Mindweave (the network), open a branch's parent: the branch's entry under its answer shows the recap
- Not verified: Windows, until CI runs on this push; recaps of branches with a real model in daily use. No migration: the schema stays v25

## 0.7.8 · 2026-12-04

- Added (quoting step 2, requirements §10.11.1, architecture §18, D-058): on macOS, Mindweave stays running when its window closes, with a quote-mark item in the menu bar; "打开 Mindweave" or the Dock icon brings the window back, and "退出" quits through the usual questions
- Added the global shortcut ⌃⌥Q: in another application, select text and press it. A box near the pointer shows the text and where it came from (the application and the window title), with a note field; Return keeps the quote, Esc drops it, and the application you were in comes back to the front. The first time, the box explains the Accessibility permission before macOS asks for it
- Added waiting quotes: kept quotes wait in the menu-bar item, which shows their number. Its panel lists them as [1], [2]… with their notes, and sends a question about them to a new exploration in any workspace or to the conversation open in the window. In the window, an offer above the input adds the waiting quotes to its quote list. Quotes from outside reach the model marked as not trusted, and they are kept across a restart
- Added (scripts): `scripts/daily.sh signing` creates one local signing certificate in your login keychain, saying first what it creates and how to remove it; daily and trial builds are signed with it, so the Accessibility permission lasts across builds. A trial installs as "Mindweave Trial" in ~/Applications and reuses the installed build of the same commit, so the keychain does not ask again
- Fixed drop-down lists and menu flyouts, which now keep their rows inside their rounded card. A sent question's Copy menu and a text box's cut/copy/paste ran their band over the menu's corners; drop-down lists (the panel's target, the settings pickers) had square rows to the card's edge. Every drop-down now has the menus' rounded rows and neutral hover
- Documents: you confirmed the architecture wording of §18.2 and the glossary row for quote, and your answers on storage, the shortcut, signing and the Dock (D-058, [ask-anywhere.md](design/ask-anywhere.md) §5); you passed the look of step 2 and its hand test. Step 2's trial opened your copied data after the upgrade to v24 with nothing wrong, so v24 may reach your data, and with the recaps trial v25 too
- Try: `scripts/daily.sh trial`, then select a sentence in Safari and press ⌃⌥Q; allow Mindweave Trial under Accessibility (on recent macOS, Device Control and Data Access) and press it again. Keep it with a note, keep a second one, then ask about both from the menu-bar item's panel
- Not verified: the daily build: before the publish that brings this, run `scripts/daily.sh signing` once, and after it remove the old "Mindweave" entry from the Accessibility list with − and allow again; a shortcut another application already holds; a second screen; whether every Electron application now gives its selection on the first press (Claude, VS Code and DeepSeek Harness needed a second press before the last change, which you did not retry); Windows and Linux, which have no quoting from outside yet; Windows, until CI runs on this push

## 0.7.7 · 2026-12-04

- Added (recaps, requirements v0.45–v0.47 §10.10, return-and-review increment 1): a conversation that has rested 36 hours and holds more questions than most in its workspace gets a short recap, written in the background: one or two key points and at most two questions left open. At most 3 per check and 10 per day; the check runs at start and every hour. The recap is written in the conversation's own language (D-055)
- Added the recap in the network: a selected dot's details show 回顾 with the key points, then 未解决的问题（n） with 不感兴趣 under each question, and a caption saying it is a hint by the AI, not a summary. 不感兴趣 ends a question for good; a newer recap does not bring it back
- Added the mark for questions left open: in the network's legend the user chooses a dashed ring (the default), a small open circle or no mark; the choice is kept across restarts (D-056). Migration v25 adds the tables `recap` and `recap_question`
- Added (Settings): 自动写回顾 (Write recaps automatically), on by default; the statistics count recap requests on a row of their own
- Changed (network): the selected dot glows instead of wearing a ring; a search hit keeps its ring
- Changed (Settings, D-057): the lines under a switch and its ⓘ text say what a feature does and that it may cost a little, not what is sent or when it runs; the same for the model connection, the personal note, the tools switch and the rename dialog. The section 提示 is now 通知与建议
- Changed (recaps): a long message reaches the model as its opening, the headings of the part left out and its end, marked as complete, so a recap no longer asks for the rest of an answer that was there. Key points state the content; a question counts as left open only if the user asked it and the answers did not reach it
- Fixed a race in the network's details: each page reload replaced the recap, so a second 不感兴趣 pressed as the page reloaded did nothing. An unchanged recap is now kept
- Fixed two flaky tests: the workspaces page tests now see the answers they add, so no new-answer hint comes up under their clicks
- Documents: requirements v0.45, v0.46 and v0.47 (D-055, D-056, D-057), all confirmed by you on 2026-12-04; your answers on the look are in [return-and-review.md](design/return-and-review.md) R5. An opt-in check (`scripts/real-api.sh test <profile> RecapRealCheck`) writes recaps of real conversations the first and the current way: on your five trial conversations with deepseek-flash, the first way offered 6 open questions, at least 5 already answered, the current way none; you kept the strict rule
- Try: `scripts/daily.sh trial`, then open Mindweave (the network) of a workspace with older, longer conversations; after a minute a dot may wear the dashed ring. Select it: the details show 回顾. In the legend (ⓘ) choose 小空心点 or 不显示. Settings › 通知与建议 › 自动写回顾 turns it off
- Not verified: today's changes (the Settings texts, the recap input and prompt) in a trial on your data; they are covered by tests, screenshots and the real-model check. Windows, until CI runs on this push. How a conversation is chosen for a recap is open for discussion (your trial, 2026-12-04)

## 0.7.6 · 2026-12-04

- Changed (testing): `scripts/test.sh full` runs the same format check as CI, so a merge no longer passes locally and fails on formatting there
- Changed (testing): one suite at a time on a machine: `suite`, `full` and `timings` wait, saying for which run, while another worktree's or session's run holds a shared lock; a lock left by a process that has ended is taken over, and the lock goes on exit and on Ctrl-C. `quick` does not wait
- Changed (testing): builds in `scripts/test.sh` leave no MSBuild nodes behind and use at most 4 nodes, and every run ends by shutting the build servers down (idle nodes from many builds nearly locked the machine up)
- Fixed (CI format check): two statements in the answer path are laid out as .editorconfig says (whitespace only), so CI's format check passes on `main` again; it had failed since 0.7.2
- Try: `scripts/test.sh full` ends with the format check; start a second `scripts/test.sh full` in another worktree meanwhile and it waits until the first ends; nothing in the app changed
- Not verified: Windows, until CI runs on this push

## 0.7.5 · 2026-12-04

- Added (quoting step 1, requirements v0.44 §10.11.1, D-054): select text in a finished answer and press 引用 (Quote) beside 创建分支 on the small card. The passage goes into a quote list above the input box as [1], [2]…, each with a note field and a remove button; removing one renumbers the rest. A question can be quotes alone; the 21st quote is refused with a reason
- Added numbered quotes for the model: it receives the quotes as numbered material with their notes, ahead of the question's words. Citations in the same answer start after the quotes, and the answer's [1]…[k] lead back to the question's quotes, even when the answer did not search
- Added quotes to a sent question: it shows its quotes above its words, never as text the user wrote. Clicking a quote scrolls to the quoted passage and marks it
- Added keeping quotes: quotes in a conversation's input box are kept when Mindweave quits, like the draft's text and attachments. Two open pages of one conversation follow each other. Shares and manual backups carry a question's quotes. Migration v24 adds one table, `pending_quote`, which quotes from outside Mindweave (step 2) will use too
- Changed (health check C2-2): every page sends a whole question (text, attachments, quotes, options) as one `Question`; none uses the text-only send any more
- Fixed a test race: a test's click could land while a placeholder answer above it was being rendered, so the release missed its button (it failed the citations test once under load). Every test click now renders the waiting answers first
- Documents: you confirmed the requirements v0.44 wording (D-054). Your answers of 2026-12-04 are in [ask-anywhere.md](design/ask-anywhere.md) §5: the look passes, judged on three screenshots; migration v24 may reach your data once `scripts/daily.sh trial` opens a copy of it after the upgrade with nothing wrong, so a daily build with schema v24 is published only after that trial
- Try: `scripts/daily.sh trial`, then in a finished answer select a sentence, press 引用, add a note, quote a second passage, and send. The question shows [1] [2] above your words; clicking one goes to its passage. Quit with a quote waiting in the input box and start again: it is still there
- Not verified: your hand test and the trial on a copy of your data, both waiting on you; a real model reading the numbered quotes (the tests use a fake model); Windows, until CI runs on this push. A quote taken in a received conversation leads nowhere from your continuation, since the passage lives in the parent

## 0.7.4 · 2026-12-04

- Changed (health check C1-6, a refactor): a closed database says so with its own exception, which the checkpoint and the resource sweep expect, instead of a general one
- Changed (health check C1-1): events are raised through one helper; a subscriber that throws is logged and no longer silences the others or breaks what raised the event. The test harnesses fail a test that logs such a failure
- Changed (health check C3-3, C4-5): a stored choice in Settings is one value with its status line, read and save; a choice made while Settings is still reading now wins everywhere, including the tools switch, the web search default and the personal note, which lost it before. The hint switches have a panel of their own; the model, note, tools, web search and MCP sections are views of their own
- Changed (health check C3-5, its `Reach` part): one function says how far a dot reaches as drawn; labels, dates, arrows and hit boxes use it
- Fixed (health check C4-1, C4-4): a request made in the background (recommendations, link suggestions, workspace names) returns why it was refused (no model, storage paused, stopped by a question) instead of throwing it. A title or naming row stored just as the exit closes the queue is cancelled, so it no longer stays queued and its mark no longer sticks
- Fixed (health check C3-6): the summary network holds its selection as one value. Selecting a recommended node no longer leaves a suggestion's line drawn as active, and a suggestion accepted or ignored while the details are folded away folds them again. Hiding the recommended nodes no longer clears a selected dot
- Try: nothing on screen changed; every settings picture of the gallery is pixel-identical to 0.7.3, apart from a test path. In Settings, flip a switch at once after opening the page: it stays as flipped
- Not verified: Windows, until CI runs on this push

## 0.7.3 · 2026-12-03

- Documents: STATUS.md puts the two main lines of 0.7.x first, quoting and return and review, each on its own branch; the small fixes and polish after them are recorded there as lower priority, with collapsing branches started after the first merge of each line and C3-7 free to do at any time
- Try: nothing on screen changed
- Not verified: nothing to verify

## 0.7.2 · 2026-12-03

- Changed (health check C3-8, a refactor): every page, and every part only pages build, takes its services as required parameters. The checks, branches and settings-page flags for an app without links, recommendations, a dispatcher or the like are gone, with their bindings in the views; the workbench's list of workspaces is a required part of a page's context. A test refuses an optional parameter on a page's constructor
- Changed (health check C1-2, a refactor): the share contents, the manual backups and the save before closing are registered with the other Application services, and their flow tests take them from the test harness. Each page is built with the services its own constructor names, so a service a page needs no longer adds to a shared list. A test builds the page of every route
- Try: nothing on screen changed (`scripts/test.sh quick CompositionTests`)
- Not verified: Windows, until CI runs on this push

## 0.7.1 · 2026-12-03

- Changed (health check C2-2, a refactor): starting a conversation, asking and retrying now share one prepare step and one accept step in `ConversationService`. The conversation row is read once per question, and the send uses the model the ready check read, so a model removed while a send waits for the previous answer can no longer break it. The context planner is called from one place (`ContextInputs.Plan`)
- Changed (health check C2-1, a refactor): a run's requests are composed by one small state (`RunRequests`): the turns, the results sent and shortened, the question's note, the cache point and the tools on offer. Quoting and recaps add their parts there
- Try: nothing looks different; ask, retry and a run with tools work as before (`scripts/test.sh quick RunLoopTests`)
- Not verified: Windows, until CI runs on this push; no real model was used, and none was needed, as behaviour did not change

## 0.7.0 · 2026-12-03

Sharing a thinking path is finished and on by default: a share with structure only or with content, importing either, and the manual backup that joins two folders by time. Security, diagnostics and upkeep, reply quality, several connections and prompt caching came with it, and a full health check closed the stage.

- Documents: the version is 0.7.0, called by you; STATUS.md's roadmap moves to its second stage, 0.7.x towards 0.8.0, ask from anywhere
- Try: Settings shows 0.7.0
- Not verified: the candidate runs of 2026-12-03 were at 0.6.68; 0.6.69 to 0.6.71 and this merge changed documents, two lines of text and one test since, and passed CI. Your daily build is 0.6.71 on your data, upgraded to v23 that day

## 0.6.71 · 2026-12-03

- Fixed the manual-backup join test failing now and then on a slow machine: it read every task's row while a conversation's title was still being asked for in the background, and the row changed before the second read (Windows CI on 0.6.70, seed 26). It now waits for the title after each answer, as the other import tests do. With every title made 0.4 s slow, the old test failed 4 of 40 seeds and the new one none; the whole Infrastructure suite passed with titles that slow, so no other test has this race
- Try: `scripts/test.sh quick ManualBackupJoinFlowTests`
- Not verified: nothing beyond the above; this changes a test only

## 0.6.70 · 2026-12-03

- Fixed a key or secret longer than Windows Credential Manager holds in one item (2,560 bytes) being refused with a line that sent you to retry or unlock: "Couldn’t save. Try again later." for an MCP server's secrets, "check the credential store" for a web search key, "unlock and try again" for a model key. All three now say it is too long, name the limit, and say nothing was saved. Found by the Windows candidate run at 0.6.68
- Fixed saving over a file another program holds saying the file "wasn’t exported" for a manual backup and a diagnostic package; the line now says it wasn’t saved, for those and for shares and summary exports
- Try: on Windows, 设置 › 工具 › MCP 服务器, add a server by address with a header value of 3,000 characters; the refusal names the 2,560-byte limit
- Not verified: the real Credential Manager limit, until Windows CI runs the new boundary test (2,560 bytes kept, 2,561 refused) on this push; the Mac's Keychain has no such limit, so the lines are tested with a fake store

## 0.6.69 · 2026-12-03

- Documents: the health check before 0.7.0 is finished, so its design and plan moved to `docs/history/design/` (frozen records); the candidate 0.6.68 passed the macOS full run, CI and the full Windows run with the six Windows checks of the review
- Try: nothing to try; no code changed
- Not verified: nothing new; the Windows run was at 0.6.68, and this merge changes only documents

## 0.6.68 · 2026-12-03

- Fixed the two new database-close tests of 0.6.67 failing now and then on a busy machine: they checked that the read's task had completed when the close returned, but the close waits for the read's work and connection, which end a moment before its task completes; they now check that the work ended. Taking out the wait in the close still fails both
- Try: `scripts/test.sh quick SqliteDatabaseCloseTests`
- Not verified: Windows, until this push. Under full load on the development Mac the old tests failed 1 of 30 runs, the new ones 0 of 60

## 0.6.67 · 2026-12-03

- Fixed closing the database returning while a read still held the database file open: each read has a connection of its own, and closing now admits no new reads and waits for those already admitted. On Windows a file still open cannot be moved, so erasing all data or restoring right after a read could fall back to the old data (found looking into an intermittent Windows CI failure of erase all at 0.6.65)
- Try: 设置 › 数据与存储 › 清除全部数据… on a throw-away data folder; the app comes back as a first launch
- Not verified: that this race caused that CI failure (Windows Defender holding a new file is the other likely cause); the test now prints which file could not be moved if it fails again. The fix has not run on Windows until this push

## 0.6.66 · 2026-12-03

- Fixed 160 test waits that did not get CI's three-times-longer waits, written with a plain `TimeSpan` or seconds count; one ran out on a slow Windows runner at 0.6.65 (`ReasoningAndStatusTests`, run 47007672593). They take `TestWaits.Seconds`, and a structure test (`TestWaitTests`) keeps new ones out
- Try: `scripts/test.sh quick TestWaitTests`
- Not verified: what the run was doing at the 5 s mark on that runner; CI keeps no per-test trace. The failed job passed on its second attempt

## 0.6.65 · 2026-12-03

- Fixed the `performance` workflow failing at random on the case of opening 60 turns: it checked the single longest of some 200 render steps, which is the runner's worst pause; it now checks their 95th percentile, still as a direct reaction (about 0.1 s), and reports the longest (health check M-1, testing.md "Performance")
- Try: `scripts/perf.sh` on a quiet Mac; the case reads about 33 ms against its baseline
- Not verified: the new measure on a GitHub runner, until the next push

## 0.6.64 · 2026-12-03

- Added a format check to CI: `dotnet format --verify-no-changes` runs on the Linux job before the build (health check M-2)
- Fixed the code's formatting: 181 whitespace errors in 10 files, fixed by `dotnet format whitespace` with no rule turned off; nothing the app does changes (M-2)
- Try: `dotnet format Mindweave.slnx --verify-no-changes`
- Not verified: the CI step runs on GitHub for the first time with this push

## 0.6.63 · 2026-12-03

- Fixed a very long conversation on a small context capacity: past about 60,000 tokens at a capacity of 8,000 to 12,000, 总结 was refused or the next question warned that the conversation was too long. When the short context summaries of the older part still do not fit, older blocks are combined and summarized together from the original messages, and reused as the conversation grows (health check P5-1, found in your hand test)
- Fixed the fake MCP HTTP server of the tests failing at random with "Address already in use" when tests ran beside each other: it closed its listener twice, which bound the port again, and a port found free could be taken before it was bound
- Try: with 上下文容量 at 8000, press 总结 on a conversation of many long answers, then ask another question
- Not verified: how combined summaries read with a real model (the tests use a fake one); the first combining on a small capacity makes about 20 to 30 extra background requests; at the smallest capacity (2,000) 总结 can still be refused

## 0.6.62 · 2026-12-03

- Changed the performance limits to what a person would notice (about 0.1 s for a reaction, about 1 s for opening) plus a baseline per machine that flags a case more than 25% slower; the cases run one at a time, so the `performance` workflow no longer fails on a busy runner (health check M-1, D-051, architecture §11.2)
- Changed the layering and boundary rules to check types instead of searching text, and the start-up code to reach the app's services only through their interfaces (P6-1, C1-3)
- Changed the summary network to key every dot, line, link and recommendation by its conversation, with one map from summary to dot (C3-4)
- Fixed a workspace's own settings (隐藏推荐, 隐藏关联, the unsent first question, prepared names) staying behind after the workspace was deleted, and half-working when the workspace was imported back in the same run (C4-2)
- Try: `scripts/perf.sh` on a quiet Mac compares each case with `tests/perf-baselines/`
- Not verified: the CI runner has no baseline yet, so only the classes apply there; sizes from real use; Windows; settings left by workspaces deleted before this version stay in the database. You ended the hand test on 2026-12-02 after start-up, the summary network and the import showed nothing wrong; restore and erase all were checked by the automated tests only

## 0.6.61 · 2026-12-03

- Changed what the next question sends after an answer that did not complete: a failed or interrupted answer that kept text is sent, marked as cut off, as a stopped one now is too; after a regenerate that ended with no text, the complete answer before it is sent (health check P5-3, D-051, requirements v0.43)
- Changed 总结 (Summarize) to read the conversation whole while it fits the model: on default settings about 20,600 estimated tokens instead of about 12,400; only a longer conversation is read partly from context summaries, and the summary page then says 较早的对话按压缩摘要读入 (P5-1, D-053)
- Changed a current attachment too long to go whole to be cut before the older conversation is summarized; earlier turns are reduced only as far as the attachment's smallest form needs, and never replaced by a summary that is not smaller (P5-4, architecture §15.4)
- Fixed every 总结 being refused on a model with a context capacity of about 18,000 tokens or less (P5-1)
- Fixed context summaries and attachment digests coming back empty on a small window: a part too big for one request is summarized in pieces and the pieces merged, each request leaving half the window for the reply (found in your hand test of P5-1 at a 7,000-token window)
- Try: set a model's 上下文容量 to 8000 and press 总结 on a long conversation; the summary is made and its page says 较早的对话按压缩摘要读入
- Not verified: no real model was called after the last fix; how well split-and-merged summaries read on a small window; whether a reasoning model fits a summary into 8,192 tokens; how models take the cut-off mark; Windows. Your hand test on 2026-12-02 found the small-window fault; after its fix you ended the test ("you fixing it is enough")

## 0.6.60 · 2026-12-02

- Fixed 移除所有密钥 (Remove all keys) leaving a started MCP server running with its secret: a local command still had it in its environment, an address still sent the header. Every server with secrets is now stopped before its keys are deleted; it keeps its settings, and starting it again says its secrets can't be found. A locked key store still changes nothing (health check P3-4)
- Try: add an MCP server as a local command with an environment variable, 启动 it, then 设置 › 数据与存储 › 移除所有密钥…; the server is no longer 已连接
- Not verified: Windows; an address with a secret header by hand (tests only). Your hand test passed on 2026-12-02 on macOS

## 0.6.59 · 2026-12-02

- Fixed desktop test waits failing at once when their condition looked up something not on screen yet (an answer view before the first one exists, an item of a list still filling): `UiWait.UntilAsync` and `SettledAsync` now retry such failures and report the last one on timeout; any other exception still ends the wait at once. Seen on CI for 0.6.56 (`A_single_line_answer_can_be_branched_from`). Tests only
- Try: `scripts/test.sh quick UiWaitTests`
- Not verified: on CI the fix is seen only as the absence of this failure; the reproduction (a mutation that takes the answer views away for 300 ms) was run on macOS only

## 0.6.58 · 2026-12-02

- Changed every manual backup and share to be read back by the app's own reader before it is kept; one the reader refuses is still kept, and the save dialog says why (C4-3, D-050)
- Changed a delete that fails with a storage error to keep its backup unless the disk is full (C4-6, D-050)
- Fixed attachment originals going missing after an in-app restore and after a backup was deleted: the cleanup keeps every original a backup still names, deleting a backup moves its copies back, and a manual backup puts back a missing original before copying it (health check P1-1, P1-2)
- Fixed `scripts/daily.sh backup` leaving out the attachment originals (P1-1)
- Fixed the start-up key cleanup removing keys of another data folder of the same channel: it now removes only keys this data folder once referred to; one list of the places that hold keys serves the cleanup and the log masking (P3-2, C1-4, requirements v0.42)
- Fixed a manual backup being refused as damaged when its branch cites its parent's material (P2-1), and a share being unreadable when its branch left from an answer without text (P2-2)
- Try: `scripts/daily.sh trial task/health-batch1-data-keys --with-backups`, attach an image, restore an older backup, then restore the 恢复前 backup and open the image
- Not verified: Windows; the real Keychain with two data folders (tests use an in-memory key store); the "couldn't read it back" line on screen; `daily.sh backup` on the real backup folder. Your hand test passed on 2026-12-02 on macOS

## 0.6.57 · 2026-12-02

- Fixed a Claude (Messages) run that reached a limit after using tools failing instead of answering: its last request now sends the same tools with "none" to call (health check P4-1, D-052)
- Fixed a run cut by its time limit while writing showing half an answer and then a second one; it now ends as stopped at the time limit with the one answer (P4-2)
- Fixed an empty reply after tool results ending the answer as complete; the run asks once more for the answer, and an empty last reply ends as stopped (P4-3, requirements v0.41)
- Fixed a reply cut off while it was calling a tool being taken as an answer on every protocol; it goes to the last request (P4-4)
- Fixed a stream that ended without finishing, or a reply with no text, being recorded as completed in the request list and the steps (C2-1)
- Fixed the Claude and Responses services waiting without limit for an error body that never finished; it ends at the first-byte limit as Chat Completions already did (C2-3)
- Fixed a question with only an attachment and web search on sending the attachment's text as the search query; no search runs before the answer then (P5-2)
- Fixed a local model server being reached through a proxy set in the environment, with its key; addresses on this computer always connect directly (P3-5)
- Try: with a Claude connection, set Settings › Tools › Model requests to 2, attach a text file and ask the model to search it with "检索附件" before answering
- Not verified: Windows; P3-5 against a real local model server and the macOS system proxy setting (proxy environment variables only); how often real models give an empty reply. Your hand test (P4-1, P5-2) passed on 2026-12-02 on macOS

## 0.6.56 · 2026-12-02

- Changed the MCP confirmation to say when a request header would go to a plain http address off this computer; such an address stays allowed (health check P3-3, requirements v0.40)
- Fixed the diagnostic package keeping model names and hosts in its log and in a request's error text when "Model names and service hosts" is unticked; the host of every address there is replaced too (P2-3, architecture §17.2)
- Fixed an MCP server's command and arguments reaching the log and so the diagnostic package: the app's MCP lines leave them out, and the package masks them in every entry about MCP, older ones included (P2-3)
- Fixed an MCP server's own secrets staying in its start error, exit reason or a failed call's text, from where they reached Settings, the stored answer and the model; only key shapes were removed (P3-1)
- Fixed the test clock firing a one-shot timer again on every later advance, which could hide a timer that stops after one tick (P6-2)
- Try: Settings › Diagnostics › Export diagnostic package with "Model names and service hosts" unticked, then search the zip for your model's name; add an MCP server by an http:// address on your network with a request header and read the confirmation
- Not verified: Windows; model names in log lines about a model no longer saved, and the package from the recovery page, where no names can be read (addresses in those lines are still replaced); P3-4 (Remove all keys stopping MCP servers) waits for batch 1. Your hand test passed on 2026-12-02 on macOS

## 0.6.55 · 2026-12-02

- Added the design philosophy ([philosophy.md](philosophy.md)): the values and trade-offs behind the product, linked third in the README's reading order
- Try: read it from the README
- Not verified: two of its statements hold only after the health-check fixes: a local model server keeps everything on the computer (P3-5, a proxy variable), and nothing is truncated silently (P5-1, summaries)

## 0.6.54 · 2026-12-02

- Added the health check before 0.7.0 ([report](reviews/health-0.7/README.md)): 21 promise findings, each reproduced by a failing test or a mutation; two mechanical findings; 23 code findings, each challenged, with a settled shape, size and class. No product code changed
- Added D-050: a delete that fails with a storage error keeps its backup after an I/O error or corruption; a backup that cannot be read back is kept and the user is told
- Added D-051: performance limits are a measured baseline plus what a person would notice; the model gets the text of a failed answer the user sees
- Try: read the report; the reproduction tests are in `docs/reviews/health-0.7/repro/`
- Not verified: Windows claims are read from code; P4-1 and P4-3 rest on Anthropic's documented behaviour, not a real call; no fresh reviewer read the report

## 0.6.53 · 2026-12-01

- Changed Settings › Model connection to offer "Add a server on this computer" before the first connection, with its hint; the list, Add connection and the background model appear with the first connection
- Fixed every question being refused on a model with a small context and no output limit (a local server's 4,096 tokens): the answer's reserve drops to a quarter of the context when the usual 4,096 would leave less than half for the question; a limit you set is kept, and contexts of 12,000 and more are unchanged
- Try: with no connection yet, Settings › Model connection › Add a server on this computer
- Not verified: Windows and Linux before CI. On your Windows laptop (Ollama 0.30.10, deepseek-r1:1.5b): Responses streamed an answer with reasoning; tool calls there unverified, since that model makes none

## 0.6.52 · 2026-12-01

- Added the Responses protocol: a third choice in a connection's Protocol picker, with streaming text, tool calls, images, reasoning and token counts; each request sends the whole conversation and the provider keeps nothing (several connections step 4, D-045); migration v23 is empty and marks data that may hold a Responses connection
- Try: `scripts/daily.sh trial` on a copy of your data (v21 to v23), then add a connection with Protocol set to Responses and ask a question with a tool call
- Not verified: Windows and Linux before CI; images and reasoning over Responses (your relay strips images and sent no reasoning); a local Ollama server (the check runs on your Windows laptop); OpenAI's own service. Through your relay with gpt-6.1-sol: a streamed answer and a tool run passed, about USD 0.03

## 0.6.51 · 2026-12-01

- Documents: the design of the health check before 0.7.0 and its execution plan. Six promises are each traced through all layers, and the code is judged from above the features (structure, hotspots, redundancy); a promise finding must be reproduced by a failing test and a code finding must survive a challenger; there is no budget step
- Try: nothing on screen changed
- Not verified: the check itself has not run; the fact scripts and the reviewers' instructions are untried

## 0.6.50 · 2026-11-30

- Added 清除全部数据 (Erase all data) under 数据与存储: a reset to first launch that removes all workspaces, conversations, summaries and attachments, the settings kept with the data, every backup and replaced database, the MCP folders, the log and every key Mindweave saved; the interface language stays. It offers a manual backup first and goes ahead only after the name is typed; keys go first, so a locked key store changes nothing, and a reset cut off is finished at the next start (D2 increment 6)
- Added `--own-keys` to `scripts/daily.sh trial`: the trial build runs on a channel of its own and cannot reach your saved keys
- Changed 诊断 to diagnose only: the requests, the log folder and the diagnostic package
- Changed 数据与存储: one card, 清除数据与密钥, holds the three ways to remove data or keys, from least to most: erase deleted content, remove all keys, erase all data. Remove all keys moved here from 诊断, and the second Open log folder row is gone
- Documents: requirements v0.39 and architecture §17.1 and §17.5 (诊断 for diagnosing only; one card for removing; the reset also clears the MCP folders, and a log folder held open is emptied)
- Try: `scripts/daily.sh trial --with-backups --own-keys`, type a key into the trial, then 数据与存储 › 清除全部数据
- Not verified: Windows and Linux before CI; a real window on Windows; the reset on a very large data folder

## 0.6.49 · 2026-11-30

- Documents: STATUS.md gets the roadmap agreed with you: finish 0.6.x and call 0.7.0 for sharing; 0.7.x builds ask from anywhere (macOS first), return and review increments 1 to 3 and collapsing branches, then 0.8.0; 0.8.x leads to 0.9.0, the first stable version; then 1.0.0
- Try: nothing on screen changed
- Not verified: nothing to verify

## 0.6.48 · 2026-11-30

- Added a sweep at start-up: the keys of this channel in the system's key store that no connection, web search, MCP server or unfinished task refers to are deleted; the log gives only counts (D-042, D2 increment 4)
- Added 诊断 › 密钥 with Remove all keys, which asks once, stops the answers using a key, and changes nothing when the key store is locked
- Try: 设置 › 诊断 › 密钥 › Remove all keys on a trial copy, then look at the key store (Keychain Access, or `cmdkey /list` on Windows)
- Not verified: Linux before CI. On your Windows laptop at 286d7f8: the key store tests 20/20 and a real window (the sweep at start, Remove all keys, `cmdkey` before and after); the fixes since then were not run there

## 0.6.47 · 2026-11-30

- Added cache points on Messages connections: a request marks the end of the instructions and tools, the end of the ancestors and the end of the conversation so far, so a later question and a sibling branch read them from the provider's cache (prompt caching step 3, D-045)
- Added the cache lifetime to a Messages connection's advanced settings: off, 5 minutes or 1 hour, 1 hour by default; Mindweave sends nothing on its own to keep a cache alive; migration v22 stores it per connection
- Try: `scripts/daily.sh trial` on a copy of your data (v21 and v22), then a Messages connection to Claude: ask twice, or ask in a sibling branch, and see the cached input in the request's details on 诊断
- Not verified: Windows and Linux before CI; a long run against the real service; the 5-minute lifetime against it. Against api.anthropic.com with claude-opus-5-5: a second question read 9,354 tokens from the cache, a sibling branch 9,421, and with the lifetime off nothing was written (about USD 0.25)

## 0.6.46 · 2026-11-30

- Fixed the manual backup's cancel test, which a fast runner could finish saving before the cancel arrived: the test holds the real atomic write open until it cancels, and checks that nothing is left
- Try: `scripts/test.sh full`
- Not verified: Windows and Linux before CI

## 0.6.45 · 2026-11-30

- Fixed the list of connections showing a new connection's row unmarked for a moment: the rows are built in one step after everything is read, and a slower, older read never replaces a newer one; the model picker beside the input gets the same guard
- Try: Settings › Model connection › Add connection, save it, and see its row marked at once
- Not verified: Windows and Linux before CI; a real window

## 0.6.44 · 2026-11-30

- Fixed the erase tests on Windows: they read a database file the app holds open through a reader that shares it, as the app allows, instead of asking it to give up write access
- Try: `scripts/test.sh full`
- Not verified: Windows before CI

## 0.6.43 · 2026-11-30

- Added 彻底清除 (erase for good) under Settings › Data and storage: the database is rewritten without deleted content, one fresh backup is made, and the backups that still held deleted content are deleted; it checks the free space first and names a running answer before it stops it (D-042, D2 increment 5)
- Added the badge 清除时 to the backup an erase makes; only the latest such backup is kept, and the delete confirmations say that a deleted conversation stays in the backups until an erase
- Added `--with-backups` to `scripts/daily.sh trial`, so a trial copy carries the backups too
- Documents: requirements v0.38 §10.8 and architecture §17.5 add 清除全部数据 (Erase all data), a reset to first launch, which is not built yet; design §2.4.1 adds it as increment 6
- Try: `scripts/daily.sh trial --with-backups`, delete a conversation, then Settings › Data and storage › 彻底清除
- Not verified: Windows and Linux before CI; a real window; a disk that is nearly full; the rewrite's time on large data

## 0.6.42 · 2026-11-30

- Added several connections: Settings › Model connection lists every connection and its models, with Use, Edit, Add connection, Add model, Remove model and Remove connection (D-045, several connections step 1)
- Added the model picker beside the input, and the model's name under every answer
- Added a model server on this computer: an address on this machine needs no key, "Add a server on this computer" fills in Ollama's address and lists its models, and a local model's context length is read from the server (step 2)
- Added the model for background work: titles, names, recommendations, link suggestions, compression and attachment digests can go to another model
- Added the Messages protocol, with an "Anthropic (Claude)" preset: reasoning, images, tools and the cache numbers over Anthropic's own protocol (step 3); migration v21 lets a connection's protocol be `messages` or `responses`
- Changed an earlier image that the current model cannot see: it is sent as text, and the answer's note says so
- Try: `scripts/daily.sh trial` to see the upgrade to v21 on a copy of your data; then add a second connection and pick it beside the input
- Not verified: Windows and Linux before CI; a real local server (Ollama, LM Studio; only recorded responses); Messages beyond three real checks against api.anthropic.com with claude-opus-5-5 (3 of 3 passed); listing a Messages relay that is not api.anthropic.com; a real window

## 0.6.41 · 2026-11-28

- Fixed three tests that failed under load: the key cleanup test waits for the shorter retired list, the double click is sent as one double click, and the motion tests read a motion mid-way with it slowed down, through an internal scale that stays 1 in the app
- Fixed the test runner's hang watch, which ended healthy desktop shards under load: a shard is ended only when tests are running and none has finished for the limit, and it names them
- Try: `scripts/test.sh full`
- Not verified: Windows and Linux before CI; RunUiTests' attachment search answer timed out once at a load average of about 28 and passed after, with no race found

## 0.6.40 · 2026-11-28

- Added 设置 › 诊断 (Diagnostics): the requests of the last 14 days, newest 200, with a 只看失败 | 全部 switch; a row opens in place into its failure details, with the service, usage, cache (未返回 when not reported, never 0) and timings (D-042 §2.2, increment 3)
- Added 在请求列表中查看 to a failed answer's block, which opens its row on the diagnostics page
- Added the export of a diagnostic package from the diagnostics page and from the recovery page: the dialog lists what leaves, with ticks for model names and hosts and for the logs, before anything is written
- Changed the failure block in messages and run steps to be made only when there is a failure, so opening a conversation is lighter
- Try: set a model with a wrong key and ask, then 在请求列表中查看; 设置 › 诊断 › 导出诊断包…
- Not verified: Windows and Linux before CI; a real window and save panel; a real log of 14 days; 200 rows are drawn at once, not as you scroll

## 0.6.39 · 2026-11-28

- Changed how a long fetched page reaches the model: a page over about 2,000 estimated tokens goes as its opening and then the paragraphs that best match the question and the searches that found it, in page order, with the missing parts marked (D-043 step 3). Search, local and MCP results keep their start, as before
- Changed the follow-up search query (L9) to be built in every web setting, not only 开
- Try: ask about a detail deep in a long web page; `scripts/real-api.sh eval <config> long-page` with a budget
- Not verified: Windows and Linux before CI; real pages (only made-up pages, and three paid runs on deepseek-flash that passed 5/5 each, reports in docs/reviews/page-passages-20261128); other models

## 0.6.38 · 2026-11-28

- Added Settings › Personal note: up to 500 characters of your own preferences, sent at the start of every answer and summary request, marked as yours; your question or a required format wins over it (D-043 step 2)
- Added the titles of matching summaries to an answer request: one local keyword search of the workspace's summaries, the top three, left out first when room is short
- Changed the model section's privacy line to name the personal note and the summary titles
- Try: Settings › Personal note, write a note and ask a question; summarize a conversation, then ask about its topic in another conversation
- Not verified: Windows and Linux before CI; a real window; a real model reading the note and the titles; match quality on real workspaces; the search's time on a large workspace

## 0.6.37 · 2026-11-28

- Added answer instructions to every answer, with a branch part that says what the branch was opened for (requirements §10.9, D-043 step 1)
- Added to the evaluation: eight scenarios for explanations, checks, time to first text, cost with a cap, a side-by-side report (`scripts/real-api.sh compare`) and an optional judge. On deepseek-flash, checks rose from 59/72 to 64/72 on the scenarios both prompt versions completed; the reports are in docs/reviews/reply-quality-20261127 and cache-stable-start-20261127
- Changed the run instructions to version 4: when to stop searching and how to refine, plain terms, original sources, and naming an attachment that has no number
- Changed the summary prompt to version 2: the gist, grouped by concept, and a "Key terms" line
- Changed every request to start the same way: the system turn holds only what is the same for every conversation, and what belongs to one request goes last, in the app's own notes (prompt caching step 2, D-045). On deepseek-flash the share of input read from the cache rose from 44% to 67%
- Fixed attachment digests: they leave the full output allowance to reasoning models, and get one more request after a cut-off, as the other summaries do
- Documents: architecture §15.5 says the run instructions take about 500 estimated tokens for one tool, and that the parts that change per request are the app's notes in a user turn on every service; decision log D-049
- Try: ask a question in a branch and read the answer against the same question before; `scripts/real-api.sh compare` with a budget
- Not verified: Windows and Linux before CI; providers other than DeepSeek for the stable start; whether answers and summaries read better, which is yours to judge in daily use

## 0.6.36 · 2026-11-28

- Added one failure block wherever a request fails (an answer, a summary, a tool step, 测试连接 and the model list, 网络搜索 › 测试, an MCP server): what failed, what to do, a link to the setting that fixes it, Details (time, model, status, request ID, duration, the service's text) and Copy details, which carries no conversation text and no key (D-042 §2.1)
- Added a "Log" row with an Open button under Settings › Data and storage › 位置
- Added to the log: a start line (version, commit, channel, system, schema, interface language), one line per storage pause, and one line per connection or web search test; every key the key store passes is scrubbed from it (D-042 §2.2)
- Added the request list and the diagnostic package behind the diagnostics page (summary, requests, settings and logs from allowed fields only, keys scrubbed, the home folder written as ~); the page itself comes later
- Changed a failed request to keep the service's request ID, which was lost on errors
- Try: set a model with a wrong key and ask, then open Details in the answer's notice; 设置 › 测试连接 with a wrong key shows the same block
- Not verified: Windows and Linux before CI; a real window; a real service's error responses (tested with a fake client), and which services send a request ID on errors

## 0.6.35 · 2026-11-28

- Added 移除密钥 (Remove key) beside 测试连接 in Settings › Model connection; when requests are using the key, it asks first and stops them (D-042 §2.3)
- Added a line in the MCP server form: arguments are stored as plain text, and a key belongs in an environment variable
- Added a guard on the drawing of every answer and summary: a message whose formatting cannot be drawn is shown as plain text under a note, and the rest of the page goes on (D-042 §2.5); 348 malformed formulas and about 90 Markdown fragments are tested, and none crashed
- Fixed retired keys that could stay in the key store for good: they are now cleaned at start-up and when a task ends, behind one gate with the settings save
- Fixed a key store that does not answer: a read, write or delete fails after 30 seconds with "unlock it and retry", for the model key, the web search key and MCP secrets
- Fixed a streamed response line without a break growing without bound: it fails as an invalid response past the event limit (security-4)
- Try: Settings › Model connection › Remove key; start an answer with a slow model first to see the question
- Not verified: Windows and Linux before CI; a real window; a real locked keychain (tested with a fake store); a real model's malformed output; very long lines without spaces are slow to lay out (47 s for 200,000 characters in a debug build), not guarded

## 0.6.34 · 2026-11-28

- Added a page while the data format is upgraded at start ("Upgrading data … a backup is made first"), and one notice afterwards that says to which version and where the backup is (D-042 §3.1)
- Added restoring a database that a restore or upgrade replaced: it is listed with the backups on the recovery page and under Settings › Data and storage, and a newer build's data is shown as kept, with how to get it back (D-042 §3.1)
- Added "Quit without saving" to the exit prompt once a retry has failed, listing what would be lost; never offered during a restore (D-042 §3.4)
- Added a progress bar to the workspace and conversation delete dialogs when the backup before the delete takes more than a second; measured 189 ms for 52.7 MB, with a 1 s budget in the benchmark
- Added tests that fix every stored name (tables, columns, stored values, JSON fields, preference keys) and that every single-implementation interface is used across projects; six forwarding interfaces removed
- Changed restoring an older backup whose file still exists: it is upgraded in place, with no second backup, and the dialog says the backup stays as it is
- Changed upgrades to roll back only when the count of broken links between rows rises; links that were already broken are logged
- Documents: daily-build.md says how to get back data kept from a newer build
- Try: `scripts/daily.sh trial` to see the upgrade page and notice on a copy of your data; Settings › Data and storage for the replaced data
- Not verified: Windows and Linux before CI; a real window; the progress bar on data large enough to take a second; a replaced database with a `-wal` file but no `-shm`; the count of broken links in the diagnostic summary (comes with the diagnostics page)

## 0.6.33 · 2026-11-28

- Fixed fetching the model list from Anthropic's own service (api.anthropic.com), which failed on a missing version header; other services are unchanged
- Try: Settings › Model connection with an Anthropic key and the address `https://api.anthropic.com/v1`, then fetch the model list
- Not verified: Windows and Linux before CI; the full desktop suite on the fix's own branch (run here at the merge)

## 0.6.32 · 2026-11-28

- Added 新建分支 (New branch) on the conversation page and in a sidebar row's menu: a branch that continues the conversation from its end, with all of it so far as context and nothing added later (requirements v0.37 §6.2)
- Added renaming by double click on a sidebar row; the first click opens it as before (requirements v0.37 §10.6)
- Try: `scripts/daily.sh trial`, then double-click a conversation in the sidebar, and press 新建分支 on a conversation page and ask a follow-up
- Not verified: a real window; Windows; a real model answering in the new branch

## 0.6.31 · 2026-11-28

- Fixed text boxes where an input method (pinyin, say) started composing over selected text: the selection stayed and the composing text was drawn in front of it, with the highlight shifted. The selection is now replaced, as typing does, in every text box (Avalonia 12.1.4 skipped this in most boxes)
- Try: rename a row in the sidebar and type pinyin over the selected name; the old name goes at the first letter
- Not verified: Windows input methods

## 0.6.30 · 2026-11-27

- Added `nuget.config` with nuget.org as the only source, and `global.json` with one SDK feature band; CI installs what it names (dependencies-2, ci-build-7, D-042)
- Added a performance workflow on `main` that never blocks a merge, with budgets three times the local ones (ci-build-9)
- Added direct tests for `ServiceAddress` and `SelectionCarry` (tests-10)
- Changed CI to end a hanging test after 5 minutes and name it (tests-7), and to run the Windows key store tests (cross-platform-5); the macOS ones run in the full local run
- Fixed the class of desktop tests that waited for one state and then asserted another, which failed now and then under load
- Try: nothing on screen changed; see the first CI run and the performance workflow on GitHub
- Not verified: whether hosted Windows runners allow the key store tests; the performance budgets on CI's machines

## 0.6.29 · 2026-11-27

- Changed every service the app builds to take its parts as required parameters; a test resolves each registered service (architecture-4, D-042)
- Changed exit and restore to run one list of what is saved before the data is closed (architecture-5)
- Fixed the new-answer marks, which the exit did not write, so a restore right after an exit could miss them
- Fixed a link suggestion test that failed now and then
- Try: nothing on screen changed; quit and restore as usual
- Not verified: Linux and Windows before CI

## 0.6.28 · 2026-11-27

- Added the cache line in Statistics › by model: the share of input read from the cache, tokens written to it, and how many requests reported it, or "not reported" ([ask-anywhere.md](design/ask-anywhere.md), prompt caching step 1)
- Added migration v20: `ai_request.cache_read_tokens` and `cache_write_tokens`
- Try: `scripts/daily.sh trial`, ask a few questions, then open Statistics › by model
- Not verified: Windows; providers other than the one in your trial; the request-details line, which is not built. You ran v20 on a copy of your data: integrity and foreign keys were fine, nothing was lost, and real cache numbers were recorded

## 0.6.27 · 2026-11-27

- Added importing a manual backup ([sharing-backup.md](design/sharing-backup.md), increment 3b): "Import…" or a drop takes a `.mwbackup`; it only adds, and the same conversation asked further on two devices is joined by time
- Fixed a backup saved as `.mwbackup.mwbackup` on macOS
- Try: `scripts/daily.sh trial`, back up a workspace, then "Import…" the file into a second data folder; ask in the same conversation in both, back one up and import it into the other
- Not verified: Windows; a real window (a file dropped from Finder); real data from two devices; a very large package

## 0.6.26 · 2026-11-27

- Added saving a manual backup ([sharing-backup.md](design/sharing-backup.md), increment 3a): "Back up to a file…" in a workspace's menu saves everything in the ticked workspaces as one package, with the originals of attachments and a readable page per workspace
- Try: `scripts/daily.sh trial`, then a workspace's menu › "Back up to a file…", and open the package's pages in a browser
- Not verified: Windows; a real window and save panel; a very large workspace

## 0.6.25 · 2026-11-27

- Documents: Added the design of sharing step 3, the manual backup ([sharing-backup.md](design/sharing-backup.md), D-046, D-047), and its text in the requirements (v0.35, v0.36) and architecture
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.24 · 2026-11-27

- Documents: Added the design for asking from anywhere, several connections, search by meaning and prompt caching ([ask-anywhere.md](design/ask-anywhere.md), D-045), and its text in the requirements (v0.34) and architecture; moved the decided directions out of the ideas
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.23 · 2026-11-27

- Documents: Added the design for return and review ([return-and-review.md](design/return-and-review.md), D-044), and its text in the requirements (v0.33, §10.10) and architecture
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.22 · 2026-11-27

- Documents: Added the design for reply quality ([reply-quality.md](design/reply-quality.md), D-043), and its text in the requirements (v0.32, §10.9) and architecture
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.21 · 2026-11-27

- Changed the checkpoint of an answer being written: it updates only the blocks that changed (performance-9, D-042); the stored rows are the same
- Changed reloading a page: usage comes from what the page already read, and a page off screen reads once when it is shown again (performance-5)
- Try: nothing on screen should look different; a long answer with many tool steps, and renaming with pages in the back stack, do less work
- Not verified: Linux and Windows before CI; a real window; pages replayed from the back stack, which have no test

## 0.6.20 · 2026-11-27

- Documents: Added the design for security, diagnostics and upkeep ([diagnostics-and-upkeep.md](design/diagnostics-and-upkeep.md), D-042, evolution D2), and its text in the requirements (v0.31, §10.8) and architecture (§17)
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.19 · 2026-11-26

- Added importing a share with content ([sharing-import.md](design/sharing-import.md), increment 2b): received conversations are read-only and show stand-ins for what did not come; your question at the end of one starts a continuation of your own
- Added a confirmation before the model reads an address that came in received text
- Changed the usage statistics to leave received questions out
- Fixed Markdown nested too deeply, which made drawing an answer fail: it is shown as written
- Documents: Changed the architecture (§16.2, the glossary: continuation, stand-in) and the import note, as you approved
- Try: `scripts/daily.sh trial`, then "Import…" with a share with content, and ask at the end of a received conversation
- Not verified: a real window (a file dropped from Finder); Windows; a real model; the shared page with a continuation in a browser; a very large file. A build before 0.6.19 cannot show a conversation that holds a stand-in. A summary's coverage taken from a file is not bounded, so a crafted file can hide that a summary has later content

## 0.6.18 · 2026-11-26

- Added importing a structure-only share ([sharing-import.md](design/sharing-import.md), increment 2a): it arrives as empty conversations, muted in the sidebar and hollow in the Mindweave page; asking in one starts a branch of your own
- Added migration v19 (`import`, `import_conversation`; `branch_source` and `branch_context_range` rebuilt for branches without a source)
- Try: `scripts/daily.sh trial`, then "Import…" and choose a structure-only share you saved
- Not verified: importing in a real window (a file dropped from Finder, the open panel); Windows; a real model. You ran the migration on a copy of your data: its session reports every branch source and range unchanged, and no conversation, message or workspace lost. No import was found in that copy

## 0.6.17 · 2026-11-26

- Windows: Fixed a shared page that left a branch's sentence unmarked when its quote ran over a line break, and a stored place after one, which was off by one per break
- Fixed the share test that failed on Windows: it compared the platform's line endings
- Try: nothing on screen changed on macOS; CI on Windows is the check
- Not verified: the marks in a shared page on a real Windows machine

## 0.6.16 · 2026-11-25

- Documents: Added the design of importing a shared file ([sharing-import.md](design/sharing-import.md), D-041), and its text in the requirements (v0.30) and architecture (§16.4 and §16.5)
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.15 · 2026-11-25

- Added sharing with content ([sharing.md](design/sharing.md), increment 1b): by choice, a share carries questions, folded answers with Markdown and formulas, branch marks and summaries; structure only stays the default
- Added KaTeX 0.19.1 with its fonts and licences, put into a share only when it holds a formula
- Changed the share dialog's list of what leaves: a card apart from the notes, where what a reader can read stands out
- Documents: Changed seam E5 (the exchange format) to what is built for shares
- Try: `scripts/daily.sh trial`, then "Share…" in a conversation's menu, choose to include content, save the file and open it in a browser
- Not verified: Safari, Firefox and Windows; the dialog's speed with content on a large workspace; the new list in a real window; the page's look, which drew no request from you but was not confirmed by name. Your trials ran da3c14a; the dialog's list changed after them. The foot of the page says the file can be opened in Mindweave, which is true only once import exists

## 0.6.14 · 2026-11-25

- Documents: Added D-040: why the macOS file panels block the app, and the trial as an `.app` that was tried and dropped (kept at the tag `archive/trial-as-app`)
- Try: nothing on screen changed
- Not verified: nothing new

## 0.6.13 · 2026-11-25

- Added sharing with structure only ([sharing.md](design/sharing.md), increment 1a): "Share…" in a conversation's menu and on a dot of the Mindweave page opens a dialog with ticks and saves one HTML file. It carries no message text and loads nothing from the network
- macOS: Fixed the file panels of export, share and attachments, which could stop taking clicks: they now block the app while open
- Try: `scripts/daily.sh trial`, then "Share…" in a conversation's menu; save the file and open it in a browser
- Not verified: Windows; Safari and Firefox; picking real attachments through the new panel; quitting from the Dock while a panel is open; an Intel Mac. The dialog took about 1.2 s to open on 1,000 conversations in a debug build. Your trials ran b95b1a8 and e47db8c; the last commit, b5d87cd, changes names and layers and leaves the saved file byte-identical. The foot of the page says the file can be opened in Mindweave, which is true only once import exists

## 0.6.12 · 2026-11-25

- Documents: Added the sharing design (D-039), its text in the requirements (v0.29) and architecture (§16), and the shared page's prototype; corrected the status of the daily build and the app icon
- Try: open `prototypes/share-page/index.html` in a browser
- Not verified: nothing on screen changed

## 0.6.11 · 2026-11-24

- Added the application icon: a brain drawn as one line, like a strand of yarn (your choice of 2026-11-24). It is the icon of the Windows program and window, and of the macOS launcher of the daily build
- Added `scripts/icons/app-icon.cs`, which draws the icon at every size; below 100 px it draws a simpler figure
- Added the app icon prototype (`prototypes/app-icon/`): the four rounds, the brain sketches and the chosen drawing
- Try: `dotnet run scripts/icons/app-icon.cs -- /tmp/mindweave-icon-sizes` and look at the sizes; `scripts/daily.sh publish` then shows the icon in the Dock
- Not verified: Windows (taskbar, title bar, the program file); your Dock; the small sizes in daily use; the black tile on a dark taskbar, where it nearly disappears

## 0.6.10 · 2026-11-24

- Added "Newer content" to the network's details
- Added the reason shown while tools are off, and everything the name suggestions send to Settings
- Added the licence texts of Markdig, Inter and the KaTeX fonts
- Changed the interface to call the network page Mindweave everywhere; the tool that searches saved summaries is now "Search summaries" / “检索总结”
- Documents: Changed requirements (v0.28) and architecture: search summaries, reading the rest of a result, a check for robots
- Fixed long results that could not be read further in a conversation without attachments
- Fixed a stopped or quit call with side effects, recorded as stopped (now unknown, D-038), and a ninth model request after a chance error
- Fixed a website's check for robots, which was taken as the page: it is a failed read with the reason
- Fixed pages that opened late (a first question, a branch, a deleted summary) over what the reader had gone to
- Fixed the network's title search, which missed a summarized conversation's other titles
- Fixed damaged originals of attachments, which counted as there: they are put back from a whole copy in a backup where there is one
- Fixed the unsent first question, which stayed in the database after its workspace was deleted
- Fixed the statistics of answers that used tools, which counted answers only offered tools, and compression and digests in the average
- Fixed `scripts/daily.sh trial`, which left out attachments and the language, and the version shown by the launcher
- Fixed tests that failed in the source package
- Removed unused texts, converters, icons, a style, members and commands; tests now find unused texts and icons
- Removed the run evaluation from the source package
- Try: run the app; ask, and go to Settings while the first question is sent; open Mindweave and search a conversation's title
- Not verified: Windows hardware; a real model reading the rest of a long page; a real MCP server stopped during a call; an onboarding or Settings screenshot of the new wording

## 0.6.9 · 2026-11-24

- Documents: Added Apache-2.0 as the licence, four built features to the requirements (§10.6), your answers of 2026-11-24 (D-038), the tables by migration to [data-model.md](design/data-model.md), the 0.6.0 row to the version table, and the rule that a merge counts as done only once CI passes (AGENTS.md)
- Documents: Changed requirements (v0.27) and architecture where they were behind the product: the delete rule, the run loop, the network, quitting, names; no mobile; the interface calls the network page Mindweave
- Documents: Changed [session-network.md](design/session-network.md) to the design as built; its record, the agent platform questions and the naming proposal moved to [finished designs](history/design/README.md)
- Documents: Changed [testing.md](design/testing.md) to say which categories run
- Fixed the source package check, which failed on the daily channel's name in a test and in a prototype's README
- Documents: Removed the text about saving a layout by hand, progress marks and questions since decided
- Try: nothing on screen changed; `scripts/package-source.sh` passes
- Not verified: Windows hardware; the decisions written ahead of the code (a stopped call with side effects is unknown, later content in the network's details, Mindweave in the interface text) wait for the code task

## 0.6.8 · 2026-11-24

- Added `scripts/script-checks.py`, which checks that the test scripts report Chinese text whole in a Windows code page; `scripts/test.sh suite` and CI run it
- Fixed the report of a failing desktop shard on Windows CI, which stopped while printing a failure message with Chinese in it and lost the message: `test-shards.py` and `test-timings.py` write UTF-8 when their output is redirected ([testing.md](design/testing.md), "Desktop test shards")
- Fixed the shard runner skipping a test class whose name starts with a letter outside English
- Try: nothing on screen changed; the app does not change (scripts and CI only)
- Not verified: `scripts/third-party-notices.py`, which reads other programs' output the same way and is not covered; a Windows console (not redirected) showing the report

## 0.6.7 · 2026-11-24

- Added scenes with the longest names to the page test of 0.6.6, which also reports a text left with no room at all ([testing.md](design/testing.md))
- Changed the recommended questions of a new conversation to scroll when the page has no room for them, and an MCP tool's risk box to grow with its text
- Fixed names at their longest, which were cut off: the archived rows, the branch path, a tool step's result links, a citation's host line, an MCP server's name and its tools' names, the tool calls in the statistics, and the workspace row, where a long name pushed the "当前" (Current) tag out
- Fixed the page test that failed CI on 0.6.6: it looked at whichever title was there first, and it archived before the answer's last write (tests only)
- Fixed the tests that pressed a row of the settings while the page was still loading (tests only)
- Try: `scripts/daily.sh trial`; give a conversation and a workspace a very long name, archive the conversation, and make the window small
- Not verified: Windows hardware; the dark theme (no colours changed)

## 0.6.6 · 2026-11-24

- Added a test that checks every main page with its forms and menus, in both languages, at the first and the smallest window size: nothing is cut off and no controls lie over each other. A new page, form or menu gets a scene in it ([testing.md](design/testing.md))
- Changed narrow pages: rows that lack room arrange themselves in two lines or under each other, and an MCP tool's risk box is wider and goes under the tool when the settings column is narrow
- Fixed at any window size: the cut-off highlights of the sidebar's fold button, of a citation and of "view result", the focus ring of the backups' check boxes, a long step of the branch path, the bold text of a chosen sidebar entry, and an MCP tool's risk in English
- Fixed at the smallest window: the last bold colour, an MCP header's value, the backups' buttons, the statistics' figures and rows, a workspace's counts, the network's list rows, the recommended node's and the link picker's buttons, the legend's icon, the line that waits for a link, the version history, and a summary's title and note while editing
- Fixed two tests that changed the interface language without the protection the other language tests use (tests only)
- Try: `scripts/daily.sh trial`; make the window as small as it goes and look at Settings, the network and a summary, in both languages
- Not verified: Windows hardware; the dark theme (no colours changed); the rarer dialogs (exit, recovery, deletion) and the attachment viewer were swept once and are not in the permanent test; a few rarer states were swept only in Chinese

## 0.6.5 · 2026-11-24

- Added `scripts/test-shards.py run --only I`, which runs one shard of the desktop tests
- Changed CI to run the desktop tests as three shards, each on a machine of its own, beside one job for all other tests: one run took 6 min 30 s where runs took 12 to 15 min ([testing.md](design/testing.md), "Desktop test shards")
- Try: nothing on screen changed
- Not verified: the CI time over more than one run; whether the timing-sensitive Windows tests fail more or less often this way

## 0.6.4 · 2026-11-24

- Fixed the web search key's buttons in Settings, which were cut off at the smallest window and, in English with a key set, at the normal one: they go under the key box when there is no room beside it, and the "密钥" (Key) label lines up with the state of the key
- Try: `scripts/daily.sh trial`; Settings › Tools › Web search, at the smallest window and in English
- Not verified: Windows hardware; the dark theme; at the smallest window in English the last bold colour choice is still cut off

## 0.6.3 · 2026-11-24

- Fixed the test of a double click while linking, which depended on the machine's speed (tests only)
- Try: nothing on screen changed
- Not verified: Windows hardware; the app's own timing of a double click, which the test no longer measures

## 0.6.2 · 2026-11-23

- Fixed the highlight of a Settings row that leads to its own page, whose left side was cut at the text's edge (0.5.12)
- Try: `scripts/daily.sh trial`; at the bottom of Settings, point at a row under 数据与工作区
- Not verified: Windows hardware; at the smallest window the web search key's buttons are still cut off on the right

## 0.6.1 · 2026-11-23

- Documents: Removed the last passages about saving the layout by hand: the requirements §11 row on a failed layout save, and architecture §2.2, §11.1 and §12.3
- Try: nothing on screen changed
- Not verified: nothing to run

## 0.6.0 · 2026-11-23

The network of every conversation is finished and on by default: each conversation is a dot, summaries are a layer on it, and it has a spatial view and a timeline.

- Added a reason when "Link to…" lands on a conversation without a summary
- Changed the network of every conversation to be the only one; `MINDWEAVE_SESSION_NETWORK` is gone (D-035, [session-network.md](design/session-network.md) §16)
- Changed the page and its sidebar entry to be called Mindweave, and title search to find every conversation
- Changed the number of recommended nodes to follow the conversations, not the summaries (requirements v0.25 §10.3.2)
- Changed the code to say conversation for session (`ConversationWeights`, …); stored names stay
- Fixed the selection being lost when a conversation gets its first summary
- Removed the summary-only view, with its path edges, captions and hollow read dots
- Removed arranging and dragging, the save button, and the prompts about an unsaved layout on switching workspace and quitting; `node_layout` stays in storage for one release, unused
- Try: `scripts/daily.sh trial`; open Mindweave in the sidebar, switch between Spatial and Timeline, select a dot
- Not verified: Windows hardware; recommended nodes and link suggestions with a real model, where a workspace that moves up a tier makes one more automatic request; a pan cut off by a window switch; the title of a root with many branches can lie over one of its branch lines

## 0.5.14 · 2026-11-23

- Changed a new-answer hint in Settings to stand at the bottom edge, with the page ending above it while it shows; elsewhere it floats above the input as before
- Fixed a hint lying on the controls of Settings, where a press meant for a switch could close it
- Fixed the bold colour losing its label at the smallest window (0.5.12): choices that do not fit beside their label go under it
- Try: `scripts/daily.sh trial`; ask something, go to Settings before the answer ends, and press the settings near the notice
- Not verified: Windows hardware; many hints at once in a very small window, where the page keeps 120 px and a hint can still overlap it; the last bold colour in English at the smallest width

## 0.5.13 · 2026-11-23

- Fixed the settings tests of 0.5.12 on Linux, where a taller font put a switch under the news hint and the press closed the hint (tests only)
- Try: nothing on screen changed
- Not verified: the hint itself still covers the lower right of Settings until it goes

## 0.5.12 · 2026-11-23

- Added a find box to Settings, on top of a list of its categories that jumps to a section and follows the scrolling (D-037)
- Changed Settings to have no boxes: one line per setting with its control on the right; long explanations are behind an icon, cost and privacy notes stay in sight
- Changed summaries to follow the text width: header, body, editor and version history; their right edge is dragged too
- Removed the fixed 720 px width of summaries
- Try: `scripts/daily.sh trial`; open Settings and type in the find box, open a summary and drag the text's right edge
- Not verified: Windows; a news hint can cover the lower right of Settings, where the controls now are, until it goes

## 0.5.11 · 2026-11-23

- Added the context ring's details: the figures on hover, and on a press what the context is made of; it now counts a run's instructions and tool definitions (D-037)
- Added a text width for conversations, in Settings or by dragging the text's edge; medium (800 px) is the default, where the text took the whole page
- Added folding and resizing to the summary network's details, both remembered
- Changed an answer being written to never move the page: sending puts the question at the top once, and what is read stays in place when other content changes size (requirements v0.26 §6.3)
- Changed the citations list to one line that opens it (requirements v0.26 §10.4.5)
- Changed the summary network's legend to an icon that shows it on hover, on a press and from the keyboard (requirements v0.26 §10.3)
- Changed the summary network's lines to be a step stronger in both themes
- Fixed a follow-up question landing out of sight below an answer that had stopped at its start
- Try: `MINDWEAVE_SESSION_NETWORK=1 scripts/daily.sh trial`; ask a follow-up in a long conversation, press the ring, drag the text's edge, open the network
- Not verified: Windows; a real model's tool steps while the page stays; summaries keep their own width for now

## 0.5.10 · 2026-11-23

- Added tags for the five finished phases, `v0.1.0` to `v0.5.0`
- Added `ChangeLogRulesTests`, which keeps this file and the build's version in step
- Changed the version to rise with every merge into `main`: the third number at each merge, the second when the owner calls a milestone ([versioning.md](design/versioning.md), D-036)
- Changed this file to one section per version, one line per change
- Try: `scripts/daily.sh publish`, then read the bottom of Settings; `git tag --list 'v*'`
- Not verified: Windows. Builds from 2026-11-22 that say "0.2.0" are not the 0.2.0 of the table above.

## Before version headings

The entries below were written by day, from 2026-11-16 to 2026-11-23, and are kept as written. This file starts on 2026-11-22. The entries from 2026-11-16 to 2026-11-22 were moved here from STATUS.md, grouped by day.

### 2026-11-23

- **Requirements §10.3.2: title search looks at conversations** (documents only; no change on screen).
  - The sentence said title search "looks only at saved summaries", left over from before v0.25. It now says "only at conversations, not recommended nodes".
  - Try: read §10.3.2 of [requirements.md](requirements.md).
  - Not verified: nothing to run. Until the switch is lifted, the default build still searches summaries only.
- **Session network: explorations keep their place** (behind `MINDWEAVE_SESSION_NETWORK=1`; **migration v18**; D-035 option C; [session-network.md](design/session-network.md) §16).
  - The spatial view saves each exploration's place and turn in `exploration_place`; nothing needs saving by hand. The molecule inside an exploration is laid out again on every load.
  - An untouched exploration stays where it was. A changed one is redrawn in its place and moves to the nearest free place only when it has outgrown it. A new one goes beside its neighbour in time, with 120 units of room to grow.
  - Measured on 1,367 simulated single-branch additions: the changed exploration moved more than 100 units in 3.8%, at most about 600; no other exploration moved; nothing overlapped. 1,000 dots in 220 explorations with saved places lay out in about 60 ms.
  - The migration runs without the switch: a build from here moves the data to v18 when it first opens it, after a v17 backup. Older builds cannot open v18 data.
  - Try: `MINDWEAVE_SESSION_NETWORK=1 scripts/daily.sh trial`.
  - Not verified: Windows; an extremely spread-out workspace, where a coarse packing grid can still push an untouched exploration.
- **Requirements v0.25 and architecture §11: the network of every conversation** (documents only; no change on screen; D-035).
  - Every conversation is a dot; a summary is a ring on it and opens from it. Lines are real lineage; the time thread joins explorations. There is a spatial view and a timeline view.
  - "Stable layout" means no large sudden shifts: each exploration keeps its place, saved automatically, and only one that has outgrown its place moves. Explicit saving, arranging and dragging go.
  - Recommended nodes count conversations; summary links are quiet until active; link suggestions never pair a summary with its own line of descent.
  - The glossary has exploration, the two views, the time thread and weight. The term "summary network" stays.
  - The text runs ahead of `main` until `task/network-stable` merges and the switch is lifted: `exploration_place` (schema v18) and `ExplorationPlace` are not in `main`, the code still says `SessionWeights`, and the default build still has the summary-only view with explicit layout saving.
  - Try: read §7.3 and §7.4 of [requirements.md](requirements.md) and §11 of [architecture.md](architecture.md).
  - Not verified: nothing to run. If the owner changes v18, the architecture text changes in its own commit that the owner confirms.
- **Session network round 3: quiet links, better suggestions, fewer reloads** (no migration; D-035; [session-network.md](design/session-network.md) §8, §16).
  - Behind `MINDWEAVE_SESSION_NETWORK=1`: a summary link is a thin, quiet line with no label. Its note shows while you point at it or select it. A selected link, or a dot with links, brings out its ends and fades the rest. The legend names the line.
  - Behind the switch: a conversation change reloads only its own workspace's network page, where it used to reload every visited workspace.
  - Not behind the switch: link suggestions never pair a summary with one it branched from, directly or further up. The model is told each summary's exploration and what it branched from, asked to prefer pairs across explorations, and any pair on one line of descent is dropped; stored suggestions of that kind are no longer offered. Both prompts changed.
  - Not behind the switch: the network page also ignores summary and visibility changes of conversations in other workspaces.
  - D-035 records your choices for finishing the network.
  - Try: `MINDWEAVE_SESSION_NETWORK=1 scripts/daily.sh trial`.
  - Not verified: Windows; suggestions with a real model.
- **Session network: the spatial view is a molecule layout** (behind `MINDWEAVE_SESSION_NETWORK=1`; no migration; [session-network.md](design/session-network.md) §6.1, §15.5).
  - Each exploration is a molecule. Lines spread round each dot by the size of the branch behind them, so two lines run straight and three sit at 120°. Turns alternate so chains never curl. Each line is long enough for its branch to fit its wedge, so lines do not cross.
  - Explorations keep gaps. The heaviest sits in the middle; the others follow outward in time order, each beside its neighbour in time.
  - Titles are whole, wrapped to about nine wide characters a line, and placed in each dot's widest free angle. A root's date sits under its title. Hit areas, "Show all" and recommended nodes follow the placed titles.
  - `SpatialLayout` replaces `SpatialPacking`. The owner judged the prototype in [prototypes/molecule-layout](../prototypes/molecule-layout/README.md) from pictures first.
  - Try: `MINDWEAVE_SESSION_NETWORK=1 scripts/daily.sh trial`.
  - Not verified: Windows; two or more explorations with hundreds of direct branches each are slow (about 4.5 s for two of 500).

### 2026-11-22

- **Free trial adopted as evolution D9, with no schedule** (documents only; no change on screen; D-034).
  - The draft moved from `docs/ideas/` to [docs/design/free-trial.md](design/free-trial.md), updated from the owner's technical discussion: the request flow, why the installer needs no secret, conservative starting limits, hosting on the owner's Singapore VPS with a C# relay and SQLite counters, server size, provider terms to check, development cost and open decisions with defaults.
  - [evolution.md](evolution.md) has D9; the design index has a Model access group.
  - Try: open [docs/design/free-trial.md](design/free-trial.md).
  - Not verified: nothing is built. Prices, DeepSeek's terms, turning thinking off, and reachability from mainland China are still to check.
- **Design documents by standing; first drafts of next-phase ideas** (documents only; no change on screen).
  - `docs/ideas/` is new: thinking that is not agreed. It holds four first drafts: a free trial, more platforms, reply quality, and more directions. None is requirements or design.
  - 14 finished-stage designs, executed plans and the stage reports moved from `docs/design/` to [docs/history/design/](history/design/README.md). `docs/design/` keeps 22 current files, and its index is in six groups.
  - AGENTS.md says what each folder means; a design or plan moves to history in the merge that finishes its work.
  - Older review batches and the track record keep the old `docs/design/` paths.
  - `DocsRulesTests` checks links in `docs/ideas/` too. The source package leaves out both new folders.
  - Try: open [docs/ideas/README.md](ideas/README.md) and [docs/design/README.md](design/README.md).
  - Not verified: the ideas themselves. Nothing in them has been built or run.
- **Version 0.2.0; the build is named in settings** (no migration; D-033).
  - The line at the bottom of Settings now reads like "Mindweave 0.2.0 · 5f50734 · 2026-11-22 · 数据通道 claude-auto" in daily and dev builds; a release shows only "Mindweave 0.2.0".
  - The version is raised at each finished plan step.
  - Try: `scripts/daily.sh publish`, then look at the bottom of Settings.
  - Not verified: on Windows (the commit date there goes through a batch file; a test checks it on CI).
- **Maintainability.**
  - Failure handling has written rules ([failure-handling.md](design/failure-handling.md)), and `CatchPolicyTests` checks them in the source.
  - 16 desktop catches that left no trace now log through `DesktopLog`.
  - The settings page saves through one helper, and saves stay in order.
  - Four unexpected-failure messages no longer show the exception text: creating or renaming a workspace, the copy before a restore, and export.
  - The design and review indexes are complete, and `DocsRulesTests` keeps them complete and checks links in living docs.
  - The requirements and architecture state no progress.
  - Prototype screenshots are no longer in git (D-032).
  - STATUS.md is split into this file, the decision log and [workstation.md](design/workstation.md) (D-032).
  - The source package passes its check again at 2.8 MB (it was 12.8 MB). Two older faults in the check were fixed: since merge 3 a long file list made it report files as missing, and a test named the daily channel.
  - Try: `scripts/test.sh full`. Nothing on screen changed except the four failure messages.
  - Not verified: the four new messages in a real window.
- **Bilingual product, merge 3** (no migration; [bilingual-ui.md](design/bilingual-ui.md)).
  - Model prompts, tool descriptions and model-facing phrases are sent in the interface language. Prompts are one file per language under `Prompts/en` and `Prompts/zh`.
  - The Chinese prompts are unchanged and pinned by captured-prompt tests.
  - English length limits count words; text with any Chinese keeps the character limits.
  - Not verified:
    - English prompts on a real model. You decided on 2026-11-22 to check them in daily use, not with a paid run (D-031).
    - English short names on the summary network canvas.
    - The language switch in a real window.
    - Windows.
  - Six minor issues are deferred in §13 of the design.
- **Session network, rounds 1 and 2**, behind the switch `MINDWEAVE_SESSION_NETWORK=1` (no migration, nothing saved; §15 of [session-network.md](design/session-network.md)).
  - Every conversation is a dot, sized by the questions asked, with a timeline view and a circle-packed spatial view.
  - Without the switch, the summary network is unchanged, except that mouse-wheel zoom is on by default.
  - You tried it and said it can pass; the spatial arrangement is to be redone.
  - Try: `MINDWEAVE_SESSION_NETWORK=1 scripts/daily.sh trial`.
- **Answer typography** (D-027, no migration; prototype `prototypes/text-spacing`).
  - Answer body text has a 24 px line height and 10 px between blocks.
  - Bold is Medium weight in a muted colour, chosen under 设置 › 外观 › “加粗颜色” (Settings › Appearance › Bold colour).
  - You agreed after screenshots.
  - Not seen on Windows, where Microsoft YaHei has no Medium face and coloured bold draws at regular weight.
- **Bold beside CJK punctuation** (D-026, render profile `cjk-emphasis-1`, no migration): `的**“火箭号”**在` shows as bold in answers and summaries. You agreed after before/after screenshots.
- **Bilingual product, merge 2** (look approved by you).
  - English is the default, with a language choice in Settings › Appearance and on the first onboarding screen.
  - A switch rebuilds the view in place; running answers, approvals and summary generation continue.
  - The choice is kept in the file `language` in the data folder, so daily data without it opens in English.
- **Tests.**
  - The two quarantined tests are back. The attachment time-out was an app race: a paste stored while the page read its draft showed as two chips, now fixed in the composer. The summary link test retries when its two presses do not make a double click.
  - The `WebSearchUiTests` approval-card flake was the test clicking before the text above the card was laid out. Now 0 of 16 under `--load`; it was 3 of 8.

### 2026-11-21

- **Bilingual product, merge 1**: every interface string in English and Chinese.
- **Answer output limit** under 设置 › 模型连接 › 高级设置 › “输出上限” (requirements v0.23 §9.6, no migration; 256 to half the context capacity, empty sends none). Not tried with a real model.
- **Reasoning and run status** (requirements v0.21, no migration; [reasoning-and-status.md](design/reasoning-and-status.md)).
  - While an answer is in progress, reasoning shows in a collapsed “思考过程” (thinking process) section that disappears when the answer ends and is never saved.
  - One status line at the end of the answer names each stage.
  - New motions: "reaching" (tools) and "holding" (waiting for approval).
  - You agreed after screenshots. Not tried with a real reasoning model.
- **Docs in English.** The living docs were translated; requirements v0.22 removed the stale §5.4 non-goal "AI execution reports and decisions".
- **Windows 11, real hardware**: full run passed at daabd5b over the home network (Core 115, Architecture 10, Infrastructure 947 + 24 skipped, Desktop 612 + 83 skipped).
  - The two failures of the 0233689 run (2026-11-20) were fixed first: the workspace badge pulse race (5 runs in a row passed on the real machine) and the scroll margin of the highlight-line test.
- **CI.**
  - Occasional failures were fixed, the last at da3348a: the MCP path and process on Windows, a database file still open, the Chinese fallback font shortening answers, a tooltip covering a test's click, and timing on slow machines.
  - The Linux CJK font package is cached.
  - From here on, a merge counts as done only once CI passes.

### 2026-11-20

- **Run loop improvements L1–L11** (requirements v0.20, no migration; section 8 of [agent-loop.md](design/agent-loop.md)): the run note and the limit line, one retry after an occasional error, answering directly when a middle round is truncated, 25% of the context kept for the run, read-only calls in parallel, repeated calls not executed again, eviction by citation, context in search terms, an index of earlier material, and attachments and summaries in the citations.
  - The real evaluation is in [loop-steps.md](reviews/run-eval-20261119/loop-steps.md). You decided to verify it in daily use.
- **CI** on `main` (Linux + Windows) passes again (a2ebf62) after failing since 2026-11-17.
- **Repository cleanup**: personal paths and relay addresses removed from current files; history kept (D-025).

### 2026-11-19

- **Agent platform phase 4, third-party tools (MCP)** (requirements v0.19 §10.4.6, no migration; M1–M18 and Q15 in [mcp.md](design/mcp.md)).
  - 设置 › 工具 › MCP 服务器 (Settings › Tools › MCP servers) adds a local command or a URL.
  - Tools are enabled one by one, and every call with side effects is approved.
  - Servers end when the app exits.
  - You tried an npx server on macOS.
- **Generating indicator** (no migration; [generating-indicator.md](design/generating-indicator.md)): a three-dot "weaving" motion per stage replaces the progress bar. You agreed after the animation and screenshots. Not tried with a real model.
- **Web reading through a system proxy** (W8 revised): fake-IP answers 198.18.x.x no longer count as local.
  - Tested under Clash Verge: Wikipedia, arXiv, GitHub, government sites and Sina could be read.
  - Baidu Baike returns a security-check page.

### 2026-11-17

- **Agent platform phase 3, web search and page reading** (requirements v0.18 §10.4.5, no migration; W1–W16 in [web-search.md](design/web-search.md)).
  - Tavily search.
  - Page reading with local and private addresses blocked.
  - Numbered citations and a citation list.
  - Approval for URLs the model made up.
  - The globe switch 自动／开／关 (Auto / On / Off).
- **Agent platform phase 2, runs and tool calls** (migration v17, requirements v0.17 §10.4.4; R1–R10 in [runs-and-tools.md](design/runs-and-tools.md)).
  - Two local tools: “检索附件” (search attachments) and “检索总结网络” (search summary network).
  - Activity text above the answer.
  - 设置 › 工具 (Settings › Tools).
- **Agent platform phase 1, resources and attachments** (migration v16; [attachments.md](design/attachments.md)).
  - "+" in the input box; long pastes become attachments; PDF, DOCX and images.
  - Full text or a digest plus relevant parts is sent, by context capacity.
  - You tried it item by item on the macOS trial build 367bcca and it passed. Not tried on Windows.
- **Icon direction A**: rounded line icons generated from `Themes/IconStrokes.xml` by `scripts/icons/outline-icons.cs`; corner radii from `Themes/Radii.axaml`.
- **Agent platform design**: requirements v0.16 §10.4 and architecture §15; resource storage (migration v15).
- **Model capabilities** under 设置 › 模型连接 › 高级设置 (Settings › Model connection › Advanced settings).
- **Direction 1 batch.**
  - Reading starts from the first sentence of new content.
  - A context ring beside the input box.
  - A daily usage calendar.
  - A conversation started from a recommendation links its first summary to the basis with “来自推荐” (From a recommendation) (requirements v0.14, migration v14).
  - Onboarding (requirements v0.15).
- **Daily build** c806fbd (schema v16) published; the backup from before publishing is in `~/Documents/Mindweave-daily-backups/`.
- The third-party notices include the full texts of Apache-2.0 and MIT.

### 2026-11-16

- **One line of development.**
  - The Claude track is merged into `main`, and the Codex track stopped at the tag `archive/codex-steady-final`.
  - The Codex working directory's untracked records (`.superpowers/`, 802 MB) were moved to `../mindweave-archive/codex-steady-superpowers`.
  - You judged that the course's technical requirements are met; the course submission version is the tag `course-submission`.
- **Context compression** keeps each requirement or prohibition together with its object and condition, and the compression window went from 7,500 to 20,000. DeepSeek passed 3 times in a row.
- **Windows 11, real hardware** (08ead83): full run 1,126 passed, 97 skipped.
  - The Release build starts on first launch and shows only "Mindweave 0.1.0".
  - Its data is in `%LOCALAPPDATA%\Mindweave\release`.
  - Stress results are from this run.
