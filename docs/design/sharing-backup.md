# Sharing, step 3: the manual backup (design note)

**Status:** approved by the owner on 2026-11-26 (D-046). Built: 3a (saving) in 0.6.26, 3b (importing) in 0.6.27. V6 agreed by the owner, 2026-12-11 (Windows finding 1, 1b + 2b). It is the short note that [sharing.md](sharing.md) §8 asks for before step 3's code. It builds on [sharing-import.md](sharing-import.md). Where it differs from sharing.md, this note holds for manual backups; sharing.md points here. Decisions are the owner's unless marked as the writer's call.

## What a manual backup is

Until 2026-11-27 this note and the documents around it called it a device copy (V5).

A complete copy of the user's work in one file. The user saves it on one device and can import it on that device again, or on another, by whatever means they have (sharing.md S3). Unlike a share it is for the same user: it holds everything, and what it brings is the user's own, not read-only (sharing.md S4, S7; sharing-import.md I4).

**It is a backup, not a sync** (V4). Importing a copy adds what the device lacks. It does not try to make two devices alike.

## Decisions

### V1 What one copy covers (2026-11-26)

- A manual backup holds all workspaces by default. The user may untick workspaces before saving; this is a list with ticks, not a view of its own.
- On import nothing is chosen: each workspace goes to the same workspace on the device, by identity, and is created there when it is missing.
- An attachment original the device already has is not copied again.

Considered: one workspace per copy (smaller files, but one save and one import per workspace every time).

### V2 Questions asked on both sides join into one line, by time (2026-11-26)

The owner's cases:

1. **Separate conversations.** Each side started new conversations. After the import the device has all of them. Nothing conflicts.
2. **A line of branches.** Each side made a branch from the same conversation. After the import that conversation has both branches. Nothing conflicts.
3. **Questions inside one conversation.** Both sides kept asking in the same conversation. The owner's rule: merge by timestamp. The questions join into one line in the order they were asked, and it stays one conversation.

How this was reached: the owner first chose, on the writer's recommendation, that the other side's questions arrive as a branch attached after the last shared question. An independent read against the code showed that the same questions would then be filed under different conversations on different devices, so that deleting or renaming one side's would not meet the other's, and that a retried answer would have no place. The owner's first form, one line by time, has neither fault.

What it costs: when the user alternated between devices in one conversation, the questions interleave by time, and an answer can follow a question it did not know. A summary made on one side does not include what the other side asked before its end; it then shows the existing mark "later content not included" (§2).

### V3 The remainder (2026-11-26)

The owner accepted these, of which V4 then withdrew two (marked):

- **Every copy is complete.** There is no copy of only what changed. Import writes only what is new.
- **Usage statistics stay on each device.**
- *Withdrawn by V4:* what was deleted here does not come back; a backup is made before a copy changes anything here.

### V4 A backup, not a sync (2026-11-26)

The owner's question: why solve consistency at all, when this is a backup and not a sync? The writer had read sharing.md S3 ("sync across multiple devices") as the goal and designed for two devices that both change and must end up alike. The owner's decision:

- A manual backup is a backup that can also be carried to another device. Importing one only adds: nothing already here is changed, and nothing is deleted (the owner's rule of sharing.md S4: only stay the same or grow).
- "The newer one wins" is dropped. A title, a name, a current summary or an archived state that differs keeps the value this device has.
- Deletions are not recorded and do not travel. What was deleted here and is in the copy comes back: that is what restoring a backup is for. This withdraws the deletion offer of sharing.md S11.
- A conversation continued on both sides is joined by time (V2).
- Step 3 therefore has no migration.

Not goals: that two devices show the same thing after exchanging copies; that a deletion or a rename on one device reaches another.

### V5 Sharing and the manual backup are one operation; sync is something else (2026-11-27)

The owner's clarification, which the documents follow from here on:

- **One operation.** Sharing and the manual backup are the same operation: export to a file, import from a file. Only the scope and what import may do differ: a share is a selection, filtered, and what it brings is read-only; a manual backup is everything, and what it brings is the user's own.
- **Not the app's automatic backups.** The backups the app makes by itself (before a deletion, a data upgrade or a restore) are versions of the app's own data, kept inside its data folder. If that data is lost, they are lost with it, however many there are. A manual backup is a file the user keeps, largely independent of the app.
- **Not sync.** Practical sync goes through a network: a shared cloud, server or repository. A file-based backup can be made to behave like sync by a careful user who accepts the conflicts and the trouble, but the product does not ask that of the user and does not call it sync. It is called the manual backup.
- **Sync stays a vision.** Real sync needs a server side and a client side, which is another architecture. The manual backup is not declared to have achieved it, and Mindweave does not rule out offering a server and good sync later ([evolution.md](../evolution.md) D10).
- **Names.** In documents: manual backup (手动备份), automatic backup (自动备份) for what the app makes by itself, and sync only for networked sync. The stored word for the kind of file stays `device` (the exchange document's kind, and the `import` table's check since migration v19): a stored name does not follow a rename.

### V6 The user's own backup makes a received copy of their conversations theirs (2026-12-11)

Agreed by the owner, 2026-12-11 (Windows finding 1, 1b + 2b; [windows-20261211](../reviews/windows-20261211/README.md)).

The case: the user imports a share of their own conversations on a device, then their manual backup that holds the same conversations. A share keeps every identity, so the backup finds them here, received and read-only, often in a workspace named after the share. Before V6 they stayed received, and the backup's workspace was created empty, with a dialog that did not say so.

- **The received mark goes.** A conversation this device holds only as received, which the backup holds as the user's own (no `received` in the package), becomes the user's own. Its identity shows that the user wrote it, so the reason for read-only (I4: two people's messages under one identity) does not apply. It stays in the workspace where it is; nothing moves. This is the one thing an import changes of what is here, beside V2's numbering.
- **Everything else stays as built.** A conversation the backup holds as received stays received. One that does not fit is skipped whole and keeps its mark. The user's continuations of it stay branches of it.
- **The dialog says where things are (2b).** A conversation that stays in another workspace is counted once, in a line that names that workspace, as the share dialog does. When nothing comes into a new workspace, the dialog says that it will be created empty. Both lines are repeated after the import.

Considered: leaving it received (as built before V6); moving it into the backup's workspace (it would move what is here, and the user's own branches and continuations would follow or be split); not creating a workspace that nothing comes into (it changes requirements §10.7 manual backup 5, while the dialog can simply say so).

## 1. What a copy holds

| In the copy | Not in the copy |
| --- | --- |
| Workspaces with their names | Keys, connections and their addresses |
| All conversations, archived ones included, with every finished question and answer and every attempt, and which answer replaced which | Model settings, tool settings, MCP servers |
| Attachments with their originals and extracted text; saved web pages, search results and tool results; the steps of a run | Drafts and reading positions |
| Branch sources as stored, with their anchors | Recommendations, link suggestions and what was ignored of them |
| Every saved summary version, which one is current, a summary's name; summary links with their notes | Usage statistics and request records |
| Whether a conversation is archived; which summary versions were read | Candidates of summaries, and edit drafts |
| That a conversation was received from a shared file, with the share's title | The places of explorations in the spatial view |
| The model's name on an answer and on a summary version, as text | The app's preferences: language, theme, text width |
| | An answer still being generated |

## 2. What import does

It extends sharing-import.md §2. Everything is matched by identity; what is here is never changed, with two exceptions: the numbering in V2's case, and a received copy of a conversation the copy holds as the user's own, which becomes the user's own (V6).

**Workspaces.** One that is missing is created with its name. One that is here keeps its name.

**Conversations.** One that is missing is created in its workspace as the copy has it: its title, its archived state, and whether it was received from a shared file. One that is here keeps its title and state, and may gain messages, branches and summary versions. A conversation that is here in another workspace than the copy says stays where it is, and is counted in the dialog. One that is here only as received, and that the copy holds as the user's own, becomes the user's own where it is (V6).

**Messages.**

- A message that is here is left as it is. A message that is missing is added.
- When the missing messages all come after the end of the line here, they are added after it.
- **When both sides have messages the other lacks** (V2), the conversation becomes one line by time:
  - a question keeps its answers with it, attempts included, so the line is ordered by when each question was asked;
  - a further attempt at an answer both sides have goes with that answer's question;
  - each side's own order is kept; questions asked at the same instant are ordered by identity.
- The messages of that conversation are then numbered anew, and which attempt replaced which follows the new line. Whatever refers to a place in it by number follows the message it meant: the context of branches that left from it, and the coverage of its summaries.
- A summary version covers only as far as the line goes without a message it did not know. Where a question from the other side now lies before its end, its coverage ends before that question, so the conversation shows "later content not included".
- The same copy imported again adds nothing and numbers nothing anew.
- A received conversation is read-only everywhere, so a copy can only bring more of it, never two lines.

**Branches** are matched by the identity of their conversation and arrive with their source as stored. Their context is built from the sources, as in sharing-import.md §2. A branch of the user's own without a source is a continuation of a parent with nothing standing: it has what that parent has above it, as data-model.md says; of a received parent, nothing of any ancestor.

**Attachments and other stored material** are matched by identity, and their originals by content hash.

**Summaries** are matched by their conversation.

- A conversation without a summary here gains the copy's, with all its saved versions, its name and its current version.
- A conversation with a summary here gains the versions it lacks as further saved versions. Its name and its current version do not change.
- Read marks arrive with the versions that are new here.

**Summary links** are matched by the pair they join; a missing one is added when both conversations have summaries here.

## 3. Safety

- One import is one transaction for the database. Originals are written first, as attaching a file does (resources.md); if the transaction fails, the unreferenced originals are removed by the existing cleanup.
- The package is read entry by entry by known names. A path in it is never used as a path on disk, and every original is checked against its hash.
- The save dialog says that the file holds everything, attachments included, and is meant for the user's own keeping and devices.
- No backup of the database is made before an import, because an import only adds.

## 4. The package

- One file with an extension of its own, a zip. It holds: the exchange document of kind `device`, split by workspace; the originals by content hash; and a readable form: an entry page and one page per workspace, drawn as a share with content is, so that after unpacking the copy can be read in a browser without Mindweave.
- The format is version 1 of seam E5, with the fields of §1 as optional additions.
- A reader refuses a higher major version, as for shares.

## 5. In the app

- **Save:** "Back up to a file…" in the workspace menu. The dialog lists the workspaces with ticks, all ticked (V1), states the size, and saves through the app-modal file panel (D-040). The suggested name is "Mindweave" and the date. Progress is shown, and saving can be cancelled; a cancelled or failed save leaves no file.
- **Import:** the same "Import…" and drop as for a share. For a manual backup the dialog shows, per workspace, what is new, what gains messages, what is joined by time, what becomes the user's own, what is already here, and what stays in another workspace, naming that workspace. When nothing comes into a new workspace, it says the workspace will be empty. After importing it names what was done, and repeats where things stayed and that a new workspace is empty (V6).
- The owner accepted both dialogs as built on 2026-11-27.

## 6. Failure cases

| Case | What happens |
| --- | --- |
| An original is missing or damaged on the saving device | The copy says so; the attachment arrives as "original missing", as the app shows it |
| An original in the package does not match its hash | It is treated as missing; the rest is imported, and the dialog says so |
| The disk fills while saving or importing | Saving leaves no file. Importing imports nothing |
| The app's own reader refuses the package just written | The package is kept, and the dialog says it could not be read back; the log has the reason. The read-back runs on the temporary file before it is moved into place, without hashing the originals again (D-050, health check C4-3) |
| The copy is from a newer Mindweave: a higher format version, or a block kind or stored name this version does not know (architecture §16.2) | Refused, saying the app must be updated; nothing changes. A name the format has for another place (a share's kind) is damage, and so is a string not in a name's form (§9, 3a point 2) |
| The package is damaged or not a manual backup | Refused; nothing changes |
| An answer is being generated in a conversation that would gain messages | The dialog asks the user to finish or stop it first |
| The devices' clocks disagree | The order of V2's line follows the clocks; nothing is lost |

## 7. Increments

- **3a: save a manual backup.** The exchange document of kind `device`, the package, the readable pages, the dialog.
- **3b: import a manual backup.** Everything in §2.

Neither has a migration. Each merge states how to try it, what was run and what was not verified.

## 8. Acceptance scenarios

3a:

1. A copy of all workspaces is saved; a copy with one workspace unticked holds nothing of it.
2. Unpacked, the copy's pages open in a browser with the network off.
3. The package contains no key, no connection address and no MCP server setting; a test plants markers in them and finds none.

3b:

4. A copy imported into an empty data folder: every workspace, conversation, branch, summary with all its versions, summary link and attachment opens there; a branch returns to its sentence; a citation opens its saved page; a received conversation is received and read-only.
5. The same copy again: nothing changes.
6. More questions, a new branch and a new attachment on the first device; a new copy imported on the second: only these are added.
7. A conversation renamed, archived or given another current summary on one side keeps this device's value after the import.
8. A conversation deleted here and present in the copy comes back.
9. Both sides ask further in the same conversation; the copy is imported: the conversation is one line in the order the questions were asked, each answer with its question; a branch from any of those answers still returns to its sentence and keeps its context; importing the other way gives the same line on the other device; importing again changes nothing.
10. In scenario 9, one side had retried the last shared answer: the retry sits with that answer's question, and the later attempt stands.
11. In scenario 9, a summary made on one side shows "later content not included" where the other side's question lies before its end.
12. A damaged package, a package with a wrong hash, and a newer format behave as §6 says.
13. A share of an exploration imported into a new workspace, then the manual backup of the workspace it came from (V6): the conversations become the user's own and stay where the share put them; the dialog names that workspace, says the backup's new workspace will be empty, and says both again after the import.

## 9. Left to the builder

- The layout of the package and the names in it, within E5.
- The numbering anew of V2's line, as long as both sides reach the same line and a second import changes nothing.
- Whether context summaries (the compression of earlier messages) travel or are made again; those of a conversation joined by time are made again.
- How the readable pages are divided for a large workspace.
- How travelled answers and run steps are stored without a local generation task (2b already shows received answers without one).
- Limits on package size and counts, from the app's existing limits.

### Details settled while building 3a (builder's calls, 2026-11-27)

1. **The package** is a zip with the extension `.mwbackup`, holding exactly these entries: `manifest.json` (format, version, kind `device`, when, the app's version, each workspace with its name, number of conversations and entries, and the number of originals carried and missing); `index.html`, the entry page; per workspace `workspaces/{id}/document.json`, its exchange document, and `workspaces/{id}/index.html`, its readable page; and `originals/{sha256}`, each original once, whichever workspaces refer to it. This replaces E5's earlier sketch (`workspace.json`, one file per conversation, a `.md` per message): the readable form is the page.
2. **The document of kind `device`** is the share's format with optional fields of version 1 (E5), written only when present, so a share's file is byte for byte as before:
   - the document: `workspace` (id, name, created_at) and `resources`;
   - a conversation: `title_by_user`, `archived`, `received` (the share's title and when it came). Its `name` is the stored title, absent when it has none; a share's `name` is the name the app shows;
   - a branch source: always its stored anchor, `block` also without an offset, and `at`;
   - a conversation's content: `summary_history` (node, name, name_source, base_title, current, created_at, and every saved version with seq, title, short_title, body, to_seq, origin, baseline, model, at and `read`). `summary` still holds the current version;
   - a message: `created_at`, `completed_at`, `supersedes`, `taken_back_at` (a question taken back, D-061), `error`, `model`, `blocks` and `run` (limit_reached, and each step's ordinal, kind, state, times, call id, tool, risk, input, result, error and approval);
   - each block by its `type`: `text`, `attachment` (the resource), `absent_attachment`, `tool_call`, `tool_result` (with its findings), `activity`, `citation` (with fetched_at, resource, start, end, target). A new kind of block has no form until one is added on purpose (a test lists the kinds);
   - a resource: id, conversation, hash, media_type, size, origin, name, source_url, provenance, created_at, `text`, `text_truncated`, `text_producer`, and `original`: `present`, `missing` or `damaged`;
   - a summary link: `id`, `origin`, `at`.

   Stored values are named by their code names in lower case with words joined by `_` (`local_read`); a test pins them, since a renamed member would change the format. Every name the format chooses from (a block's type, a stored value, a role, a state, a citation's or a document's kind) has that form: lower-case letters and digits from a letter on, words joined by `_`. A reader takes an unknown name of that form as a newer Mindweave's (§6), and a string of any other form, an empty one included, as damage (review of 2026-12-11).
3. **Messages.** Every finished question and answer and every attempt, a failed one included. While an answer is being written, the copy goes up to the last finished answer, as a share does (sharing.md §9).
4. **Held back beyond §1's table**, because each can hold what §1 keeps home: the detail of an answer's error and of a step's error (it can name a connection's address; the kind travels); the request record a model step names (a usage record); the host a step went to; how far a summary version was read and where (a reading position; only whether and how it was read travels).
5. **Material.** What the copied messages' blocks and runs refer to; a draft's attachments are not. Its extracted text travels with the extractor's name. Model-written digests, scaled images and chunks are made again from the original and the text. An original missing or damaged here is recorded as `missing`; one that does not match its hash while it is copied, as `damaged`. Neither fails the save.
6. **Context summaries** (the compression of earlier messages) do not travel; they are made again (§9).
7. **The readable pages.** One page per workspace, drawn by the share's own builder and writer as a share with content of every conversation, so it shows exactly what such a share shows: attachment names but not their contents, no saved page text, tool steps as a count, a replaced attempt only where a branch left from it. A large workspace is not divided further. A page with a formula carries KaTeX (about 640 KB). The entry page is plain HTML in both languages that loads and runs nothing.
8. **Writing.** The atomic file writer gained a streaming form: the package goes into a temporary file beside the target, one workspace in memory at a time, and is moved into place at the end. A cancel or a failure removes the temporary file; a file already there of that name stays as it was. Quitting the app stops a backup being written rather than waiting for it.
9. **The dialog** lists each workspace with its number of conversations and its size. The size is counted before compression (originals once by content, and the text), so it reads "Up to about"; the file is usually much smaller. Save opens the app-modal panel with "Mindweave" and the date. Progress is counted in workspaces.
10. **Import** still offers only shared files; a package is not offered until 3b. The refusal of a document of kind `device` now names the manual backup.
11. **Measured** on a synthetic folder shaped like the owner's trial copy of 2026-11-26 (6 workspaces, 59 conversations, 408 messages, 10 text attachments of about 110 KB): a database of 5.2 MB gave a package of 196 KB. Attachments that are already compressed (images, PDF files) add about their own size.

### Details settled while building 3b (builder's calls, 2026-11-27)

1. **Entry.** "Import…" and a drop take a `.mwbackup` file beside `.html` and `.htm`; the file panel offers all three. A package is told by its extension. The dialog for one has no workspace to choose: each workspace goes where it is, or is created.
2. **Reading.** `manifest.json` first; each workspace's document by the name made from the identity the manifest gives, never by a name taken from the zip. Not a zip, no manifest, or another format: "not a manual backup". A higher version: refused, saying Mindweave must be updated. Anything malformed or impossible (an identity twice, a parent or a branch's source message that is not in the document, a message or a material in another conversation, a summary whose current version is not among its versions): damaged. Limits: 16 MB for the manifest, 512 MB for one document, the attachment limit for an original, 10,000 workspaces, and per document the limits of a share. Every original is read through its hash before anything is shown, and again when it is written; one that does not match is counted, said in the dialog, and treated as missing.
3. **The line by time.** A question with the answers after it is one group. The groups of both sides are merged so that each side's own order is kept; of the groups that may come next, the one asked first goes first, then the lower identity. Within a group the attempts of both sides are merged the same way, by when each began. An attempt both sides have stays in both orders, so a retry stamped by a clock that is behind still comes after the answer it retried, on both devices. Two orders that contradict each other, which the app never makes, still give one line. A question's time is when it was asked, as stored.
4. **Numbering.** When everything new comes after what is here, what is here keeps its numbers and the new messages keep theirs when those follow on, otherwise they are numbered on from the end. Otherwise the whole line is numbered from 0. Lines of the user's own are numbered from 0 without gaps, so both sides reach the same numbers too.
5. **Which attempt replaced which follows the line.** Every answer of a conversation that gains messages is the retry of the answer directly before it, which is the rule a retry here follows. Two sides' retries of one answer thus form one chain, the latest standing. This changes a stored link only where the line was joined. §2 says so since the owner approved it on 2026-11-27.
6. **Places by number.** The context of every branch below a joined conversation (rows copied down the tree included) follows the message it ended at, as §2 says; so a branch now also has the other side's questions asked before its source. A summary version's coverage, a candidate's, and a finished summary task's end before the first message the version did not know. Coverage never goes below the first message (the store requires it): a version that knew nothing of the line's first message keeps covering it and shows "later content not included"; the owner accepted this on 2026-11-27. Context summaries of a joined conversation are deleted and made again when needed. Before any of this, the reader keeps a version's coverage, and that of each branch it covers, at most at the last message the package holds for that conversation (review of 2026-12-08, built 2026-12-10), so a branch that gains nothing here cannot hide what is asked in it later. A package holds every finished message of its side, so an honest number is never cut. A covered branch the package holds without a message covers none, as a branch that had no finished message does.
7. **Received conversations** gain messages at their own numbers, as from a share. One that either side marks as received is treated so for its line, since both copies came from one line. *Changed by V6 (agreed by the owner, 2026-12-11):* one that is here only as received and that the backup holds as the user's own loses its received mark in the same transaction, and with it the record of the share when no other conversation names that record. Its answers then show as the user's own: the mark "Imported" on them comes from the conversation, and messages already here are left as they are, so they keep no model name. One the backup holds as received stays received. One that does not fit is skipped and counted, and keeps its mark.
8. **What does not fit.** A conversation whose message, summary version, summary node or material is another conversation's here is skipped whole and counted, and a new one takes its new branches with it.
9. **Another workspace.** A conversation here in another workspace than the backup says still gains what it lacks where it is, and a new branch of it is created beside it. Both are counted.
10. **A new conversation** gets the stored title and whether the user wrote it. One archived in the backup is archived as of the import, since the package has no time for it. One received gets a record of kind `device` with the share's title and the time it came, as the package says.
11. **Summaries.** A new summary keeps the backup's node and version numbers; versions added to a summary here are numbered after its own. Read marks arrive with the versions that are new here, without a reading position.
12. **Links** keep their identity, origin and time where the identity is free here.
13. **Material** goes into the workspace its conversation is in here, with its extracted text; chunks and their keyword index are made again from that text.
14. **What an answer's task kept** arrives as a finished task row without any connection: the model's name, and the steps of a run. Usage records do not travel; the statistics that count from the conversations (questions, runs and their tool calls) count what is in them, wherever it was asked.
15. **An answer being written** in a conversation that would gain messages, or **a summary being written** of one that would be joined (it was asked for up to a number the joining would move): the dialog says to let it finish or stop it, and Import is unavailable. The transaction checks again and imports nothing if one began meanwhile.
16. **The dialog** shows per workspace its name (marked when it is new) and what will happen: new, gains messages, joined by time, gains summary versions or a source, links, becomes the user's own, already here, in another workspace, skipped. *Changed by V6 (agreed by the owner, 2026-12-11):* a conversation in another workspace is not also counted as already here; its line names the workspace that holds it; and a new workspace that nothing comes into has a line saying it will be empty. After importing it stays open and names what was done, then the lines of where things stayed and of an empty new workspace, then Close. A created workspace appears in the list; nothing opens by itself.
17. **No migration.** Nothing in the schema changed.
18. **An independent review** of the joining and renumbering (2026-11-27) found: attempts' order lost under clock skew, a summary written during a join, and links or sources the plan counted but could not write. All three are fixed and tested. It also raised the question below, which the owner decided.

*Decided by the owner on 2026-11-27: the branch follows the line.* Following §2, a branch below a joined conversation keeps the place it left from, so its context now also holds the other side's questions asked before that place, and, where the other side retried an answer above it, the later attempt. The alternative is to keep a branch's context to what it knew, as a summary's coverage is; that would need a stored exception to "up to number N", which is a migration, and was not chosen.

## 10. Known limits

- A workspace exists once per device it was created on. Two devices that were each used before have their own first workspaces; a copy brings the other one beside this one, and the two are not joined.
- After V2's joining, the numbers of that conversation's messages differ from those in a share made earlier from one side. A recipient who imported that share and later imports a newer one may find that conversation skipped as not fitting (sharing-import.md §2).
- A question taken back (D-061) after its conversation was shared or copied stays as it was in that copy: importing only adds messages, so the mark does not reach a message the other side already has. The owner accepted this for now on 2026-12-05.

## 11. Text that changed with this note

The requirements and architecture rows were written as their own commit and confirmed by the owner on 2026-11-27 (requirements v0.35). The renaming to manual backup, with "automatic backup" as the documents' name for the backups the app makes by itself, followed as requirements v0.36, which the owner accepted on 2026-11-27.

| Where | Change |
| --- | --- |
| [sharing.md](sharing.md) S3, S4, S11, §6.5 | A manual backup is a backup that only adds; no "newer one wins", no deletion offer, no separate conversation for two continuations: they join by time |
| Requirements §10.7, Manual backups | All workspaces by default; only adds; joined by time; deleted things in a copy come back; what a copy holds; the acceptance rows |
| Architecture §16 | The package; joining by time and numbering anew; no migration for manual backups; the times of single values and the record of deletions are dropped |
| [evolution-seams.md](evolution-seams.md) E5 | The device kind of the exchange document |
