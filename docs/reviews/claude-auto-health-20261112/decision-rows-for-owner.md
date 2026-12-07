# The parked low-priority rows, sorted for 1.0.0 (2026-12-07)

Source: the 44 rows marked 待决定 in "需要设计、迁移或你的决定（待办）" of `docs/reviews/claude-auto-health-20261112/low-triage.md`, plus three questions from the code findings. Each row was checked against the code at 07ae3fc (the patch sweep plus tune-maint), and the list was brought up to date with 0.8.13 (42e3668). Most were settled on 2026-11-25/27 in D-042 and `docs/design/diagnostics-and-upkeep.md` §1 and then built; the table was never updated. low-triage.md gives the same status per row.

In short: of the 44 rows, 26 are already solved, 4 go to the performance line, 6 are worth doing before 1.0.0 and 8 can wait. Two of the six need your answer (A1, A3); the other four need none (B), and two of those are done in 0.8.13. A2, A4 and A5 are the three questions from the code findings.

## Your answers (2026-12-07)

- **A1 contrast:** yes. Done in a787508 and 46c4425, with TextContrastTests. Fluent drew the placeholder at half opacity (1.5:1 light, 1.9:1 dark as drawn), so it is now drawn at full opacity in its new colour; the dark suggestion colour (4.3:1 on the input) was raised with the placeholder, as the same kind of text.
- **A2 Chinese font across the interface:** yes. Done in b7dd808: Chinese everywhere comes from the answers' list, Latin stays Inter. On macOS nothing changes; it shows on Windows and Linux.
- **A3 Mac build for others:** 1.0.0 does not ship a notarized macOS build; other people install it through GitHub.
- **A4 C1-5 step 2:** yes. Done in 641bb5e; the dialogs are pixel-identical before and after.
- **A5 architecture §16:** approved. Reworded in 0e5fc6d.

You approved the before/after comparison sheets for A1, A2 and A4 ("Looks good", 2026-12-07), so their look is confirmed.

## A. Your answers needed (recommendation first)

1. **Contrast of a few colours (a11y-i18n-5).** Main text passes easily (about 17:1). Four colours fail: the light placeholder in every text box (2.5:1), the light recommended question in the composer (3.2:1), the dark primary button's hover, which is lighter than at rest (3.4:1), and the dark placeholder (3.6:1). **Recommend:** raise those four to at least 4.5:1 (light placeholder and ghost text about #7A746F, dark placeholder about #8A93A3, dark hover darker than rest, about #4F67D9), add one contrast test, and leave the near misses (4.0 to 4.8:1). You see before/after screenshots first. Size S.
2. **The Chinese font across the whole interface (cross-platform-9).** Today only answers name a Chinese font list; everything else takes whatever the system falls back to, which differs on Windows and Linux. **Recommend:** use the same list for the whole interface, after screenshots. Mostly changes Windows and Linux. Size S.
3. **A Mac build for other people (cross-platform-4).** Your own Mac is covered: the daily build is a signed `Mindweave.app` with its icon. Nothing makes a build another person's Mac opens without Gatekeeper warnings. **Recommend:** decide first whether 1.0.0 ships on macOS. If yes: an Apple Developer ID (paid) with notarization, size M; if not, nothing now.
4. **C1-5 step 2** (the four dialogs drawn inline in `RootView.axaml` become views of their own; no change to the look). **Recommend:** leave it until the next dialog is added. Step 1, which closed the safety part (one list the language switch asks), is done.
5. **Architecture §16 says "one importer" (C4-3).** The code has one writer, one reading of the values and one set of shared rules, but a share and a manual backup each compare with the store in their own way. **Recommend:** reword the sentence to say that, as a commit for you to confirm.

## B. Before 1.0.0, no decision needed

6. **A second launch on Windows may not bring a visible window to the front (cross-platform-7).** Your hand test passed for a window hidden in the tray. A window behind a browser, or minimized, most likely only flashes in the taskbar, because the second process never hands over the right to come to the front. **Done in 0.8.13 (66e3321):** the second process calls `AllowSetForegroundWindow` before it signals. Not yet tried on Windows: one hand test with the window behind a browser and once minimized.
7. **The runtime inside a release build is whatever the build machine has (dependencies-3).** **Done in 0.8.13 (4110fa0):** both publish commands print the runtime version, and the daily build records it in `release.txt`. Left before 1.0.0: raise `global.json` to the current patch, a release checklist step.
8. **Two fixes to what the model is sent, with the agent line** (no visible change, no decision; ai-client-8 is in progress on that line together with C2-3):
   - **ai-client-8:** Chat Completions sends a context summary as a `system` turn in the middle of the conversation. Strict local servers (llama.cpp with `--jinja`, LM Studio, vLLM with some templates) refuse that with a 400, so a long branch stops getting answers. Fix: keep only the first system turn; put later ones before the next question. Messages puts them after the question, which also needs moving. Size S.
   - **requirements-6:** with a tight budget in a branch, the planner can summarize the conversation's last exchange while older parent text is still sent whole, so "explain step 2" loses what it refers to. Fix: summarize ancestors first and the newest exchange last. Size S.

## C. After 1.0.0, or not worth doing

- **a11y-i18n-6** (every sidebar row is a Tab stop): wait for the sidebar rework of performance-3.
- **a11y-i18n-8** (no reduced motion or high contrast): the motion is short and decorative; later, a Settings switch.
- **a11y-i18n-9** (screen reader: no speaker labels, notices not announced): only screen-reader users notice; later, start with the composer notice and a failed answer.
- **gap-summary-9** (two summaries can keep the same name now and then) and **gap-unprompted-3** (same-name naming sends the whole group, no cap): nothing is lost and a rename fixes it; one small later change covers both.
- **gap-branch-anchor-5** (a quoted table, list or code block is flattened): the model still gets the whole source answer; a quote format is a later product change.
- **dependencies-2** (no NuGet lock files): every version is pinned and nuget.org is the only source; D-042 already says to look again at 1.0.0, and the advice then is "not yet".
- **storage-9** (two summary references checked in code, not by the database): you chose on 2026-11-25 to wait until a migration touches those tables.

## D. Already solved (commit)

| Row | How | Commit |
| --- | --- | --- |
| gap-schema-3 | Every stored name is recorded against the schema version; changing one without a new version fails a test (D-048) | 7bd9725 |
| gap-schema-4 | Start-up says an upgrade is running, then where the backup is | 7bd9725 |
| gap-schema-5 | A database a restore replaced is listed and restorable; the "newer version" page says so | 7bd9725, cbce9d0 |
| gap-schema-6 | Restoring an older backup makes no second upgrade copy | 7bd9725 |
| gap-schema-7 | An old dangling row no longer stops an upgrade; only new ones roll it back (D-042) | 7bd9725 |
| errors-9 | After a failed retry, exit offers "Quit without saving" and says what is lost | 7bd9725 |
| observability-7 | Failure block, Settings › 诊断, the diagnostic package | e75d480, 2ca1194, ffb3cb2 |
| dependencies-4 | A message the renderer cannot draw shows as plain text with a note; malformed-input tests | 3bdcc05 |
| security-2 | Remove key, remove all keys, and a start-up sweep of keys nothing refers to | 197bc78, 5e40cae, 0f3fe5d |
| gap-native-interop-1 | Every key-store call gives up after 30 s with a readable message | 197bc78 |
| cross-platform-5 | The real key stores are tested in Windows CI and in the macOS full run | 40bf3d7 |
| ci-build-7 | `global.json` pins the SDK band, the analysis level is fixed | e175d82 |
| storage-8 | data-model.md matches the schema's rules | a9b8f1e |
| requirements-4 | Requirements §9.2 and the architecture now say questions and summaries share first-come order | 3f91d76, f7797a6 |
| gap-unprompted-6 | Requests without reported usage are counted apart (requirements §10.6) | ef6e8cf |
| gap-unprompted-7 | You chose to leave it; the cost is labelled approximate | 9774d40 |
| gap-summary-7 | Per-node layout is gone (D-035, D-038) | 4fc8d17, 19463c3 |
| a11y-i18n-7 | Selected sidebar rows show a tick (0.8.8) | 31b33d1 |
| architecture-4 | No optional constructor parameters; a composition test enforces it (D-042) | 9f33a9b and others |
| architecture-5 | One list of what is saved before the data closes | 74797d4, a3c1c61 |
| architecture-8 | One interface per Application service the Desktop uses, enforced by a test | 7bd9725 |
| ci-build-9 | Performance budgets run on every push to main; the gallery stays manual by your choice | 40bf3d7 |
| tests-7 | Hanging tests are ended and named; no coverage figure, by your choice | 40bf3d7 |
| tests-10 | Direct tests for the helpers named | 5c809b1 |
| docs-8 | Requirements §5.2 and §8.2 agree | 9ea2e6c |
| docs-9 | Shipped features are in requirements §10.6 | ef6e8cf, 4f44f04 |

Small leftovers inside solved rows, all internal: Stop could wait up to 30 s while a macOS keychain prompt was open (done in 0.8.13, c72865a: the key read takes the task's stop token); the "Tables by migration" table in data-model.md stopped at v19 (done in 0.8.13, 5a09755: up to v31); a new NuGet advisory can turn an old green commit red (loud and quick to fix; left as it is).

## E. The performance line

performance-3, performance-5, performance-7 and performance-9 stay with the performance line, as does gap-branch-anchor-8 from the quick-fix section.
