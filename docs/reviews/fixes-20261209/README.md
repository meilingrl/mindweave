# Fixes after the compute day: the batch report, 2026-12-09 to 2026-12-10

Branch `task/fix-findings`, from `task/test-tuning` at `def1c0e` (0.9.0 at `0bb7a90`, plus the test tuning). It was made for the owner's answer to question 1 of 2026-12-09: "Fix all the problems found so far, as far as possible." Every unit was reviewed by an independent reader, and every problem the review found was followed up on this branch. Nothing here is merged into `main`. STATUS.md, `docs/changes.md` and the version are not changed.

| File | Holds |
| --- | --- |
| [plan.md](plan.md) | The plan: sources, rules, the 41 units with their choices and first-failing tests, and what was held and why |
| [fixes.md](fixes.md) | One row per unit: what changed, the test and its red run, what was run, what was not, and the follow-up after review |
| This file | The outcome, the review's verdicts, the owner's open choices, and what was not verified |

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
