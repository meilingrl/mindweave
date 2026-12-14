# Release material for 1.0.0 · 2026-12-09

Four documents were drafted for people who will use Mindweave 1.0.0. Each was then reviewed by an independent reader. This folder keeps one table per document and the questions only the owner can settle.

## What was drafted

| File | What it is |
| --- | --- |
| [docs/install.md](../../install.md) | Installing Mindweave from GitHub on macOS and Windows, first open, permissions, updating, where the data lives, and removing it |
| [docs/user-guide.md](../../user-guide.md) | A guide for someone who has never used Mindweave: one section per task, with steps and the controls named as the English interface shows them |
| [docs/release-notes-1.0.0.md](../../release-notes-1.0.0.md) | What 1.0.0 does, platforms, known limits and upgrading; marked as a draft until the owner sets the version and date |
| [README.zh-CN.md](../../../README.zh-CN.md) | A Chinese version of the repository README |

## How each was reviewed

An independent reader, not the drafter, checked every claim against the code, the UI text (`UiText`, the views) and the designs. Control names were checked against what the product shows, in both languages. The Chinese README was compared with the English README line by line, and its terms with the glossary in [architecture §2.3](../../architecture.md).

Each problem was checked against its evidence before the page changed. A problem was either fixed in the draft or left for the owner. None was refuted.

| File | Claims checked | Problems | Fixed | For the owner | Table |
| --- | --- | --- | --- | --- | --- |
| docs/install.md | 112 | 19 | 17 | 2, and 10 notes moved out of the page | [install.md](install.md) |
| docs/user-guide.md | 240 | 30 | 25 | 5 (6 questions: one fix leaves its tooltip to the owner) | [user-guide.md](user-guide.md) |
| docs/release-notes-1.0.0.md | 131 | 30 | 24 | 6 | [release-notes.md](release-notes.md) |
| README.zh-CN.md | not counted | 14 | 7 | 7 | [readme-zh.md](readme-zh.md) |

The install page had a "Not decided yet" section that named development tooling. It was taken out of the page, so it does not ship. Its ten notes are kept in [install.md](install.md), under "Notes moved out of install.md".

The README.zh-CN table first said 8 fixed and 6 for the owner. Its rows say 7 and 7; the summary line was corrected to match.

## For the owner

Gathered from the four tables. An item raised in more than one table appears once.

**How 1.0.0 ships**

1. **Is there a macOS download?** D-066 can mean a download that is not notarized, or no macOS download at all. The install page and the release notes assume a download. The Chinese README says there is no ready-made package and to build with the .NET SDK (from the run guide). One answer settles all three. (install 1; readme-zh)
2. **Which Macs, and which minimum versions.** No source supports Intel, and whether `osx-x64` ships is open. No minimum macOS is set for release builds (start at login needs 13; the daily Info.plist says 12.0). Windows 10 and Windows on Arm are not addressed. (install notes 4, 5; release notes)
3. **Sign the macOS release with a stable self-signed certificate?** It would keep the Accessibility permission and keychain access across updates. It means keeping a signing key. (install 2)
4. **How a release is built.** Nothing publishes a release yet: no workflow or script builds, packages or uploads one. There is no release app bundle or bundle id, no fixed asset names and no checksums. The Windows build is a zip with no installer or code signing. (install notes 1, 2, 3, 6, 7)
5. **Linux wording.** "Not supported" or "no build". (release notes)

**Product text shown to everyone**

6. **The Erase all data dialog names the daily build.** `UiText.EraseAllNotReached` says the erase does not reach "the copies the daily build's script keeps" (日常构建脚本保留的副本). A release build shows this to everyone, against the rule that builds for others present only as Mindweave. It needs a UI text change before 1.0.0. (install note 8; user guide 3; release notes)
7. **New conversation or New exploration.** The sidebar button says New conversation (新会话). Other texts say New exploration (新探索). Pick one; the documents will follow. (user guide 5; release notes)
    **Done, 2026-12-14.** New exploration (新探索) names every control that opens the blank page (`dd111e3`); New conversation (新会话) is only the name of an untitled conversation. The guide and the release notes follow.
8. **Skip introduction tooltip.** It says the button creates a workspace; it only goes to the workspace step. (user guide 1)
    **Done, 2026-12-14.** The tooltip reads "Go straight to creating a workspace; you can connect a model later in Settings" (`cda1276`). The guide already said so.
9. **Settings › Quoting on Windows.** The section shows on Windows. Its button uses the macOS name **Open System Settings**, and the two permission rows show as allowed. Decide the Windows label and whether the guide covers it. (user guide 2)
    **Done, 2026-12-14.** On Windows the section shows no permission rows, and the button beside start at sign-in is **Open Settings** (打开设置), shown only while Windows has Mindweave's startup turned off (`948e1ca`, `0aa6e3c`). The guide says both.
10. **Data folder path.** A release build keeps its data in `…/Mindweave/release/`. The guide prints the parent folder. Print the full path, which names the channel, or point to **Data folder** in Settings. (user guide 4)
    **Done, answer (a), 2026-12-11.** The guide §23 says the data folder is a folder inside the parent, and that **Data folder** in Settings shows its exact path.
11. **"Claude" as a provider name.** Keep "Anthropic (Claude)" and "Claude shows its reasoning"? They name Anthropic's models, as the UI does. (user guide 6)
    **Done, answer (a) keep, 2026-12-11.** Nothing changes: the guide keeps both, as the UI shows them.

**Release notes**

12. **"Upgrading" in the first release.** A reader has no earlier release. Say that first-time users can skip it, or drop it. (release notes)
    **Done, answer (a), 2026-12-11.** The section stays, and its first line says that first-time users can skip it.
13. **"Not in 1.0.0".** The phrase suggests an account, sync and a free trial come later. Sync is only a direction, and the trial has no schedule. (release notes)
    **Done, answer (a), 2026-12-11.** The line now reads "Mindweave has no account, sync or free trial."

**The two READMEs**

14. **README.md must catch up, or the Chinese must go back.** The Chinese README now has three changes the English one lacks: the interface starts in English and where to switch; what using the app takes; and that the Messages check was blocked. AGENTS.md "Language and writing" rule 6 wants the two to change in the same commit. README.md is the owner's to change. (readme-zh)
    **Drafted, answer (a), 2026-12-11; waits for the owner's yes.** One commit, "For the owner's yes: …", adds the three to README.md and brings the matching Chinese lines up to date: the downloads (macOS 15 on Apple silicon, Windows 11 x64) replace "no ready-made package", the model service follows the install page, and the probe row adds that the app's Messages support later passed three real checks (0.6.42). The probe's own Messages check of 2026-10-23 is still blocked: nothing reran it. Reverting that commit alone takes the draft back out. Like the install page, the downloads line is true only once 1.0.0 is on the Releases page; if this merges into `main` before then, the READMEs describe an empty page.
    **Done, 2026-12-14.** The owner: approval of the release material depends only on whether it is the material as of the moment v1.0.0 is announced. It merged into `main` as 0.9.25 with `main` 0.9.24 merged in first, and nothing in `main` contradicts it, so the two README commits (`89cc636`, `e845aca`) go in with it.
15. **Terms and wording in both READMEs.** 总结网络 never shows in the app (it says Mindweave): keep it, or gloss it once. One word for the owner (用户 or 项目所有者). 正文间距, or 正文排版. A marker such as （英文） on links to English-only documents. (readme-zh)
    **Done, all as recommended, 2026-12-11.** Both READMEs gloss the term once: 总结网络（界面中显示为 Mindweave）, "summary network (shown in the app as Mindweave)". Both say 项目所有者 / owner. The prototype link reads 正文排版. Chinese links to English-only documents carry （英文）.
16. **What the READMEs point to.** The pointer to `docs/reviews/README.md` is dead in the source package. The folder `claude-design-readiness-20261024-172436` carries an agent name. Linked documents one click away carry development and agent names (evolution.md is a living document; the rest are frozen). Four more prototypes the owner judged from are not listed. (readme-zh)
    **Done, answer (a), 2026-12-11.** Both READMEs drop the pointer to `docs/reviews/README.md` and list the two chosen baselines, app-icon and share-page. `docs/evolution.md` was reworded in a commit of its own: it no longer names the development agent or the old parallel tracks. The folder name is question 9, not this item.
17. **Links to the new pages.** Neither README nor the run guide links to the install page or the user guide yet. The release notes link to the install page. (install note 9)
    **Done, answer (a), 2026-12-11.** Both READMEs and the run guide now link the install page and the user guide.
18. **This folder in the source package.** The notes moved out of install.md name development tooling (the daily build, its bundle id and script). Whether this batch gets an `export-ignore` line in `.gitattributes` is open. (install)

## What was not verified

No claim was checked in a running app. The screen and the test suite were in use by other lines of work, so every check was made by reading code, UI resources and designs. The owner's read-through of the four documents in the app is the check that remains.

The steps for a blocked first open on macOS and Windows follow the systems' own behaviour. They have not been tried with a Mindweave download, because no release build exists yet.

## Refresh for 0.9.22 · 2026-12-14

**Why.** The material was written at 0.9.0. Twenty-two merges followed, and the owner approves the material only if it describes Mindweave as it will be at 1.0.0. The branch took `main` at 0.9.22 (`e8643fb`), and each version section of `docs/changes.md` from 0.9.1 to 0.9.22 was read for what a user sees, installs or builds. Each fact was checked against the code, the UI text and `scripts/release.sh`.

**What changed.**

- macOS signing: the build is signed with Mindweave's own certificate, not an Apple Developer ID, and not notarized (0.9.10, D-066). The install page's update step says permissions should carry over, since every release uses the same certificate; the keychain may still ask (not verified).
- Search by meaning: an embedding model only on a Chat Completions or Responses connection; such a connection cannot switch to Messages or the Anthropic preset (0.9.14, 0.9.16). What turning it on sends now includes conversations, as the dialog says.
- MCP: each tool's inputs in Settings and "Copy arguments" on its card (0.9.14).
- Sharing: a summary written with an unticked branch stays out (0.9.14).
- Manual backup: a received copy of your own conversations becomes yours (0.9.16, D-067).
- The service URL is used as typed, and many services need `/v1` (F12, 0.9.17).
- Known limits: the slow layout of hundreds of branches is gone (0.9.14).
- Upgrading: 1.0.0 is the first release, so it names an earlier Release build, such as one made with `dotnet publish`.
- Run guide: .NET SDK 10.0.405 or a later 10.0.4xx patch (`task/sdk-405`); the three protocols and a local server; a macOS run from source cannot start at login; the downloads come from `scripts/release.sh`. The READMEs name the same SDK, in a commit of their own for the owner's yes.

**Owner items above, now settled.** 1 to 4: a macOS download, signed with a self-signed certificate and not notarized, for macOS 15 on Apple silicon, and Windows 11 x64, both built by `scripts/release.sh` (0.9.10). 5: "Not supported". 6: the Erase all dialog no longer names the daily build in builds for others (0.9.10, 0.9.14). 18: `docs/reviews/` stays out of the source package by the broad rules of 0.9.9. Item 14 is done (above). Items 7, 8 and 9 are done (see below).

**Second pass, 2026-12-14.** After main 0.9.23: items 7 to 9 were already fixed in the code, and the guide and the release notes now use New exploration, the visible heading Questions left open, and the Windows Quoting section as it is. F12 is built (`8a29d10`): after a 404 from an address with no version at its end, Test connection and the model list suggest `/v1`, and the address stays as typed. The known-limit line and the guide's §3 note say so.

**Not verified.** Nothing was checked in a running app. The charts' look is not described, so `Styles/Charts.axaml`, which never applies, needed no line.
