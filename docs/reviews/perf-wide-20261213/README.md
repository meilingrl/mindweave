# Many Desktop cases read slower than their baselines, 2026-12-13

On `main` 0.9.21 a full `scripts/perf.sh` run read many Desktop cases 1.2 to 3.6 times their baseline on the
development Mac, and "conversation: open 200 turns" failed its 1 s class ([perf-100k](../perf-100k-20261212/README.md),
"For the owner" item 5). The owner asked on 2026-12-13 why, and to fix what the code caused.

## Result

- **The machine's share is about 0.** Timed today at the commit of their baseline, the cases read their baselines:
  "show 100k" 688 and 682 ms against 677, "open one answer of 30k" 254 and 254 against 254, "open 200 turns" 913 and
  907 against 950. The Mac is not slower than when the baselines were recorded. No baseline was recorded again.
- **Half of the scatter was the harness.** The runtime optimizes a method only once no new code has been compiled for
  100 ms. A case that keeps compiling new code measured unoptimized code, unless a test that ran before it in xUnit's
  random order had warmed the same paths. The workspace cases read 1.5 to 3 times slower in one run than in the next.
  `scripts/perf.sh` now sets `DOTNET_TC_CallCountingDelayMs=0` (commit `54042ec`).
- **The code cause is the global styles.** Every style in the application's style files is tried on every control of
  its type in every window. An answer of 100k holds about 2,800 text blocks, 2,200 stack panels and 1,300 borders, so
  the styles of the sidebar, the dialogs, the pages, the settings and the workspace switcher were tried about 140,000
  times on each 100k answer, and allocated about 30 MB more than on 2026-12-02. They grew merge by merge; no single
  merge is the cause.
- **The fix** (commits `442eb6d`, and `ca4e384` for the tests). 201 of the 308 styles of those area files moved to `Styles/Scoped/`, which only the
  views that use them include. All 1,471 screenshots of the UI tests are the same to the pixel. Every Desktop case is now at its baseline or under it, most by 20 to 35%: "show 100k" 618 to 632 ms, "open 200
  turns" 610 to 702 ms, "open one answer of 100k" 780 to 818 ms.
- **One step was the harness again.** 0.9.6 (`82ba92d`) made the test harness close the windows it showed. That alone
  added about 250 ms to "open 200 turns" and 13 ms to its render step. It is a change in how the cases measure, not in
  the product.
- **One Infrastructure case was code too.** "storage: list 1,000 conversations" read 48 to 54 ms against 32.6 since
  0.7.25 (`8c11846`, take back and edit): finding each conversation's first question sorted all its questions. It
  reads 34 to 35 ms after commit `58e3e83`.

## Method

- **Machine.** The development Mac (Apple M5, 4 performance and 6 efficiency cores), macOS 27.2, .NET 10.0.13.
- **One timing.** The Desktop `Performance` category in Release, one test at a time, as `scripts/perf.sh` runs it:
  `MINDWEAVE_PERF=1 dotnet test tests/Mindweave.Desktop.Tests -c Release --filter Category=Performance -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`.
  Each cell below is one such run. "Delay 0" adds `DOTNET_TC_CallCountingDelayMs=0`.
- **Quiet.** Before each build and each run, no `dotnet test`, testhost, `test-shards.py`, MSBuild or `dotnet build`
  process ran, and the 1-minute load was below 2 twice, 20 s apart. The Mac's own apps keep about 1.3 cores busy; the
  load rose to about 2 to 3 during the runs.
- **Where.** Each commit was built and timed in a temporary detached worktree (`perf-bisect-*`), removed afterwards.

## Per case

Times in ms. "At the baseline commit" is today's run of the commit that recorded the baseline, with delay 0 (the 12-03
commit with the default harness). "`main`, default" are the two full `perf.sh record` runs of 2026-12-13 on the perf-100k
branch (`5bb0dd9`, 0.9.20 with that fix). "`main`, delay 0" are five runs of 0.9.21; the last two carry a report of collections in "show". "After the
fix" are three runs of this branch with delay 0.

| Case | Baseline (commit, date) | At the baseline commit | `main`, default | `main`, delay 0 | After the fix |
| --- | ---: | ---: | ---: | ---: | ---: |
| answer: new width at 100k | 127 (096251c, 12-07) | 146 / 135 | 127 / 125 | 124 / 128 / 126 / 127 / 127 | 121 / 119 / 121 |
| answer: scroll step at 100k | 0.9 (2911ca9, 12-10) | – | 0.8 / 0.8 | 0.8 / 0.7 / 0.7 / 0.7 / 0.7 | 0.8 / 0.7 / 0.7 |
| answer: show 100k | 677 (d80a2f6, 12-02) | 688 / 682 | 888 / 875 | 824 / 913 / 886 / 907 / 893 | 632 / 623 / 618 |
| answer: show 30k | 211 (d80a2f6, 12-02) | 222 / 216 | 268 / 278 | 233 / 298 / 304 / 284 / 271 | 197 / 176 / 176 |
| conversation: open 200 turns | 950 (096251c, 12-07) | 913 / 907 | 1208 / 1147 | 1136 / 1096 / 1118 / 1153 / 1148 | 610 / 696 / 702 |
| conversation: open 60 turns | 316 (096251c, 12-07) | 354 / 340 | 387 / 389 | 400 / 355 / 357 / 354 / 400 | 181 / 263 / 246 |
| conversation: open one answer of 100k | 960 (6431cc4, 12-12) | – | 1113 / 1098 | 1040 / 1113 / 1139 / 1102 / 1045 | 780 / 818 / 816 |
| conversation: open one answer of 30k | 254 (d80a2f6, 12-02) | 254 / 254 | 359 / 361 | 340 / 347 / 356 / 328 / 315 | 251 / 245 / 273 |
| conversation: render step after opening 200 turns | 116 (096251c, 12-07) | 120 / 120 | – | – | 74 / 76 / 75 |
| conversation: render step after opening 60 turns | 33 (3d08f5b, 12-03) | 29 / 29 | 50 / 37 | 48 / 43 / 50 / 45 / 42 | 29 / 27 / 33 |
| diagnostics: open on 14 heavy days | 552 (285e97f, 12-10) | – | 529 / 537 | 550 / 503 / 487 / 464 / 480 | 377 / 406 / 406 |
| diagnostics: show all of 14 heavy days | 463 (285e97f, 12-10) | – | 411 / 407 | 679 / 428 / 413 / 447 / 453 | 335 / 337 / 338 |
| network: load 1,000 conversations | 95 (d80a2f6, 12-02) | 78 / 73 | 73 / 93 | 80 / 71 / 71 / 80 / 81 | 71 / 81 / 81 |
| network: open the page of 1,000 conversations | 111 (096251c, 12-07) | 138 / 98 | 249 / 265 | 78 / 93 / 89 / 78 / 90 | 72 / 68 / 70 |
| share: open the dialog on 1,000 conversations | 823 (d8af6b2, 12-09) | – | 733 / 707 | 812 / 731 / 744 / 777 / 622 | 535 / 624 / 626 |
| share: tick content on 1,000 conversations | 276 (199827d, 12-12) | – | 277 / 274 | 274 / 273 / 272 / 274 / 275 | 269 / 266 / 264 |
| sidebar: reload 1,000 conversations, UI thread | 1.2 (096251c, 12-07) | 1.2 / 1.8 | 3.8 / 4.2 | 1.1 / 2.8 / 2.9 / 1.7 / 2.9 | 1.1 / 0.9 / 0.9 |
| sidebar: switch to 1,000 conversations | 49 (096251c, 12-07) | 83 / 43 | 121 / 121 | 38 / 43 / 43 / 38 / 44 | 36 / 36 / 36 |
| spatial layout: 1,000 sessions without branches | 70 (d80a2f6, 12-02) | 64 / 74 | 80 / 69 | 72 / 75 / 72 / 72 / 71 | 77 / 70 / 74 |
| spatial layout: 220 roots | 134 (199827d, 12-12) | – | 144 / 148 | 131 / 129 / 129 / 130 / 131 | 129 / 130 / 130 |
| spatial layout: one binary tree | 85 (d80a2f6, 12-02) | 88 / 84 | 83 / 85 | 90 / 85 / 83 / 87 / 92 | 81 / 93 / 85 |
| spatial layout: one session with 1,000 branches | 94 (096251c, 12-07) | 92 / 93 | 86 / 87 | 91 / 87 / 86 / 92 / 90 | 82 / 88 / 90 |
| spatial layout: two sessions with 500 branches each | 191 (c50cc03, 12-11) | – | 189 / 175 | 189 / 186 / 185 / 193 / 189 | 171 / 189 / 189 |
| start-up: 1,000 conversations | 108 (096251c, 12-07) | 157 / 112 | 175 / 182 | 82 / 78 / 79 / 77 / 78 | 72 / 72 / 72 |
| stream in the app: chunk at 100k | 8.9 (d80a2f6, 12-02) | 9.7 / 9.1 | 8.8 / 10.1 | 9.5 / 9.1 / 9.9 / 6.8 / 7.3 | 6.9 / 8.5 / 7.5 |
| stream in the app: chunk at 30k | 4.0 (096251c, 12-07) | 4.9 / 4.3 | 8.0 / 8.9 | 9.0 / 5.5 / 8.2 / 10.3 / 4.7 | 4.3 / 3.6 / 4.5 |
| stream: apply and lay out at 100k | 1.2 (096251c, 12-07) | 1.9 / 1.4 | 1.0 / 1.2 | 1.2 / 1.6 / 1.3 / 1.3 / 1.4 | 1.2 / 1.1 / 1.2 |
| stream: apply and lay out at 10k | 0.3 (d80a2f6, 12-02) | 0.4 / 0.3 | 0.4 / 0.4 | 0.3 / 0.4 / 0.4 / 0.3 / 0.3 | 0.3 / 0.3 / 0.3 |
| stream: apply and lay out at 30k | 0.3 (d80a2f6, 12-02) | 0.3 / 0.3 | 0.4 / 0.4 | 0.3 / 0.3 / 0.3 / 0.3 / 0.3 | 0.3 / 0.3 / 0.3 |
| stream: apply and lay out at 60k | 0.6 (d80a2f6, 12-02) | 0.6 / 0.7 | 0.7 / 0.8 | 0.6 / 0.6 / 0.7 / 0.6 / 0.7 | 0.8 / 0.7 / 0.7 |
| stream: parse at 100k | 1.6 (d80a2f6, 12-02) | 1.6 / 1.5 | 1.5 / 1.5 | 1.3 / 1.3 / 1.3 / 1.4 / 1.3 | 1.4 / 1.3 / 1.3 |
| stream: parse at 10k | 0.1 (096251c, 12-07) | 0.5 / 0.5 | 0.1 / 0.1 | 0.1 / 0.1 / 0.1 / 0.1 / 0.1 | 0.1 / 0.1 / 0.1 |
| stream: parse at 30k | 0.3 (096251c, 12-07) | 1.1 / 1.0 | 0.4 / 0.4 | 0.3 / 0.3 / 0.3 / 0.3 / 0.3 | 0.3 / 0.3 / 0.3 |
| stream: parse at 60k | 0.8 (096251c, 12-07) | 2.5 / 2.4 | 0.8 / 0.9 | 0.7 / 0.7 / 0.7 / 0.7 / 0.7 | 0.7 / 0.7 / 0.7 |
| timeline layout: 1,000 dots | 1.2 (096251c, 12-07) | 1.8 / 1.1 | 1.7 / 0.3 | 0.3 / 1.7 / 7.4 / 0.3 / 0.6 | 0.3 / 0.3 / 0.3 |

Not in the table: the Infrastructure cases (storage, statistics, search by meaning, manual backup, summary titles).
Only "storage: list 1,000 conversations" read slower than its baseline; it has its own section below.

## The harness: when code is optimized

.NET compiles a method first without optimization. It optimizes it after 30 calls, but only once no new method has
been compiled for 100 ms (`TC_CallCountingDelayMs`). A case that opens a page compiles new code all the time, so its
methods stay unoptimized through the measured runs, unless an earlier test in the same process ran the same paths.
xUnit v3 runs the tests in a new random order each time.

The workspace test alone, five runs, against the same test after the diagnostics test, and alone with the runtime's
settings changed (ms):

| Setting | Start-up | Switch | Reload, UI thread | Network page | Share dialog |
| --- | ---: | ---: | ---: | ---: | ---: |
| Default, alone (×5) | 178–183 | 114–124 | 4.1–4.2 | 260–322 | 693–701 |
| Default, after the diagnostics test (×2) | 76–79 | 38–43 | 2.1–2.2 | 84–85 | 666–667 |
| `TieredCompilation=0` (×2) | 79–82 | 43–44 | 1.3 | 91–93 | 896–903 |
| `TC_CallCountingDelayMs=0` (×2) | 78–81 | 42–43 | 3.3 | 89–90 | 719–728 |
| `TieredPGO=0` (×2) | 142–144 | 54–55 | 2.6 | 141–158 | 803–808 |

Turning tiering off makes the share dialog slower, because it loses profile-guided optimization. A zero delay keeps
it and makes the order not matter. Code that runs once per moment still needs 30 moments: the sidebar reload ran 4,
so it now warms up with 30 reloads.

The 2026-12-02 commit with delay 0 reads its own baselines, so the baselines stay valid under the new setting.

## The code: global styles

### Why they cost

Avalonia 12.1.4 rules a style out for a control only when the type in the selector's last part differs from the
control's, or the part names the control. Otherwise it attaches an activator that watches the control's classes, and
keeps an instance of the style for the control, whether or not the style ever applies. `MarkdownTextBlock` derives
from `SelectableTextBlock` without its own style key, so `TextBlock` styles do not reach it, but the answer's own
text blocks, stack panels, borders and buttons meet every style that ends on those types.

Counted from the style files, the tries on one 100k answer:

| File | Tries on `main` | After the fix |
| --- | ---: | ---: |
| Controls | 57,890 | 57,890 |
| Sidebar | 38,414 | 7,331 |
| Pages | 37,086 | 0 |
| Dialogs | 30,018 | 1,345 |
| Conversation | 29,609 | 29,609 |
| Settings | 19,520 | 2,961 |
| Runs | 17,700 | 17,700 |
| WorkspaceSwitcher | 16,754 | 202 |
| Attachments | 13,051 | 10,361 |
| Connections | 10,700 | 3,030 |
| Quotes | 10,095 | 10,095 |
| Charts, Motion | 3,094 | 3,094 |
| **All** | **about 284,000** | **about 144,000** |

With the collections counted in "show 100k" (two runs each): `main` allocates about 369 MB per show, 206 MB of it while
building, and spends about 265 ms in collections; the 2026-12-02 commit allocates about 335 MB, 176 MB while building,
and spends about 243 ms.

### What it costs: the area styles left out

As an experiment, `main` without the area style files in `App.axaml` (the sidebar's, the dialogs', the pages', the
settings', the workspace switcher's, the attachments', the quotes', the runs', the connections' and the charts'), two
runs with delay 0. Much is drawn wrongly then; the times only show the cost:

| Case | Without the area styles | `main` |
| --- | ---: | ---: |
| answer: show 100k | 466 / 565 | 824–913 |
| conversation: open 200 turns | 500 / 629 | 1,096–1,153 |
| conversation: open one answer of 100k | 667 / 709 | 1,040–1,139 |
| conversation: open one answer of 30k | 199 / 213 | 315–356 |
| diagnostics: open on 14 heavy days | 202 / 224 | 464–550 |
| share: open the dialog on 1,000 conversations | 311 / 458 | 622–812 |
| start-up: 1,000 conversations | 54 / 55 | 77–82 |

The perf-100k review measured about 45 ms here because it removed only the 52 selectors that walked up from an
answer's part. A style that names only a class is still tried on every control of its type.

### The merges

`main`'s first parents, the cases that grew, with delay 0, two runs each:

| Commit | Version | show 100k | open 200 turns | open 1 answer of 30k | render step, 60 turns |
| --- | --- | ---: | ---: | ---: | ---: |
| `d80a2f6` | 12-02 | 688 / 682 | – | 254 / 254 | – |
| `67da15f` | 0.7.16 | 741 / 744 | – | 272 / 269 | 37 / 40 |
| `096251c` | 12-07, 0.8.16 | 774 / 764 | 913 / 907 | 338 / 353 | 33 / 33 |
| `2e13b8f` | 0.8.18 | 996 / 845 | 1,018 / 889 | 413 / 338 | 53 / 43 |
| `018dab4` | 0.8.19 | 844 / 879 | 988 / 1,048 | 386 / 438 | 33 / 41 |
| `0bb7a90` | 0.9.0 | 738 / 762 | 952 / 963 | 302 / 368 | 34 / 32 |
| `dce4dca` | 0.9.1 | 918 / 857 | 950 / 914 | 320 / 313 | 34 / 33 |
| `928fb01` | 0.9.5 | 857 / 795 | 961 / 937 | 341 / 325 | 34 / 32 |
| `82ba92d` | 0.9.6 | 840 / 860 | 1,221 / 1,195 | 405 / 392 | 54 / 40 |
| `787bcbb` | 0.9.14 | 909 / 878 | 1,165 / 1,099 | 340 / 332 | 43 / 43 |
| `d52ad5f` | 0.9.21 | 824–913 | 1,096–1,153 | 315–356 | 42–50 |

Two runs of one commit differ by up to 150 ms, so most steps are inside the noise. What grew steadily is the number of
style alternatives that end on an answer's types:

| Commit | `TextBlock` | `Border` | `StackPanel` | `Button` |
| --- | ---: | ---: | ---: | ---: |
| `d80a2f6`, 12-02 | 66 | 75 | 10 | 52 |
| `878c216`, 0.7.26 | 78 | 86 | 10 | 60 |
| `096251c`, 12-07 | 84 | 89 | 10 | 61 |
| `787bcbb`, 0.9.14 | 89 | 89 | 15 | 61 |
| `d52ad5f`, 0.9.21 | 98 | 89 | 20 | 71 |

The one step outside the noise is 0.9.6 on "open 200 turns" (about +250 ms) and its render step. 0.9.6 changed no
product code: the test harness began closing the windows it showed. `main` with that one line taken out again reads
"open 200 turns" 887 and 900 ms, its render step 30 and 30 ms, "open 60 turns" 271 and 272 ms. Why a closed earlier
window makes a later opening slower was not found; a likely reason is caches that lived as long as the old windows did.
The product keeps its window open, so the harness now measures a colder start than the product sees.

## The fix

### Styles where they are used

A style whose classes appear only in some views moved from the application's file into
`Styles/Scoped/<Area>.axaml`, and each of those views includes that file in its own `Styles`:

- the dialogs' styles in the ten dialog views, the attachment viewer and the three prompts of `RootView`;
- the sidebar's in the sidebar column, the conversation list, the news toasts, the sidebar header, the summary and the
  recovery view;
- the pages' and the settings' in each page and settings view that uses them;
- the workspace switcher's in the sidebar header, the onboarding view, the workspaces page and the quote box;
- three of the attachments' styles in the attachment viewer, and five of the connections' in the two model views.

A style stays in the application when a view of a conversation uses its class (the answer, the question, the composer,
the failure block), when a template in the style files gives it to a part, or when a view model sets it. The quotes'
and the runs' files stay whole; `Charts.axaml` is not touched. `App.axaml` says where a new style goes.

Precedence: a style in a control's own `Styles` wins over the application's. Every moved style was checked against
the application styles that came after it in the old order and could set the same property on the same control. Two
pairs came up, both impossible (a named part, and a check box outside the setting row). Each view includes the scoped
files in the old order.

### Checks

- **Tests.** Six tests built a bare control with a moved class (a dialog, a toast, a segment button) in a bare window
  and expected the application's styles; one listed the home mark's radius under its old file. They now include the
  scoped files as the views do (`ScopedStyles.With`, commit `ca4e384`). One finding while fixing them: styles added to a
  window after its content reach a hidden control only once it is shown. The views declare their includes in XAML
  before their children, so the app is not affected; the motion test now puts the sidebar styles on its toast list,
  as the shell does. `Motion.axaml`, which the app adds last, sets transitions on four selectors, none of them moved,
  so no precedence against it changed.
- **Screenshots.** Every test that draws a screenshot (77 classes and the `Gallery` category) ran on `main` and on this
  branch, with each element's style properties written beside each picture. All 1,471 pictures are the same to the
  pixel (the six of the fold gallery from a second run of `main`, whose first run failed in that test). The properties differ only where the run differs: clock text, animation frames, recycled sidebar rows and
  focus adorners. One real difference was in a test: the passage search's "B" mock-up puts a copy of the summary
  network's details into the window's overlay, outside the page, so it lost the page's styles. The test now brings
  them along, and its properties match `main`.
- **Times.** The table above, "After the fix". The closest to its baseline: "open one answer of 30k" 245 to 273 ms
  against 254, "spatial layout: 1,000 sessions without branches" 70 to 77 ms against 70 (no style is involved).

### Streaming cases

"stream: parse at 100k" read 1.3 ms in every `main` run but 4 to 9 ms in this branch's runs, and 5 to 9 ms on `main`
too when only the answer cases ran. With the collections reported per parse: by then the process holds 300 to 700 MB
from the earlier cases, and every second parse meets a collection of the youngest generation that takes 2 to 17 ms.
The streaming cases now start each chunk with that collection, so it no longer lands in what they measure: the parse
reads 1.3 to 1.4 ms, "stream in the app: chunk at 30k" 3.6 to 4.5 ms (it read 2 to 10). A full collection before
each chunk instead doubled "apply and lay out" at 60k and 100k (1.1 to 2.0 ms), its tree being cold after it.

## The storage list

The first full `scripts/perf.sh` run after the two commits above passed every Desktop case and failed one
Infrastructure case: "storage: list 1,000 conversations" 48.5 ms against 32.6. Timed with delay 0, two runs each
(`StoragePerformanceTests` only):

| Commit | storage: list 1,000 conversations (ms) |
| --- | ---: |
| `d80a2f6` (12-02) | 34 / 34 |
| `991ce96` (0.7.24) | 30.7 |
| `8c11846` (0.7.25, take back and edit, migration v27) | 46.6 |
| `main` `d52ad5f` | 48 / 54 |
| `main`, the first question ordered by `m.seq` only (experiment) | 35 / 33 |
| `main`, the last answer's "still stands" check removed (experiment) | 45 / 47 |
| after the fix (`58e3e83`) | 34 / 35 |

Cause: 0.7.25 made the list show the first question that is not taken back, else the first question. It wrote this as
`ORDER BY m.taken_back_at IS NOT NULL, m.seq LIMIT 1`. SQLite cannot follow the (conversation, order) index for that
order, so for each conversation it sorted all its questions through a temporary b-tree, about 14 ms on the generated
workspace. The query plan shows `USE TEMP B-TREE FOR ORDER BY` only in this form.

Fix: two walks along the index, `coalesce(<first question not taken back>, <first question>)`, each `ORDER BY m.seq
LIMIT 1`. The second runs only when the first finds nothing; a block's text is `NOT NULL`, so the result is the same
question as before. The same lookup in the summary network's long first questions now uses the same expression.
Measured alone on the generated data: the old form 43.6 ms, one walk 29.6 ms, the coalesce 29.4 ms. A `CASE WHEN
EXISTS (…)` form walked twice and read 57.7 ms; it was not kept. The take-back, summary and recap tests pass.

### The full run after the fixes

`scripts/perf.sh` on this branch after the three commits (2026-12-14, 02:42): all 46 cases pass, none flagged. The
highest ratios: "spatial layout: 1,000 sessions without branches" 79.7 ms against 70.3 (1.13; no style or query is
involved, and it read 70 to 77 in the runs above), "stream: apply and lay out at 60k" 0.6 (1.11), "stream in the app:
chunk at 30k" 4.2 against 4.0 (1.07), "storage: list 1,000 conversations" 34.6 against 32.6 (1.06). "show 100k" 624.9
(0.92), "open 200 turns" 696.2 (0.73), "open one answer of 100k" 817.5 (0.85).

## Baselines

None changed. The machine's share is about 0, and the cases measured at their baseline commits match their baselines
with the new setting. The cases that are now much faster keep their older, slower baselines; a later slowdown still
has to pass them.

## For the owner

1. **Styles by view.** This is perf-100k's choice (b), taken here because it is pixel-identical and worth about 300 ms
   on a 100k answer. It is two commits (`442eb6d`, and `ca4e384` for the tests) and can be reverted alone. A new style for one view's classes now
   belongs in `Styles/Scoped/`; `App.axaml` says so.
2. **Memory held across the cases.** By the streaming cases the test process holds 300 to 700 MB, and in "show 100k"
   the heap after a full collection grows by about 130 MB with each answer window shown and closed. Whether the
   product or the test holds the closed windows was not found.
3. **0.9.6's closed windows** make the opening cases measure a colder start (above). The baselines of "open 200
   turns" and its render steps were recorded with windows left open. Nothing was changed.
4. **Not touched:** `Styles/Charts.axaml`, whose fix is the owner's decision.
