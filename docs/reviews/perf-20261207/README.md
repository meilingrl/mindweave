# Measured performance on large data, 2026-12-07

Evolution step D4 with E6 ([evolution.md](../../evolution.md)): measure first on large, realistic shapes, fix the largest
costs with a number before and after, and put the important moments into the performance run (D-051,
[testing.md](../../design/testing.md) "Performance") so a slowdown shows on CI.

## Method

- **Machine.** The development Mac (Apple M5, 10 cores), Release builds, the headless window with real text layout. The
  Mac was shared with other sessions' builds and test runs the whole day (load average 6–34). Every comparison below is
  an A/B run back to back under the same load, and the load is given. Times on a quiet machine are in the baseline
  ([darwin-arm64-apple-m5-10.json](../../../tests/perf-baselines/darwin-arm64-apple-m5-10.json)).
- **Shapes.** Generated with `PerfSeed` (now in `tests/Mindweave.Testing`, shared by the storage and desktop tests):
  - a workspace of 1,000 conversations, a chain of ten branch levels and one conversation with 200 direct branches
    (1,210 sidebar rows), plus 20 more workspaces of 50 conversations;
  - a conversation of 200 turns with 2,500-character answers, stored and opened through the app;
  - answers of 30,000 and 100,000 characters of Markdown;
  - search by meaning over 1,000 conversations of 16,000-character answers: 14,000 parts at 1,024 dimensions, built by
    the app's own index builder with a fake embedding service;
  - the existing storage cases (1,000 conversations, a 200-turn conversation with 20,000-character answers, the deepest
    branch context) and the network layouts of 1,000 dots.
- **Profiling.** No profiler was available, so costs were found by bisecting: the same moment timed with parts of a row
  template or a code path removed.
- **Query plans.** A new audit (`tests/Mindweave.Infrastructure.Tests/Performance/QueryPlanAudit.cs`) records every
  distinct statement the app issued during the Infrastructure test run, then asks SQLite how it would run each one on the
  current schema. The app never runs ANALYZE, so the plans depend on the schema only, not on how much data there is.

## What was measured

| Moment | Size | Time | Load | Class |
| --- | --- | --- | --- | --- |
| Start-up until the sidebar is laid out | 1,210 rows | 5,180 ms | ~12 | Opening (1 s): **far past** |
| Switch to the large workspace | 1,210 rows | 3,773 ms (5,903 at load 18) | ~12 | Opening: **far past** |
| Sidebar reload after a change | 1,210 rows | 53 ms, 44 ms of it on the UI thread | ~12 | Direct (0.1 s) |
| Summary network page, open | 1,000 conversations | 1,704 ms | ~12 | Opening: **past** |
| Open a stored conversation | 60 turns | 2,008 ms | 10–13 | Opening: **past** under load (730 ms quiet, 2026-12-03) |
| Open a stored conversation | 200 turns | 6,026 ms | 10–13 | Opening: **far past** |
| Lay out a 100k answer again at a new width | 100,000 characters | ~200 ms | 17 | Direct: past under load |
| Scroll step in a 100k answer | 100,000 characters | 1.8 ms | 17 | Direct |
| Search by meaning | 14,000 vectors × 1,024 | 139 ms (read 85 ms, decode and compare 54 ms) | 19 | Opening |
| Build the meaning index | 14,000 parts | 76.7 s | 19 | Progress (shown) |

The storage reads (list, load 200 turns, deepest branch context, backup) were already cases and stayed well inside their
classes; the query-plan audit below explains why.

## Where the time went

1. **The sidebar built every row.** The list was a plain `ItemsControl` with a non-virtualizing panel, so start-up, a
   switch of workspace and any page that re-shows the shell built all 1,210 rows' controls on the UI thread. Bisecting
   the row template: the cost is spread over the row's parts (icons, marks, the menu, the rename box), about 1.5–3 ms a
   row under load; a bare text row is ten times cheaper. The summary network page paid it too, as the shell re-laid the
   sidebar. This is health-check finding performance-3.
2. **Every message row built every part.** A question row and an answer row share one template, and each part (the
   answer's text and branch section, reasoning, run activity, approval, citations, attachment notes, errors, quotes,
   taken-back line) was built for every row and only hidden. Opening 200 turns built 400 rows of the full template. This is
   health-check finding C3-1, which waited for this measurement (M-1).

## What was changed

Neither change alters what is drawn; see "Look" below.

| Change | Moment | Before | After | Load |
| --- | --- | --- | --- | --- |
| Sidebar: a virtualizing panel; folded rows are left out of the list instead of hidden | Start-up, 1,210 rows | 5,180 ms | 376 ms | 12 / 9 |
| | Switch to the large workspace | 3,773 ms | 301 ms | 12 / 9 |
| | Reload, UI thread | 44 ms | 10.7 ms | 12 / 9 |
| | Summary network page | 1,704 ms | 257 ms | 12 / 9 |
| Message rows: each optional part is built only when first shown | Open 60 turns | 2,008 ms | 701 ms | 10–13, A/B |
| | Open 200 turns | 6,026 ms | 1,811 ms | 10–13, A/B |

- **Sidebar** (`ConversationListView.axaml`, `ConversationListViewModel.VisibleRows`). A virtualizing panel misjudges the
  scroll length when rows inside it are hidden, so the rows a fold hides are no longer in the panel's list at all;
  `VisibleRows` follows `Items` and the folds in place, so a fold or a reload moves rows rather than rebuilding them. The
  reload's reorder now looks rows up by id instead of scanning the list twice per moved row.
- **Message rows** (`ConversationView.axaml`). Each optional part is a `ContentControl` whose template is built the first
  time it is shown, with clipping off so the part draws and reports scrolling exactly as before (with the default clip the
  floating branch action stopped following a scroll; a test caught it). Measured step by step: making the answer part
  lazy took 60 turns from 2,008 to 1,101 ms; the other parts took it to 701 ms.

**Keyboard in the sidebar.** The health check warned that a virtualized sidebar changes keyboard handling, and it does:
a virtualizing panel's Tab stops at the last row built, its child order stops matching the rows once it scrolls, and it
moves the focus on the arrow keys. `SidebarKeyboardTests` pins the old behaviour, checked against the old list on
80 rows: Tab and Shift+Tab walk every row in order, scrolling each into view, then leave the list for the same controls
as before; the arrows, Home and End move nothing. One difference remains: Page Down and Page Up scroll a page as before,
but the panel lets go of a focused row scrolled out of view, so the focus moves to the nearest row in view instead of
staying on the row scrolled away.

**On a quiet machine** (`scripts/perf.sh record`, 2026-12-07, cases one at a time): start-up with 1,210 rows 108 ms,
a switch to that workspace 49 ms, a reload 1.2 ms on the UI thread, the summary network page 111 ms; opening 60 turns
316 ms (the baseline was 730 ms), opening 200 turns 950 ms; search by meaning 52 ms.

Two moments are past their class even when quiet, and are not changed here:

- a 100k answer laid out again at a new width: 127 ms against the 0.1 s of a direct reaction;
- the render steps after opening 200 turns: 116 ms at the 95th percentile, against 39 ms after 60 turns, so each step
  grows with the length of the conversation.

Both cases are recorded and compared with the baseline like the others, but report their class rather than fail
(`AnswerRenderPerformanceTests.Known`), until they are worked on.

## The open performance rows of the health check

[low-triage.md](../claude-auto-health-20261112/low-triage.md) rows performance-3, -4, -5, -7 and -9. The numbers for
-4, -7 and -9 come from `HealthRowMeasurements` (`MINDWEAVE_PERF_ROWS=1`), at load ~12.

| Row | Outcome | Numbers | Recommendation |
| --- | --- | --- | --- |
| performance-3, the sidebar builds every row | **Fixed** here | 1,210 rows: start-up 5,180 → 376 ms, switch 3,773 → 301 ms, reload on the UI thread 44 → 10.7 ms | The one keyboard difference above (Page Up/Down) is the owner's to accept |
| performance-4, the list reads whole first questions | **Fixed** by the maintainability line (`7859412`, in `main` by 0.8.15): the list reads the first 1,000 characters | 1,000 conversations opening with 30,000-character questions (87 MB): the list 259 ms and 58 MB allocated per call; the first questions alone 215 ms / 57 MB whole, 124 ms / 2 MB cut | Nothing more: what is left is SQLite reading the long rows' pages, off the UI thread, in an extreme shape; storing the excerpt apart would be a migration for about 0.1 s |
| performance-5, page reloads read twice; hidden pages reload | **Fixed** before this round, except duplicates in the back history | The page hands its loaded messages to the context estimate (one read per reload), and a page off screen reads nothing until shown again. A shown 200-turn page reloads 47 ms after a change (quiet) | Leave the duplicates: going back to A, B, A, B is the history the user made; they hold memory only (at most 50 per section) and no longer read |
| performance-7, a delete's backup copies the whole database; never pruned | **Not worth changing** | A verified copy of an 87 MB database: 259 ms (73 ms for the storage case's database, quiet); about 3 ms a MB, so about 3 s at 1 GB | Keep: never pruning is a decision (D-005, the round-4 review), and the storage page shows the total. If the owner wants a cap, it is a setting of how many delete backups to keep |
| performance-9, checkpoints rewrite the whole answer | **Not worth changing** | Checkpoints already write only the blocks that changed. 600 checkpoints of a 100,000-character answer (ten minutes): 772 ms of the writer in all, about 1 ms each at the end, the longest 16 ms; 81 MB through the WAL, which stays at about 4 MB | Leave: append-only text would be a storage change (a migration) to save about 1 ms a second |

## Query-plan audit

[query-plans.txt](query-plans.txt): 388 statements, 54 of which read a growing table in full. None is on a common moment:
opening and listing conversations, asking, branch context, reading and search by meaning all go through indexes. The full
scans are on rare or background paths:

- start-up recovery of unfinished messages and run steps (`state IN ('pending','streaming')`);
- the meaning-index builder's pending and count queries, and dropping vectors of another model;
- recaps (a scan of quote blocks), the diagnostics request list, diagnostics facts and statistics;
- the resources a delete takes (`resource.conversation_id` has no index);
- summary links of a node (`node_a = $n OR node_b = $n`);
- migrations and the import of a manual backup.

One foreign key has no index on its child column: `model_config.connection_id → service_connection`, a table of a few
rows. An index is a migration, which the owner decides; none of these is worth one now. If the delete of a large
conversation with many attachments or the summary links of a large network become slow, the indexes to add are
`resource(conversation_id)` and `summary_link(node_b)`.

## Look

Every gallery picture (`Category=Gallery`, 1,197 of them) was drawn before and after the two changes, one run after the
other, and compared pixel by pixel. 981 are identical. Of the 216 that differ, each difference was located and the
conversation and sidebar ones were looked at:

- **What changes from run to run** (most of them): times shown to the minute, database sizes and file paths on the
  storage, diagnostics and reset pages, the usage statistics, a pulsing dot and the spinners' phase. The same code drawn
  twice differs the same way (3 of 55 pictures in a partial second run).
- **Two shots that do not wait for the sidebar** (`failure-1-answer`, `connections-5-answer`, all four looks): in the
  "after" run the picture was taken before the sidebar's first read had come back, so it shows no rows and no
  "Conversations" heading (the heading shows only once the list has rows). The tests wait for the answer, not the list.
- **Antialiasing**: a few pixels at rounded corners change by 1–3 levels of 255.

Nothing in the message rows or the sidebar rows is drawn differently. The "before" run missed three fold pictures
(`fold-4`, `-5`, `-6`): that gallery test, already written for the new list, failed against the old one.

## The cases added to the performance run

| Case | Class |
| --- | --- |
| start-up: 1,000 conversations | Opening |
| sidebar: switch to 1,000 conversations | Opening |
| sidebar: reload 1,000 conversations, UI thread | Direct |
| network: open the page of 1,000 conversations | Opening |
| conversation: open 200 turns | Opening |
| conversation: render step after opening 200 turns | Direct |
| answer: new width at 100k | Direct |
| answer: scroll step at 100k | Direct |
| search by meaning: 1,000 long conversations at 1,024 dimensions | Opening |

Each has a smoke run on every test pass that keeps its seed and its measured path working without timing them. Their
baselines on the development Mac were recorded on a quiet machine. In that run three existing cases measured slower
for reasons outside this round, and their baselines were left as they were, so the comparison still flags them:
`storage: list 1,000 conversations` (33 → 44 ms on two reruns; the list query gained the taken-back conditions, D-061),
`stream: parse at 100k` (1.6 → 4.0 ms; Markdown parsing changed with the charts) and `network: load 1,000 conversations`
(229 ms in the record, 96 ms on two reruns: a noisy moment). Other existing cases that measured slower but within 25%
also kept their earlier times.

## Not measured

- Context assembly for trees deeper than the storage case's chain, and writes (append, finish) on a full database: the
  storage cases cover the deepest branch context and the reads, and the audit found the writes indexed, but no write was
  timed at size.
- Real Windows hardware: every number here is from the Mac.
- Search by meaning could be made cheaper (decoding without allocating, a vector dot product); at 139 ms under load it is
  well inside its class and was left alone.
