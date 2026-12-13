# The unverified sweep, 2026-12-08 to 2026-12-10

The "Not verified yet" section of `STATUS.md` at `0bb7a90` (0.9.0) went through one sweep on the branch
`task/unverified-sweep`. Every line was split into items that can each be checked alone, and every item was put in one
group by what can show it. Group 1 was done here. Groups 2 to 4 are written as lists for whoever can run them. No file
under `src/` changed.

## Files

| File | What |
| --- | --- |
| [items.md](items.md) | The 156 items, their groups and why, after a second reader challenged every row |
| [results.md](results.md) | Group 1: one row per item, the test, the break made to show the test catches it, the commit |
| [hand-test-mac.md](hand-test-mac.md) | Group 2: 33 checks in real macOS windows |
| [real-services.md](real-services.md) | Group 3: the command or place for each item, its requests and its profile |
| [windows-task.md](windows-task.md) | Group 4, Windows hardware: a mailbox task for the Windows tester, not sent |
| [owner.md](owner.md) | Group 4, the rest: what only you can check or decide |

## Counts

| Group | Items | Outcome |
| --- | --- | --- |
| 1, an automated test on the Mac | 28 | 13 test added, 10 already covered, 5 blocked |
| 2, a real macOS window | 29 | Listed as 33 hand checks; none run |
| 3, a real AI or embedding service | 35 | Listed with commands; none run, as no budget was given; 1 likely met (network-0.6.0-3) |
| 4, only you or Windows/Linux hardware | 64 | 36 in the Windows task (7 likely met), 28 for you (6 likely met); none run |
| All | 156 | 23 with a test (21 of them close their part of a line), 5 blocked, 128 listed for others |

Every test added or named as covering was shown to catch its defect: a break was made in `src/`, the test went red,
and `src/` was restored. Each row of [results.md](results.md) says which break and what went red.

**The five blocked items** need a product change or your leave, which this sweep may not give itself:

- import-0.6.18-7: a crafted file can still set a summary's coverage past the file's messages. The fix is small, in
  `ImportRules.ContentIsSound`, and its test is written in the row.
- passages-0.6.39-1 and -3: real pages and PDFs need your leave to download them and a decision on keeping their text
  in the repository. Found on the way: the PDF extractor keeps line breaks inside a paragraph, so an answer that wraps
  across lines is lost; the fix belongs in `PdfTextExtractor`.
- molecule-2: two explorations of 500 branches took about 23 s on a heavily loaded Mac (about 4.5 s was noted before),
  far past the 1 s class, while one exploration of 1,000 branches is fast; the case comes with a faster layout.
- molecule-3: a busy dot's title lies over its own lines from 5 branches on; a guard needs a layout change whose look
  is yours to judge.

## What can leave "Not verified yet" at the merge

Only what group 1 covers fully. One line leaves whole:

- "Many new-answer hints at once in a very small window, which can lie over the page" (hints-0.5.14-1).

Parts of these lines leave; the rest of each line stays:

| Line | The part that leaves | Item |
| --- | --- | --- |
| Sharing (0.6.13, 0.6.15) | The 1.2 s opening and the unmeasured speed with content; the foot of the page | share-0.6.13-4, -5, -7 |
| Manual backup | A very large package | backup-0.6.26-6 |
| Import | A very large file | import-0.6.18-6 |
| 0.6.10 | A real MCP server stopped during a call | 0.6.10-2 |
| In a real window | English short names on the summary network canvas | bilingual-2 |
| Erase all data | A very large data folder | eraseall-0.6.50-2 |
| Erasing for good | A nearly full disk; large data | erase-0.6.43-3, -4 |
| The diagnostics page | A real log of 14 days | diagnostics-0.6.40-4 |
| The personal note and summary titles | The speed on a large workspace | note-0.6.38-4 |
| Performance (0.8.16) | Page Up and Page Down move the focus to a row in view | perf-0.8.16-3 |
| A summary with branches | The open summary page that does not refresh (closed in 720fdfb); a backup import that joins lines | sumbranches-0.8.11-2, -3 |
| Zoom and text size | Every page at 200 percent in a small window | zoom-0.8.8-3 |
| Search by meaning step 2 | A very large workspace | meaning2-0.8.6-3 |
| The details of a dot | English in a real window | dot-0.7.24-2 |
| Removing keys and the drawing guard | The drawing guard in a real window ("in a real window" stays for removing keys) | keys-0.6.35-5 |
| Upkeep of data and exit | The delete progress bar on data that takes over a second | upkeep-0.6.34-4 |

Two items have a test but stay: places-2 measured the limit its line names (it is real past about 46,000 units across,
and a comb of 24 to 26 conversations reaches it), so the line stays with those numbers; passages-0.6.39-2 guards English
sentence ends, but the hit rate on real English pages has the blocker of passages-0.6.39-1.

If you agree to the likely-met items, these leave too: the six migration and upgrade items in [owner.md](owner.md), then
the whole line "A summary with branches (0.8.11)"; the seven Windows ones in [windows-task.md](windows-task.md)
(cache-0.6.47-3, agent-0.8.18-3, anchors-0.8.15-1 to -3, sweeps-0.8.13-3, nodelayout-0.8.9-2); and network-0.6.0-3.

**Found, to carry into `STATUS.md` at the merge** (known, not failed):

- The share dialog with content ticked on 1,000 conversations is at the edge of the 1 s class or past it under load
  (1.0 to 1.4 s), and the live heap grows by about 21 MB per open and close (about 42 MB with content), so its dots
  seem to be kept after it closes.
- The summary-title search before every answer takes about 180 ms on 1,000 summaries, past the Direct class; about
  three quarters of it splits the same bodies into words again for each request.
- After erasing a 3.5 GB data folder, the next start waits about 2.5 s for the file system's delete.
- Erasing for good rewrites at about 5.5 ms per MB; a 500 MB database takes about 5 s, during which writes wait.

## What is left, and for whom

| Who | What | Where |
| --- | --- | --- |
| You, on this Mac | 33 hand checks, about an hour; about 15 short questions to your model | [hand-test-mac.md](hand-test-mac.md) |
| You | A budget for group 3, and which services; leave to install Firefox, Ollama, LM Studio or llama.cpp | [real-services.md](real-services.md) |
| You | Agree to send the Windows task; then tell Windows Claude to check the mailbox | below |
| Windows tester | 35 checks on one screen | [windows-task.md](windows-task.md) |
| You | 28 items: six likely met to agree, two decisions, daily use, your data, other hardware | [owner.md](owner.md) |
| You | Leave to download real pages and PDFs, and where their text may be kept (passages-0.6.39-1, -3) | [results.md](results.md) |
| A layout task | A faster layout with the two-explorations case (molecule-2); a title kept off its own lines, with the guard (molecule-3), whose look you judge | [results.md](results.md) |
| A small fix task | The summary coverage check in import (import-0.6.18-7); joining a PDF paragraph's lines (passages-0.6.39-3) | [results.md](results.md) |

**Sending the Windows task.** The file holds the message as it will look; the script writes the header itself, so the
first ten lines are left out:

```bash
sed '1,10d' docs/reviews/unverified-20261208/windows-task.md | scripts/mailbox.sh send --kind task --slug unverified-windows --sha 0bb7a900e1557b38ef6fdadcfaccff1615632b7e
```

Before sending, Mac Claude puts a share made on the Mac that holds branches from a code block and from a poem at
`E:\mindweave-unverified\mac-branches.html` (check 35 there). After it, `scripts/mailbox.sh wait <id>` both waits for
the reply and checks sweeps-0.8.13-2.

## What was not verified

- No full test suite ran on this branch; another line may run one on this Mac, and only one may run at a time. Each
  test class touched ran alone, green after its break was restored, with the format check. The full suite and CI run at
  the merge.
- The performance baselines added by hand (share, manual backup, diagnostics, summary titles) were taken with other
  worktrees busy, mostly not on a quiet machine. A quiet `scripts/perf.sh record` may lower them.
- The commands in [real-services.md](real-services.md) were read against `scripts/real-api.sh` and the test names, not
  run. The steps in [hand-test-mac.md](hand-test-mac.md) and [windows-task.md](windows-task.md) were checked against the
  code and the interface text, not tried; check 21 of the Mac list (a full disk on quit) may not reach a failed save.
- The heap growth of the share dialog was seen, not looked into.
