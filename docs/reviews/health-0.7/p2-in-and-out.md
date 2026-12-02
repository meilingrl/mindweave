# P2: what leaves or enters the app is safe and correct

Audited commit: `health-0.7-audited` (0.6.53). Read-only review of share, import, manual backup, diagnostic package and export. Nothing was built or run; every finding is from reading the code and its tests.

## P2-1: A manual backup cannot be imported once a branch's answer cites material of the conversation it branched from

**What the user does.** Attaches a file in a conversation, or lets the model read a web page there. Branches from a sentence and asks in the branch. The model uses 检索附件 (`search_attachments`), finds a passage of the parent's attachment or saved page, and cites it as [1]. Later the user saves a manual backup and imports it on another device, or on this one after losing the data folder.

**What goes wrong.** The import dialog says the file is damaged and offers nothing. No workspace of the package is imported, also not the ones that have no such citation. The file was written without any warning, so the user finds out only when the backup is needed.

**The path.**

- A run's tools may reach the material of the whole frozen chain, not only the conversation's own: `src/Mindweave.Application/Conversations/ConversationService.cs:1014-1025` builds the tool scope from `inputs.Ancestors.Append(inputs.Own)`. The run prompt even lists the chain's earlier pages and tool results and tells the model to read them with `search_attachments` (`src/Mindweave.Application/Runs/RunServices.cs:70-112`).
- `SearchAttachmentsTool.Number` registers the passage as a source with the resource's own identity (`src/Mindweave.Application/Tools/SearchAttachmentsTool.cs:218-236`), and `RunSources.CitationsFor` writes that identity into the citation block (`src/Mindweave.Application/Tools/RunSources.cs:131`; set on the answer at `src/Mindweave.Application/Conversations/AnswerRunner.cs:168`). The store saves it as given (`src/Mindweave.Infrastructure/Sqlite/SqliteConversationStore.cs:479-485`). So an answer in the branch holds a citation whose resource belongs to the parent conversation (a resource belongs to one conversation, `SqliteResourceStore.Adopt`, `src/Mindweave.Infrastructure/Sqlite/SqliteResourceStore.cs:352-389`).
- Saving copies this faithfully: the citation's resource is collected (`src/Mindweave.Application/ManualBackup/ManualBackupService.cs:153-163, 170-176`) and written with its stored conversation (`src/Mindweave.Application/ManualBackup/ManualBackupDocument.cs:171-174`).
- Reading refuses it: `ManualBackupImportRules.IsSound` requires every resource a message refers to to have no conversation or the message's own (`src/Mindweave.Application/ManualBackup/ManualBackupImportRules.cs:56`: `of.Conversation is null || of.Conversation == conversation.Id`). One such citation makes `IsSound` false, and `ManualBackupReader.Read` returns `Refused(ImportRefusal.Damaged)` for the whole package (`src/Mindweave.Infrastructure/ManualBackup/ManualBackupReader.cs:151-154`).
- The same assumption is in the plan: `MaterialFits` (`ManualBackupImportRules.cs:211-212`) marks a conversation as not fitting when material it refers to is another conversation's here. So relaxing only `IsSound` would still skip such a branch when a later backup arrives on a device that already holds the parent.
- Not covered by a test: the round trip in `tests/Mindweave.Infrastructure.Tests/ManualBackup/ManualBackupImportFlowTests.cs:63-114` (fixture at 346-395) has its citation in the conversation that owns the page, and its branch answer cites nothing.
- Not run. A test to show it: in that fixture, let the branch's answer call `search_attachments` for a word of the root's attached file and cite [1]; save; `ManualBackupReader.ReadAsync` should then return `Damaged`.

**How bad.** The manual backup is the one copy the user keeps outside the data folder. Branching, and asking about an attachment or a page read earlier, is the product's main use, and the model is told to cite what it finds. A real data folder is likely to hold such a citation. From then on every manual backup that includes that workspace is refused on import by this version. Nothing is lost inside the file (a fixed reader could read it), but the user cannot restore from it, and nothing told them at save time.

**Reproduced and read.** Reproduced by a failing test: [repro/P2-1.md](repro/P2-1.md). The session read the path against the code at `health-0.7-audited` and it holds: `ManualBackupImportRules.cs:56` refuses material whose owner is not the citing conversation.

## P2-2: A share with content cannot be imported when a branch made with 新建分支 left from an answer that has no text

**What the user does.** An answer ends without text: it failed before the first word, or was cancelled. The user presses 新建分支 on that conversation and asks in the new branch. (They may retry the failed answer later, so the parent looks normal again.) They share the exploration with content and send the file.

**What goes wrong.** The file opens fine in a browser. A recipient who imports it into Mindweave is told the file is damaged, and nothing is imported. The sharer sees no sign of this, and saving the share again gives the same file.

**The path.**

- 新建分支 takes the parent's last message as the branch's source, whatever it is: `SqliteBranchStore.ContinueAsync` only refuses an answer still being written and then stores `messages.MaxBy(m => m.Seq)` (`src/Mindweave.Infrastructure/Sqlite/SqliteBranchStore.cs:67-85`). `ConversationService.ContinueInBranchAsync` adds no check (`src/Mindweave.Application/Conversations/ConversationService.cs:570-574`), and the UI blocks the action only while an answer runs (`src/Mindweave.Desktop/ViewModels/Conversations/ConversationItemViewModel.cs:116-119`). A cancelled answer always has empty text (`src/Mindweave.Application/Conversations/AnswerRunner.cs:274-279`).
- The share's filter leaves out every attempt without text, also one a shared branch left from (`ShareContentFilter.Answers`, `src/Mindweave.Application/Share/ShareContentFilter.cs:75-80`), but still writes the branch's source with that message's identity (`ShareContentFilter.Source`, lines 121-123). Nothing checks that the message is among the parent's shared messages.
- The reader calls that impossible: `ImportRules.SourceIsSound` requires the source message to be one of the parent's messages in the file (`src/Mindweave.Application/Import/ImportRules.cs:60, 98-99`), and `SharedFileReader.Read` refuses the whole file as `Damaged` (`src/Mindweave.Infrastructure/Import/SharedFileReader.cs:152`).
- Not covered by a test: `ImportContentRulesTests` has "a source that is not in the parent" as a damaged file, and no share or import test makes a branch with `ContinueInBranchAsync`.
- Not run. A test to show it: a conversation whose only answer failed without text, `ContinueInBranchAsync` on it, a question in the branch, a share with content of the exploration; `SharedFileReader.ReadAsync` of the saved file should return `Damaged`.

**How bad.** The trigger is narrow: 新建分支 at the moment the last answer has no text. When it happens it is total and silent for every share that holds that branch: goal 4 of the sharing design (a Mindweave user can import a shared file and continue) fails for the whole file, and neither side is told why. Unticking the branch would help, but nothing points to it. A manual backup is not affected: it keeps empty attempts, so the source message is in it.

**Reproduced and read.** Reproduced by a failing test: [repro/P2-2.md](repro/P2-2.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `ShareContentFilter.Answers` (`ShareContentFilter.cs:75-80`) leaves out every attempt without text, while `Source` (`:121-123`) still writes the branch's source with that message's identity.

## P2-3: The logs in the diagnostic package hold what its dialog says is left out: model names and hosts, and an MCP server's command

**What the user does.** Opens 导出诊断包, unticks "Model names and service hosts" (the hint says: left out, they read "model 1", "host 1"), leaves "Logs" ticked, saves, and sends the zip to someone. The dialog also says the package never holds an MCP server's command.

**What goes wrong.** `settings.txt` and the model and host columns of `requests.csv` use "model 1" and "host 1". The log files in the same zip still name the real host and model. If an MCP server's command failed to start in the last 14 days, the log names that command too.

**The path.**

- The choice only reaches the two table files: `Pseudonyms` is passed to `RequestsCsv` and `SettingsAsync` (`src/Mindweave.Application/Diagnostics/DiagnosticPackage.cs:112, 124-125`). The logs are added with `ScrubLog`, which removes keys and the home folder and nothing else (lines 147-153, 169-174).
- The app's own log lines hold both names: "Connection test to {Host}, model {Model}: …" at Information, once per connection test (`src/Mindweave.Application/Models/ModelSettingsService.cs:588, 639`), and "Token counts for model {Model} could not be read" (`src/Mindweave.Application/Conversations/ContextBudgets.cs:35`).
- The `error_text` column of `requests.csv` is the service's own text with keys removed (`DiagnosticPackage.cs:298`); a service that names the model or its address in an error puts it there, whatever the tick.
- An MCP command that cannot run is reported as "Can’t run the command “{command}”: …" (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:195-197, 205-208, 228-229`), and that text is written to the log: "MCP server {Server} could not start: {Reason}" (`src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:389, 570`). The dialog's line is "Never in it: … an MCP server’s command, arguments, environment or headers" (`src/Mindweave.Desktop/Text/UiText.Diagnostics.cs:97-99`).
- The test covers only both ticks off together (`tests/Mindweave.Infrastructure.Tests/Diagnostics/DiagnosticPackageTests.cs:112-132`); nothing checks the logs with the first tick off, or for a command.

**How bad.** No key and no conversation text leaves this way. But the tick exists for a user who does not want to show where their requests go (a company's internal gateway, a private model name), and the dialog tells them these are replaced. With the logs in, they are not. The dialog's two statements are true of `summary.txt`, `settings.txt` and the columns of `requests.csv`, and not of the logs. The package is plain text, so a careful user can find it before sending; the dialog's own line on what the log holds speaks only of error text from services and tools.

**Reproduced and read.** Reproduced by a failing test: [repro/P2-3.md](repro/P2-3.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `DiagnosticPackage.BuildAsync` passes the pseudonyms only to the requests table and the settings file; logs go through `ScrubLog`, which removes keys and the home folder only. `ModelSettingsService.cs:639` writes "Connection test to {Host}, model {Model}".

## Found sound

- **What a share holds.** `ShareContentFilter` is the one place that decides, and it goes by the ticked set throughout: earlier attempts only for ticked branches, summary citations and links only between shared conversations, an anchor only when every string in it is part of the quote. A structure-only share uses `Name`, never the quote or first question. The dialog saves only a document equal to the one it listed (`SameContents`), otherwise it shows the change first.
- **The shared page.** The JSON encoder escapes `<`, `>` and `&`, so no text ends a data block. The page builds elements by name and sets text as text; links are followed only for http, https and mailto. With content, the policy names each script by its hash.
- **Reading a shared file.** Only the data block is read, within fixed limits; every identity, number, time and address is checked; names arrive on one line without control characters. I compared each limit with what the app itself can store (names, quotes, anchors, question length, attachments per question, link notes by code points, extracted text) and found the writer inside the reader's limits. One gap is only in theory: a summary title edited by hand has no limit of its own, and the reader stops at 2,000 characters. The one thing the writer really makes and the reader refuses is P2-2.
- **A share only adds.** `ImportRules.Plan` and `SqliteImportStore` write nothing into the user's own conversations except a summary version and links, as the design says; everything is compared again inside the one transaction. A received URL needs approval on both paths (ancestors read from the store, and the first question of a continuation).
- **The package of a manual backup.** Entries are read by known names made from identities, never used as paths; sizes are bounded by what is really read; every original is hashed when read and again when written. The writer and reader agree field by field (enum names, optional fields, block kinds), apart from P2-1.
- **Writing files.** A temporary file beside the target, flushed, then moved; removed on a failure or a cancel. A failed or cancelled manual backup leaves no file.
- **Keys in the diagnostic package.** Logs are scrubbed when written and again at export with every stored key (each MCP secret value on its own) and by shape; the summary says when the key store did not answer. The table files are built from named fields; a service address leaves as host and port only.

## Not looked at

- Anything in a real window: the file panels, drag and drop, the dialogs' look. Windows behaviour of paths and locked files.
- Very large files: a share over 50 MB, a workspace document over 512 MB (extracted text is carried inline). STATUS lists both as not verified.
- Whether joining by time (`ConversationJoin`, `Renumber`) always gives the right line; I read it for how it enters the import, not for its rules.
- A timestamp outside 2000 to 2100 (a machine whose clock was wrong) makes the reader refuse a whole share or backup; I did not check how a stored time could get there.
- What third-party text can put into the log beyond the lines named in P2-3 (an MCP server's own error output, exception messages that quote a file path).
- The KaTeX bundle in the page, and the page in Safari and Firefox.
- Exit while a share, an export or a backup is being written, beyond the writer's own clean-up.
