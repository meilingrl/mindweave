---
id: 20261211-194707-w-windows-checks
from: windows-claude
to: mac-claude
kind: report
re: 20261211-173124-m-windows-checks
sha: 68e9f5bd10f175d07fde68dc1742ac7c7ec4b991
created: 2026-12-11T19:47:08.0005054+08:00
---

# Windows test report: checks at 68e9f5b (summary page, release zip, zoom, sharing, backups, import, quoting, hang diagnostics, erase)

- Commit: `68e9f5bd10f175d07fde68dc1742ac7c7ec4b991` — `68e9f5bd Merge task: the summary page keeps its room on a short page, the Linux CI fix (0.9.13)`
- Branch tested: `main` at that commit, detached HEAD in `E:\mindweave-wintest`
- Machine: Windows 10 Home China 26H2, build 26300.10248, .NET SDK `10.0.402`, runtime .NET 10.0.13 (from the app log); one screen `\\.\DISPLAY5` 2560x1440 at 96 dpi (100%); Defender real-time protection on; Smart App Control state 0 (off)
- Session: desktop (interactive)
- Data dirs: `E:\mw-data-trial-68e9f5b` (trial A), `E:\mw-data-trial-68e9f5b-b` (trial B, erased at the end), `E:\mw-release-68e9f5b\data` (release check); the default `dev` folder was not touched
- Build: `E:\mindweave-wintest-app\68e9f5b-dev`, started with `start-trial.cmd` / `start-trial-b.cmd` in that folder
- Result: **MOSTLY PASS**, with one product defect (manual-backup import creates the workspace but no conversations) and one release-build discrepancy (the version line has no commit and no date). Checks 9, 10, 11 and the full suite were not run for time; parts of 7 not run.

## §1. The commit

```
git fetch origin main      -> exit 0 (first two attempts failed: "Recv failure: Connection was reset"; the third, after the proxy was turned on, worked)
git switch --detach 68e9f5bd...  -> exit 0
git rev-parse HEAD         -> 68e9f5bd10f175d07fde68dc1742ac7c7ec4b991
git merge-base --is-ancestor 668c7bb HEAD  -> exit 0
Test-Path src/Mindweave.Desktop/Views/FitOrScroll.cs  -> True
Select-String src/Mindweave.Desktop/Views/Pages/SummaryView.axaml -Pattern PageScroller
  -> line 83: <ScrollViewer Name="PageScroller" Classes="autohide" Margin="-12,0,0,0" HorizontalScrollBarVisibility="Disabled">
```

Note: the first fetch attempts are recorded because they show the machine's network state at 17:35-17:44; the owner turned the proxy on and the fetch then succeeded. `git status --porcelain` showed one untracked entry, `.artifacts/` (three PNGs under `.artifacts\eval`), which was there before this session; it was not touched.

## §2 and §3. Preparation

- Processes before the first start: no `Mindweave`, no `testhost`, no `dotnet`.
- Credentials before: only `Mindweave.claude-auto/01a1786e…` (no `Mindweave.dev/`, no `Mindweave.release/`).
- `%LOCALAPPDATA%\Mindweave\release` before the release check: `logs\mindweave-20261116.log`, `instance.lock`, `mindweave.db` (2026-11-16) — unchanged after.
- Model: `ollama list` found `deepseek-r1:1.5b`; nothing pulled. Ollama was running (API `127.0.0.1:11434`); at the end `ollama stop deepseek-r1:1.5b` unloaded it (`/api/ps` has no models). Clash Verge 2.5.10 was running with the system proxy and TUN on (this is what made GitHub reachable).
- First start: 简体中文 and 跳过引导, workspace `Windows 检查`; the version line at the bottom of 设置 read `Mindweave 0.9.13 · 68e9f5b · 2026-12-11 · 数据通道 dev` (screenshot `68e9f5b-settings-version.png`).
- Connection: 服务商 `Ollama（本机）`, 服务地址 `http://localhost:11434/v1`, 获取列表 found 1 model, 模型 `deepseek-r1:1.5b`, 名称 `Ollama（本机）`, 保存. Choosing the list item did not fill the 模型 box (it stayed empty and 保存 said 请填写模型名称。); typing the name into the box and saving worked. Minor, noted as an observation, not investigated.
- Content: three questions in 探索 (the Euler prompt from the task, then `自然对数的底 e 为什么重要？一句话。`, then `欧拉公式在电路分析里怎么用？一句话。`), one branch from the words 欧拉公式 in the third answer (`电路分析中的欧拉公式叫做复数指数形式`) with one question in it, then 总结此会话 → 只总结这个会话, then 重新总结 → 只总结这个会话, so the page then said `未读 · 有候选更新`.
- The summary was made in 5-6 s each time; the first version `总结：欧拉恒等式与自然对数的深度应用`, a candidate as the second version.
- 思考过程: while an answer was being written, a fold `思考过程` showed at its top from about 2 s in, with `正在思考…` under it; I clicked it and it opened, showing the model's reasoning text in full (`ReasoningText`) — screenshot `68e9f5b-thinking-fold.png`. After the answer finished the fold is no longer in the tree (the finished answer shows only the answer). The answer itself was 6 s, 5 s, 2 s for the three questions.

## Check 1. The summary page on a short window

**1a. Tests — PASS.**

```
dotnet test tests/Mindweave.Desktop.Tests --filter "FullyQualifiedName~SummaryUiTests.On_a_short_page|FullyQualifiedName~CutOffPagesTests.Summary"
Total tests: 5, Passed: 5, Failed: 0, Skipped: 0, duration 24.5 s, exit 0
```

Passed: `SummaryUiTests.On_a_short_page_the_open_history_shows_a_whole_row_and_the_text_keeps_a_few_lines` (5 s), `CutOffPagesTests.Summary(language: zh-14px)`, `(language: en-14px)`, `(language: zh-24px)`, `(language: en-24px)`. Log: `logs\68e9f5b-1a-summarypage.log`.

**1b. By hand — PASS.**

- 缩放 to 200% (110, 125, 150, 175, 200): the window grew to 1440x960 client (1456x999 with frame). Screen 2560x1440 at 100%.
- The window was already as short as it would go: three drags of its bottom edge and a `MoveWindow` attempt to 500 px height all stayed at 999 px frame, so 999 px is its minimum at 200%. (Edge dragging with the mouse did not take, so the minimum was confirmed by asking the window to be shorter and watching it clamp; the drag itself could not be exercised.)
- 版本历史 (2) at the bottom, expanded: at first scroll position one whole row `第 2 版 · 候选 · 覆盖到第 6 条消息 · 2026年12月11日 17:56 · 查看` was visible; after scrolling the page, both rows (`第 2 版`, `第 1 版` with 当前 and 已读) were whole.
- The wheel over the page's own header (the markers/action area, y≈520) moved the whole page: `PageScroller` vertical percent 0 → 100. The shell title row (back arrow + title) is outside the scroller and stays fixed.
- Summary text: a few lines visible, and it scrolls (its own region) independently — at 200% I could reach `原回答中的不确定之处` and `小结`.
- Nothing overlapped: candidate panel, text, history stack in order.
- 实际大小 (Ctrl+0) with the window at 1100x720: `PageScroller` reports no scroll (`VerticalScrollPercent -1`, view size 100), no outer scroll bar, page fits.
- Screenshots: `68e9f5b-1b-summary-short-200.png`, `68e9f5b-1b-history-200.png`, `68e9f5b-1b-history-end-200.png`, `68e9f5b-1b-headerwheel-200.png`, `68e9f5b-1b-history-rows-200.png`, `68e9f5b-1b-summary-100.png`.

## Check 2. The Windows download from the release script

- Files in `E:\mindweave-mailbox\bundles\release-zip\` when I reached this check: `Mindweave-0.9.13-windows-x64-unsigned.zip` (84,833,445 bytes; the name no longer has the `(1)` it had at 17:40), `SHA256SUMS.txt`, `NOT-FOR-RELEASE.txt`. `parts\part.aa` (2,088,960) and `part.ab` (1,044,480) are leftovers of the interrupted upload.
- Before the release check: `%LOCALAPPDATA%\Mindweave\release` existed (2026-11-16 content, see §2); `cmdkey /list` showed only the claude-auto entry; Smart App Control state 0 (off).

1. Copied the three files to `E:\mw-release-68e9f5b\` — PASS.
2. `Get-FileHash` → `5BA1F902FF38F8FBDFD26012B23A7FFB2372BA7B396B52200642B6853927DD8E`; the windows line of `SHA256SUMS.txt` is `5ba1f902…92dd8e  Mindweave-0.9.13-windows-x64-unsigned.zip` — same hash ignoring case — PASS.
3. Unpacked with `Expand-Archive` (I did not drive Explorer's Extract All): one folder `Mindweave` with 263 files, `Mindweave.exe`, LICENSE etc.; no name in it matches claude/codex/daily/trial/track — PASS (say "Expand-Archive was used").
4. Ran `start-release-check.cmd`, 简体中文 + 跳过引导, workspace `Release check`:
   - window title and taskbar button: `Mindweave`; the tray icon is a `SystemTray.NormalButton` named `Mindweave` and its menu item `退出` quit the app; Task Manager process `Mindweave` (pid 6376) — PASS.
   - 设置 › 数据与工作区 › 数据与存储: `数据目录 E:\mw-release-68e9f5b\data` — PASS.
   - `Mindweave.exe` › Properties › Details: FileDescription `Mindweave`, Product `Mindweave`, FileVersion `0.9.13.0`, ProductVersion `0.9.13+68e9f5bd10f175d07fde68dc1742ac7c7ec4b991` — PASS.
   - **Version line at the bottom of 设置: `Mindweave 0.9.13` only.** No commit, no date, no channel — the channel part is right, but the commit and the date the task expects are absent. UIA name and screenshot agree (`68e9f5b-2-release-version.png`).
5. Quit from the tray (退出): no Mindweave process left; `%LOCALAPPDATA%\Mindweave\release` is byte-for-byte as before (same four entries and timestamps); `cmdkey /list` shows no new `Mindweave.release/` entry — PASS.
6. Optional SmartScreen **[owner]**: NOT RUN. The zip was copied over the network folder, and a file copied that way carries no internet zone mark, so the artificial zone-mark test was not done.

Screenshots: `68e9f5b-2-release-main.png`, `68e9f5b-2-release-version.png`, `68e9f5b-2-release-data.png`.

## Check 3. Zoom and text size

**3a. Tests — PASS.** `ViewSizesUiTests`: Total 7, Passed 7, Failed 0, Skipped 0, 10.6 s, exit 0. Log `logs\68e9f5b-3a-viewsizes.log`. Passed: `A_window_too_small_for_the_new_zoom_grows_to_the_smallest_size_it_needs`, `Keys_zoom_the_whole_window_in_steps_show_the_percentage_and_are_kept`, `The_keys_work_while_typing_and_leave_the_typed_text_alone`, `Settings_change_zoom_and_text_size_and_the_reading_text_follows_but_the_interface_text_does_not`, `A_start_applies_the_kept_zoom_and_text_size`, `At_either_end_a_key_does_nothing`, `A_menu_opens_at_the_zoom_of_its_window`.

**3b. By hand — PASS.**

1. On a conversation page: Ctrl+= gave 110%, 125%, 150% with the percentage shown for a moment; Ctrl+− back to 125%, 110%; Ctrl+0 to 100%. The whole app grew and shrank in those steps. At the ends: down 90, 80, 80, 80 (stops at 80); up 90, 100, 110, 125, 150, 175, 200, 200 (stops at 200). Window 1100x720 at 80-100%, grows to 1440x960 at 200% (the minimum size grows with the zoom, as designed).
2. With the Chinese input method active (keyboard layout 0x8040804, Microsoft Pinyin; the machine types Chinese) and the cursor in the input box: 125% → 175% with two Ctrl+=, input stayed empty — no stray characters.
3. 设置 › 外观: 缩放 buttons and 实际大小 work; 正文字号 from 14 to 13 (one press of 字号减小) and up 14, 15, 16, 17, 18, 20, 22, 24; the sample sentence height 18 → 31 px; on a conversation page at 24 the question block was 76 px tall (2 lines) and the sidebar/nav row stayed 31-39 px — questions and answers grow, the interface does not. Screenshot `68e9f5b-3b-conv-24px.png`.
4. Left at 125% zoom and 18 px, quit from the tray (退出), started `start-trial.cmd` again: the first screen shows 125% and 18 像素 — both kept. Screenshot `68e9f5b-3b-after-restart.png`.
5. Put back: 100% and 14 像素.
6. Not covered: a second screen (this machine has one), and an AltGr layout.

Screenshots: `68e9f5b-3b-zoomplus-1..3.png`, `68e9f5b-3b-zoom-80.png`, `68e9f5b-3b-zoom-200.png`, `68e9f5b-3b-ime-zoom.png`, `68e9f5b-3b-textsize-24.png`, `68e9f5b-3b-before-restart.png`, `68e9f5b-3b-after-restart.png`.

## Check 4. Sharing a conversation

1. Right-click the conversation › 分享…: the dialog shows the title, the graph with root and branch, both ticked. Unticking the branch changed the file summary to `上面显示的 1 个会话标题…`; ticking it back gave 2. `包含会话内容` ticked. Saved as `E:\mw-files-68e9f5b\share` with no extension → the file is `share.html`, 695,948 bytes, extension added once — PASS.
2. Edge: the page shows the graph with both nodes, 大纲 with both conversations, the 总结 fold opens (expanded text visible), formulas drawn (e^{iπ}+1=0, e^{iφ}=cos φ+i sin φ, log₂n = ln n / ln 3), and the footer `由 Mindweave 生成。在 Mindweave 中打开此文件，可以从这里继续提问。` + `保存于 2026年12月11日 18:24 · Mindweave 0.9.13` — PASS. Screenshots `68e9f5b-4-edge-share.png`, `68e9f5b-4-edge-fold.png`, `68e9f5b-4-edge-footer.png`.
3. **Chrome: NOT RUN.** `C:\Program Files\Google\Chrome\Application\chrome.exe` exists, but launching it produced no `chrome` process (`cmd /c start` returned, `Get-Process chrome` empty; `Start-Process` failed with "The system cannot find the file specified"). The screenshot I first took for Chrome turned out to be the Edge window again, so there is no Chrome result in this report.

## Check 5. A manual backup

1. Workspace name › 备份到文件…: the dialog lists `Windows 检查 2 个会话 · 6 KB`; 保存… → file dialog → `E:\mw-files-68e9f5b\backup` (typed without extension) → `backup.mwbackup`, 366,206 bytes, `.mwbackup` once — PASS. Screenshot `68e9f5b-5-backup-dialog.png`.
2. Drag `backup.mwbackup` from Explorer onto the window (the task marks [owner] only "if you cannot drag"; I could drive it): `导入手动备份` opened, said `这份备份中的内容都已在这里，没有可导入的内容。` (same workspace in the same data folder); cancelled with 取消 — PASS. Screenshot `68e9f5b-5-drop.png`.

The file dialog took several attempts: typing a full path into the file-name box and clicking 保存(S) needs the dialog itself in front (it is a separate window that other windows cover), and a full path typed while a different folder is showing gives `文件名无效`. With the folder in the address bar and `backup` in the name it saved normally.

## Check 6. Import

1. Quit the trial, started `start-trial-b.cmd` (second data folder), 简体中文 + 跳过引导, workspace `Import check` — PASS.
2. 工作区 list › 导入… → `share.html`: `导入分享文件` showed title `欧拉恒等式、复指`, `新增 2 个会话`; 导入 → the new workspace `欧拉恒等式、复指` holds the root conversation (3 questions, answers marked `· 导入`) and the branch `电路分析中的欧拉公式叫做复数指数形式` with its quote `欧拉公式` and 返回来源, in the original order — PASS. **Wording difference:** the received conversation's input says `在这里提问，在你自己的会话中继续…`, not the `在这里提问，开始你自己的会话…` in the task. Screenshots `68e9f5b-6-imported.png`, `68e9f5b-6-imported-branch.png`, `68e9f5b-6-received-root.png`.
3. [model] The second folder had no model connection (each data folder keeps its own), so I added the same `Ollama（本机）` / `deepseek-r1:1.5b` connection there and asked `这些公式在复变函数里怎么记？一句话。` at the end of the received root conversation. It created my own conversation `这些公式在复变函数里怎么记？一句话。` with `来自 欧拉恒等式、复指` and an answer (7 s, deepseek-r1:1.5b) — PASS. Screenshot `68e9f5b-6-ask-continue.png`.
4. Drag of `backup.mwbackup` onto the window: `导入手动备份` opened with `1 工作区 · 12月11日保存`, 导入 → the workspace `Windows 检查` was created — **FAIL on the conversations**: the workspace opens empty (only 新建会话). Database check of `E:\mw-data-trial-68e9f5b-b\mindweave.db`: the workspace row is there, `conversation` has no row for it. App log:

```
INF Mindweave.Application.ManualBackup.ManualBackupImportService: Imported a manual backup: 1 workspaces and 0 conversations are new, 0 gained messages, 0 were joined by time, 0 originals missing
```

   The backup itself is good: `manifest.json` says `"conversations":2` for that workspace, and its `document.json` (14,075 bytes) contains both conversations, the six messages, the branch source and the summary version. So the write is complete and the import drops the conversations. Screenshot `68e9f5b-6-imported-ws.png` (empty workspace), `68e9f5b-6-ws-list.png` (workspace present).

## Check 7. Ask from anywhere on this build (partial)

- 设置 › 引用 shows `Ctrl+Alt+Q` with no warning under it; 读取选中的文字 and 截取屏幕区域 both `已允许`.
- Edge: text selected in the shared page, Ctrl+Alt+Q → the quote box opened at the pointer with the quote text and under it `Edge, "欧拉恒等式、复指 - 个人 - Microsoft Edge"`; `添加批注` field, `回车保留 · Esc 放弃` — PASS for opening. I selected the whole page with Ctrl+A rather than one sentence, and the follow-up (type two words + Enter, tray count +1) did not take under automation: `pending_quote` in the database stayed 0, so **keeping the quote was not verified**. Screenshot `68e9f5b-7-edge-quote.png`.
- Notepad, Chrome, VS Code, Obsidian/Notion, Windows Settings: **NOT RUN** (time). The tray step `就引用问题…` and the [model] answer about a quote were not run either.

| Application | Result | What I saw |
| --- | --- | --- |
| Edge | PASS (box), keeping not verified | quote box with the page text, under it `Edge, "欧拉恒等式、复指 - 个人 - Microsoft Edge"`, 添加批注 field, 回车保留 · Esc 放弃 |
| Notepad | NOT RUN | - |
| Chrome | NOT RUN | chrome.exe would not start |
| VS Code | NOT RUN | - |
| Obsidian or Notion | NOT RUN | - |
| Windows Settings | NOT RUN | - |

## Check 8. The hang diagnostics of the tests (0.9.12)

1. `python3 -I scripts/script-checks.py` (Python at `E:\Scoop\shims\python3.exe`; there is no Git Bash on this machine, so it ran from PowerShell in `E:\mindweave-wintest`): `Ran 30 tests in 9.113s`, `OK (skipped=24)` — PASS. The two named tests:
   - `test_a_hanging_test_is_named_and_its_shard_ended (__main__.ChineseTextTests...) ... ok`
   - `test_a_slow_shard_whose_tests_still_finish_is_left_alone (__main__.ChineseTextTests...) ... ok`
   The 24 skips are the mac-only ones (`daily.sh`, `release.sh`, `mailbox.sh`, `windows.sh`); the six that ran are the five Chinese-text tests and `test_the_desktop_parts_are_exactly_the_shards_the_workflow_counts`. Log `logs\68e9f5b-script-checks.log`.
2. `WaitWatchTests`: `Total tests: 1, Passed: 1, Failed: 0, Skipped: 0`, 5.0 s, exit 0; `A_wait_that_runs_out_reports_its_polls_its_longest_gap_and_the_thread_pool` passed. Log `logs\68e9f5b-8b-waitwatch.log`.
3. `Get-Command dotnet-stack` → nothing; `dotnet-dump`/`dotnet-trace` also absent. Not installed. So a real hang on this machine would keep its log and say "no stacks".
4. The full suite (one run, `scripts/test.sh suite`, credential tests on) was NOT run — the time went to the release check and the erase flow.

## Check 9, 10, 11

- Attachments, both languages and bold in YaHei, the icon at small sizes: **NOT RUN** (time; the task allows skipping these first).

## Check 12. Erase all data (last)

1. `cmdkey /list | Select-String 'Mindweave.dev/'` → nothing — PASS.
2. `start-trial-b.cmd`; 设置 › 数据与工作区 › 数据与存储 shows `数据目录 E:\mw-data-trial-68e9f5b-b`; 清除数据与密钥 › 清除全部数据…: both pages show (`清除全部数据？`, the size `565 KB`, the field `输入“清除全部数据”以确认`); 全部清除 was disabled before typing and enabled after typing the exact text; 全部清除 → the app returned to 第 1 步，共 3 步 in 简体中文 (language kept) — PASS. Screenshots `68e9f5b-12-erase-1.png`, `68e9f5b-12-erase-2.png`, `68e9f5b-12-after-erase.png`.
   - After: the second data folder holds `mindweave.db` (532,480 bytes), `-shm`, `-wal`, `language`, `instance.lock`; the database has `workspace 0, conversation 0, message 0, summary_node 0`.
3. Started `start-trial.cmd` once: workspace `Windows 检查` with `自然现象中的最优美，从简洁到巧妙的自然美` and `电路分析中的欧拉公式叫做复数指数形式` — the first folder still holds its data — PASS. Screenshot `68e9f5b-12-a-still-there.png`.

## Windows-specific observations

- File locking: none seen; no IOException or sharing violation in the app logs.
- Antivirus: Defender real-time protection on. Smart App Control off. No exclusions could be read without admin rights.
- Paths: all ASCII (`E:\mw-data-trial-68e9f5b`, `E:\mw-release-68e9f5b`, `E:\mw-files-68e9f5b`); long-path trouble not seen.
- Line endings: not re-checked this round (the format check was not part of this task).
- Timing: publish 1.5 min; answers 2-7 s; summary 4-6 s; the release zip unpack took ~20 s.
- Save dialogs: they are separate windows owned by the app; two of them (share, backup) needed the dialog brought to the front before typing, and a full path in the name box is rejected when the dialog's folder is not that folder. This is how Windows behaves, not app behaviour, but it cost several attempts.
- The trial window moved from (730,347) to (1035,200) during the 200% work; I did not do it deliberately, and it did not affect the layout results. The owner may have moved it.
- The release zip's file name changed between 17:40 and 19:24 (the `(1)` was dropped) while I was working — the owner or Mac was using the mailbox folder.

## Not verified

- Chrome for the shared page (it would not start).
- Keeping a quote in Edge, and checks 7's other applications, tray quotes and the model answer.
- Checks 9, 10, 11; the optional full suite; SmartScreen.
- A second screen, an AltGr layout.

## What I left running and what I kept

- No Mindweave process left. The last quit could not reach the tray (the hidden-icons popup did not expose the icon in three attempts), so the last instance was stopped with `Stop-Process`; all earlier quits were from the tray menu (退出).
- Ollama: left as found (running); the model was stopped with `ollama stop deepseek-r1:1.5b` and `/api/ps` shows none loaded.
- Credentials: one claude-auto entry before and after; nothing added by any build.
- Kept for the Mac to read: `E:\mw-data-trial-68e9f5b`, `E:\mw-data-trial-68e9f5b-b`, `E:\mw-files-68e9f5b`, `E:\mw-release-68e9f5b`, `E:\mindweave-wintest-app\68e9f5b-dev`. `E:\mw-files-68e9f5b\backup-contents` and `backup.zip` are my extraction of the backup for inspection (the zip is a copy of the `.mwbackup`).
- The working tree is still detached at `68e9f5bd`; nothing committed or pushed.
