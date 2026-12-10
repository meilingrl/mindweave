# Health check before 1.0.0

Audited commit: `0bb7a90` (version 0.9.0). Design: [health-check-0.7.md](../../history/design/health-check-0.7.md), run again with five more promises for what was built since. Run 2026-12-08 to 12-09 as line A of the [compute day](../../design/compute-day-plan.md).

## How it ran

1. **Facts** by the scripts of the 0.7 batch, at the audited commit ([facts/](facts/)). The clone report was not refreshed: the detector is not installed and was not downloaded.
2. **Fifteen reviewers**, reading only: eleven promises (P1 to P11) and four code lenses (C1 to C4), with the caps of the design.
3. **A second reader per finding**, who got the finding without the reviewer's reasoning and tried to refute it. 51 findings: 50 stand, 38 of them in a corrected form, and 1 was refuted (C4-4).
4. **A reproduction per testable promise finding**: a failing test, or for the safety net a mutation that stays green. 36 of 36 reproduced, run with filtered tests in throwaway worktrees. P10-1 has no test: it is about how the build reaches another person.
5. **The session's own reading.** It checked P2-1 and P10-2 against the files, and ran P1-1's recorded test again itself: it fails on the same assertion. It did not read the other findings against the code line by line; they rest on the reviewer, the second reader and the recorded reproduction in each file under [repro/](repro/).

The mechanical full suite passed at the same code (`scripts/test.sh timings`, 2026-12-08: 4,436 passed, 225 not executed, 0 failed). `dotnet format`, the package audit and a Release start were not run in this batch.

## What to look at first

- **Loss of data or of privacy:** P1-1 (an erase after a restore deletes the only copy of what was written before the restore), P2-1 (a share carries an unticked branch's text inside a summary with branches), P3-1 (a tool result carries its server's secret to the model and into stored data), P2-4 (the diagnostic package can hold what a local tool server printed).
- **What blocks giving 1.0.0 to others:** P10-2 (the source package cannot be made at this commit, and nothing runs its check), P10-1 (on macOS the only route for another person is a terminal run), P6-1 (no test and no CI step starts the program), P2-3 (a file from a later version is called damaged; this must be settled before the first files leave).
- **Hangs from content the user did not write:** P11-1 (a flowchart link of thousands of dashes freezes the window at each opening), P11-2 (a small web page keeps a run busy past the limits and Stop).
- **A question taken back still acts:** P5-1, P5-2 and P9-5 are one class.

Several findings are a product choice before they are a fix (P1-1, P2-1, P2-3, P4-2 among them). Each finding's file under [repro/](repro/) names the choices.

## Promise findings

"Second reader" is the verdict of step 3; "corrected" means the claim stands in a narrower or different form, which the finding's file states.

**P1. Stored data survives every upgrade, backup, restore and erase** ([report](p1-stored-data.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P1-1](repro/P1-1.md) | After a restore, "Erase deleted content for good" deletes the only copy of everything written before that restore, as deleted content, without the warning the backup list gives | stands | reproduced |

**P2. What leaves or enters the app is safe and correct** ([report](p2-in-and-out.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P2-1](repro/P2-1.md) | A share with content carries what was said in an unticked branch, inside a summary with branches | stands | reproduced |
| [P2-2](repro/P2-2.md) | One quote of a long passage makes every share and manual backup that holds it unreadable to the app | stands, corrected | reproduced |
| [P2-3](repro/P2-3.md) | A file from a later version is called damaged, because the format version does not rise when a value is added | stands, corrected | reproduced |
| [P2-4](repro/P2-4.md) | The diagnostic package can hold what a local MCP server printed, which may be conversation content | stands, corrected | reproduced |

**P3. Keys stay safe and go only where the user chose** ([report](p3-keys.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P3-1](repro/P3-1.md) | A tool's result carries its server's secret to the model and into stored data | stands, corrected | reproduced |
| [P3-2](repro/P3-2.md) | A key replaced or dropped in the session it was saved in stays in the key store for good | stands | reproduced |

**P4. A run always ends in a state the user can read and continue** ([report](p4-runs.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P4-1](repro/P4-1.md) | On the Messages protocol, a run whose tools are all withdrawn fails on its next request (old P4-1, fix incomplete) | stands, corrected | reproduced |
| [P4-2](repro/P4-2.md) | The time limit ends the run with only a lead line when the model writes before its tool calls | stands, corrected | reproduced |

**P5. The model receives what the user thinks it receives** ([report](p5-model-input.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P5-1](repro/P5-1.md) | A branch still sends the answer of a question that was taken back, without the question; a new branch from the end brings a taken-back answer back | stands | reproduced |
| [P5-2](repro/P5-2.md) | A question taken back still feeds the tools and the 开 search of the questions after it | stands | reproduced |
| [P5-3](repro/P5-3.md) | A summary with branches reads a branch's questions as typed words only | stands, corrected | reproduced |

**P6. The safety net works** ([report](p6-safety-net.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P6-1](repro/P6-1.md) | No test and no CI step starts the program, so a broken start stays green | stands, corrected | reproduced |
| [P6-2](repro/P6-2.md) | The local-server proxy fix is tested for the model client only; the MCP transport and the embedding client have no test (P3-5 of health-0.7) | stands, corrected | reproduced |
| [P6-3](repro/P6-3.md) | The performance workflow has no baseline for its runner, so green means only under three times the class | stands, corrected | reproduced |
| [P6-4](repro/P6-4.md) | The licence notices that ship with the app are checked for seven names, not against what the build ships | stands, corrected | reproduced |
| [P6-5](repro/P6-5.md) | The number of desktop shards is written twice in ci.yml; raising only one silently leaves a shard's classes unrun | stands, corrected | reproduced |

**P7. Quoting from outside takes only what the user pointed at** ([report](p7-quoting.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P7-1](repro/P7-1.md) | Deleting a workspace drops the screen pictures that wait in it, and then no quote can be kept | stands, corrected | reproduced |
| [P7-2](repro/P7-2.md) | A selection longer than 20,000 characters is cut when it is kept, and nothing says so | stands | reproduced |
| [P7-3](repro/P7-3.md) | A rectangle is labelled with the window that was in front, not with what was pictured, and that window's title is sent | stands, corrected | reproduced |

**P8. Search by meaning matches the content, and text goes only to the chosen connection** ([report](p8-meaning-search.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P8-1](repro/P8-1.md) | Turning search by meaning off, or choosing another model, does not stop a build that is running | stands, corrected | reproduced |
| [P8-2](repro/P8-2.md) | The statement shown before a remote model is turned on names summaries and attachments, not conversations | stands, corrected | reproduced |
| [P8-3](repro/P8-3.md) | Moving the chosen embedding model's connection to another address sends everything there with no statement | stands, corrected | reproduced |
| [P8-4](repro/P8-4.md) | In the user's search, stored tool results take the places of passages by meaning and are then dropped | stands, corrected | reproduced |
| [P8-5](repro/P8-5.md) | One text the service always refuses stops the index for everything behind it | stands | reproduced |

**P9. What the app says about past conversations is true** ([report](p9-return-and-review.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P9-1](repro/P9-1.md) | A manual backup import that renumbers a conversation leaves its recap pointing at the wrong message | stands | reproduced |
| [P9-2](repro/P9-2.md) | An exported summary says it covers one conversation when it covers the conversation and its branches | stands, corrected | reproduced |
| [P9-3](repro/P9-3.md) | A question left open stays listed after the conversation answered it; for some recaps nothing ever replaces it | stands, corrected | reproduced |
| [P9-4](repro/P9-4.md) | The summary page's later-content note speaks of "this version" but is computed for the current one | stands, corrected | reproduced |
| [P9-5](repro/P9-5.md) | A question taken back counts as later content | stands, corrected | reproduced |

**P10. Another person can install, add a key and get an answer** ([report](p10-first-time.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P10-1](repro/P10-1.md) | On macOS the only route for another person is a terminal run, and the app's permission and login texts assume an installed application | stands | no test: not a code path |
| [P10-2](repro/P10-2.md) | The source package cannot be made at this commit, and nothing runs the check that would have said so | stands, corrected | reproduced |

**P11. Content the user did not write cannot hang, crash or steer the app** ([report](p11-untrusted-content.md))

| | Finding | Second reader | Reproduction |
| --- | --- | --- | --- |
| [P11-1](repro/P11-1.md) | A flowchart link of thousands of dashes freezes the window, each time the conversation opens | stands | reproduced |
| [P11-2](repro/P11-2.md) | A small web page keeps a run busy for a very long time, and neither the time limits nor Stop end it | stands | reproduced |
| [P11-3](repro/P11-3.md) | Web and third-party material can write its own end mark | stands, corrected | reproduced |
| [P11-4](repro/P11-4.md) | A third-party tool's input schema reaches the model unmarked, uncut and unseen by the user | stands | reproduced |
| [P11-5](repro/P11-5.md) | The approval card for a third-party call shows only the first 4,000 characters of what is approved | stands, corrected | reproduced |

## Code findings

A code finding is not reproduced by a test. Its check is the challenger of step 3, who argued the opposite; in all 13 that stay, a different shape than first proposed survived, and the finding's file gives the settled shape, its size and whether it breaks a rule written in `architecture.md`.

| | Finding | Challenger | Report |
| --- | --- | --- | --- |
| [C1-1](repro/C1-1.md) | Quoting from outside is a second surface of the application that the composition does not know | stays, with another shape | [C1](c1-structure.md) |
| [C1-2](repro/C1-2.md) | What a session starts and stops beside generation is listed by hand in three Desktop classes, and Application has no list | stays, with another shape | [C1](c1-structure.md) |
| [C2-1](repro/C2-1.md) | Three stored names are derived from C# identifiers, outside SqlNames and the stored-names guard | stays, with another shape | [C2](c2-hotspots-core.md) |
| [C2-2](repro/C2-2.md) | The coordinator tells work kinds apart by type, and the newest kind needed a fake request | stays, with another shape | [C2](c2-hotspots-core.md) |
| [C2-3](repro/C2-3.md) | IConversations and IModelSettings carry forms only tests call, some with default bodies that state wrong behaviour | stays, with another shape | [C2](c2-hotspots-core.md) |
| [C2-4](repro/C2-4.md) | The recommendation service wrote its request shell a second time for extend | stays, with another shape | [C2](c2-hotspots-core.md) |
| [C2-5](repro/C2-5.md) | Three small parts of the 0.7 C2 findings were left unbuilt, and the records list a finished part as open | stays, with another shape | [C2](c2-hotspots-core.md) |
| [C3-1](repro/C3-1.md) | What the network's details show of the selected dot is state of the whole page | stays, with another shape | [C3](c3-hotspots-desktop.md) |
| [C3-2](repro/C3-2.md) | A message row is one template with a lazy-host idiom written eleven times, and its actions arrive as twelve callbacks | stays, with another shape | [C3](c3-hotspots-desktop.md) |
| [C3-3](repro/C3-3.md) | A place in an answer has three records and three reveal paths | stays, with another shape | [C3](c3-hotspots-desktop.md) |
| [C4-1](repro/C4-1.md) | A stored value has two tables of names, and the one for the manual backup file is derived from C# identifiers | stays, with another shape | [C4](c4-redundancy.md) |
| [C4-2](repro/C4-2.md) | Searching a workspace by keyword and by meaning is written four times, with different halves | stays, with another shape | [C4](c4-redundancy.md) |
| [C4-3](repro/C4-3.md) | Asking a model outside a conversation has six gates and three outcome vocabularies, and the pages disagree on which failure leads to Settings | stays, with another shape | [C4](c4-redundancy.md) |
| [C4-4](repro/C4-4.md) | The recap service writes one recap in two methods | falls | [C4](c4-redundancy.md) |

## Found sound

Each reviewer's report starts with what it read and found sound. In short: every migration to v32 only adds or copies in full, with a verified backup before each upgrade; the fixes of the 0.7 batch for P1 to P3 hold; a saved key goes only to the host it was saved for, and channels cannot reach each other's keys; writer and reader of shares and backups agree field by field except where P2-2 says.

## Not looked at

Look and feel, accessibility, performance beyond P6-3, real services, and Windows hardware: every Windows claim is read from code.
