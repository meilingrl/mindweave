# P1: Stored data survives every upgrade, backup, restore and erase

Audited commit `0bb7a90` (0.9.0, schema v32). Reading only: nothing was built or run. Earlier batch: [health-0.7/p1-stored-data.md](../health-0.7/p1-stored-data.md).

## The promise

Stored data survives every upgrade, backup, restore and erase. The one question: where can this promise break?

## What I read

Whole files:

- `src/Mindweave.Infrastructure/Sqlite/`: `Migrations/SchemaMigrations.cs` (v1 to v32), `Migrations/Migration.cs`, `SqliteDatabase.cs`, `SqliteDatabase.Erase.cs`, `SqliteBackupFiles.cs`, `SqliteConnections.cs`, `SqliteWriteQueue.cs`, `SqliteResourceStore.cs`, `SqlitePendingQuoteStore.cs`, `SqliteWorkspaceState.cs`, `QuoteJson.cs`.
- `src/Mindweave.Infrastructure/Resources/`: `FileResourceBlobStore.cs`, `BackupResources.cs`.
- `src/Mindweave.Infrastructure/Hosting/`: `DataFolderReset.cs`, `AppPaths.cs`, `FileViewSizeChoice.cs`.
- `src/Mindweave.Application/Startup/`: `StartupCoordinator.cs`, `ErasureService.cs`, `Erasing.cs`, `EraseAll.cs`; `Application/Storage/BackupBeforeDelete.cs`; `Application/Conversations/ConversationDeletion.cs`.
- `scripts/daily.sh`.

In part, where a trail led:

- `SqliteArchiveStore.cs` and `SqliteWorkspaceStore.cs` (the delete transactions), `SqliteConversationStore.cs` (take back, block writing, picture quotes), `SqliteReadingStateStore.cs` (draft quotes), `Application/Startup/DatabaseOpenResult.cs`, `Application/Storage/SaveBeforeClose.cs`, `Application/Workspaces/WorkspaceDeletion.cs`, `Application/Resources/ResourceService.cs` (clean-up), `Infrastructure/Hosting/SingleInstance.cs` (taking the lock).
- Desktop, outside the starting list: `AppHost.cs` (the hand-over of a restore and of erasing all data, the end of a session), `Services/AppStartup.cs`, `ViewModels/BackupDialogs.cs`, `ViewModels/ExitCoordinator.cs` (the restore path), `ViewModels/EraseViewModel.cs` (the rows), `Text/UiText.Backups.cs`, `Text/UiText.Erase.cs`.
- Git history: the migration file at every merge into `main` since `f8b0463`; the diff of `SqlNames.cs` and of the stores since then; commit `18be12c` (the exit no longer waits without end for a file write).
- Tests, by name and the bodies that matter: `ErasingTests`, `ErasureTests`, `EraseUiTests`, `InPlaceRestoreTests`, `UpgradeAndRestoreUpkeepTests`, `RestoreKeepsOriginalsReproTests`, `SchemaV24`, `V29`, `V31`, `V32MigrationTests`, `SummaryBranchCoverageMigrationTests`.
- Design: `docs/design/diagnostics-and-upkeep.md` §2.4 and §2.4.1, `docs/architecture.md` §17.3, `docs/design/attachments.md` (Q4), `docs/design/daily-build.md`.

## What I tried and found sound

- **Migrations v24 to v32.** Each step only adds, except v29 and v32. v29 drops `node_layout`, which nothing has read since 0.6.0 and nothing references. v32 rebuilds `recommendation` with every earlier column and its rowids, recreates both indexes, and its new checks hold for every row the old checks allowed. v23, v26 and v31 only raise the version. No statement drops user content.
- **No merged step was edited.** The migration file at each of the nine merges since `f8b0463` differs from today's only by added lines. The edits to the recap step (a `language` column, a `reason` step) happened on task branches before their merge.
- **No stored name was removed.** `SqlNames.cs` only gained values since `f8b0463`, so a restored older backup still reads after its upgrade.
- **Opening and upgrading.** Unchanged in substance: a verified copy before any migration, all pending steps in one transaction, a foreign-key check before commit, and the recovery page on any failure. A restored backup that still exists stands for the upgrade backup only when its version matches the file's header.
- **The fixes of the earlier batch hold.** P1-1: the sweep counts every backup's originals unless a whole copy lies beside a backup (`FileResourceBlobStore.cs:305-317`, `:374-420`). P1-2: deleting or discarding a backup moves its copies back into the store first, under the gate the sweep holds (`BackupResources.cs:27-55`). I walked delete, restore, delete-the-backup and erase in several orders, with a hash shared by a live and a deleted conversation, and found no order that loses an original live data names. P1-3: `rollback` installs the older build and no longer names the route that cannot work (`scripts/daily.sh:500-522`); that build returns "too new" before it writes anything (`SqliteDatabase.cs:612-615`).
- **New tables in deletes.** `recap`, `recap_question`, `pending_quote`, `embedding` and `recommendation.extends_conversation_id` cascade with their conversation, message, resource or workspace. `summary_version_branch` holds a branch as an identity only, so a deleted branch cannot fail a delete. The start-up clean-up keeps a resource that a waiting quote names (`SqliteResourceStore.cs:286-294`).
- **Erasing deleted content, as a database operation.** Vectors and recaps of deleted content go by cascade before the rewrite; every FTS5 index is merged; the order and the retries are as designed.
- **Erasing all data.** Every folder and file the app writes for its data is in the move list; the language, zoom and text-size files stay, as the requirements say.
- **`daily.sh`.** `trial` copies through SQLite's backup, never opens the daily folder, and refuses a trial folder that is the daily one. `backup` copies the originals too. The schema reader matches all 32 declarations.

Seen, and not reported because each needs a fault at an exact moment:

- A reset killed between its renames (a few milliseconds) leaves the backups and originals in place while the next start deletes the database moved aside and shows first-launch setup. `FinishInterrupted` deletes what was moved; it does not move the rest (`DataFolderReset.cs:37-76`, `:82-106`).
- If a move fails and moving back fails too, the log says to move the file back by hand before starting again, but the new session starts at once and its open deletes the folder (`AppHost.cs:216-234`, `DataFolderReset.cs:149-169`).
- The copies of originals a delete puts beside its backup are not flushed to the disk before the sweep removes the originals (`FileResourceBlobStore.cs:176-179`). A power cut within seconds of a delete could leave a damaged copy. The database copy is flushed.

## Findings

### P1-1: After a restore, "Erase deleted content for good" deletes the only copy of everything written before that restore, as deleted content, without the warning the backup list gives

**What the user does.** On the storage page the user restores an older backup, for example the one made before a delete, to get a conversation back. The dialog says: "Before restoring, your current data is first saved as a 'Before restore' backup, which you can restore from this list later" (`src/Mindweave.Desktop/Text/UiText.Backups.cs:32-34`). Later, with that backup still in the list, the user runs 彻底清除已删除的内容 (Erase deleted content for good), for example after deleting something private. The same happens after a restore on the recovery page, where the earlier data stays as "old data replaced by a restore", and so after a rollback through the older build's "newer version" page.

**What goes wrong.** The "Before restore" backup (or the replaced database) is deleted. It was the only copy of every conversation, summary and attachment written between the time of the restored backup and the restore. The user never deleted any of it. The dialog calls it deleted content: "Deleted content can still be in backups and in the database file" and "Delete the N backups below that still hold deleted content" (`src/Mindweave.Desktop/Text/UiText.Erase.cs:12-14`, `:34-38`). It cannot be undone.

**The path.**

1. The in-app restore makes the "Before restore" backup and, because it exists, drops the replaced database (`src/Mindweave.Desktop/ViewModels/BackupDialogs.cs:210-232`; `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:181-188`). From then on that backup is the only copy of the newer data. A restore on the recovery page keeps the replaced database instead (`SqliteDatabase.cs:91-125`; `SqliteBackupFiles.cs:397-415`).
2. Erasing counts a copy as "holding deleted content" when it has a conversation, a summary version or a resource whose ID is not in the current data (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.Erase.cs:14`, `:23-53`, `:130-147`). After a restore of an older backup, everything newer has such IDs. The rule cannot tell "deleted by the user" from "not there because an older backup was restored".
3. `ErasureService.EraseAsync` deletes every such copy once the fresh backup of the current data exists (`src/Mindweave.Application/Startup/ErasureService.cs:81-96`). The fresh backup holds the restored, older data.
4. The erase dialog lists each copy with its date, size and a badge (恢复前, or 恢复时替换下的旧数据) and nothing more (`src/Mindweave.Desktop/ViewModels/EraseViewModel.cs:305-321`). The dialog for deleting backups by hand knows this case and warns: "once it is deleted, you can't go back to your data from before that restore", and for a replaced database "it may be the only copy of that data" (`BackupDialogs.cs:311-319`; `UiText.Backups.cs:188-192`). The erase dialog has no such line.
5. The tests pin the rule itself and use exactly these copies as their examples (`tests/Mindweave.Infrastructure.Tests/ErasingTests.cs:25-38`, `:66-80`). No test opens the erase dialog with a "Before restore" backup or a replaced database that holds content the user did not delete.

The code follows the design: `diagnostics-and-upkeep.md` §2.4 defines erasing as "make every copy match the current data", and architecture §17.3 states the ID rule. Neither mentions a restore. So this is a gap between the mechanism and what the action's name and text tell the user, not a coding slip.

**How bad.** Permanent loss of user content that was never deleted, in the one copy the restore dialog named as the way back. No fault is needed. It takes two deliberate actions in a natural order: restore an older backup, then erase. The user does confirm a list in which the copy appears, but the list's heading tells them it holds deleted content, and the one warning the app has for this copy is not shown here. Not reproduced: this review ran nothing.

## Not looked at

- Nothing was built or run. The finding and every "sound" line are from reading the code and its tests.
- Windows behaviour of the file moves beyond what the code says about it.
- What a share and a manual backup carry, and the import rules: P2 of this batch covers them.
- The stores of recaps, embeddings and passages beyond their schema, their cascades and their place in erase and restore: P7 and P8 of this batch read them.
- `StorageHealth`, `SqliteDiskProbe` and the paused-storage path beyond their diffs' names; the text extractors; the statistics, summary-link and recommendation stores beyond what deletes touch.
- A real `daily.sh rollback`, a nearly full disk and a very large data folder: STATUS.md tracks them.
