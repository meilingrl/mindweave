# P1: Stored data survives every upgrade, backup, restore and erase

## P1-1: Restoring a backup from the storage page deletes the originals of every attachment added since, and the "Before restore" backup cannot bring them back

**What the user does.** On the storage page the user restores an older backup (an upgrade backup, or one made before a delete, to get a deleted conversation back). The dialog says: "Before restoring, your current data is first saved as a 'Before restore' backup, which you can restore from this list later" (`src/Mindweave.Desktop/Text/UiText.Backups.cs:32`). Later the user restores that "Before restore" backup to return to the data they had.

**What goes wrong.** Every attachment added after the older backup was made has lost its original file. Its row is back, so the attachment shows in the conversation, but as 原件缺失: an image cannot be viewed or sent again (an image has no extracted text, so nothing of it is left), and a PDF or DOCX keeps only its extracted text. The files are deleted within seconds of the first restore, without a word, and no later step can undo it.

**The path.**

1. `BackupRestoreViewModel.HandOverAsync` makes the kept copy with `BackupAsync(BackupReason.BeforeRestore)` (`src/Mindweave.Desktop/ViewModels/BackupDialogs.cs:215`). That is `SqliteBackupFiles.CreateVerified` only: a `VACUUM INTO` copy of the database (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:250`). No original is copied beside it; `CopyToBackupAsync` is called only by the two delete flows (`ConversationDeletion.cs:142`, `WorkspaceDeletion.cs:160`).
2. `SqliteDatabase.RestoreInPlaceCore` puts the older backup in place and, because the kept copy exists, deletes the files it had moved aside: `if (File.Exists(keptCopy)) _backups.DropReplaced(replacement)` (`SqliteDatabase.cs:180`). No "replaced" database is left.
3. The new session continues as a start does: `StartupCoordinator.LoadAfterOpenAsync` runs `resources.CleanUpAsync` in the background (`src/Mindweave.Application/Startup/StartupCoordinator.cs:133`), which ends in `FileResourceBlobStore.SweepAsync` (`src/Mindweave.Application/Resources/ResourceService.cs:201`).
4. The sweep counts as referenced only the hashes in the open database and in "replaced" databases (`src/Mindweave.Infrastructure/Resources/FileResourceBlobStore.cs:273`, `:290`–`:306`). Backups are left out on purpose ("Backups do not"). Every file in `resources/` that the older database does not name is deleted (`:325`–`:343`).
5. Restoring the "Before restore" backup brings the rows back. `TryRecover` looks for a missing original only in `backups/*.resources/` folders (`FileResourceBlobStore.cs:196`–`:244`); the "Before restore" backup has none.

The restore from the recovery page does not have this problem: it keeps the replaced database, and the sweep reads it. The rule "the old database left behind by a restore keeps its originals" (`docs/design/attachments.md` §Q4, architecture §15.2) is what the in-app restore silently drops when it trades the replaced database for a backup file. No test restores in place with an attachment present (`InPlaceRestoreTests`, `BackupRestoreUiTests`, `ResourceStoreTests` do not combine the two).

The cause is one rule: the sweep takes the database that is open as the whole list of what is needed, and backups never count. Two more cases follow from the same rule.

- A start that finds no `mindweave.db`, or a zero-length one, makes an empty database and reports it ready (`SqliteDatabase.cs:446`–`:455`, `:540`–`:551`). The same background sweep then deletes every original that no "replaced" database names, while the backups in the folder still name them. The 2026-11-12 batch rated this start low as "a silent empty start, recoverable without loss from the in-app backup list" (storage-4). Attachments came later; for them that is no longer true.
- `scripts/daily.sh` (`backup_db`, lines 99–110) copies only `mindweave.db` into the folder it keeps to survive a disk failure; `trial` is the only command that copies `resources/`. A daily database put back from that folder by hand loses the newer originals to the same sweep, and after a disk failure it has none at all.

For keys the design weighed the same cost and accepted it, because a key can be typed again (`docs/design/diagnostics-and-upkeep.md` §2.3). No decision does that for attachments, and an original cannot be typed again.

**How bad.** Permanent loss of user files in the one flow the app itself names as the way back. It needs no fault, no crash and no unusual timing: one restore from the storage page with any attachment newer than the chosen backup. The database part of the promise holds; the attachment part does not.

**Reproduced and read.** Reproduced by a failing test: [repro/P1-1.md](repro/P1-1.md). The session ran the test again on 2026-12-02; the output is quoted in the reproduction. The session read the path against the code at `health-0.7-audited` and it holds: `SqliteDatabase.cs:180` drops the replaced database after an in-app restore; the start-up sweep of `FileResourceBlobStore` then counts only the live database and the leftovers, not the "before restore" backup.

## P1-2: An original that live data needs can exist only inside a backup's folder, and deleting or erasing that backup removes it

**What the user does.** The user deletes a workspace, or conversations, that hold attachments. Later the user restores the backup made before that delete, from the storage page. The dialog says "Restoring brings back what was deleted then" (`src/Mindweave.Desktop/Text/UiText.Backups.cs:38`). The user opens a few of the restored conversations, not all. Some time later the user either deletes that backup from the list (it is the largest one, because it carries the originals), or deletes something else and runs 彻底清除已删除的内容.

**What goes wrong.** The attachments of every restored conversation the user had not opened yet lose their originals for good. They are live data: nothing the user did asked for them to go.

**The path.**

1. The delete copies the originals into `<backup>.resources/` and the sweep removes them from `resources/` (`src/Mindweave.Application/Conversations/ConversationDeletion.cs:75`–`:79`, `:124`).
2. A restore puts back the database only. Originals come back one at a time, and only when something asks for one: `ResourceService.HasOriginalAsync` and `OpenOriginal` call `TryRecover` (`src/Mindweave.Application/Resources/ResourceService.cs:148`–`:155`). In the window that happens when a conversation page marks its attachments (`src/Mindweave.Desktop/ViewModels/Conversations/ConversationViewModel.cs:541`–`:556`). Nothing puts back the rest after a restore.
3. Until then the only copy is in the backup's folder. Deleting the backup deletes the folder with no look at what the open database still names: `SqliteBackupFiles.Delete` (`src/Mindweave.Infrastructure/Sqlite/SqliteBackupFiles.cs:100`–`:106`), `BackupResources.DeleteFor` (`src/Mindweave.Infrastructure/Resources/BackupResources.cs:11`–`:18`). The warning shown is "it may be the only copy of the deleted conversations" (`UiText.Backups.cs:185`), which a user who has just restored them reads as no longer true.
4. Erasing reaches the same code. The restored backup counts as "holding deleted content" as soon as any conversation, summary version or resource it holds is deleted afterwards (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.Erase.cs:130`–`:147`), and `ErasureService.EraseAsync` deletes it with its folder (`src/Mindweave.Application/Startup/ErasureService.cs:83`–`:96`). The dialog's line for this step ends "that still hold deleted content (…), with the attachment copies beside them" (`src/Mindweave.Desktop/Text/UiText.Erase.cs:37`); nothing says a live attachment may be among them.
5. A manual backup saved in that state does not carry these originals either: `ManualBackupPackage.CopyOriginalAsync` reads with `blobs.OpenRead` and never tries `TryRecover` (`src/Mindweave.Infrastructure/ManualBackup/ManualBackupPackage.cs:108`–`:123`), so it records them as missing while a whole copy sits in `backups/`. (This file is outside the P1 starting list; the trail led there.)

The tests cover the two halves apart: an original is put back when asked for (`ResourceStoreTests.A_backup_made_before_deleting_a_workspace_restores_its_attachments_with_their_originals`), and deleting a backup removes its folder (`Deleting_a_backup_removes_the_originals_it_kept`, `ErasingTests.Deleting_a_copy_takes_the_attachment_copies_beside_it…`). None deletes or erases a backup whose folder still holds an original the open database names.

**How bad.** Permanent loss of attachment originals of live conversations, with no fault involved. It takes a restore of a pre-delete backup followed by a clean-up, which is the natural order: restore, see that it worked, tidy the list. It is most likely after restoring a deleted workspace, where nobody opens every conversation first.

**Reproduced and read.** Reproduced by a failing test: [repro/P1-2.md](repro/P1-2.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `SqliteBackupFiles.Delete` removes a backup's originals folder through `BackupResources.DeleteFor` without asking whether a live row still needs a file in it; `ResourceService.HasOriginalAsync` and `OpenOriginal` recover a file from a backup only when it is opened.

## P1-3: The way back after an upgrade that the daily script and its document name cannot lower the data's version

**What the user does.** The owner publishes a daily build that upgrades the data (v20 to v23 is the next one), finds the new build wrong, and runs `scripts/daily.sh rollback`. The script refuses and says: "first restore the backup made before the upgrade (in the app: 设置 › 数据与存储 › 备份 …). Then run rollback again" (`scripts/daily.sh:339`–`:343`). `docs/design/daily-build.md:23` says the same. The owner restores the upgrade backup on the storage page and runs `rollback` again.

**What goes wrong.** `rollback` refuses again with the same message, however often this is repeated. The live data is now the content from before the upgrade, upgraded once more by the build the owner wanted to leave. Everything written since the upgrade is out of the live data and sits in a "Before restore" backup that only the new build can open; attachments added since are deleted (P1-1).

**The path.**

1. The app in `~/Applications/Mindweave.app` is the new build. Its restore puts the v20 backup in place and opens it "exactly as on startup": `RestoreInPlaceCore` calls `OpenCore(restoredFrom: backup)` (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:176`), which migrates any older version before it returns (`:571`–`:604`). The dialog says so (`UiText.RestoreUpgrades`, `src/Mindweave.Desktop/Text/UiText.Backups.cs:69`), and a test pins it (`UpgradeAndRestoreUpkeepTests.Restoring_in_place_an_older_backup_upgrades_it_without_a_second_copy`). There is no restore that leaves the data at the backup's version.
2. `cmd_rollback` reads `PRAGMA user_version` of the live database and refuses while it is above the previous build's schema (`scripts/daily.sh:337`–`:343`). After step 1 it is v23 again.
3. The document's second route, the older build's "newer version" page, needs the older build running. The script will not install it: `rollback` refuses as above, `app` refuses a build below the data's version (`:327`), and `publish` refuses an older commit (`:220`).

By the code, what would work is not written down: with the app closed, start `~/Applications/Mindweave-daily/previous/Mindweave` directly and restore from its "newer version" page (the newer data then stays as "replaced" data and keeps its originals), or copy a database file over `mindweave.db` by hand. I did not run either. `scripts/script-checks.py` runs `rollback` only where both builds have the same schema.

**How bad.** No row is destroyed by this alone; the newer data stays in the "Before restore" backup. But the one written procedure for leaving a bad upgrade fails at the moment it is needed, on the owner's real data, and following it costs the attachments of P1-1 and resets the live data for nothing. STATUS.md tracks that a build before v23 cannot open upgraded data; it does not track that the stated way back is closed.

**Reproduced and read.** Reproduced by a failing test: [repro/P1-3.md](repro/P1-3.md). The session read the path against the code at `health-0.7-audited` and it holds: `SqliteDatabase.RestoreInPlaceCore` opens the restored file with `OpenCore(restoredFrom: backup)` (line 176), which migrates it; `scripts/daily.sh:337-343` then refuses again. Its message also names the file in the backup folder, which is the route that would work.

## Found sound

- **Opening and upgrading** (`SqliteDatabase.OpenCore`, `OpenExisting`, `Migrate`). A verified copy is made before any migration; all pending migrations run in one transaction with a foreign-key check before commit; a failed backup or migration leaves the data as it was and leads to the recovery page. Lock and storage errors are not called damage.
- **Migrations v1 to v23.** Every table rebuild copies all earlier columns and recreates the indexes and triggers the old table had. I found no statement that drops user content.
- **The swap of a restore** (`ReplaceDatabaseWith`, `PutBack`, `RestoreInPlaceCore`). The copy is flushed before the rename, a failed move is undone, a copy that will not open is replaced by the previous database, and a start that finds `.restoring` without a database refuses to create an empty one.
- **Restore from the recovery page.** The replaced database stays, with its log files; it is listed, restorable, and the sweep counts its originals.
- **The blob store's own races** (`FileResourceBlobStore`). Write to a temporary file, flush, rename; pins and the touched set keep a sweep from taking an original whose row is just being committed; an unreadable kept database stops the sweep.
- **Erasing deleted content, as a database operation.** The rewrite, the fresh backup and the deletes are each safe when the next one fails; only the confirmed list is deleted. (What it does to attachment copies is P1-2.)
- **Erase all** (`DataFolderReset`, `AppSession.ResetAsync`). A move that fails puts everything back; nothing is deleted before everything is out of the way; an interrupted reset is finished at the next open.
- **The exit sequence before a restore or a reset** (`ExitCoordinator`, `SaveBeforeClose`). Nothing irreversible runs while a draft, an edit or an answer's end is unsaved.
- **Start-up clean-up of rows** (`DeleteAbandonedAsync`, `RecoverUnfinishedAsync`). Only unsent material no draft holds goes; unfinished work is marked, not removed.
- **Keys after a restore.** A key entered after the backup is removed by the start-up sweep; the design names and accepts that cost (D2 §2.3), so it is not reported.
- **Backups reach the disk.** SQLite's documentation says `VACUUM INTO` syncs its output when `synchronous` is NORMAL or FULL, and the writer sets FULL. The 2026-11-12 batch had left this as an assumption (storage-4). I checked the documentation, not the bundled library.

## Not looked at

- Nothing was built or run: every finding is from reading the code and its tests.
- Windows behaviour of the file moves (restore, erase all, the sweep) beyond what the code says about it.
- What a manual backup carries and leaves out, and the rules of joining by time (`ManualBackupImportRules`, `ConversationJoin`). The reset dialog offers a manual backup as its safety net, so this matters for the promise; it is in the P2 list. I read only how the import writes originals and rows.
- The stores not named above (summaries, branches, links, recommendations, statistics, model settings, reading state), beyond what the delete and import transactions touch.
- The text extractors and the image processor.
- A nearly full disk, a very large data folder, and a clock set back (upgrade backups rotate by the time in their name).
- A manual backup import that finds an original already in the store but named by no row does not pin it; a sweep in that instant could take it. Too narrow to follow further.
