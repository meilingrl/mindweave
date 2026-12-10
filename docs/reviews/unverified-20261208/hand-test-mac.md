# Hand tests in real macOS windows (group 2), 2026-12-10

The 29 items of group 2 in [items.md](items.md), as checks in the real app on this Mac. None has been run. The sweep
changed only tests, so the build under test is `main` at `0bb7a90` (0.9.0) or any later commit.

Each check says what you do, what it checks and what passing looks like. Separate checks stay separate: one can fail
while the next passes. A step an ordinary user would not take is marked **Testing shortcut**, with the reason.

## How to start

**A. A fresh data folder** (most checks). From the main checkout:

```bash
cd ~/Developer/Projects/mindweave
MINDWEAVE_DATA_DIR="$HOME/Library/Caches/mindweave-handtest-a" dotnet run --project src/Mindweave.Desktop
```

This is a Debug build on the `dev` channel: it never opens your daily data, and its key goes to the `Mindweave.dev`
keychain entry. The first start opens in English. In the guide, connect your usual model (for example deepseek-flash)
and create a workspace.

**Content to work with.** Ask three short questions in one conversation, for example: "Explain Euler's identity, with
the formula", then "Why does it matter?", then select a phrase in an answer and make a branch from it, and ask one
question there. This costs a few cents. Checks marked **[model]** ask the model again; together about 15 short
questions.

**B. A second fresh data folder**, only for check 12. **Testing shortcut:** it stands in for another person who
receives your shared file. Start it beside A (each folder has its own lock):

```bash
MINDWEAVE_DATA_DIR="$HOME/Library/Caches/mindweave-handtest-b" dotnet run --project src/Mindweave.Desktop
```

**C. A trial copy of your data**, for checks 31 to 33, which need a large workspace, a long conversation or a compressed
one. `--own-keys` keeps the trial away from your daily keys; these checks ask nothing.

```bash
scripts/daily.sh trial --own-keys
```

**Afterwards.** Quit every Mindweave window, then remove the folders. Optionally first press Settings › Data and storage
› Remove all keys… in A, which removes the keys of the `dev` channel.

```bash
rm -rf "$HOME/Library/Caches/mindweave-handtest-a" "$HOME/Library/Caches/mindweave-handtest-b"
```

## Files and panels (folder A)

1. **panels-0.6.13-1 · Picking attachments through the file panel.** In the input, press Add attachment › File…, and
   pick a PDF and a text file with ⌘-click. Then Add attachment › Image…, and pick a PNG.
   *Checks:* the macOS panel works in the real app, the case D-040 is about (a panel that stops taking clicks).
   *Passes when:* the panel takes every click, including in its location menu and sidebar; the three files appear as
   attachments in the input; Cancel in the panel adds nothing. **[model]** Send a question about the PDF: it is answered.

2. **panels-0.6.13-2 · Quitting from the Dock while a panel is open.** Type a draft in the input and do not send it.
   Open Add attachment › File… and leave the panel open. Right-click Mindweave's Dock icon › Quit.
   *Checks:* a quit request that arrives while an app-modal panel is open.
   *Passes when:* the app does not freeze and needs no Force Quit. Either it quits at once, or it quits once you close
   the panel. Start A again: the draft is still in the input. Note which of the two happened.

3. **backup-0.6.26-2 · Manual backup in a real window.** Open the workspace menu at the top of the sidebar › Back up to
   a file….
   *Checks:* the dialog in the real window.
   *Passes when:* the workspaces are listed, all ticked, with a size; unticking all says "Tick at least one workspace.";
   nothing is cut off; the dialog closes with Esc.

4. **backup-0.6.26-3 · Manual backup's save panel.** In the same dialog, press Save…, keep the suggested name and save on
   the Desktop.
   *Checks:* the native save panel and the file it writes.
   *Passes when:* the suggested name is "Mindweave" and the date, ending `.mwbackup` once (not `.mwbackup.mwbackup`);
   progress shows; the file is on the Desktop.

5. **backup-0.6.26-3 · Cancelling the save panel.** Open the dialog again, press Save…, then Cancel in the panel.
   *Passes when:* the dialog says "Cancelled. No file was saved." and no new file appears.

6. **backup-0.6.26-4 · A backup file dropped from Finder.** Drag the `.mwbackup` file from the Desktop onto an empty part
   of A's window (not the input box).
   *Checks:* a real Finder drag reaches the import; the headless tests only raise the drop event.
   *Passes when:* the "Import a manual backup" dialog opens and reads the file. It is A's own backup, so it finds
   little or nothing new; close it.

7. **import-0.6.18-2 · Import through the open panel.** First save a share: in the sidebar, the conversation's row menu
   › Share…, tick to include content, Save…, save on the Desktop. Then the workspace menu › Import….
   *Checks:* the native open panel for import.
   *Passes when:* the panel is titled "Import a shared file or a manual backup"; `.html`, `.htm` and `.mwbackup` files
   can be picked and others cannot; picking the share opens "Import a shared file", which says everything in it is
   already here. Close it.

8. **import-0.6.18-1 · A shared file dropped from Finder.** Drag the share's `.html` file from the Desktop onto an empty
   part of A's window.
   *Passes when:* "Import a shared file" opens, as in check 7. Dropping it on the input box attaches it instead; that is
   expected.

## Sharing in a real window and in a browser

9. **share-0.6.13-6 · The share dialog's list.** In A, open Share… on the conversation that has the branch.
   *Checks:* the list "Conversations to share" and the card of what a reader can read, in the real window.
   *Passes when:* unticking the conversation also unticks its branch; ticking the branch ticks the conversation above
   it; the counts under "What the file will hold" follow each tick; the card "Anyone who has the file can read" changes
   when content is ticked; nothing is cut off, also with the window made small.

10. **share-0.6.13-2 · The shared page in Safari.** Open the share from check 7 in Safari.
    *Checks:* the page's script, folds and formula fonts, which run only in a real browser.
    *Passes when:* the tree of the conversation and its branch is shown; an answer folds and unfolds on a click; Euler's
    formula is drawn as a formula, not as `$…$` text, in KaTeX's fonts; the branch mark sits at its passage; the foot
    says the file can be opened in Mindweave. Optional: Safari's Web Inspector › Network shows only the file itself.

11. **share-0.6.13-3 · The shared page in Firefox.** Only if you choose to install Firefox; it is not on this Mac. The
    same steps and the same passing as check 10.

12. **import-0.6.18-5 · A shared page with a continuation.** In B (Testing shortcut above), Import… the share from check
    7 and import it. Open the imported conversation. **[model]** Ask one question at its end: it starts a conversation
    of your own that continues it. Share that conversation from B with content, and open the file in Safari.
    *Checks:* how the page shows a continuation of a received conversation.
    *Passes when:* the imported part and your continuation are both on the page, the continuation under the
    conversation it continues, and the page says which part is received; folds and the formula work as in check 10.

## Settings and data (folder A)

13. **bilingual-1 · The language switch in a real window.** Settings › Appearance › Language › 简体中文. Then click
    Mindweave's item in the menu bar (the quoting item).
    *Checks:* the switch reaches the window and the menu-bar item's menu, which exists only in a real session.
    *Passes when:* the window is Chinese at once, with no restart, on the page you were on; the menu-bar menu is Chinese.
    Switch back to English: both are English again.

14. **bilingual-1 · A switch while an answer streams. [model]** Ask for a long answer ("Write 800 words on the history of
    the slide rule"). While it streams, switch the language.
    *Passes when:* the answer keeps streaming without a break or a repeat, and the draft in the input stays.

15. **note-0.6.38-1 · The personal note.** Settings › Personal note. Type a short note. Then paste a text of more than
    500 characters.
    *Checks:* the note box in the real window: the counter, the limit and saving.
    *Passes when:* the counter reads "n / 500"; the pasted text stops at 500 with "500 / 500 · the limit; no more can be
    typed"; after quitting and starting A again, the note is there. The summary titles show nothing on screen; how a
    model uses both is in [real-services.md](real-services.md).

16. **connections-0.6.42-5 · Several connections.** Settings › Model connection › Add connection. Add a second service
    you have a key for (Kimi, GLM or Qwen, say); you type its key.
    *Passes when:* both connections are listed with their models; the new one's row is marked at once after saving; the
    model picker beside the input lists both. **[model]** Pick the second and ask: the answer names that model under it.
    Remove model and Remove connection then take it away, and the picker follows.

17. **failures-0.6.36-2 · A failure you can read.** **Testing shortcut:** in Settings › Model connection › Edit, change
    the model name to one that does not exist (`no-such-model`). It makes a request fail on purpose. Ask a question.
    *Checks:* the failure block in the real window.
    *Passes when:* the answer shows what failed (the model or address was not found), what to do and a link to the
    setting; Details show time, model, status, request ID if the service sent one, duration and the service's text; Copy
    details, pasted into TextEdit, holds no key and no conversation text. Put the model name back.

18. **diagnostics-0.6.40-2 · The diagnostics page.** From the failed answer of check 17, press "Show in request list".
    Then switch between Failures only and All, and open two rows.
    *Passes when:* the failed row opens in place with its details; usage, cache ("not reported" when the service did not
    say, never 0) and timings read sensibly; the page scrolls smoothly; nothing is cut off.

19. **diagnostics-0.6.40-3 · The diagnostic package's save panel.** On the diagnostics page, Export diagnostic package….
    Untick "Model names and service hosts". Save… and save on the Desktop.
    *Passes when:* the dialog lists what will be in the package before anything is written; the save panel opens and
    the file is written; inside it, models and hosts read "model 1" and "host 1", no key appears and your home folder is
    written as `~`.

20. **upkeep-0.6.34-2 · Old data replaced by a restore.** Delete a conversation (row menu › Delete): a backup "Before
    deleting a conversation" is made. In Settings › Data and storage › Available backups, restore that backup.
    *Checks:* the replaced database in the real window. Restoring is not everyday use, but it is what this item is about.
    *Passes when:* the window comes back with the deleted conversation; the list now has "Old data replaced by a
    restore"; restoring that entry brings back the state before (the conversation deleted again).

21. **upkeep-0.6.34-2 · Quit without saving.** Optional. **Testing shortcut:** a save on quit must fail twice, which
    needs a full disk. A small disk image (no admin rights) gives one:

    ```bash
    hdiutil create -size 40m -fs HFS+ -volname mwfull "$HOME/Library/Caches/mwfull.dmg"
    hdiutil attach "$HOME/Library/Caches/mwfull.dmg"
    MINDWEAVE_DATA_DIR=/Volumes/mwfull/data dotnet run --project src/Mindweave.Desktop
    ```

    Skip the model in the guide and create a workspace. Fill the disk in Terminal:
    `dd if=/dev/zero of=/Volumes/mwfull/filler bs=1m` (it stops when the disk is full). Type a draft in the input and
    press ⌘Q.
    *Passes when:* the exit says some content couldn't be saved; "Try quitting again" fails again; then "Quit without
    saving" is offered, lists what would be lost (the draft), and quits. If the first ⌘Q quits at once, the setup did
    not reach a failed save: note it; that is not a failure of the app. Afterwards:
    `hdiutil detach /Volumes/mwfull && rm "$HOME/Library/Caches/mwfull.dmg"`.

22. **erase-0.6.43-2 · Erasing for good.** Delete another conversation. Settings › Data and storage › Erase deleted
    content for good….
    *Passes when:* the dialog first looks for backups that still hold deleted content and lists them; Erase shows
    "Rewriting the database and replacing the backups…"; afterwards those backups are gone and one backup is badged
    "Made when erasing"; searching for a word only the deleted conversation held finds nothing.

23. **keys-0.6.35-2 · Removing a key while it is in use. [model]** Ask for a long answer. While it streams, Settings ›
    Model connection › Remove key.
    *Checks:* the question shown when requests use the key, and stopping them.
    *Passes when:* it asks first; Cancel keeps the key and the answer goes on; asked again, "Stop them and remove" stops
    the answer, keeping what was written, and the key box reads "Not saved yet". Type the key again afterwards.

24. **keys-0.6.35-3 · A locked keychain.** **Testing shortcut:** it locks your login keychain for every app until you
    unlock it. In Terminal: `security lock-keychain "$HOME/Library/Keychains/login.keychain-db"`. Then ask a question in
    A and press Cancel at the system's unlock prompt.
    *Passes when:* the window keeps responding; within about 30 seconds the answer fails with "the system credential
    service is unavailable (it may be locked); unlock it and try again".

25. **keys-0.6.35-3 · Unlocking at the prompt. [model]** Ask again, and this time unlock at the prompt with your
    password.
    *Passes when:* the answer comes as usual.

## Charts and branches (folder A)

26. **charts-0.8.12-1 · Charts in a real window. [model]** Ask "Draw the steps of making tea as a flowchart" and "Show
    how a day of 24 hours is spent as a pie chart".
    *Passes when:* both are drawn in the app's font and colours; a wide chart scrolls sideways inside the answer; Show
    text and Show chart switch between the two; in Settings › Appearance › Dark the chart follows. If the model writes
    no chart, note it; that belongs to [real-services.md](real-services.md) (charts-0.8.12-3).

27. **charts-0.8.12-4 · A chart on the real clipboard.** On a drawn chart, press Copy. In Preview, File › New from
    Clipboard. Then paste into a TextEdit document in plain text.
    *Passes when:* Preview shows the chart as drawn, sharp; TextEdit gets the Mermaid text.

28. **charts-0.8.12-5 · A chart's save panel.** Press Save as image, keep the name, save on the Desktop.
    *Passes when:* the save panel suggests "Chart" as a PNG image; the file opens in Preview and shows the chart as
    drawn.

29. **newbranch-0.6.32-1 · Renaming by double click.** In the sidebar, click a row that is not open, then double-click a
    row.
    *Passes when:* the first click opens the conversation as before; the double click opens the name box with the name
    selected; typing replaces it and Return saves; Esc leaves the name as it was.

30. **newbranch-0.6.32-4 · 新建分支 (New branch).** On a conversation page, press New branch. Also open a row's menu and
    choose New branch there. **[model]** Ask a follow-up in the new branch.
    *Passes when:* each makes a branch under that conversation in the sidebar, which continues from its end; the
    follow-up is answered there, with the whole conversation as context.

## On a trial copy of your data (C)

31. **perf-0.8.16-1 · The sidebar of a large workspace.** Open your largest workspace. Scroll the sidebar from top to
    bottom with the trackpad, fast, then with Page Down and Page Up.
    *Passes when:* scrolling is smooth; rows never stay blank; no pause you notice. Note any stall and where.

32. **perf-0.8.16-2 · A long conversation.** Open your longest conversation. Scroll from top to bottom and back, and jump
    to the end.
    *Passes when:* it opens within about a second; long answers with formulas or code draw without stalls; the reading
    place stays where you leave it.

33. **ctxnotes-0.7.15-1 · The context notes in the context details.** Open a long conversation whose earlier part was
    compressed, or one with a PDF attached early on. Click the context ring.
    *Passes when:* the rows "Context summaries" (上下文摘要) and "Attachments" (附件) say their detail short and muted;
    hovering a row shows the whole in its tooltip; nothing is cut off, in English and in 简体中文. In English at large
    sizes the detail may end in "…": that was your choice.

## Report

One line per check: the number, the id, pass or fail, and a note on what you saw. Items with more than one check
(backup-0.6.26-3, bilingual-1, upkeep-0.6.34-2, keys-0.6.35-3) pass when all their checks pass.
