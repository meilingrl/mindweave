# The Windows test of 0.9.13, 2026-12-11

The Windows tester checked `68e9f5b` (0.9.13) on 2026-12-11. Their report is
[windows-report.md](windows-report.md), copied unchanged. It found one failure (check 6 step 4) and three smaller
points. Each was checked here against the code, the requirements and the designs on the branch `task/windows-findings`.

| # | Finding | Outcome |
| --- | --- | --- |
| 1 | A manual backup imported after a share of the same conversations creates its workspace and no conversations | As designed; the design did not weigh this case. The owner chose 1b + 2b on 2026-12-11; built (requirements v0.82, sharing-backup.md V6) |
| 2 | The release build's version line has no commit and no date | By design (D-033, versioning.md) |
| 3 | Choosing a fetched model did not fill the model box | Not reproduced with a pointer click; UI Automation's Select only highlights the item |
| 4 | A received conversation's input says "在这里提问，在你自己的会话中继续…" | By design; the task text quoted the other placeholder |

Finding 1 changed the requirements (v0.82), the design (sharing-backup.md V6) and the import; findings 2 to 4 changed nothing.

## Finding 1: the manual backup after its own share

### What happened

Data folder B started empty. The tester imported `share.html`, a share with content of the exploration in workspace
"Windows 检查", into a new workspace named after the share, "欧拉恒等式、复指". Then they dropped the manual backup of
"Windows 检查", made in folder A, onto the window. The import created the workspace "Windows 检查" and left it empty.
The two conversations stayed in "欧拉恒等式、复指", received and read-only.

### Cause

The hypothesis holds. A share keeps every conversation's and message's identity (sharing-import.md §2: a new one "is
created in the chosen workspace with its identity"). The backup holds the same identities: its document has the root
`01a26483-8f6f-…` and the branch `01a26486-4927-…`, the same ids the share brought. So
`ManualBackupImportRules.Plan` finds both conversations already here, in another workspace than the backup names:

- `Compare` marks each `Elsewhere`. Its messages are all here, so it gains nothing (`Same`). The share carried the
  current summary version with its identity too, so that is here as well.
- The workspace is not here, so the plan creates it (`Create`), and that alone makes the plan write.
- The store writes the workspace row and nothing else. The log line "1 workspaces and 0 conversations are new" is exact.

### What the design says

The code does what the design says, rule by rule:

- A missing workspace is created with its name (sharing-backup.md §2; requirements §10.7, manual backup 5).
- "A conversation that is here in another workspace than the copy says stays where it is, and is counted in the dialog"
  (sharing-backup.md §2; 3b point 9).
- A received conversation stays received: "What it brings is the user's own, not read-only, except conversations that
  were received from a shared file, which stay received" (requirements §10.7, manual backup 2). 3b point 7, a builder's
  call: "One that either side marks as received is treated so."
- Nothing here is changed (V4).

No decision weighs this sequence: the user's **own** conversations, held here only as a received copy of their own
share, then met by their own backup. The rules combine into a result nobody chose: an empty new workspace, and the
user's own work read-only under the share's name. So this is case (b): the owner chooses; nothing was built.

### Does the dialog mislead?

Yes, partly. Before importing, the dialog shows, under the file's line "12月11日保存。其中的内容都是你自己的。…":

- "“Windows 检查”，新工作区"
- "2 个会话已在这里，保持不变"
- "2 个会话在这里的其他工作区中，留在原处"

Each line is true, but together they mislead:

- The same two conversations are counted twice (`AlreadyHere` includes those `Elsewhere`). It can read as four.
- It does not name the workspace that holds them. The share dialog does ("已在工作区“…”中").
- It does not say that the new workspace will be empty, nor that the two stay read-only. The line above says that
  everything in the backup is the user's own.

After importing, it shows "已导入" and the heading "“Windows 检查”，新工作区" with no line under it: it names nothing
about the two conversations. The tester's "1 工作区" matches this.

### Options for the owner

Two questions, which can be decided apart.

**Q1. Does the user's own backup make a received copy of their own conversations theirs again?**

- **1a. No (as built).** They stay received and read-only where the share put them. Asking in one still works: it
  starts a continuation of the user's own (I4). Nothing here ever changes on import.
- **1b. Yes, where they are.** When the backup holds a conversation as the user's own (no `received` in it), and here
  it is only received, the import drops its received mark. It stays in its workspace, and it can then gain messages as
  any conversation of the user's own does. The identity shows that the user wrote it, so I4's reason for read-only (two
  people's messages under one identity) does not apply. Cost: one exception to "nothing here is changed"
  (requirements §10.7 manual backup 2, sharing-backup.md §2 and 3b point 7), and a few lines in the plan and the store.
  The user's continuations made from the received copy stay branches of it, as they are.
- **1c. Yes, and move them to the backup's workspace.** Not recommended: it moves what is here, and the user's own
  branches and continuations in the share's workspace would have to move too or be split across workspaces.

**Q2. What does the dialog say, and is the empty workspace made?**

- **2a. As built.** The workspace is created empty; the dialog as above.
- **2b. Created, and the dialog says so plainly.** Count a conversation that stays elsewhere once, in its own line, and
  name the workspace, as the share dialog does: "2 个会话已在工作区“欧拉恒等式、复指”中，留在原处". When nothing of
  a new workspace's conversations comes into it, say before importing that it will be created empty. Repeat the
  elsewhere line after importing. Text only; the rules stay.
- **2c. Not created** when the backup holds conversations for it and all of them stay in other workspaces. A backup of
  a workspace with no conversations still creates it. This changes requirements §10.7 manual backup 5.

**Recommendation: 1b and 2b.** 1b gives the user what a manual backup promises, their own work as their own, without
moving anything. 2b fixes what misled the tester and keeps the workspace rule simple. With 1b the workspace still comes
out empty in this sequence, and 2b says so before the user imports.

### The owner's choice and what was built

The owner chose **1b + 2b** on 2026-12-11 ("Yes, 1b + 2b"). The documents changed first, in a commit of their own:
requirements v0.82 (§10.7, manual backup 2; v0.60 on the branch until main was merged in, so commit `09f4381` says v0.60), architecture §16.4, sharing-backup.md V6 with §2, §5, 3b points 7 and 16
and scenario 13, and D-067.

- **1b.** A conversation the backup holds as the user's own (no `received` in the package), which this folder holds only
  as received, loses its received mark in the import's transaction (`ManualBackupConversationPlan.BecomesOwn`; the store
  deletes its `import_conversation` row). The record of the share goes with its last conversation, by the existing
  trigger. It stays in its workspace. Its line is still matched at its own numbers, as both copies came from one line.
- **Its messages' import marks go with it.** There is no mark per message: the "导入" on an answer and the received
  input text both come from the conversation. Messages already here are left as they are, so those answers keep no
  model name. A conversation the backup holds as received stays received, and one that does not fit keeps its mark.
- **2b.** A conversation in another workspace is no longer also counted as already here. Its line names the workspace
  that holds it: "2 个会话已在工作区“Euler”中，留在原处" / "2 conversations are already in the workspace “Euler” and will
  stay there". A new workspace that nothing comes into has the line "新工作区导入后是空的" / "The new workspace will be
  empty". The received conversations that become the user's own have their own line ("2 个来自分享文件的会话是你自己的，
  导入后不再只读" / "2 conversations from a shared file are your own and will no longer be read-only"). After the import
  all three are said again in the past.
- A conversation page open behind the dialog follows: its input asks in it, and an answer offers a retry.

Screenshots for the owner's look (light, both languages, not committed): the dialog before and after the import, made
by the Desktop test below with `MINDWEAVE_SCREENSHOT_DIR`.

### Tests

- `ManualBackupImportFlowTests.A_backup_after_its_own_share_makes_the_received_conversations_its_own_where_they_are`
  (tests/Mindweave.Infrastructure.Tests/ManualBackup/ManualBackupImportFlowTests.cs) replaces the as-built test of the
  first commit. Folder A makes a root and a branch, shares the exploration and saves the backup; folder B imports the
  share into a new workspace, then the backup. It checks the plan (workspace created, 0 new, 2 elsewhere, 0 already here,
  2 becoming the user's own), then the result: the workspace is created and empty, both conversations stay in the
  share's workspace and are no longer received, the share's record is gone, the same backup again adds nothing, and a
  question in the root is asked in it. It failed first on the plan (2 already here, 0 becoming the user's own).
- `ManualBackupImportUiTests.A_backup_after_its_own_share_says_where_its_conversations_are_and_that_its_workspace_is_empty`
  (tests/Mindweave.Desktop.Tests/ManualBackupImportUiTests.cs), in Chinese and in English: the same sequence through the
  import dialog, with the dialog's lines before and after the import as literal text, and the open page following. It
  failed first with the old dialog line ("2 个会话在这里的其他工作区中，留在原处").

## Finding 2: the release build's version line

By design. D-033 (decisions.md): "A release still shows only “Mindweave 0.2.0”". versioning.md §3 repeats it: "version,
short commit, commit date and data channel outside a release; only the version in a release".
`SettingsHomeViewModel.VersionTextFor` returns the version alone when the channel is `release`.
`scripts/release.sh` still passes the commit and its date to the build, and they are in the file's details: the tester
read `ProductVersion 0.9.13+68e9f5bd…` under Properties. The task text expected the dev form.

Test: `ReleaseChannelTests` already pins both forms ("Mindweave 0.2.0" for `release`, the long form otherwise).

## Finding 3: choosing a fetched model

Not reproduced. The list in the model field chooses an item on pointer release (`OnSuggestionReleased`) or on Enter.
Selecting an item without either only highlights it, so that arrow keys can move through the list without changing the
field. UI Automation's Select on a list item does exactly that: it sets the selection and nothing more. The tester drives the app through UI
Automation (the report reads UIA names throughout) and noted this step as "not investigated", which fits.

A probe Desktop test repeated the tester's path on a fresh folder: no connection, 服务商 Ollama, a real click on 获取列表
with one model found and the field empty, then a real mouse press and release on the item. The field read
`deepseek-r1:1.5b`, the list closed, and 保存 saved without a problem. Setting the list's selection alone left the field
empty, as on Windows. The probe was not kept: `SettingsPolishTests.Clicking_the_model_field_shows_every_fetched_model_and_clicking_one_chooses_it`
already clicks an item with the pointer, and `Fetched_models_show_at_once_typing_narrows_them_and_a_typed_name_is_kept`
already opens the list by a click on 获取列表.

Not verified: a real mouse click on Windows, where the list is a separate popup window. The next Windows round can click
the item with the mouse instead of selecting it through automation.

## Finding 4: the received conversation's input text

By design. There are two texts (UiText.Import.cs), chosen in `ConversationViewModel`:

- an empty received conversation: "在这里提问，开始你自己的会话…" (sharing-import.md 2a point 12: "asking starts a
  conversation of the user's own");
- a received conversation with messages: "在这里提问，在你自己的会话中继续…" (sharing-import.md §5: "Its input box
  says that the question continues in a conversation of the user's own"; requirements §10.7 import 7).

The tester typed at the end of a received root with three questions, so the second text is right. The task text quoted
the first, which belongs to empty received conversations. `ImportUiTests` and `ImportContentUiTests` pin both.

## After main 0.9.14 was merged in (2026-12-12)

For the dispatcher, before this branch merges. Main's last requirements version was v0.81 and its last decision D-066.

- **The merge** (`b955c3a`) of `main` at `787bcbb` (0.9.14, the fix rounds). Three files conflicted. sharing-backup.md 3b:
  point 6 takes main's sentence on coverage cut at the package's last message, and point 7 keeps V6. The requirements'
  history keeps main's v0.60 to v0.81 and adds this branch's entry after them. The reviews index keeps both new rows.
- **Renumbered in the merge commit:** this branch's requirements change, v0.60 on the branch, is **v0.82**: the version
  line, its history entry (which says it was v0.60 on the branch), §10.7 manual backup 2, architecture §16.4, D-067's
  "Where" and this file. Commit `09f4381`'s message still says v0.60. D-067 was free on main and keeps its number.
- **Round 5's Y03 leftovers,** by the owner's answer "go with the recommendations":
  - (a) The Anthropic preset, whose protocol is Messages, is not enabled on a connection that holds an embedding model.
    Its item in the provider picker has the protocol picker's tooltip, in both languages ("This connection holds an
    embedding model, and the Messages protocol has no embeddings. To use Messages, add another connection." /
    "这个连接上有向量模型，而 Messages 协议没有向量接口。要使用 Messages，请添加另一个连接。"). Chosen any other way,
    nothing of it applies and the picker goes back to the address's preset. Typing its address still matches it.
    ask-anywhere.md "The setting" says so (`55cd15c`, a commit of its own); code `cb9f124`.
  - (b) Up, Down and the wheel on a closed provider or protocol picker move to the nearest item that can be chosen, so
    Down from Chat Completions reaches Responses and Up comes back, skipping Messages. Any other way an item that is not
    enabled lands (a typed letter) still goes back after the write, as Y03's follow-up built.
  - Test: `MeaningSearchUiTests.The_protocol_picker_does_not_enable_Messages_while_the_connection_holds_an_embedding_model`
    sends Key.Down and Key.Up and turns the wheel on the real, closed picker, sets Messages on it directly, opens the
    real provider picker to check the Anthropic item (not enabled, the tooltip), and chooses it there. Red before the
    code: Down left the picker on Chat Completions (both cases of the theory).
- **Perf (V12, V13, V14):** `adabd36`. The share tick case and the summary-title case fail past their class now; the
  summary-title comment says the words are kept and the median times the kept words.
- **Perf baseline** (`199827d`): one run of `scripts/perf.sh record`, started at a 1-minute load of 1.88 with no test or
  build running (2.60 at its end). Only the three cases asked for were taken from it, with the reason notes kept and
  extended: "share: tick content on 1,000 conversations" 1,032.9 to 275.77 ms, "summary titles: search 1,000 summaries
  before an answer" 174.65 to 22.91 ms, "spatial layout: 220 roots" 181.82 to 134.28 ms. The other 43 cases keep their
  earlier times: in that run several read 1.3 to 2.4 times slower on paths this branch does not touch, so the run was not
  taken as their baseline.
- **Known, from main:** "conversation: open one answer of 100k" failed its 1 s class in that run (1,024.6 ms; baseline
  764.71 ms of 2026-12-07). Alone, at a load of 2.2 to 2.6, it was 1,019.6 and 1,024.1 ms on main `787bcbb` and 1,006.0
  and 988.5 ms on this branch: the same on both, so not this branch. Not looked into further.
- **Full suite** (`scripts/test.sh full`, 2 shards, on `199827d`, the code as merged): Core 976 passed; Architecture 49
  passed; Infrastructure 2,104 passed, 74 skipped; Desktop shard 0 639 run, 21 skipped, shard 1 917 run, 169 skipped, 0
  failed; the scripts' 32 Python tests OK.
- **Not verified:** the pickers on Windows and in the running app; the Anthropic item's tooltip was checked by test, not
  seen; no look screenshots were drawn for this change.
