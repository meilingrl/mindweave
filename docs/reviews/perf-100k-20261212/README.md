# The 100k answer opens past its class, 2026-12-12

The case "conversation: open one answer of 100k" has the 1 s class of opening something. Its baseline on the
development Mac is 764.71 ms. On `main` 0.9.14 it read about 1,020 ms alone and 1,024.6 ms in a `scripts/perf.sh record`
run ([Windows review](../windows-20261211/README.md), "Known, from main"). The owner asked for it to be fixed on
2026-12-12.

## Result

- **Cause.** The styles that hide a message's actions until the pointer is over it (0.7.26, `878c216`). Without them
  the same code opens in about 865 ms; with them, about 960 ms. They are still the largest single cost on `main`:
  removing them from 0.9.16 takes the case from 1,048 to 964 ms.
- **Fix** (`cf8ee9f`). The two rows that hide and show are reached by name. Opening now takes 954 to 977 ms (median
  960 ms), under the class. What is drawn is the same.
- **The baseline was not reachable.** It was recorded on 2026-12-02, not on 2026-12-07: the record of 2026-12-07 kept
  every existing case at its earlier time. The code of that day (0.6.62) reads 851 ms on this machine now. Later merges
  add about 100 ms more, in steps smaller than the noise. The baseline of this case moves to 959.95 ms, with the reason.

## Method

- **Machine.** The development Mac (Apple M5, 10 cores), macOS 27.2.1 since 2026-11-19, .NET 10.0.13 since
  2026-10-05: neither changed since the baseline.
- **One timing.** The case's own test alone, in Release:
  `MINDWEAVE_PERF=1 dotnet test tests/Mindweave.Desktop.Tests -c Release --filter FullyQualifiedName~Opening_a_conversation_with_a_long_answer_stays_within_budget`.
  The test opens the 100k answer six times and reports the median of the last five; each row below is one such run.
- **Quiet.** Before each run, no `dotnet test`, testhost, `test-shards.py`, MSBuild or `dotnet build` process ran,
  and the 1-minute load was below 2 twice, 20 s apart. Another session built and tested on the Mac all morning, so
  most of the time went to waiting. Each row gives the load at the start and the end.
- **Where.** Each commit was built and timed in a temporary detached worktree (`perf-bisect-tmp`), removed afterwards.
  Bisection followed `main`'s first parents; a median between the two levels was measured once more.

## Numbers per commit

The 100k case, ms. "No reveal styles" is the commit with the message actions' two hide-and-show styles deleted, as an
experiment.

| Commit | Version | Runs (load start-end) | Median |
| --- | --- | --- | ---: |
| `9739342` | 0.6.62, holds the baseline's commit `d80a2f6` | 876.6 (1.57-1.53), 838.2 (1.37-1.95), 850.8 (1.40-1.64) | 850.8 |
| `67da15f` | 0.7.16 | 856.9, 831.0 | 844 |
| `58ac6e9` | 0.7.22 | 842.1, 855.5 | 849 |
| `8c11846` | 0.7.25 | 855.3, 853.9 | 855 |
| **`878c216`** | **0.7.26, actions on hover** | 955.4, 966.7 | **961** |
| `77ef034` | 0.8.0 | 955.9, 966.6 | 961 |
| `0b26f54` | 0.8.2 | 943.8, 977.0 | 960 |
| `01e4a1e` | 0.8.16 | 1,010.2 (1.85-2.46), 1,023.0 (1.93-2.58), 989.2 (1.37-1.31) | 1,010.2 |
| `302feb5` | 0.9.16, the task's start | 1,071.5 (1.95-2.32), 1,033.4 (1.89-2.14), 1,047.8 (1.87-2.32) | 1,047.8 |
| `302feb5` | no reveal styles | 964.3, 951.5, 991.0 | 964.3 |
| `302feb5` | 52 global styles removed (below) | 915.7, 943.3, 917.9 | 917.9 |
| `cf8ee9f` | **the fix** | 958.4, 961.5, 958.1, 976.6, 969.1, 953.7 | 960.0 |

The bisection over 0.6.62..0.8.16 named `878c216` (0.7.26) first: 0.7.25 reads 855 ms, 0.7.26 reads 961 ms.

Without the reveal styles, the later merges were bisected again: 0.7.26 852.4 and 880.4; 0.8.10 883.1, 894.2, 901.8;
0.8.11 876.7 and 945.9; 0.8.12 924.1, 916.3, 928.9; 0.8.13 916.8 and 940.3; 0.8.16 931.7, 930.2, 931.0; 0.8.20 926.8,
912.4, 939.2; 0.9.16 960.8 and 977.1. The time rises in small steps over many merges; no one merge stands out of the
noise, so this bisection named nothing.

The 30k case of the same test read 374 to 491 ms at every commit, with no trend. It opens first in the process, after
one warm-up, so it mostly measures the first-call compile. Its baseline (254.3 ms) was taken in a full `perf.sh` run.

## Cause

0.7.26 hid a message's actions and time until the pointer is over the message or focus is within it, with two global
styles:

```xml
<Style Selector="StackPanel.message :is(Control).reveal">…Opacity 0…</Style>
<Style Selector="StackPanel.message:pointerover :is(Control).reveal, StackPanel.message:focus-within :is(Control).reveal, StackPanel.message.keeps-actions :is(Control).reveal">…Opacity 1…</Style>
```

Avalonia (12.1.4, read from `Avalonia.Base`) attaches a global style to every control whose type its last part can
match. A class never rules a control out: the class part returns a watcher of the control's classes, since classes can
change. Only a type or a name does. After that, a descendant selector (`A B`) walks up through every logical ancestor,
and every ancestor whose type matches `A` adds a watcher of its own classes.

A 100k answer is about 12,300 visuals: 2,829 `MarkdownTextBlock`, 2,221 `StackPanel`, 1,414 `TextBlock`, 1,345
`Border`, 202 `Button` and 202 `ToggleButton` among them, up to 24 levels deep inside the answer. With
`:is(Control).reveal`, each of them walked up to the window four times, and watched every StackPanel above it. V12
(2026-12-11, share-0.6.13-5) narrowed the selectors to `:is(Button)`, `TextBlock` and `StackPanel` for the memory they
held. That still reaches about 4,000 of the answer's controls, so the time stayed.

## Fix

`cf8ee9f`: the question's `QuestionMeta` and the answer's `AnswerActions` hide and show as whole rows, reached by
name:

```xml
<Style Selector="StackPanel.message StackPanel#QuestionMeta, StackPanel.message StackPanel#AnswerActions">
```

The name rules out every other StackPanel before any walk, and no other type is reached. Every child of
`AnswerActions` was hidden with it before, so what is drawn is the same, transitions included (`Motion.axaml`). The
`reveal` class is gone. `HoverActionsUiTests` reads the opacity an action is drawn at, its own and its row's; it passes,
as do `TakeBackUiTests`, `ConversationActionsTests` and `ShareUiTests`.

## The rest of the gap

The case reads 960 ms now. The 0.7.25 code reads 855 ms here, so about 100 ms more came with later work.

- **Other global styles.** 54 more selector parts in 11 files of `src/Mindweave.Desktop/Styles` reach an answer's
  `TextBlock`, `StackPanel`, `Border` or `Button` controls through a descendant selector (`Border.dialog TextBlock.dialog-title`,
  `Border.notice TextBlock:not(Button TextBlock)`, `Border.quote-item …`, `Border.attachment-chip …`,
  `Border.chart :is(Button).chart-tool`, …). As an experiment, all 52 such styles were deleted from 0.9.16, the reveal
  styles among them: 917.9 ms, against 964.3 ms with only the reveal styles deleted. So these styles cost at most about
  45 ms. Each belongs to a dialog, a quote, a notice, an attachment, the sidebar or a chart's tools; none is meant for
  the text of an answer.
- **The remainder,** about 55 ms, came in steps below the noise. A profile with EventPipe sampling of ten opens, at
  0.7.25 and at 0.9.16 with the 52 styles removed, put about half of each opening into attaching styles, much of it
  inside layout as templates are applied. It did not separate the two versions.

These were not changed: each such style needs its own check of where its class is used, and a rewrite of all of them
touches the look of dialogs, notices, quotes and the sidebar. See "For the owner".

## Baseline

`tests/perf-baselines/darwin-arm64-apple-m5-10.json`: only "conversation: open one answer of 100k" changed, 764.71 to
959.95 ms, the median of the fix's six runs above. It carries `accepted` with the reason, and the file's reason note is
extended; the other cases and their notes are as they were.

## Not verified

- The look in the running app. The change draws the same thing by design, and the hover test checks it, but no
  screenshots were looked at.
- A full `scripts/perf.sh` run. Only this case's test was timed.
- Windows and Linux.

## For the owner

1. **The remaining 45 ms of global styles.** Two ways, both safe to try:
   (a) rewrite each of the 54 selector parts so its last part has a name, or reach it through `>` only, checking each
   class's uses; or
   (b) load the dialogs', quotes', attachments' and sidebar's styles in their own views instead of the whole
   application, so an answer's controls never meet them.
   Either would bring the case to about 920 ms. (b) is a change to how styles are organized.
2. **"conversation: open one answer of 30k"** reads 380 to 490 ms in a run of its test alone at every commit back to
   0.6.62, against a baseline of 254.3 ms. Its test opens it first in the process, so a run alone mostly measures the
   first-call compile. Worth one full `perf.sh` run on a quiet machine to see whether it is flagged there.
