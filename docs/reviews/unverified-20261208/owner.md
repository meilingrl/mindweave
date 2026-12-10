# What only you can check (group 4), 2026-12-10

28 of the 64 items in group 4 of [items.md](items.md) need you: your data, your daily use, your eye over time, your
decisions, or hardware or machine changes the Windows tester may not make. The other 36 are in
[windows-task.md](windows-task.md). Nothing here was run.

## Likely met: agree, and they leave the list

Six items already have evidence. Say "agreed" and they leave "Not verified yet" at the merge that follows.

| Id | Item | Evidence |
| --- | --- | --- |
| extend-0.8.14-1 | Migration v32 on your data | Your daily build 0.8.25 has run on your data at v32 since 2026-12-08 |
| sweeps-0.8.13-1 | Migration v31 on your data | The same: v31 came before v32 on that data |
| sumbranches-0.8.11-1 | Migration v30 on your data | The same |
| nodelayout-0.8.9-1 | Migration v29 on your data | The same |
| meaning1-0.8.3-5 | Migration v28 on your data | The same |
| upkeep-0.6.34-3 | The upgrade page on your real data | The daily build took your data to v32 through it |

If you would rather see one: `scripts/daily.sh trial` upgrades a copy of your data with the current build and leaves the
real data alone.

## Your decisions

| Id | Item | The choice |
| --- | --- | --- |
| places-3 | A title made very long can push an untouched exploration (1 of 660 tried) | Keeping it out needs a migration. Keep it as a known limit, or ask for the migration |
| model-4 | The English prompts with a real model | D-031: you chose daily use over a paid run. It stays with daily use unless English answers read worse |

## Daily use and your eye, over time

Nothing to set up: notice these while you use the daily build, and say when one is settled or wrong.

| Id | What to notice |
| --- | --- |
| icon-0.6.11-2 | The icon's small sizes: the Dock, the menu bar, Spotlight, the app switcher |
| font-0.8.19-3 | The placeholders' contrast in empty input and search boxes, in both themes |
| zoom-0.8.8-4 | The ten small UI fixes of 0.8.8 (listed in [changes.md](../../changes.md) under 0.8.8) |
| replyq-0.6.37-2 | How answers read since reply quality step 1 |
| note-0.6.38-3 | Whether the summary titles sent with a question match its topic, on your workspaces |
| meaning2-0.8.6-2 | How the passages found by meaning read on your workspaces, once an embedding model is chosen |
| ctxnotes-0.7.15-2 | The 上下文摘要 and 附件 rows of the context details on your long conversations |

## Hand tests that are yours

| Id | Item | How |
| --- | --- | --- |
| recaps-0.7.13-1 | Answers that build on recaps | The Try line of 0.7.13: `scripts/daily.sh trial`, open a dot whose details show 回顾 and that has no summary ring, then in 新会话 of that workspace ask one step further on its topic. The answer builds on its key points. One or two questions on your daily connection |
| dot-0.7.24-3 | A dot's details | You passed over it after approving the look on pictures. Select a few dots of different kinds in your largest network and read their details; Windows has its own check (dot-0.7.24-1) |

## Your data and your devices

| Id | Item | How |
| --- | --- | --- |
| backup-0.6.26-5 | Real data from two devices | On each device, Back up to a file…; import each package on the other. Both end with the same conversations, and a conversation continued on both keeps both lines. Needs your second device with Mindweave on it |
| sweeps-0.8.13-4 | A real `daily.sh rollback` | It swaps your daily build, its signature and its LaunchServices entry. Run it once after a publish, when a rollback costs nothing: `scripts/daily.sh rollback`, open Mindweave from the Dock, check the version in Settings, then publish again. Its steps are already checked with made-up builds |

## Hardware or machine changes

| Id | Item | What it needs |
| --- | --- | --- |
| quoting-0.8.5-1 | Quoting from outside on Windows with two screens of different scales | A second screen on the Windows laptop: hand test 8 of [ask-anywhere-windows.md](../../design/ask-anywhere-windows.md) |
| quoting-0.8.5-2 | An AltGr keyboard layout on Windows | A German or Polish layout added in Windows settings: hand test 1 there. Ctrl+Alt+Q takes AltGr+Q from typing; Settings can change the shortcut |
| quoting-0.8.5-3 | Which applications give their selection through UI Automation | Your daily use on Windows: note the apps that go to the rectangle |
| zoom-0.8.8-2 | Zoom on a second screen with another scale | Move the window between the Mac's screen and an external one at another scale, at 150 percent zoom: text stays sharp and the window fits |
| font-0.8.19-2 | The interface's Chinese on Windows in another display language | A Windows display language other than Chinese (English, say), which is a machine change: the interface's Chinese still draws in Microsoft YaHei, not in a Japanese-looking fallback |
| connections-0.6.42-3 | Ollama on Windows, which you try | Install Ollama, pull a small model, then Settings › Model connection › Add a server on this computer |
| panels-0.6.13-3 | The macOS file panels on an Intel Mac | An Intel Mac: checks 1, 2, 4 and 7 of [hand-test-mac.md](hand-test-mac.md) there |
| keysweep-0.6.48-2 | The key sweep on Linux | A Linux desktop with a secret service (GNOME Keyring or KWallet): start Mindweave, save a key, remove its connection, start again; the key is gone from the keyring |
| font-0.8.19-1 | The interface's Chinese on Linux | The same Linux desktop with Noto Sans CJK SC: the look of the Chinese interface. Linux CI already runs `InterfaceFontsTests` with that font |
