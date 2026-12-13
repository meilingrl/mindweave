# P2: what leaves or enters the app is safe and correct

Audited commit: 0bb7a90 (0.9.0), branch `task/health-1.0`. Reading only: nothing was built or run. Every finding is from reading the code and its tests, and none is reproduced yet. The earlier batch is [health-0.7/p2-in-and-out.md](../health-0.7/p2-in-and-out.md).

## The promise

What leaves or enters the app is safe and correct: share, import, manual backup, diagnostic package, export. The one question: where can this promise break?

## What I read

Whole files:

- `src/Mindweave.Application/Share/` (all), `Exchange/` (all), `Import/` (all), `ManualBackup/` (all but `ManualBackupContracts.cs`), `Export/SummaryExportService.cs`, `Export/SummaryMarkdown.cs`, `Diagnostics/DiagnosticPackage.cs`, `Redaction.cs`, `KnownSecrets.cs`.
- `src/Mindweave.Infrastructure/Share/SharePage.cs`, `Import/SharedFileReader.cs`, `Import/ExchangeJson.cs`, `ManualBackup/` (all three), `Diagnostics/` (both), `Export/AtomicFileWriter.cs`, `Sqlite/SqliteImportStore.cs`, `Sqlite/SqliteManualBackupImportStore.cs`.
- `src/Mindweave.Core/Conversations/ConversationJoin.cs`.

In part, where a trail led out of the list:

- `SharePage.html`: only what changed since 0.6.53 (quotes, conversation searches).
- Quotes: `Core/Conversations/ContentBlock.cs`, `Desktop/Markdown/SourceAnchors.cs` (the anchor format and its capture), `Desktop/Views/Conversations/AnswerView.axaml.cs` (the 引用 action), `Desktop/ViewModels/Conversations/Composer.cs` and `ConversationViewModel.cs`, `ConversationService.cs` (`CheckAsync`, `WithPicturesAsync`, `QuestionMessage`).
- `Application/Tools/SearchConversationsTool.cs` (what a conversation search cites and stores), `Application/Tools/Mcp/McpServerManager.cs` (standard error), migration v30 in `SchemaMigrations.cs`.
- Every `LoggerMessage` template in `src` that takes a name, a path or free text.
- Designs: `sharing.md` S7, `sharing-backup.md`, `return-and-review.md` R8, `diagnostics-and-upkeep.md` §2.2; requirements §10.7, §10.8, §10.10.6.
- Tests: the names and fixtures of `Share/`, `Import/` and `ManualBackup/` in `tests/Mindweave.Infrastructure.Tests`, `SourceAnchorTests`, `QuoteFlowTests`, searched for the cases of each finding.

## What I tried and found sound

- **The three fixes of the earlier batch hold.** P2-1: `ManualBackupImportRules.IsSound` and `MaterialFits` go by the chain of ancestors. P2-2: `ShareContentFilter.LeftFromShared` moves a source to the last shared message before an attempt that is left out, and a question taken back goes the same way. P2-3: the package hides model names and hosts in the log and in error text, and masks MCP commands.
- **The read-back (D-050).** A share and a manual backup are read by the app's own reader before they are kept, on the bytes that are written.
- **Writer against reader, field by field**, for what is new since 0.6.53: quotes (numbering 1 to k, text and note limits, the source application, a picture quote in a share and in a backup), a question taken back, conversation searches, covered branches of a summary version, the error kind of migration v31. Every block kind in `ContentBlock.cs` has a form in `ManualBackupJson` and in `ManualBackupReader`. The one thing the writer makes and the reader refuses is P2-2 below.
- **A conversation search in a share.** Its citation carries another conversation's title in the store; `ShareContentFilter.Citation` writes only the kind. The search runs inside one workspace, so a backup of one workspace holds nothing of another.
- **A picture quote.** `QuotePictures.ForSendingAsync` gives the question a picture of its own conversation, so the chain rule of a backup holds.
- **The shared page.** Quotes are drawn as text nodes; no new place turns text into markup.
- **Importing a share.** Quotes arrive without a picture, a passage outside the conversation loses its place, and nothing new is written into the user's own conversations.
- **Importing a backup with covered branches.** `summary_version_branch` has no foreign key to the conversation, so a branch that arrives later, is skipped or was deleted cannot fail the import. Ranges follow a joined line. One case does not (a covered branch that gains no message while its numbers differ from the package's, `SqliteManualBackupImportStore.BranchRange`), but I found no scenario where “有后续” then shows differently, so it is not a finding.
- **The summary export.** It carries title, body and a source line only. For a summary with branches the source line still says "covers up to message N" of the one conversation; the text is the user's own choice to export.

Noted, not a finding: a manual backup carries no recaps. `return-and-review.md` leaves that to the sharing design, and `sharing-backup.md` does not say. They are written again after a restore, at the cost of new requests.

## Findings

### P2-1: A share with content carries what was said in an unticked branch, inside a summary with branches

**What the user does.** Summarizes a root conversation with “连同全部分支一起总结”. Opens "Share…", chooses content, and unticks one branch because it is private. Saves and sends the file.

**What goes wrong.** The root's summary is in the file in full, on the page and in the data block. It was written from the questions and answers of every branch, the unticked one included. The dialog lists "N summaries in full, current version" and says nothing about what a summary covers. The reader of the file sees the content of the branch the sharer took out.

**The path.**

- A summary with branches is a version of the conversation's own summary node. Its text is made from every branch below it (requirements §10.10.6; `return-and-review.md` R8, "The request").
- `ShareContentService.ReadAsync` reads the current version of each ticked conversation (`src/Mindweave.Application/Share/ShareContentService.cs:52-59`).
- `ShareContentFilter.Of` writes its title and body whatever it covers (`src/Mindweave.Application/Share/ShareContentFilter.cs:33`). Nothing in the filter reads `SummaryVersion.Branches` (`src/Mindweave.Core/Summaries/Summary.cs:93`).
- `SharePage` writes the body into the data block and draws it (`src/Mindweave.Infrastructure/Share/SharePage.cs:75-78, 254-263`).
- The dialog's line: `src/Mindweave.Desktop/Text/UiText.Share.cs:51-52`.
- The rule it breaks: requirements §10.7, "Conversations that are not ticked: nothing of them, not even that they exist" (`docs/requirements.md:694`), and S7 of `docs/design/sharing.md:131`. R8 only says a shared page does not carry the coverage (`docs/design/return-and-review.md:189`).
- No test: no share test has a version with covered branches. The marker test of `ShareContentFlowTests` plants its unticked marker in a conversation's messages only.

**How bad.** This is the one leak of content I found in a share. It is silent, and the user did the right thing: they unticked the branch. It needs a summary with branches (new in 0.8.11) and a share that leaves out one of the covered branches.

### P2-2: One quote of a long passage makes every share and manual backup that holds it unreadable to the app

**What the user does.** Selects a large part of an answer, for example a whole table of 40 rows by 8 columns, and presses 引用 (quote). Sends the question. Later saves a manual backup, or shares that conversation with content.

**What goes wrong.** The backup's save dialog says the app could not read the file back. Importing it, on this or another device, is refused as damaged, for every workspace in the package. A share of that conversation is refused as damaged by any recipient's app. The user cannot repair it: the quote is part of a sent question.

**The path.**

- A quote of a passage keeps the selection's anchor: `AnswerView.Quote` → `ConversationViewModel.Quote` (`src/Mindweave.Desktop/Views/Conversations/AnswerView.axaml.cs:578-587`, `src/Mindweave.Desktop/ViewModels/Conversations/ConversationViewModel.cs:394-401`).
- The anchor has one segment per selected text block, a table cell included, each with a 64-character hash (`src/Mindweave.Desktop/Markdown/SourceAnchors.cs:33, 163-193`). `SourceAnchorTests` (`tests/Mindweave.Desktop.Tests/SourceAnchorTests.cs:13-29`) shows that a table of 36 by 8 cells is close to 64 KB.
- A branch refuses an anchor over `BranchRules.MaxAnchorLength` (`src/Mindweave.Core/Branches/BranchSource.cs:66, 101`). A quote has no such check: `Composer.AddQuote` checks only the count (`src/Mindweave.Desktop/ViewModels/Conversations/Composer.cs:64-73`), and `ConversationService.CheckAsync` checks only the text and the note (`src/Mindweave.Application/Conversations/ConversationService.cs:852`). The quote may be 20,000 characters long, five times a branch's quote.
- Both writers write the anchor as it is (`src/Mindweave.Infrastructure/Import/ExchangeJson.cs:134-145`).
- Both readers refuse it: `ExchangeJson.Passage` throws "An anchor is too long" (`ExchangeJson.cs:85-95`), which `SharedFileReader.Read` (`SharedFileReader.cs:72-76`) and `ManualBackupReader.Read` (`ManualBackupReader.cs:100-104`, called from `:422`) turn into `Damaged` for the whole file.
- No test: `QuoteFlowTests` uses the anchor `{"start":0}`.

**How bad.** It is the same kind of failure as the earlier P2-1: the manual backup is the copy the user keeps outside the data folder, and one stored row makes every later backup of that workspace unusable. Since D-050 the user is told at saving, which is better than finding out at restore, but nothing they can do fixes it. The trigger is quoting a big selection with many small blocks; for a branch the same limit was hit in real use (gap-branch-anchor-4).

### P2-3: A file from a later version is called damaged, because the format version does not rise when a value is added

**What the user does.** Has Mindweave 1.0.0 on one device and a later version on another, or receives a share from someone with a later version. Imports the backup or the share into 1.0.0.

**What goes wrong.** If the file holds a kind of block or a stored value that 1.0.0 does not know, the dialog says "This backup is damaged and can’t be imported", not "made by a newer Mindweave. Update Mindweave". The user believes their backup is broken. Once 1.0.0 is released, its reader cannot be changed.

**The path.**

- The format version is 1 and has never changed (`src/Mindweave.Application/Exchange/ExchangeDocument.cs:49`). Only a higher number gives `NewerFormat` (`SharedFileReader.cs:116-120`, `ManualBackupReader.cs:126-129`).
- An unknown block is damage (`ManualBackupReader.cs:423`), and so is an unknown value of any stored enum: error kind, run limit, step kind, tool risk, approval, finding kind, origin, provenance (`ManualBackupReader.cs:497-510`). In a share: an unknown role, state or citation kind (`SharedFileReader.cs:197-211, 244-251`).
- New values are added inside version 1 as a matter of course (`ManualBackupJson.cs:10-11`). It has happened twice since 0.7.0: the `quote` block (715bf89, 0.7.5) and the error kind `model_not_found` (0.8.13).
- So today a backup from 0.9.0 with one quote is "damaged" to the reader of 0.7.0 (`git show v0.7.0:src/Mindweave.Infrastructure/ManualBackup/ManualBackupReader.cs`, line 419). A share whose question is a quote alone is "damaged" there too (`git show v0.7.0:src/Mindweave.Application/Import/ImportRules.cs`, line 76).
- The design promises the other message: "The copy is from a newer Mindweave: refused, saying the app must be updated" (`docs/design/sharing-backup.md:139`, `docs/design/sharing.md:317`). The texts: `src/Mindweave.Desktop/Text/UiText.ManualBackupImport.cs:83-84`, `UiText.Import.cs:88-89`.

**How bad.** Nothing is lost, and updating the app fixes it. But the message is wrong and points away from the fix, and it will meet people who are not the owner as soon as a version after 1.0.0 adds a value. What 1.0.0's reader does with something it does not know is decided now. The file already carries `app_version`, which the reader reads and does not use for this.

### P2-4: The diagnostic package can hold what a local MCP server printed, which may be conversation content

**What the user does.** Runs a local MCP server that writes each call to standard error (stdout is the protocol, so many servers log there). Asks questions that use its tools. Later exports a diagnostic package with "Logs" ticked and sends it.

**What goes wrong.** The first 100 lines the server printed after each start are in `logs/`, as the server wrote them: search terms, file paths, whatever it echoes. The dialog says "Never in it: conversation text, titles, workspace names, attachments". Its note on the log speaks only of "error text from services and tools".

**The path.**

- `McpServerManager.OnStandardError` logs each line at Information, with the server's secrets and its command line removed and nothing else (`src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:483-512`, template at `:567`).
- The package adds the log files after `ScrubLog`, `WithoutCommandLines` and, with the first tick off, `Hide` (`src/Mindweave.Application/Diagnostics/DiagnosticPackage.cs:168-174`). None of them knows what a tool was asked.
- The dialog: `src/Mindweave.Desktop/Text/UiText.Diagnostics.cs:96-99`. The design names "MCP server names and their error output" as log content (`docs/design/diagnostics-and-upkeep.md:96`) and lists conversation text under "Never in it" (`:131`).
- The earlier batch listed this under "Not looked at" (health-0.7 P2, "What third-party text can put into the log"). I looked: this is the one path I found where third-party text reaches the log line by line. Exceptions logged with "Tool {Tool} failed" carry only the exception's own message.

**How bad.** Limited: 100 lines per start, plain text the user can read before sending, and only with a server that echoes its calls. But the "never" sentence of the dialog is not true for such a user, and they have no reason to look.

## Not looked at

- Anything in a real window, and Windows behaviour of paths and locked files. `AtomicFileWriter`'s retry on a held target is read from code.
- Very large files, and a crafted file's coverage of a summary: both are in STATUS.md.
- The rules of joining by time beyond how a line enters the import (`ConversationJoin.Order`, `Merge`).
- The rest of `SharePage.html` and the KaTeX bundle, unchanged since the earlier batch.
- The share and import dialogs' view models in `Mindweave.Desktop`.
- Exception messages in the log that quote a file path (an export's file name is a summary's title): only on a failed write, not traced further.
