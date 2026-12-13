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
- **The rewrite of the other global styles** (`7587d82`, the owner's choice (a), 2026-12-12). Every global selector that
  ended, after a space, on a part an answer holds now drops its ancestor, ends on a name, or reaches its last part
  through `>`. All 1,469 screenshots of the UI tests are the same to the pixel before and after. It brought no time:
  959 ms against 960 ms for the fix alone. The walk up was not the cost; the cost is a style being tried on each of the
  answer's controls at all. See "The rewrite".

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

The owner chose to rewrite them (below).

## The rewrite

`7587d82`, on top of the fix. Every global selector in `src/Mindweave.Desktop/Styles` that ended, after a space, on a part
without a name whose type an answer holds (`TextBlock`, `Border`, `Button`, `StackPanel`, `:is(Button)`, `md|CodeBlock`)
was rewritten: 55 selector alternatives in 11 files, the 54 counted above and `Border.chart md|CodeBlock`. Each class's uses were read first, in the views' XAML and in the C# that builds controls
(`uses.py`, `paths.py` in the scratch folder), and one of three forms was taken:

- **The class alone,** where every use of the class lies inside the ancestor the selector named: `TextBlock.dialog-title`
  for `Border.dialog TextBlock.dialog-title`. The same controls match. Used for the dialog parts (52 uses, all inside
  `Border.dialog`), the share parts, the quote parts, the chip parts, the toast's two lines and `TextBlock.notice-icon`
  (48 uses, all inside a notice).
- **A name,** where the ancestor carries a state: `Button.chip-body:disabled TextBlock#ChipName`,
  `Button.nav:pointerover Border#FoldToggle`, `Button.nav:pointerover Border#RowCheck`.
- **`>` only,** along each way the views hold the part: `Button.branch-mark > Border.branch-mark-bar`,
  `Border.selection-actions > StackPanel > Button.quiet`, `Border.zoom-percent > TextBlock`,
  `Border.row-notice > DockPanel > TextBlock`, the model picker's name, the selection bar's buttons, the new-workspace
  form's button, a narrow workspace row's actions, the price editor's labels. A notice's text, its buttons and the
  colours of its icon go through panels up to three deep, a list of rows, or the failure block (directly or through a
  content control); a settings card's labels through panels up to three deep or a price editor in a list of rows.

Left as they are: 59 alternatives of the same shape whose last part is a type no answer holds (`PathIcon` 38, `MenuItem`
3, `TextBox` 3, `SelectableTextBlock` 2, `Separator` 2, `ComboBoxItem` 2, and one each of `CheckBox`, `ComboBox`,
`Ellipse`, `Image`, `ListBox`, `ListBoxItem`, `UniformGrid`, `WrapPanel`). Several are general by design
(`:is(Button).quiet PathIcon`, `ContextMenu MenuItem`, `Border.card.settings TextBox`); narrowing them would mean listing
every layout, for no time an answer spends. Template selectors (`… /template/ ContentPresenter#PART_ContentPresenter`) end
on a name already.

`StyleSelectorTests` (Architecture) keeps the global styles in this shape: a selector that ends after a space on a part
without a name fails it, unless the part's type is in the list above.

**What is drawn.** The screenshots and the property check below found no difference. Two things change that no screenshot
shows, both in pop-ups. A tooltip or a menu is a logical child of the control it opens from, so the wide selectors reached
into them:

- the close button's tooltip in the sidebar's row notice drew its text at 12.5 px; now at the tooltip's own 12 px, as
  every other tooltip;
- the Copy menu of selectable text inside a notice (a failure block's headline and details, the MCP confirmation's lines)
  drew its shortcut in the primary text colour; now in the menu's own shortcut colour, as every other menu.

Keeping them would mean writing selectors for the accident, so they were not kept.

**Charts.** `Styles/Charts.axaml` never applies: `ChartView` derives from `Border` but its style key is `ChartView`, so
`Border.chart` matches nothing (Avalonia matches a type selector on the exact style key). The property check confirms
it: a drawn chart has no background, border, padding or margin, though the file gives it all four. Its two descendant selectors
were rewritten to `>` and still match nothing, so the chart looks the same. Making them apply would change how charts look.

## Screenshots

- **How.** The UI tests' own screenshots (`Screenshots.Capture` with `MINDWEAVE_SCREENSHOT_DIR`): every test class that
  takes one, plus `Category=Gallery`, 718 tests, at `302feb5` (before the branch) and at `7587d82` (the rewrite), each in
  a temporary detached worktree. For this check only, `Screenshots.Capture` also wrote, beside each picture, 35 style
  properties (colours, sizes, margins, padding, font, wrapping, alignment, opacity, visibility, …) of every visual in the
  window, hidden ones included. Not committed.
- **Pixels.** 1,469 pairs, all identical.
- **Properties.** On every element present in both runs, no style property differs, apart from timing: animations caught
  at different moments (the news badge's pulse, progress bars, tooltips and the workspace menu fading in), rows still
  loading, and `AnswerActions`' own opacity, which the fix moved from its children to the row.
- **For the owner:** 34 pairs, one per kind of view the rewrite touches, in
  `/private/tmp/claude-501/s/103087576930/scratchpad/perf-100k-shots/` as `before-<view>.png` and `after-<view>.png`:
  the answer with its actions, the selection's actions, branch marks, an answer's failure notice, the source notice,
  attachment chips (composer, sent question, refused), quotes (composer, sent, box, panel), charts (drawn, as text), the
  model picker, the erase, backup, share and diagnostics dialogs, two notices, the model form, MCP confirmation, storage
  details, usage prices, the sidebar (row hover, selection bar, row notice, news toast), the workspace switcher and its
  new-workspace form, and the workspaces page (narrow, new). Each pair is identical to the pixel.

## Timing after the rewrite

The 100k case alone, on a quiet machine as before (ms):

| Code | Runs | Median |
| --- | --- | ---: |
| `cf8ee9f`, the fix | 958.4, 961.5, 958.1, 976.6, 969.1, 953.7 | 960.0 |
| `7587d82`, the fix and the rewrite | 935.2, 957.7, 976.8, 960.5 | 959.1 |
| `5bb0dd9`, the same merged with `main` 0.9.20 | 984.5, 976.8, 958.5, 963.6, 960.2, 983.1 | 970.2 |
| `f25aa33`, `main` 0.9.20 without the branch | 1,009.6, 1,003.8, 1,003.8 | 1,003.8 |

The rewrite takes nothing off. Deleting the same styles took about 45 ms off (917.9 against 964.3, above). The difference
is where the cost lies. Avalonia tries a style on a control by its last part first: the type, then the name, then the
classes. A class part always returns a watcher of the control's classes, before any combinator is looked at. So
`TextBlock.dialog-title`, `Border.dialog > StackPanel > TextBlock.dialog-title` and the old
`Border.dialog TextBlock.dialog-title` are all tried on each of the answer's 1,414 text blocks and set up a watcher on
each; only the old form then walked up. The measurement says the walk costs little next to trying the style at all. Only
a name, or a type an answer does not hold, rules a control out before its classes are watched.

**The full run.** `scripts/perf.sh record` ran twice on `5bb0dd9`, each started at a load below 2 with no other build or
test running; a sampler every 10 s saw none during the second run. Both times "conversation: open one answer of 100k" read
1,112.6 and 1,098.0 ms, against 970 ms alone, and "conversation: open 200 turns" failed its 1 s class (1,208.4 and
1,147.4 ms). Many Desktop cases read 1.3 to 2.5 times their baseline in both runs ("answer: show 100k" 875 against 677,
"start-up: 1,000 conversations" 182 against 108, "sidebar: switch to 1,000 conversations" 121 against 49), as the
0.9.13 Windows review found in its own record run. The Desktop performance category alone, twice on `main` 0.9.20 and
twice on the branch, alternating, read the same on both: "answer: show 100k" 842 to 877 ms on all four, the 100k case
1,020 to 1,101 ms, and start-up, the sidebar switch and the network page jumping between about their baseline and about
twice it on both. So these readings come from `main`, not from this branch.

**The 30k case** read 359.4 and 361.0 ms in the two full runs, 348 to 372 ms in the category runs on both `main` and the
branch, and 394 to 477 ms alone. It is slow in the full run too, where other tests run before it in the same process, so
it is not only the first-call compile. Its baseline (254.3 ms) was left as it is.

**Baseline.** No case taken from the full runs: the 100k case read slower there than its accepted 959.95 ms, and its
median alone (970.2 ms with `main` merged) is not below it either. The file is as `6431cc4` left it.

## Baseline

`tests/perf-baselines/darwin-arm64-apple-m5-10.json`: only "conversation: open one answer of 100k" changed, 764.71 to
959.95 ms, the median of the fix's six runs above. It carries `accepted` with the reason, and the file's reason note is
extended; the other cases and their notes are as they were.

## Not verified

- The look in the running app. The UI tests' screenshots and properties are the same before and after; the two pop-ups
  above were read from Avalonia's code, not seen.
- Hover and other states no UI test draws: their selectors were checked against the views' XAML by hand.
- Windows and Linux.

## For the owner

1. **Keep the rewrite or not.** It draws the same, holds fewer watchers on ancestors (the kind that kept memory in
   share-0.6.13-5) and comes with a test, but it brings no time. Dropping it means reverting `7587d82`.
2. **The 45 ms are still there.** Two ways would take them:
   (a) a name at the end of each selector, so an answer's controls are ruled out before their classes are watched; that
   means a name on each part in the views, about a hundred, and one per element where a view repeats a part; or
   (b) load the dialogs', quotes', attachments', notices' and sidebar's styles in their own views instead of the whole
   application, so an answer's controls never meet them. A change to how styles are organized.
3. **The two pop-ups** above changed slightly, by design. Say if either should stay as it was.
4. **Charts.axaml never applies** (above). Making it apply changes how charts look.
5. **The full `perf.sh` run reads many Desktop cases 1.3 to 2.5 times their baseline on `main` as well**, and "open 200
   turns" fails its class there. Not from this branch; not looked into.
