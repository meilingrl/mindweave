# Fixes after the compute day: the batch report, 2026-12-09 to 2026-12-12

Branch `task/fix-findings`, from `task/test-tuning` at `def1c0e` (0.9.0 at `0bb7a90`, plus the test tuning). It was made for the owner's answer to question 1 of 2026-12-09: "Fix all the problems found so far, as far as possible." Every unit was reviewed by an independent reader, and every problem the review found was followed up on this branch. Round 1 (41 units, U01 to U41) is reported first; round 2 (15 units, V01 to V15), built after `main` 0.9.1 was merged in, is in [Round 2](#round-2); round 3 (10 units, W01 to W10), built for the owner's answers of 2026-12-11, is in [Round 3](#round-3); round 4 (12 units, X01 to X12), built for the owner's answers given after round 3, is in [Round 4](#round-4); round 5 (4 units, Y01 to Y04), built for the owner's answers of 2026-12-12, is in [Round 5](#round-5) at the end. Nothing here is merged into `main`. STATUS.md, `docs/changes.md` and the version are not changed.

| File | Holds |
| --- | --- |
| [plan.md](plan.md) | The plan: sources, rules, the 41 units with their choices and first-failing tests, and what was held and why |
| [fixes.md](fixes.md) | One row per unit: what changed, the test and its red run, what was run, what was not, and the follow-up after review |
| This file | The outcome, the review's verdicts, the owner's open choices, and what was not verified |
| [plan-2.md](plan-2.md) | Round 2's plan: sources, rules, the 15 units, and what was held and why |
| [fixes-2.md](fixes-2.md) | Round 2: one row per unit, in the form of fixes.md |
| [plan-3.md](plan-3.md) | Round 3's plan: the owner's answers, the 10 units, and what was held and why |
| [fixes-3.md](fixes-3.md) | Round 3: one row per unit, in the form of fixes.md |
| [plan-4.md](plan-4.md) | Round 4's plan: the owner's answers after round 3, the 12 units, and what is kept as it is |
| [fixes-4.md](fixes-4.md) | Round 4: one row per unit, in the form of fixes.md, and the rows kept as they are |
| [fixes-5.md](fixes-5.md) | Round 5: one row per unit, in the form of fixes.md |
| [requirements-diff.md](requirements-diff.md) | For the owner: every change to the requirements, the architecture and the decisions on this branch, as before and after, and the choices still open |

## Result

- **41 units planned, 41 built.** 42 unit commits (U09 has two), then 31 follow-up commits after review and 3 requirements proposals in commits of their own: 76 commits after the plan's commit.
- **Review:** 10 units sound (U01, U02, U04, U17, U21, U23, U33, U34, U35, U41). 31 with problems; each has one follow-up commit ("Fixes: U<nn>, after review: …"). For each unit the reviewer ran the new test on the parent commit, saw it fail for the finding's reason, and probed the class with throwaway tests.
- **Tests:** each fix has the test that fails without it, and the follow-ups add one test per problem they close. All runs were filtered runs on this Mac; fixes.md lists them per unit.
- **CI state:** U08 turned `ChineseTextTests.Services_have_no_Chinese_outside_T` red, and its follow-up (`b891f7e`) made it green again. The Architecture tests run green for this report (48).

## Units

"Sound" means the reviewer found no defect. Under "Problems" are the reviewer's findings, in short. Under "Follow-up", the commit and what is left open. The full text is in the unit's row of [fixes.md](fixes.md).

| Unit | Findings | Outcome | Review | Follow-up |
| --- | --- | --- | --- | --- |
| U01 | P1-1 | The erase dialog marks each "Before restore" backup and each replaced database as maybe the only copy of what was written before that restore. | Sound | None |
| U02 | P2-2 | A quote's passage anchor over the readers' limit is left out of shares and manual backups, so the file stays readable. | Sound | None |
| U03 | P9-1 | A join that renumbers a conversation moves its recap's covered number. | Problems: when the joined line begins with an arriving question, the recap covers that question without having read it. | `ee6f08f`: what reads on after a recap or a version reads a question it ends at again. The recap is kept and shown as older; dropping it instead is the owner's choice. |
| U04 | P7-1 | Deleting a workspace removes its pictures from the waiting quotes and composers; the list still takes quotes. | Sound | None |
| U05 | P2-1 | A share with content leaves out a summary written with an unticked branch, and the dialog names it. | Problems: the conversation's name still comes from that summary; the code departed from requirements §10.7 with no proposal; the notice sat in the box "Anyone who has the file can read", and no CI test covered it. | `36d8bab`: requirements v0.60 (proposal). `935b8d4`: the notice is under "Not in it", with a CI test; sharing.md's data-format lines follow. The name is left to the owner, as part of question 13. |
| U06 | P2-4 | The diagnostic package leaves out what local MCP servers wrote to standard error. | Problems: a log cut to its last 8 MiB let a partial line through; the test went red for another reason than recorded; a guard could fail with nothing leaked. | `6946950`: text before the first whole entry is dropped, with a test; the checks are reordered; the flaky guard is gone. |
| U07 | P3-1 | A third-party tool's result loses its server's stored secrets before it reaches the model, the stored result and backups. | Problems: credential shapes masked ordinary text (page tokens, code, "Bearer authentication."); every environment value of 8 or more characters is masked. | `274bec5`: results lose only stored values, not shapes, with a test. The environment values are left to the owner (see below). |
| U08 | P11-3 | A closing mark inside web or third-party material cannot end it early. | Problems: it turned `ChineseTextTests` red, so CI on `main` would fail; the test checked one mark of four. | `b891f7e`: the marks are kept as `BilingualText` and the guard is green; the test checks all four marks. |
| U09 | P5-1, P5-2, P9-5 (recap part) | A question taken back stops acting: in a new branch, the run's scope, the 开 search and the recap. | Problems: the automatic title still came from the withdrawn question; the frozen range went by position, so older branches sent the withdrawn question and its attachment; a new branch of a branch with nothing standing lost all ancestor context; one change had no test. | `05a87c6`: the frozen range goes by time; such a branch keeps what is above it; titles come from a question that stands; the addresses have a test. Not done: that branch does not carry the parent's quote. |
| U10 | P3-2 | A key dropped in the run it was saved in leaves the key store. | Problems: a key written before a failed database write was left; a connection's old key was not retired when a sibling model's write failed. | `4fdbfc6`: an unstored key is deleted; the retire runs before the sibling writes. Not done: when storage refuses the retire write too, the key is only logged. |
| U11 | P8-3 | Moving the model for search by meaning elsewhere sends nothing there unstated. | Problems: a choice made during a slow key write turned it on at the new address unstated; the list's fix had no kept test. | `9e980fa`: one gate; a choice carries the address stated and is refused otherwise; the list's test is kept. Not done: the form may say "Saved." when a choice in the list came during its save. |
| U12 | P8-1 | Turning search by meaning off during a build sends nothing more. | Problems: a request waiting on a keychain prompt could still go after Off. | `19b164a`: each request reads the setting again once its key is read. |
| U13 | P8-2, P8-4 | The index holds only what is searched, and the statement names conversations. | Problems: a taken-back question's attachment was still sent and searched. | `9eb8021`: one "stands" condition bounds what is searched and indexed; vectors made before go at the next pass. |
| U14 | P7-3 | A picture taken with the rectangle names no window. | Problems: pictures kept earlier still showed and shared the window; requirements §10.11.1 item 4 said otherwise; the screen marker is a stored value. | `37c9e55`: requirements v0.61 (proposal). `68b2e98`: one output-time rule; a share writes the screen as the source; the stored names are marked. |
| U15 | P11-1 | The flowchart reader refuses a link longer than length 5. | Problems: the timings stated were not the worst case; a labelled link without an arrowhead read one longer. | `c667ac6`: worst-case figures in charts.md §4; one length rule. Limit 5 or 3 is the owner's choice. |
| U16 | P11-2 | Page text extraction reads nested elements in one pass. | Problems: a dropped element that opened inside a taken article could leak its text as the main text. | `5ac9ae8`: the walk refuses only starts inside the taken range, with a test. Not done: a mark-only title from an `h1` that is not nested (older than U16). |
| U17 | P4-1 | A request after every tool was withdrawn sends them as withheld, so a Messages service does not refuse it. | Sound. Nits: two doc comments and a class summary still speak only of the last request of a run. Pre-existing: that request still carries the line on tool rounds left; the budget estimate leaves out withheld tools. | No follow-up commit. The nits are open (see below). |
| U18 | P4-2 | A run cut at its time limit after tool results still sends the last request. | Problems: for a slow model the old P4-2 came back (two broken halves); before tool results the finding stood; the cost was stated wrongly. | `92fb5b9`: requirements v0.62 and architecture §15.5 item 4 (proposal). `53406a7`: a cut reply of a short line or less (100 estimated tokens) goes to the last request; more ends as one stopped answer. |
| U19 | F3 | A refusal whose text says the model does not exist is "model not found". | Problems: dotted names, OpenRouter's and Mistral's wording and a Chinese name in between were missed; the whole body was read; the text beat the context code; a missing tool misfired. | `2df22e9`: one pattern covers all six, with test cases. The OpenRouter and Mistral bodies are not recorded from a real service. |
| U20 | P5-3 | A summary with branches writes each branch message as the conversation's own. | Problems: both attempts of a regenerated answer went; the passage cut at 200 characters could be lost. | `a4b1bff`: branch messages are chosen as the branch sends them; the passage goes whole. |
| U21 | C2-5 part 1 | One guarded read of the personal note serves answers and summaries. | Sound | None |
| U22 | P9-2 | An exported summary's note states the coverage the app's label states. | Problems: one case and the counts had no test through the real stores; the words were a copy. | `95ccfa6`: tests through stored versions; the words have one place (`SummaryCoverageWords`). |
| U23 | P9-4 | The summary page's later-content note is about the version on screen. | Sound | None |
| U24 | F1 | A summary's label in a recommendation or link suggestion is shown as its name. | Problems: English text with a Chinese name got the Chinese limits; unbalanced marks; real tokens such as "S3" renamed; CJK questions dropped; lowercase labels; E labels in the prompt. | `74e3e43`: limits on the model's own text; balanced marks; the workspace's own tokens stay; lowercase read. Not done: suggestions stored earlier keep their labels; a token the model brings from outside is still renamed. |
| U25 | C4-3 | One rule decides which failed hint requests lead to Settings. | Problems: a model not found hid the stored recommendations, against §10.3; a locked key store showed hidden ones again. | `185b7f8`: only a missing or refused key hides them; only a request that reached the service shows them again. |
| U26 | P8-5 | A text the embedding service refuses is set aside, not a stop for the index. | Problems: refused texts at the front brought P8-5 back; an outage mid-pass set everything aside; a 429 lost the pass's results; reads grew with every round. | `421b32f`: a short probe text decides; content is set aside only after a later take; a wait keeps what was found; set-aside content is skipped in SQL. Not done: a refused part sets its whole summary version aside; the probe is a fixed word. |
| U27 | F7 | A clear winner by meaning comes before weak keyword matches. | Problems: content not indexed yet lost first place; only the top item moved; the reason given for 0.15 was wrong. | `07c2ae3`: content not indexed keeps its place; every clearly closer part moves up; the reason is stated per service. Unshown: whether 0.15 fires on the real F7 question. |
| U28 | C4-2 steps 1 and 2 | The search tools take the user's search terms; one keyword ranking of summaries serves both. | Problems: lone CJK keywords were dropped (猫, A股); one-letter Latin terms matched inside words. | `c9dcba5`: only particles are left out; English function words too; a single letter or digit is not matched inside words. The cost is stated for question 21. |
| U29 | P7-2 | A quote or note over the limit is kept cut, and the box says so first. | Problems: the panel's note field cut silently; Return before recognition ended cut silently; no test where the user sees it; the model is not told. | `dbbc990`: the box waits for recognition; the panel says when a note is full; two UI tests. Telling the model is left to the owner. |
| U30 | ch10-10-to-12-G4, G5 | With no model the quote panel's Send is off with the reason; a picture with no text is marked for a model that cannot view images. | Problems: the composer still let quotes be sent with no model; the mark showed with no model, with a wrong reason; it repeated the line above it. | `1178eed`: the composer is covered; the mark is only for a connected model that cannot view images; a shorter mark. |
| U31 | ch04-06-G4 | Going back to a source inside a turn taken back opens its fold. | Problems: a reading place restored inside the turn landed on the closed line. | `267d5ad`: a hidden place opens the turn; a place on the closed line leaves it closed. |
| U32 | F2 | 標題： and 標題: are stripped from titles. | Problems: a label inside emphasis or quotes was kept; the two paths differed on "#"; the colon ︰ was missed. | `24e49e1`: one helper (`ConversationRules.BareTitle`) and one label pattern. |
| U33 | Release item 6 | The Erase all data dialog names the daily script's copies only in a build that script stamped. | Sound. Note: a trial built with the main checkout's `daily.sh` is not stamped, and a trial of the same commit is reused. | None in code; see "How to try". |
| U34 | Release item 8 | The Skip introduction tooltip says the button goes to the workspace step. | Sound | None |
| U35 | Release item 7 | The sidebar button and the new exploration page say New exploration. | Sound | None |
| U36 | Release item 9 | Settings › Quoting shows no permission rows where the system asks none; the Windows button says Open Settings. | Problems: the settings finder showed a whole section that is not offered (an older bug). | `0aa6e3c`: a section is found only where its category is shown. This part stays whatever the owner chooses. |
| U37 | P6-2 | The tests of the loopback rule's two untested users (added in `32ed781`) are checked red under their mutations. | Problems: the tool server used its own copy of the loopback check, pinned only for 127.0.0.1; a failure did not name its cause. | `6f4de9f`: one loopback check for all three users (a product change); the failure names the key and the marker. No `localhost` row for the tool server: the fake listener answers only 127.0.0.1. |
| U38 | P6-3 | CI checks the performance classes only, and compare fails on a case it did not compare. | Problems: the new check failed on Windows CI (cp1252 output); three documents still said otherwise; the message named the wrong cause. | `311221c`: UTF-8 output and a check run as on Windows CI; the documents follow, and D-051 gets a dated item marked proposed (question 34); the message names a failed test as a cause. |
| U39 | P6-4 | The notices test checks both ways. | Problems: KaTeX's version was not tied to the file that ships; the test was green with no restore output. | `499f7ee`: the version is read from `katex.min.js`; a missing assets file fails. The csproj comment and sharing.md §6.7 still say 0.19.1 (neither ships). |
| U40 | P6-5 | The CI shard check (added in `839781a`) is checked red under the repro's mutation. | Problems: where the number is used was not checked; an `exclude:` of one part on one system passed; a comment or a quoted number gave a false red. | `c6493f6`: all three covered, with a second test. |
| U41 | C2-1, C4-1 | Stored names stop following C# identifiers. | Sound | None |

## Choices the owner has not answered

These units build a recommendation from the owner's question list of 2026-12-09 that the owner has not answered. Each is in commits of its own, so a "no" reverts those commits. Where a follow-up commit belongs to the unit, it goes too.

| Question | Choice built | Units and commits |
| --- | --- | --- |
| 12 | (a) | U01 `181c526` |
| 13 | (a) | U05 `80ce8f1`, `935b8d4`, and requirements v0.60 `36d8bab`. Open part, added by the review: the conversation's name still comes from the summary written with branches, so it can describe the unticked branch. One option: while that summary stays home, the conversation goes by its own title or "Untitled conversation". |
| 14 | (a) | U06 `384c38b`, `6946950` |
| 15 | (a) | U09 case 1, `a05b2a7` (`05a87c6` states the same rule by time) |
| 16 | (a) | U14 `eae81ee`, `68b2e98`, and requirements v0.61 `37c9e55` |
| 17 | (a) | U13 `c62e8bc`, `9eb8021`. The take-back part of `9eb8021` can also be reversed with question 26. U11 is the same under either answer. |
| 18 | (b), narrowed | U18 `34da41e`, `53406a7`, and requirements v0.62 with architecture §15.5 item 4, `92fb5b9`. The rule kept: a cut reply of a short line or less goes to the last request. The alternatives not built are in fixes.md. |
| 19 | (a) | U23 `ceabdc0` |
| 21 | (a) | U21 `6bc23f8`; U25 `a88e47f`, `185b7f8`; U28 `1232edf`, `c9dcba5` (the cost is in its row: a query of one letter or digit, or of function words alone, finds summaries and messages by meaning only) |
| 22 | (b), against the recommendation (a) | U30 `476cb3a`, `1178eed`. The recommendation rested partly on "0.9.x is build and release only", which answer 1 withdrew; the code was wrong against the current text. |
| 33 | (a) | U31 `3fa2d1b`, `267d5ad` |
| 34 | (a) | U38 `2911ca9`, `311221c` (with D-051's proposed item) |
| 37 | (a) | U33 `c31c75c` |
| 38 | (a) | U35 `dd111e3` |
| 39 | (a) | U34 `cda1276` |
| 40 | (a) | U36 `948e1ca`. The follow-up `0aa6e3c` fixes an older bug and stays either way. |
| 53 | (a) | U19 `63ae1b1`, `2df22e9`; U24 `cc21456`, `74e3e43`; U27 `deb9a1e`, `07c2ae3`; U32 `86bc6f9`, `24e49e1` |

**Requirements proposals.** Three commits change `docs/requirements.md`, each marked "proposal, needs the owner's yes": v0.60 (`36d8bab`, U05), v0.61 (`37c9e55`, U14), v0.62 (`92fb5b9`, U18, with `docs/architecture.md`). Each states what its unit does, so the owner takes or reverses the text and the code together.

**Other choices the review raised.** None is built; each is described in its unit's row.

- U03: a recap that covers an arriving question it never read is kept and shown as older. Dropping or resetting it is the other choice.
- U07: every environment value of a third-party server of 8 or more characters is removed from its results, secret or not (decision M3). A path or a region in the environment then reaches the model as `[redacted]`. The way out is M3's alternative, marking each variable secret or not, which changes M3 and requirements §10.4.6.
- U15: the longest link drawn is length 5; length 3 would bring the worst case from about 0.6 to 0.9 s down to about 0.35 to 0.55 s (Release).
- U17: the request after every tool was withdrawn still tells the model how many tool rounds are left, though it offers none (older than U17).
- U29: whether, and how, the model is told that a quote was cut.
- U30: with no model, Send stays on for a question without quotes, and a click is refused with the reason, as before.

## Known and not done

Left open after the follow-up, each stated in its unit's row unless marked otherwise.

- U09: a continuation of a branch with nothing standing does not carry the parent's quote.
- U10: when storage refuses the retire write as well, the old key is only logged and stays.
- U11: the form may report "Saved." when a choice in the list came during its save; the list shows the setting off.
- U13: in a branch made before its parent's question was taken back, 检索附件 finds that attachment by keyword only (read from code).
- U16: a mark-only title ("##") still comes from an `h1` that is not nested; this is older than U16.
- U17: `ChatRequest.WithheldTools` (ChatContracts.cs), the comment in `MessagesClient.cs` and the class summary of `MessagesRunLimitTests` still speak only of the last request of a run. `ChatTurns.Estimate` leaves out withheld tools (older; the budget's margin absorbs it). Neither is in fixes.md.
- U24: link suggestions and recommendations stored earlier keep their labels; a label-like token the model brings from outside the request is still renamed.
- U26: a refused part of a summary sets its whole version aside; the probe is a fixed word, not a text the service took before.
- U28: a keyword of two letters or more still matches inside longer words in summaries and messages, weighed by rarity.
- U39: the comment in `Mindweave.Infrastructure.csproj` and sharing.md §6.7 still say KaTeX 0.19.1.
- fixes.md, the U37 row: a code span holding two pipes splits the table row, so the row renders with extra cells. Noted here, not changed there.

## Held

Nothing was held during the building: the 41 units in the plan were all built. What the plan held stays held, with its reasons in [plan.md](plan.md), "Held":

- Questions the owner asked to have explained first: P2-3 (question 7), P6-1 (11), P10-1 (2), P10-2 and the package check (8 to 10).
- The release building of questions 3 to 6, which a separate line does.
- Findings that need a requirements change to be right: P9-3 (question 20), the summary-mark part of P9-5 (26; its test and its fix are ready), P11-4 (27), P11-5 (28), ch10-1-to-4-G3 (23), and the trace's rewordings (24, 25).
- Code findings that change nothing a user meets: C1-1, C1-2, C2-2 to C2-4, C2-5 parts 2 to 4, C3-1 to C3-3. C4-4 was refuted.
- F4, F5, F6 and F8, which are decisions (questions 54 to 56); release material items 1 to 5 and 10 to 18; the test line's questions 29 to 32, 35 and 36.

## How to try

In `mindweave.worktrees/fix-findings`, so that the branch's own `daily.sh` builds it and stamps it as the daily script does (U33):

```
scripts/daily.sh trial task/fix-findings --rebuild
```

It runs a build of the branch on a copy of the daily data; the real data is untouched. `--rebuild` matters: a trial of the same commit built earlier by the main checkout's `daily.sh` is not stamped and would be reused. Add `--with-backups` to see U01's line beside the app's own "Before restore" backups.

**Look.** These units change what a page shows: U01, U05, U11, U13, U14, U23, U25, U26, U29, U30, U31, U33, U35, U36. Each was drawn and looked at once by its builder; screenshots are not committed. The tests redraw them into a folder given by `MINDWEAVE_SCREENSHOT_DIR`, for example:

```
MINDWEAVE_SCREENSHOT_DIR=$HOME/Desktop/fix-shots MSBUILDDISABLENODEREUSE=1 dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~EraseGalleryTests|FullyQualifiedName~ShareContentGalleryTests|FullyQualifiedName~MeaningSearchUiTests|FullyQualifiedName~SummaryWithBranchesUiTests|FullyQualifiedName~OutsideQuoteUiTests|FullyQualifiedName~TakeBackUiTests|FullyQualifiedName~EraseAllGalleryTests|FullyQualifiedName~QuotingSettingsUiTests"
```

U35's drawings are G02 and G03 of `GalleryTests`. U25 and parts of U29 were drawn by scratch tests that were not kept. Several looks were drawn only in Chinese and light (U30, U31, U35, U36).

## Not verified

- **The full suite** has not run on this branch. Every run was filtered (fixes.md lists them per unit). The full suite runs later, alone on this Mac. The branch merges after `task/test-tuning`.
- **Windows hardware**: nothing ran on Windows. U36's button label is checked only by its test on Windows CI; its look and U14's label on Windows go to the Windows tester. U38's check was run as Windows CI runs it, but CI itself has not run.
- **CI**: the branch is not pushed, so no workflow has run, the `performance` workflow included.
- **The app itself**: most units were checked only through their tests, not by using the app.
- **Real services**: no real DeepSeek, GLM, OpenRouter or Mistral refusal (U19); no real embedding service, so whether U27's margin of 0.15 fires on the F7 question is unshown; no real Messages service (U17); no real keychain prompt (U10, U11, U12); no model reaching the 5-minute limit (U18).
- **The owner's data**: no unit needs a migration, and no stored value is rewritten. At the first index pass after the update, vectors of content no longer searched (tool results, unsent drafts' attachments, questions taken back and their attempts) are deleted (U13). Recaps joined wrong before U03 are not repaired.

## Round 2

Planned on 2026-12-10 in [plan-2.md](plan-2.md), on this branch at `1183598` (round 1, then `main` 0.9.1 merged in; the full suite passed there on 2026-12-10). Built and reviewed on 2026-12-10 and 2026-12-11. One row per unit is in [fixes-2.md](fixes-2.md); this section is the summary.

### What was planned

15 units from four sources: health finding P2-3 with the owner's answer 7 (a); local finding 1 of the local server checks; three items the unverified sweep could not fix and its two speed findings; and round 1's leftovers. By kind: 3 data (V01 to V03), 1 privacy (V04), 7 behaviour (V05 to V11), 3 speed (V12 to V14), 1 text (V15). Everything else in the sources is held, with its reason, in plan-2.md, "Held".

### Result

- **15 units planned, 15 built.** After the plan's commit `5e861f9`: one architecture commit (`9c615ad`), 16 unit commits (V05 has two, one per way), then 39 follow-up commits after review: 56 commits.
- **Review:** 2 units sound (V09, V14). 13 with problems; each has one or more follow-up commits ("Fixes: V<nn>, after review: …"), and its row in fixes-2.md says what changed after review. For every unit with a test, the reviewer ran it on the parent commit and saw it fail for the finding's reason, then probed the class with throwaway tests.
- **Requirements and architecture:** requirements unchanged. Architecture §16.2 changed once, in its own commit `9c615ad`, marked "agreed by the owner, 2026-12-10" (question 7 (a)). Design notes changed with their units: ask-anywhere, data-model, diagnostics-and-upkeep, evolution-seams, reasoning-and-status, runs-and-tools, sharing, sharing-backup, sharing-import.
- **Tests:** each fix has the test that fails without it; follow-ups add one per problem they close. V02's follow-up removed one of its two tests, since one line of shared code needs one. The speed units have numbers before and after in Release; V14 has a guard (opt-in perf case), V12 and V13 a cheap test each. All runs were filtered runs on this Mac.
- **CI state:** V10 turned `UiTextSourceTests.English_words_appear_only_inside_T` red; its follow-up `f3c663a` made it green again. The Architecture tests run green for this report (48).

### Units

| Unit | Findings | Outcome | Review | Follow-up |
| --- | --- | --- | --- | --- |
| V01 | P2-3 | A name a share or manual backup reader does not know (block type, any of the 14 stored enumerations, role, state, citation kind, document kind, a workspace document of a later version) gives `NewerFormat`, not `Damaged`. The format's names are pinned by a guard test. | Problems: the guard missed a new message role or state (written silently as `answer` or `failed`); the kind check compared three literals; any unknown string, a typo or an empty type too, asked for an update that does not exist. | `3596de0`: the guard lists each role, state and document kind; only a string in a name's form (`ExchangeJson.IsName`) is a newer Mindweave's, anything else is damage. Left: a corrupted name that keeps the form (`answex`) still reads as newer; no reader can tell. |
| V02 | U02, not done | A quote anchor over the limit in a file from 0.7.5 to 0.9.1 is read as none; the quote and the file are kept. | Problems: the writer's cut had lost its only test (the read-back passed either way); two tests for one line. | `86025bd`: the writer's test reads the written bytes; the backup flow test is removed, the reader test stays. |
| V03 | import-0.6.18-7 | A received summary never covers past the messages its file holds. | Problems: in an honest flow (share, summarize, take back, share again) the receiver showed a false "later content not included"; a covered branch with no messages got 0, not null. | `55dc88c`: a share's bound moved into the import plan and counts what a received conversation already holds; such a branch covers none. |
| V04 | U10, not done and "Seen nearby" | A key whose retire write storage refused still leaves the key store; Remove key and Remove connection stop naming the key first, then delete it. | Problems: the owner's trade was understated (a locked or cancelled key store now says "Key removed."); architecture §7.3 (prompt to unlock / retry) was not named; the `RemoveKeyAsync` contract was stale; dead code. | `6ef1679`: the contract, a dead catch in "Remove all keys" and the dead cancellation branch. The message and §7.3 are the owner's choice (below). Left: a save and a removal of one connection racing (not reachable from one page; the old order had it too); if storage refuses every write for a whole run, a key typed and removed in it stays until "Remove all keys". |
| V05 | local finding 1 | (a) Background work a reasoning model cut off with no text is asked once more with more room. (b) Background work to a server on this computer asks it not to reason. Of the three servers, llama.cpp obeys the field; LM Studio and Ollama accept and ignore it. | Problems: (a) gave compression and digests nothing in windows up to about 18,000, and three texts said otherwise; a retry could ask for almost no more room; (b)'s fallback failed every request behind a relay that refused the field without naming it; scope and wait not raised as choices. | `80afbe5`, `6a75a85`, `d7d5ef4`, `7b8e6d8`: texts corrected and the two lines tested; a retry only for at least twice the room; any non-key refusal is asked again without the field, remembered per server. Scope and wait are the owner's (below). Left: a local server reached by its LAN address gets no field; a template-opened `<think>` is not recognized. |
| V06 | passages-0.6.39-3 | The PDF reader joins the lines of a paragraph, so a wrapped sentence reaches the page passages whole. | Problems: table rows, list items and headings ran together; producer kept at `pdfpig/1` though the text's shape changed; Chinese quotes, dashes and ellipsis got a space; a page break still parts a sentence. | `2b2079a`, `127e5d9`, `ff25b85`, `eb99974`: a line joins only when the one before is full and neither is a table row, a list item or after a colon; the punctuation joins; new rows say `pdfpig/2`. Left: the page break (owner's choice, below); nearly full last lines; plain-text pages keep their hard wraps (a unit of its own). |
| V07 | U09, not done | A 新建分支 continuation of a quoted branch with nothing standing carries the quote. | Problems: lost after a manual backup round trip; continuations made by older builds do not carry it; 写总结 on such a continuation had no quote. | `7476262`, `c870393`, `6112e22`: the import gives such a continuation what 新建分支 gives; the summary takes the quote. Old continuations are the owner's choice (below). |
| V08 | U12, not done | An automatic request reads its setting again once it holds its slot and once its key is read. | Problems: 隐藏推荐 was not read again; V05's second request did not ask; a 换一批 joining at the moment of withdrawal said "Mindweave is quitting"; the row's reason was wrong. | `e1abd5a`, `e40f57b`, `00b5ec3`, `d64f423`: all four. |
| V09 | U11, not done | The form says why a save turned search by meaning off when the model was chosen in the list meanwhile. | Sound. Note: older than V09, a storage failure after the turn-off leaves the list unrefreshed (read from code). | None |
| V10 | U04, not done | The delete dialog counts the screen pictures waiting elsewhere; a composer on screen drops its own. | Problems: a failed read after the delete committed reached the crash handler; the drafts in memory had no test; the count missed a picture kept while the dialog is open; the Workspaces page flushed drafts per row; no failure-case row in the design. | `f3c663a`, `6fb7e6f`, `3c7bfd2`, `4f4498d`, `4f4b4a5`, `aeeed3c`: all five, and the English list inside `T`. |
| V11 | U16, not done | A fetched page's title of marks only is passed over for the next source. | Problems: titles in letters outside the BMP gave the host; the `##` came from the writer, so it still leaked into titles with words and into page text; the file-name title was left out; emoji-only titles changed unstated. | `22b89d3`, `48834da`, `2d6d9ae`, `feb8373`, `703cd00`, `860fa44`: code points, not chars, and no cut inside a surrogate pair; no mark for whitespace inside `pre`; the test guards every source; file names too. Emoji-only titles are the owner's (below). |
| V12 | share-0.6.13-5 | The share dialog lets go of its dots (a style selector held them); ticking content moves dots instead of drawing them again. Tick 1,204 to 1,218 ms before, 275 to 284 ms after; heap flat at 175 MB over 12 openings. | Problems: the claim that the leak ended elsewhere in the app had no numbers; a change while the dialog is open still drew all 1,210 dots again (about 0.8 s). | `c91cc59`, `324c064`: such a change keeps the dots (800 to 100 ms); the claim is dropped. Left: a conversation added or deleted while the dialog is open redraws all; not measured. |
| V13 | note-0.6.38-4 | The summary-title search keeps each body's words by version id. Before 171 to 192 ms, after 19 to 24 ms (Release). | Problems: a deleted workspace's words stayed until exit; `string.Intern` tied words to the process; no guard against a stale cache; memory figures about double; the sweep's case needs changing at its merge. | `3d01504`, `b74de95`, `49b830e`, `89e1da9`: the delete forgets; per-workspace shared words; a guard test; calibrated memory figures (about 6.5 to 13.6 MB per 1,000 summaries of real text). Left: a search racing a workspace delete (under 0.25 s); the first search after a start still splits every body (about 165 to 210 ms). |
| V14 | molecule-2 | Packing a second large exploration checks blocks against tiles of the grid. Two explorations of 500 branches: about 3.8 to 3.9 s before, about 190 ms after; places byte-identical on 59 layouts; 220 roots also faster (about 175 to 130 ms). | Sound. Nits: the "before" ranges differ between fixes-2.md and the baseline's reason; the 220 roots baseline (181.82 ms) still allows the old speed. | None. Re-recording the 220 roots case is optional (below). |
| V15 | U17 nits, U39 and U37 notes | Comments on withheld tools name both requests; KaTeX's version is no longer repeated; the U37 row of fixes.md is one row. | Problems: a requirement citation now pointed at the wrong item; a comment claimed a cache hit that one order of events misses. | `3343519`, `d863deb`: both corrected, with the same claim in `AnswerRunner.Compose` and `ChatRequest.WithheldTools`. The cache of a Claude run's last request is the owner's (below). Left: two frozen review records with the same split-row defect, kept as written. |

Round 1's "Known and not done" items taken here: U04 (V10), U09 (V07), U10 (V04), U11 (V09), U12 (V08), U16 (V11), U17's comments, U37's row and U39 (V15), and U02's older files (V02). The rest stays held (plan-2.md, "Held").

### Choices for the owner that came up

None is built beyond what the row says; each is set out in its unit's row of fixes-2.md.

- **V04, a key removal on an unavailable key store.** (a) Keep as built: it says "Key removed." and leaves the item to the next cleanup; architecture §7.3 then needs a proposal that a removal does not prompt. (b) Recommended: keep the order, and say when the key store did not delete the key (new text, both languages; web search and MCP removals the same); §7.3 holds. (c) Undo part (2), by hand, since it shares `a2b5dcd` with part (1).
- **V05 (A), scope of way (a).** It applies to remote services too: a remote reasoning model cut off on a title gets a second paid request of up to 16,384. (i) Only servers on this computer; (ii) every service, and an empty cut-off reply counts as spent on reasoning, so hidden reasoning is covered too; (iii) as now.
- **V05 (B), the wait.** On a server that runs one request at a time and ignores (b) (LM Studio, Ollama), the next answer waits behind a title's retry: measured 40 to 109 s, against 23 s before. (i) Keep; (ii) the retry asks for at most four times the first; (iii) a waiting question cancels a retry sent only for room. Also open, not built: (c) per-server switches for LM Studio and Ollama; (d) compression that sends less input when reasoning used the room.
- **V05 (b) stays or goes.** Plan-2 left it to the owner with the three servers' results: llama.cpp obeys it (a title in 4 tokens, not 1,024 of reasoning); LM Studio and Ollama accept and ignore it.
- **V06, a sentence parted by a page break.** Joining across pages needs running headers, footers and page numbers recognized, then dropped from the stored text or kept apart.
- **V07, continuations made by older builds.** (a) A migration (the next schema version), tried first on a copy with `scripts/daily.sh trial`; (b) leave them: they send only their own messages. A read-time rule is not recommended.
- **V11, emoji-only titles.** A title of emoji only, or a numeral that is not a decimal digit (`Ⅻ`, `①`), now gives the host. Keeping them needs a rule for which symbols count.
- **V13, the first search after a start** still splits every body (about 165 to 210 ms on 1,000 summaries): time it as a known case, or fill the cache in the background when a workspace opens.
- **V14, optional:** re-record the 220 roots perf baseline so the new speed is guarded.
- **V15, the cache of a Claude run's last request.** Anthropic's documentation (read 2026-12-11) says changing `tool_choice` drops the messages cache, so the last request sends the conversation uncached; D-052 and runs-and-tools.md R8 claim more. Accept the miss and correct D-052 and R8, or keep `tool_choice: auto` on Messages, which changes requirements §10.4.4 item 3. Not checked on a real call.
- **V01, the date.** The agreement is dated 2026-12-10 as the owner's answer list records it; the task that started the round said 2026-12-09.
- **Look:** V09's line (the gallery's meaning-5-turned-off) and V10's dialog and composer (`workspace-delete-waiting-pictures`, `-after`) were drawn by their tests for the owner; not committed. Drawn in one language each (V09 English, V10 Chinese), light.

### Held

Everything plan-2.md held stays held, with its reasons there: round 1's open choices and the other choices its review raised; findings that need a requirements change (questions 20 and 23 to 28); answered questions with nothing for this line (2, 8 to 11); refactors; F4 to F6, F8 to F11; molecule-3; passages-0.6.39-1; and round 1's leftovers U06, U07, U08, U13, U16's cancellation token, U17's `ChatTurns.Estimate`, U24, U26 and U28. Nothing was held during the building: all 15 units were built.

For the dispatcher, when `task/unverified-sweep` merges: its share and summary-title perf cases need baselines from a quiet `scripts/perf.sh record`; V12's tick case loses its "known, not failed" note; V13's case should fail past the Direct class, its comment should say the words are kept, and its baseline (174.65 ms) must be recorded again, or a return to the old speed passes.

### Not verified

- **The full suite** has not run on round 2. Every run was a filtered run (fixes-2.md lists them per unit). The full suite runs later, alone on this Mac.
- **Windows hardware**: nothing ran on Windows.
- **CI**: the branch is not pushed, so no workflow has run.
- **The app itself**: no unit was tried in the running app; the English text of V10's dialog was not seen on screen.
- **Real services**: no paid service was called. V05 was probed on three local servers with the title request only; compression, digests and the other background requests were not run on a real server, and the remote side of (a) was not run at all. V15's cache claim rests on documentation.
- **The owner's data**: no migration and no stored value rewritten. New PDF attachments store their text under `pdfpig/2`; older ones keep `pdfpig/1` and their text. Continuations made by older builds are not repaired (V07).
- **Speed numbers** (V12 to V14) are from this Mac in Release, load mostly under 4 (V13's first runs up to 9.7).

## Round 3

Planned on 2026-12-11 in [plan-3.md](plan-3.md) (`3025cf4`), on this branch at `ff9feb4`, for the owner's answers of 2026-12-11 to questions 16, 20, 22 to 28, 54 and 55. Built and reviewed on 2026-12-11. One row per unit is in [fixes-3.md](fixes-3.md); this section is the summary. Every change to the requirements, the architecture and the decisions on this branch, all three rounds, is set out for the owner in [requirements-diff.md](requirements-diff.md), with the choices still open.

### What was planned

10 units, one or two per answer: 2 privacy (W01, W02), 4 behaviour (W03 to W06), 1 text (W07), 3 documents (W08 to W10). W01 first reverts round 1's U14 and U30, which built the other options of questions 16 and 22.

### Result

- **10 units planned, 8 built, 2 blocked.** W03 and W06 stopped at their stop rules; nothing in `src/` or the documents changed for them, and their rows hold the measurements. After the plan's commit: 5 reverts (W01), 14 requirements commits (v0.63 to v0.75, and `b727039` for v0.70; two with the architecture, one with the decisions), 1 design commit (`4fa7a87`), 10 unit commits and 7 follow-up commits after review: 37 commits.
- **Review:** 8 units reviewed; the blocked W03 and W06 changed nothing to review. 1 sound (W04). 7 with problems; each has one follow-up commit ("Fixes: W<nn>, after review: …"), and where the documents were wrong, a requirements commit of its own before it (v0.71 to v0.75, `b727039`). For every unit with a test, the reviewer ran it on the parent commit and saw it fail for the finding's reason.
- **Requirements and architecture:** v0.62 to v0.75; v0.61 is reverted. Every commit is marked "agreed by the owner, 2026-12-11 (question N)", except v0.70 with its architecture sentences (`4eb10eb`, `b727039`), which waits for the owner's yes to the diff (question 24 (b)). Design notes changed with their units: ask-anywhere, mcp, model-capabilities, return-and-review, and the five passages of W10 (`4fa7a87`: session-network, sharing, ask-anywhere, runs-and-tools, the design index).
- **Tests:** W01, W02, W04 and W05 each have a test that fails without the fix; the follow-ups add one per problem they close (W01 presses Return on the focused link; W02's `McpSchemaTests`). W07 to W10 change documents only. All runs were filtered runs on this Mac.
- **CI state:** the Architecture tests run green for this report (48).

### Units

| Unit | Question | Outcome | Review | Follow-up |
| --- | --- | --- | --- | --- |
| W01 | 16 (b), 22 (a) | U14, U30 and the proposal v0.61 are reverted. The box keeps the label of the window in front, and "Clear app and window" (清除应用和窗口) keeps the picture as from the screen; a picture with no application reads as a screen picture everywhere. Requirements v0.63, v0.64. | Problems: Return on the focused clear link kept the window's title, since the box took every Return as "keep", and the test called the command directly; a picture kept with its window travels in a share as text from that application (older than the unit); a pasted screenshot was told to the model as taken of the screen; nits on the left-out line and the hint's wording. The five reverts were checked exact. | `210956d`: Return on a focused button presses it, so the link clears and the note gets the keyboard again, tested by keys; a pasted picture is named as pasted. Left: the share case (a change to the shared file's format, the owner's); the left-out line; the hint's wording (the owner's look). |
| W02 | 27 (a) | A third-party tool's input schema reaches the model under the server's note, its descriptions and titles cut to 1,000 characters in all; Settings show each tool's inputs, on or off. Requirements v0.65. | Problems: other strings (allowed and default values, examples, comments, the server's own keywords) reached the model uncapped and were never shown (a probe sent 26,903 characters); names were never cut; a repeated key threw, breaking the tool list in Settings and every question once such a tool is on (a regression); definitions showed as top-level inputs; a cut pattern or `$ref` could make a provider refuse the request; the requirements narrowed (a) silently. | `783d19b` (v0.71), `da68de7`: the schema keeps only what says what to send; one budget of 1,000 characters, values and patterns left out whole, descriptions and titles cut; names over 64 characters go; a repeated key counts once; Settings show every string the model gets; definitions by their own path. Left: a tool whose allowed values do not fit is offered without the list; examples no longer reach the model. |
| W03 | 28 (a) | Blocked. With every argument shown, one long unbroken run freezes the window on the UI thread (100,000 characters 3.3 s, 200,000 about 13 s; a file sent as base64 is such a run). The card stays at 4,000 characters. | Not reviewed: nothing changed. | Choice for the owner (below). |
| W04 | 20 (b) | An older recap's open questions stay listed with "May have been answered since" (之后可能已经回答过) on the new exploration page, a branch's entry and the network's details; the new exploration page now reloads when a listed question's conversation changes. Requirements v0.66. | Sound. Nit: "each with the note" is literal only on the new exploration page; the other two places have one note for the list. | None. |
| W05 | 26 (a) | A question taken back, with its attempts, is not later content of a summary, in the conversation or a covered branch (both queries). Requirements v0.67, with architecture §8. | Problems: requirements §10.10.6 and `return-and-review.md` still stated the old rule; one comment line too long. Both tests were red on the parent, each for its own query. | `4b45590` (v0.72), `7ec542e`. |
| W06 | 54 (a) | Blocked. On a local embedding model (`qwen3-embedding:0.6b`, no paid call), keeping every relevant hit needs a ratio of at most 0.671 to the top, and leaving a question about nothing only its top needs more than 0.914. No ratio does both. | Not reviewed: nothing changed. | Choice for the owner (below). |
| W07 | 55 (a) | No code change: the info icon's hover note beside the output limit already says a reasoning model's thinking counts toward it. | Problems: requirements §9.6, `model-capabilities.md` and D-029 still described the visible one-line note removed on 2026-12-06; the row said "under the field". | `e8369f2` (v0.73, with D-029 and `model-capabilities.md`), `6e4fe2a`. Left: the warning shows only on hover; the failure's hint points the right way. |
| W08 | 23 (a) | The §10.4.1 principle "Say clearly what was sent" reworded to its detailed rules. Requirements v0.68. | Problems: it said a note below the answer states every way an attachment went, which neither §10.4.3 nor the app does; it cited sections that do not hold the failed step's service; it left out where the question itself went; one clause was long and unclear. | `3915a9e` (v0.74), `fcac480`. |
| W09 | 25 (b) | Chapter 11's last table split under one heading per section; a sentence points to the acceptance of §10.8 and §10.10 in their design files. Requirements v0.69. | Problems: the pointer missed the acceptance list of erasing all data (§2.4.1 of `diagnostics-and-upkeep.md`); curly quotes; §10.6 still has no acceptance anywhere, which answer 25 does not cover. The 49 rows were checked unchanged. | `b730857` (v0.75), `6c67a73`. §10.6 is the owner's (below). |
| W10 | 24 (b) | The ten requirement and architecture sentences in one commit for the owner's yes (v0.70, `4eb10eb`); the five design passages directly (`4fa7a87`). | Problems: the row's proposed rewording of §10.4.4 item 1 was wrong; §10.11.3 item 1 states a rule Settings do not enforce; the subject of `4eb10eb` does not say it waits; `4fa7a87` already follows pending text in two places; the new §9.5 sentence was not grammatical; the §7.1 marker. | `b727039` (v0.70 marked pending, §9.5 plain, its own marker), `7c49b92`. Left: the subject of `4eb10eb` stays, since rewording it would change every later commit; the dispatcher shows the diff of `4eb10eb` and `b727039` before merging. |

### Choices for the owner that came up

Each is set out with its options in [requirements-diff.md](requirements-diff.md), together with round 1's and round 2's open choices.

- **Question 24 (b):** the diff of v0.70 and its architecture sentences, before merging. With it: §10.11.3 item 1 says an embedding model works only on a Chat Completions or Responses connection, but Settings still offer one on a Messages connection (a code follow-up, not built); a candidate update's "↻" hides with the titles when zoomed out; two design lines of `4fa7a87` follow the pending text.
- **W03:** how the approval card shows every argument without freezing on a long run.
- **W06:** the threshold for search by meaning, now that no ratio fits the data.
- **W09:** whether §10.6 (smaller additions) gets acceptance rows.
- **W01:** whether a picture kept with its window is shared as a picture (a change to the shared file's format); the hint's wording.
- **W02:** the two trade-offs in its row (allowed values that do not fit; examples).
- **Marks in the documents:** v0.60 and v0.62 (questions 13 and 18) and D-051's dated item (question 34) were kept by the owner on 2026-12-10 ("Keep them all"), but their text still says proposal or not yet answered. Marking them agreed is one documents commit, if wanted.
- **Look:** W01's box with and without the label, W02's tool inputs and W04's three notes were drawn by their tests in Chinese and English, light; not committed. To draw them again:

```
MINDWEAVE_SCREENSHOT_DIR=$HOME/Desktop/fix-shots-3 MSBUILDDISABLENODEREUSE=1 dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~OutsideQuoteUiTests|FullyQualifiedName~McpUiTests|FullyQualifiedName~RecapReturnUiTests"
```

### Held

Everything plan-3.md held stays held, with its reasons there: round 2's choices and round 1's other choices (both restated in requirements-diff.md), questions 29 to 52 and 56, which have nothing for this branch, and §10.6's acceptance.

### Not verified

- **The full suite** has not run on round 3. Every run was a filtered run (fixes-3.md lists them per unit). The full suite runs later, alone on this Mac.
- **Windows hardware**: nothing ran on Windows. W01's box and its clear link on Windows go to the Windows tester.
- **CI**: the branch is not pushed, so no workflow has run.
- **The app itself**: no unit was tried in the running app; the looks were drawn by tests only, and the owner has not seen them.
- **Real services**: no paid service was called. W06 ran one local embedding model; whether its numbers hold on the providers' models is not shown.
- **The owner's data**: no migration and no stored value rewritten. The stored names of a picture with no application are those used since `551a3ed`, so older pictures read the same in either language.

## Round 4

Planned on 2026-12-11 in [plan-4.md](plan-4.md) (`032a05a`), on this branch at `907744d`, for the owner's answers given after round 3 on 2026-12-11: question 28 in the owner's own words, and "go with your recommendations" for every other open choice. Built and reviewed on 2026-12-11. One row per unit is in [fixes-4.md](fixes-4.md); this section is the summary. Every change to the requirements, the architecture and the decisions on this branch, all four rounds, is set out for the owner in [requirements-diff.md](requirements-diff.md), with the choices still open.

### What was planned

12 units, one per answer, except the documents-only items, which share X12: 2 privacy (X01, X02), 7 behaviour (X03 to X09), 1 text (X10), 2 documents (X11, X12). The answers that keep something as it is have rows only (fixes-4.md, "Kept as they are").

### Result

- **12 units planned, 12 built.** After the plan's commit: 10 unit commits, 10 requirements, architecture and decisions commits, 13 design commits, 8 follow-up commits after review and 19 report rows: 60 commits.
- **Review:** 4 units sound (X05, X07, X08, X10), with nits only. 8 with problems (X01 to X04, X06, X09, X11, X12); each has one or more follow-up commits ("Fixes: X<nn>, after review: …"), and where the documents were wrong, a documents commit of its own. For every unit with a test, the reviewer ran it on the parent commit and saw it fail for the finding's reason. X03's test does not compile on its parent, so the reviewer forced the old cut back instead.
- **Requirements, architecture and decisions:** requirements v0.76 to v0.80, v0.70's entry marked agreed (question 24 (b)), and one wording correction of §10.4.6 item 3 without a new version. Architecture §15.7 (twice) and §6. Decisions D-052 (twice), with a pointer in D-049. Every commit is marked "agreed by the owner, 2026-12-11 (<item>)"; none waits for a yes. Design notes changed with their units, each in a commit of its own: sharing, diagnostics-and-upkeep D2, mcp M16, ask-anywhere, reasoning-and-status, agent-loop L2, charts §4, testing and runs-and-tools R8.
- **Tests:** X01 to X09 each have a test that fails without the fix (X02 has two). The follow-ups add one per problem they close (X02, X03, X04, X06, X09) or extend the unit's test (X01). X10 and X11 change wording and documents only. X12 had none; its follow-up changed `MessagesClient` and added the test for it. All runs were filtered runs on this Mac.
- **CI state:** the Architecture tests run green for this report (48).

### Units

| Unit | Item | Outcome | Review | Follow-up |
| --- | --- | --- | --- | --- |
| X01 | U05 (question 13, open part) | While a conversation's summary stays home in a share, the conversation goes by its own title, or "Untitled conversation" (未命名会话), with content and in a share of structure only. The dialog's dots, its default share title and the "Not in it" notice follow the ticks. Requirements v0.76. | Problems: unticking a summarized conversation turned its own dot into "Untitled conversation", so the user could not find it to tick it again (a regression); the default share title followed only ticks that changed a name; the "Not in it" notice now names an untitled conversation, not its summary, a reach past the answer; the §10.7 sentence dropped "that still exists", and sharing.md §6.6 point 1 contradicted point 2; the saved HTML was not checked for the short name. | `ad2168d` (v0.79, sharing.md), `a580bb5`. Left for the owner: the notice's wording. |
| X02 | V04 (b) | Remove key, Remove connection, the web search key and removing an MCP server keep their order and say when the system's key store kept the key; it goes at a later cleanup. | Problems: a finished MCP removal left an earlier locked removal's line on the page, where it read as about the new server; the shared sentence spoke of unlocking on Windows, whose Credential Manager has no lock; D2 §2.3 said unlocking deletes the key, though it goes at the next cleanup; a delete given up after the 30-second wait was not mentioned. | `0054342`, `825f5db` (design). Left: no page test for Remove connection's line (`ModelKeyTests` asserts its `KeyLeft`); the Windows wording has not run on Windows. |
| X03 | Question 28 / W03 | The card keeps the 4,000-character cut, never half a character, with a note that gives the whole length; “复制参数” (Copy arguments) on every third-party card copies the whole formatted arguments. Requirements v0.77, architecture §15.7, mcp.md M16. | Problems: the note was written once in Application, so it did not follow a language switch and named a button no longer on screen; the 取网页 (fetch_page) card lays out a long address whole, the same defect; requirements item 3 and §15.7 left out "never half a character", which v0.77's history entry and M16 say; one assertion could not fail; "exact" shows escapes. | `c4b38ca` (the cut moves to Desktop's `ApprovalCard`), `63430a6` (requirements and architecture wording). For the owner: the fetch_page card and "exact". |
| X04 | Question 24 (b) | v0.70's entry marked agreed. Search by meaning offers only embedding models on a Chat Completions or Responses connection; the model form does not enable the embedding kind on Messages, with a tooltip; a stored choice on Messages is shown marked and not rewritten. | Problems: the withdrawal of a statement waiting for consent, once its model's connection speaks Messages, had no test that failed without it; Settings can still leave an embedding model on Messages without a word (the form of a saved one, or a sibling carried along by its connection); the design pointed at a past moment with no date; one screenshot showed a stale "ready" line; requirements-diff still listed question 24 (b) as waiting. | `9b2e7fc` (test, screenshots), `f7f964c` (design); requirements-diff in this report. For the owner: the Settings gap. |
| X05 | V05 (A) (i) | The request again with more room goes only to a server on this computer (`ServiceAddress.IsOnThisMachine`); a service elsewhere is as before V05. | Sound. Nits: the design row names titles and names only, where every request with a fixed limit is withheld, and its next sentence's "This" now seems to point at the new sentence; a loopback gateway to a paid service still gets the retry, and a free server on another machine of the LAN does not, as option (i)'s words say; only the title path has a test. | None. |
| X06 | V05 (B) (iii) | A request sent again only for room gives way to the user: user work for the same service cancels it once queued, and it is not sent while such work runs or waits. The work ends with the first request's reason. | Problems: architecture §6 still said running recommendations and link suggestions are not interrupted; "same service" compares spelling (`localhost` against `127.0.0.1`); what is built is wider than "a waiting question"; the design row's wording; the not-sent path had no test. | `2da3124` (test; comments), `2e389c9` (architecture §6), `d0c2e83` (design). Spelling not changed: the request sent again and the user work carry the same saved model for background work, so the strings match (a probe confirmed it). Left: the run going on after its approval has no test of its own. For the owner to know: the wider scope. |
| X07 | U29 | A quote or note cut at its limit ends with a line saying so, within the limit, in the interface language at keeping; the model gets it with the quote. Nothing stored changes shape. | Sound. Nits: the panel's note field cuts a pasted note at 2,000 by its own limit, without the line (the panel says the note is full); a cut note leaves room to type after the line; the English line, a surrogate pair at the cut and a picture's text over the limit were probed, not committed. | None. |
| X08 | U17 | No allowance line on a request after every tool was withdrawn; no empty note is added. | Sound. Nits: the row's commit cell was not in the form of the other rows; "on a first request" in the comment and in L2 describes a case that cannot happen. | The commit cell, in this report. |
| X09 | U15 | The longest link a flowchart may draw is length 3. | Problems: charts.md §4, the row and the message of `8420db5` gave `----` as length 3; it is 2, and `-----` is 3; no test pinned a link without an arrowhead; an older answer whose flowchart has a link of length 4 or 5 now shows as text, unreported. | `c16aaa4` (design), `bbb782f` (test). The older answers are named in the row. |
| X10 | W01 | The clear link's hint names "the window named above"; the share format stays. | Sound. Nit: with an application but no window title, "the window named above" names none, as "this window" did before. | None. |
| X11 | W09 | Requirements v0.78: chapter 11 gains "Smaller additions acceptance", 19 rows over the seven items of §10.6, each checked against the code. | Problems: four rows did not match the code: the statistics period, the number of names, the sound for two answers "together", and the right-click menu while conversations are selected. | `0f3674a` (v0.80), `6cd73e8` (comments). Left for the owner: two tooltips say "2–3 names". |
| X12 | V15, V13, W06 (c), question 34's marks | D-052 and R8 accept the cache miss of a Claude run's last request; testing.md records the first matching-summaries search as a known case; W06 (c) is recorded; question 34 is marked agreed. | Problems: the accepted request still carried cache marks, so it wrote the messages again at up to twice the input price, more than "uncached"; the tools are read from the cache only when long enough; an ambiguous citation of §10.4.4; the known case is the first search in each workspace, also after a restore or erase, and its figure left out the compile; the message of `33f45f5` dates question 34 to 2026-12-11. | `17e391e` (a request with `none` marks only the instructions, with a test), `a63d403` (D-052, R8), `26b2af9` (testing.md). Not put back to the owner: the code change makes the chosen description true and can only lower the cost. The commit message is not rewritten; the row gives the right date, 2026-12-10. |

### Kept as they are

By the owner's answers of 2026-12-11, with a row each in fixes-4.md: W02's two trade-offs (allowed values that do not fit, and examples); V05 (b), asking a local server not to reason; V06, a sentence parted by a page break, left for a unit of its own; V07 (b), no migration for older continuations; V11, titles of emoji only; V01's date, 2026-12-10; U03, a recap after a join; U07, environment values in a third-party tool's results; the looks of W01, W02 and W04. "↻" keeps hiding when zoomed out (question 24 (b)). V14, the 220 roots speed case, is Mac Claude's: it is recorded again at a quiet `scripts/perf.sh record`, not on this branch.

### For the owner

Each is set out with its options in [requirements-diff.md](requirements-diff.md), "Open choices".

- **X01:** the "Not in it" line names a left-out summary by the conversation's name as it leaves, so two untitled ones read the same.
- **X01, a share of structure only:** the rule applies there too, as planned. If the answer meant shares with content only, one condition goes.
- **X03:** the 取网页 (fetch_page) card shows a long address whole, which can freeze the window; and "exact" copies show escapes.
- **X04:** Settings can still leave an embedding model on a Messages connection, without a word.
- **X06:** what is built is wider than "a waiting question": any user work for that server gives way to it.
- **X11:** the tooltips of 建议名称 (Suggest names) and 换一批 say "2–3 names"; up to three are offered.
- **To know, nothing to choose:** X09 draws an older answer's link of length 4 or 5 as text now; X12's code change was made without asking, since it only lowers the cost; X05 tells "this computer" by a loopback address.
- **Look:** these were drawn by their tests and are not committed: X01's dialog (Chinese dark, English light), X03's card and X04's picker and model form (both languages, light and dark), and X10's box with its link (both languages, light; the hint is a tooltip, so it is not in the picture). To draw them again:

```
MINDWEAVE_SCREENSHOT_DIR=$HOME/Desktop/fix-shots-4 MSBUILDDISABLENODEREUSE=1 dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~ShareContentGalleryTests|FullyQualifiedName~McpUiTests|FullyQualifiedName~MeaningSearchUiTests|FullyQualifiedName~OutsideQuoteUiTests"
```

- **Windows:** the owner said Windows testing can be done now. For the Windows tester, by this branch's SHA through the mailbox: the box's clear link and its hint (W01, X10); the approval card's copy, whose length counts `\r\n` there (X03); a key removal with Credential Manager refusing the delete (X02).

### How to try

In `mindweave.worktrees/fix-findings`, as for round 1:

```
scripts/daily.sh trial task/fix-findings --rebuild
```

### Held

Nothing new. V14 stays off this branch (above). Questions 29 to 52 and 56 still have nothing for this branch.

### Not verified

- **The full suite** has not run on round 4. Every run was a filtered run (fixes-4.md lists them per unit). The full suite runs later, alone on this Mac.
- **Windows hardware**: nothing of this branch ran on Windows; the items above go to the Windows tester.
- **CI**: the branch is not pushed, so no workflow has run.
- **The app itself**: no unit was tried in the running app; the looks were drawn by tests only, and the owner has not seen round 4's.
- **Real services**: no paid service was called. V15's cache miss and its cost rest on Anthropic's documentation, not on a real call. X06 ran against a stand-in that answers in parallel, so the tests show the cancellation, not that a server running one request at a time lets the answer through sooner.
- **The owner's data**: no migration and no stored name changed. X07 writes its line into the text of a quote it cuts, a form every quote already has. An older answer's flowchart with a link longer than 3 now shows as text (X09).

## Round 5

Built on 2026-12-12 for the owner's answers to round 4's open choices, given that day: "Yes, merge it", to "Accept the looks and my seven recommendations, then merge?". Round 4's looks (X03's card, X04's picker, X10's box) are accepted. There is no plan file: each answer is one unit, Y01 to Y04, and the three answers that keep something as it is have no unit. Built after `main` 0.9.13 was merged in (`bfe36e9`). One row per unit is in [fixes-5.md](fixes-5.md); this section is the summary. Every change to the requirements, the architecture and the decisions, all five rounds, is set out for the owner in [requirements-diff.md](requirements-diff.md).

### Result

- **4 units planned, 4 built.** After `bfe36e9`: 4 unit commits, 1 requirements commit (v0.81, with web-search.md W17), 2 design commits (ask-anywhere.md, W17 again), 3 follow-up commits after review and this report: 11 commits.
- **Review:** Y04 sound. Y01, Y02 and Y03 with problems; each has one follow-up commit ("Fixes: Y<nn>, after review: …"), and Y02's documents a commit of their own. For Y01, Y02 and Y03 the reviewer ran the unit's test on its parent commit and saw it fail for the finding's reason; Y03's committed test does not compile on its parent, so the reviewer ran it with the two lines that need the new members removed.
- **Requirements, architecture and decisions:** requirements v0.81 (§10.4.5, X03 (a)), marked "agreed by the owner, 2026-12-12 (X03)". No architecture or decisions change. Design notes, each in a commit of its own unless fixed with its code after review: web-search.md W17 (twice), ask-anywhere.md "The setting", sharing.md S6 and S7 (with Y01's follow-up).
- **Tests:** Y01 to Y04 each have a test that fails without the fix. The follow-ups add one per problem they close (Y02 two) or make the unit's test drive the real control (Y03); Y01's new theory is coverage of what is built.

### Units

| Unit | Answer | Outcome | Review | Follow-up |
| --- | --- | --- | --- | --- |
| Y01 | X01, the "Not in it" line, (c) | With content, the share dialog's "Not in it" line names a conversation whose summary stays home by both names: “未命名会话（火车全程）” / "Untitled conversation (Whole line)". One name when the two are the same. Only that line; the dots, the share's title and the file are as built. No requirement change. `85c917b`. | Problems: sharing.md S6 and S7 still described the old line; the one-name rule for equal names goes past answer (c) and had no test, nor did the English form; the gallery seeded equal names, so the screenshot showed one name. | `39f4971`: sharing.md S6 and S7; a theory over the English form, the Chinese form and equal names; the gallery's root is titled unlike its summary, so the screenshot shows both. The one-name rule is Mac Claude's own choice, for the owner to reject (below). |
| Y02 | X03, 取网页 (fetch_page), (a) | fetch_page reads no address longer than 4,000 characters, before any card; the model gets the reason in both languages and the run goes on; the step's title is cut there, never half a character. Requirements v0.81 and W17 (`660752c`); code `a157935`. | Problems: the address was counted with its fragment, which is never sent, so the model was told a false reason; the limit also refuses addresses that never get a card (pasted by the user, from search results or a page's links), wider than the question was framed; the code also counted the address as written, which §10.4.5 does not say; step titles stored before the rule, or brought in by a backup or an exchange file, were not cut. | `246cbc5` (W17), `f5bb110`: counted only as sent, without the fragment; a title is cut where a step is shown (4,100 characters, room for the tool's name). Two new tests. The wider scope is for the owner (below). |
| Y03 | X04, (a) | The model form's protocol picker does not enable Messages while the connection holds an embedding model, with a tooltip saying why; the Anthropic preset fills only its address there. `ask-anywhere.md` "The setting" (`a82f8a3`); code `b14faf8`. No requirement change (§10.11.3 item 1 already says it). | Problems: the real picker could still show Messages (Down or the wheel on the closed picker) while Chat Completions was saved, since the view model's change notice inside the binding's write is ignored; "Red before" in fixes-5.md came from a hand-adapted run; the tooltip told the user to remove the embedding model, which the form cannot do when it is the connection's only model; the preset quietly keeps the protocol, past the answer. | `f54fe66`: the picker goes back itself after the write; the test presses Down on the real, closed picker; the tooltip now ends "To use Messages, add another connection."; the row is corrected. The preset is for the owner (below). |
| Y04 | X11 | The tooltips and help text of “建议名称” (Suggest names) and “换一批” (Suggest others) say "up to three" names, both languages. `ee90a06`. | Sound. | None. |

### Kept as they are

By the owner's answers of 2026-12-12; no unit and no change:

- **X01, a share of structure only:** the conversation goes by its own name there too while its summary stays home (v0.76). Such a share's "Not in it" line is the fixed text, which names no conversation, so Y01 changes nothing there.
- **X03, "exact":** “复制参数” (Copy arguments) copies the card's formatted JSON, escapes and all; parsed, it equals what the server gets.
- **X06:** any user work for the same server cancels a request sent again only for room, or keeps it from being sent; architecture §6 as written in round 4 (`2e389c9`).

The three "to know" items of round 4 (X09, X12, X05) stand as reported.

### For the owner

Two points came up in round 5's review, past the answers. Each is built as said here; neither changes the requirements unless you choose so.

- **Y02, the reach of the 4,000-character limit.** It applies to every fetch_page address, also one read freely: pasted by you, from search results or from a page's links. §10.4.5 and W17 say so; your question and the v0.81 entry framed it as the card case. Options: keep, one rule (a real page address is far shorter); or apply it only where a card would be shown (the step's title is cut either way). Recommended and built: keep.
- **Y03, the Anthropic preset on a connection with an embedding model.** It moves the address to api.anthropic.com and quietly keeps Chat Completions. Options: keep; refuse the preset there too, its item not enabled with the picker's tooltip; or apply the address and say why the protocol stayed. Recommended: refuse it, one rule for both pickers. Built: keep.
- **Y01, one name when the two are the same:** Mac Claude's own choice, so a name is not said twice. Say if you want both names always.
- **To know:** on a closed protocol picker, Down from Chat Completions lands on Messages and goes back, so Responses is reached by opening the list, where disabled items are skipped.
- **Look, not yet seen by you:** Y01's dialog with both names and Y03's picker, both languages, drawn by their tests and not committed. To draw them again:

```
MINDWEAVE_SCREENSHOT_DIR=$HOME/Desktop/fix-shots-5 MSBUILDDISABLENODEREUSE=1 dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~ShareContentGalleryTests|FullyQualifiedName~MeaningSearchUiTests"
```

- **Windows,** for the Windows tester by this branch's SHA: the protocol picker's going back from Messages and its tooltip on a disabled item (Y03).

### How to try

In `mindweave.worktrees/fix-findings`, as for round 1:

```
scripts/daily.sh trial task/fix-findings --rebuild
```

### Not verified

- **The full suite:** run once on this round, after this report, alone on this Mac; its result goes to the merge, not into this file.
- **Windows hardware:** nothing of this branch ran on Windows.
- **CI:** the branch is not pushed, so no workflow has run.
- **The app itself:** no unit was tried in the running app; the looks were drawn by tests only.
- **Real services:** no paid service was called. fetch_page's limit ran against a stand-in.
- **The owner's data:** no migration and no stored value rewritten. A long stored step title is cut only where it is shown; an embedding model already on Messages is shown, not rewritten.
