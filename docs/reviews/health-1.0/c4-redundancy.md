# C4: Redundancy and missing abstractions

Health check before 1.0.0. Reviewer C4, code area, lens "redundancy and missing abstractions across the solution". Audited commit `0bb7a90` (version 0.9.0), 2026-12-09. Method: `docs/history/design/health-check-0.7.md` §2, §4, §5.3, §7.

Nothing was built or run. Every statement is read from code and from git history. A statement about Windows is marked "read from code". The clone report was not refreshed, so repeated shapes were searched for by hand, family by family.

Four findings, ordered by cost. The earlier C4 findings are all done; what is new came with the features of 0.7.x and 0.8.x (search by meaning, recaps, Extend), each of which copied a shape that was already there.

## What was read

Whole files:

- Clients: `Infrastructure/Ai/MessagesClient.cs`, `ResponsesClient.cs`, `EmbeddingsClient.cs`, `ProtocolChatClient.cs`; `ChatCompletionsClient.cs` lines 1 to 330 and its outline; `AiHttp.cs` lines 1 to 200 and its outline.
- Background helpers: `Application/Conversations/BackgroundTasks.cs`, `Recaps/RecapService.cs`; the request and outcome parts of `Recommendations/RecommendationService.cs`, `RecommendationService.Extend.cs`, `RecommendationService.Nodes.cs`, `SummaryLinks/LinkSuggestionService.cs`, `Workspaces/WorkspaceNameSuggestions.cs`, `WorkspaceNamePreparation.cs`; `Conversations/GenerationWork.cs` (the result types).
- Search: `Application/Tools/SearchConversationsTool.cs`, `SearchSummariesTool.cs`, `SearchAttachmentsTool.cs` (lines 100 to 297), `MeaningSearch/PassageSearch.cs`, `Core/Resources/SearchTerms.cs`, `ToolArguments` in `Tools/ITool.cs`.
- Exchange: `Application/Exchange/ExchangeRules.cs`, `ExchangeStored.cs`, `Import/StoredContents.cs`; `Infrastructure/ManualBackup/ManualBackupJson.cs` (lines 100 to 239), the block and value readers of `ManualBackupReader.cs`, `Sqlite/QuoteJson.cs`, `Sqlite/SqlNames.cs` (the enumerations a backup also writes), the outlines of `SharedFileReader.cs`, `ImportRules.cs`, `ManualBackupImportRules.cs`, `Share/SharePage.cs`.
- Deleting: `Application/Conversations/ConversationDeletion.cs`, `Workspaces/WorkspaceDeletion.cs`, `Storage/BackupBeforeDelete.cs`, `Infrastructure/Sqlite/SqliteWorkspaceState.cs`.
- Desktop: `ViewModels/ConversationDeletionViewModel.cs` whole; the save flows of `ShareViewModel.cs`, `ManualBackupViewModel.cs`, `DiagnosticPackageViewModel.cs`; the outlines of the eight window dialogs; the row menu of `Conversations/ConversationListViewModel.cs` (375 to 580) and `ConversationItemViewModel.cs` (130 to 185); the write actions of `Pages/SummaryLinksPanel.cs` and `LinkSuggestionsPanel.cs`; `HintRequest.cs` (120 to 150); the outcome mappings in `WorkspacesViewModel.cs`, `SummaryNetworkHomeViewModel.Recaps.cs`, `UiText.Recaps.cs`, `UiText.Failures.cs`.
- Platform: every place that branches on the operating system (63 hits of `OperatingSystem.Is…` and `SupportedOSPlatform`), and the factory of each capability in `Infrastructure/Platform/`.

Also: `docs/reviews/health-0.7/README.md` and `c4-redundancy.md`, `STATUS.md`, the `C4-` lines of `docs/changes.md`, the reports of C1, C2, C3, P2, P8 and P9 of this batch (to leave out what they report), `docs/design/sharing-backup.md` §193, `tests/…/ManualBackupDocumentTests.cs` (55 to 95), `tests/…/StoredNamesTests.cs` (its header), and `git log` of the files named in each finding.

## The earlier findings in this lens

| Earlier finding | Verdict | Evidence at `0bb7a90` |
| --- | --- | --- |
| C4-1, every background AI helper rebuilds its shell | Done as settled. The part the settlement left out has since cost what the finding said it would: see C4-3 and C4-4 below | `GenerationCoordinator.TryRequestTransientAsync` returns `TransientResult`; `BackgroundTasks` holds the stop token and the tasks in flight, used by five services (`RecapService.cs:149`, `LinkSuggestionService.cs:96`, `WorkspaceNamePreparation.cs:270`, `RecommendationService.cs:192`, `MeaningIndex.cs:125`). The waits and gates stayed per service, as settled |
| C4-2, a value kept per workspace is hand-built four times | Done; the cut was right | `IWorkspaceState`, `SqliteWorkspaceState` (the write is refused when the workspace is gone, `:22-35`; every row goes in the delete's transaction, `:47-53`); five `…KeyPrefix` constants; no `_forgotten` set is left in Application |
| C4-3, one exchange document, two readers, two rule sets | Done as settled. The two pipelines that remain are no longer the right cut | The read-back (D-050); `ExchangeJson` for the checked values; `ExchangeRules` for the shared rules. Since 2026-12-03 the readers and rule sets changed only for content that one kind alone carries (a question taken back, covered branches: `b2abb3e`, `1a260a1`), and quotes went through the shared `ExchangeJson.Quote` (`715bf89`). Joining the two stores or the two flows of the dialog would now cost more than it saves |
| C4-4, three task runners, type tests on the work kind | Runners: done (`TaskRunners.RunTaskAsync`, `TaskRunners.cs:127`, three callers). Type tests: still hold, and C2-2 of this batch reports them with the new `SlotWork`; I add nothing | `GenerationTaskKind.NameSuggestion` is gone from the coordinator; 16 type tests on work kinds remain in `Application/Conversations` |
| C4-5, a setting has no type | Done; the cut was right | `SettingChoice<T>` in `HintsPanel`, `ToolSettingsPanel`, `WebSearchSettingsPanel`, `PersonalNotePanel`, `SettingsHomeViewModel`; one view per section under `Views/Pages/Settings/`. A new switch (recaps) was one member of `HintsPanel` |
| C4-6, deleting with a backup first is written twice | Done for the rule (`BackupBeforeDelete.Drops`, both paths). The shared sequence (`BackedUpDelete`) was not built and is no longer the right cut | The two sequences changed once since (`673baf8`, one side only, for its own reason). `CopyOriginalsAsync` is still the same 12 lines twice (`ConversationDeletion.cs:142-153`, `WorkspaceDeletion.cs:165-176`); below the bar |
| `STATUS.md` "ranked code findings" entry | Stale for this lens | It lists "the shared reader kernel of C4-3" as waiting for quoting. The kernel is in (`95260ae`, `19d62b6`; `docs/changes.md:132`, `:558`). Nothing of the earlier C4 is open; the entry should drop the C4-3 item |

## What is sound

- **The three protocol adapters.** Transport is once, in `AiHttp` (send, the guard that scrubs the key, the error mapping, the event reader, the second try within an output limit). What differs between the adapters is the protocol itself. The small helpers written per adapter (`IsObject` three times, `Int`, `Str`) are five lines each and say what each protocol accepts.
- **Platform code.** One Application interface per capability, one factory per capability in `Infrastructure/Platform/` that picks macOS, Windows or a stand-in that does nothing (`SelectionReaders`, `GlobalShortcuts`, `LoginItems`, `ScreenPictures`, `SystemAlertSound`, `CredentialStores`). Nothing above the factories names an operating system except UI text. Windows types carry `SupportedOSPlatform` (read from code).
- **The SQLite stores.** As at 0.7: one way to read and write, static inserts shared inside a transaction. The stores added since (`SqliteRecapStore`, `SqliteEmbeddingStore`, `SqlitePassageStore`, `SqliteWorkspaceState`, `SqlitePendingQuoteStore`) follow it.
- **A conversation's name.** `ConversationNames.Of` is the one rule; the sidebar, the pages, the network, recaps and the share all call it.
- **A quote's data.** `QuoteJson` is used by a message block and by a waiting quote; `ExchangeJson.Quote` by the share and the backup.
- **`TaskRunners`, `SettingChoice`, `IWorkspaceState`, `BackgroundTasks`, `ExchangeRules`.** The earlier findings were carried out in the smaller shapes the challengers argued for, and the later features used them without change.
- **The window's dialogs.** Eight view models with the same outline (open, count or read, a problem line, busy, run). Their stages differ enough that a base class would be a set of hooks. See "Seen and left" for the one part that repeats.

## Findings

### C4-1: A stored value has two tables of names, and the one for the file a user keeps is derived from C# identifiers

**Problem.** How an enumeration value is written into storage is one concept. The database has an explicit table for it, `SqlNames`, with a round-trip test and a record pinned to the schema version. The manual backup, the one file meant to outlive an installation, writes the same enumerations by a second mechanism: the C# member name turned into snake case by reflection. Three more values are named by switches inside single stores.

**Evidence.**

- `Infrastructure/Share/SharePage.cs:365-367`: `Name<T>(value)` is `value.ToString()` in snake case. `ManualBackupJson.cs` calls it for 14 enumerations (lines 29, 41, 58, 72, 76, 113, 116, 133, 134, 143, 146, 147, 174, 180, 190; `SharePage.cs:154`): `ToolRisk`, `RunStepKind`, `RunStepState`, `Approval`, `RunLimit`, `ToolResultStatus`, `ToolFindingKind`, `GenerationErrorKind`, `ResourceOrigin`, `ResourceProvenance`, `NameSource`, `SummaryOrigin`, `ReadSource`, `SummaryLinkOrigin`: 62 values.
- `ManualBackupReader.cs:496-510`: `Parse<T>` walks the enumeration and compares with `SharePage.Name`; a name it does not find throws `FormatException`, and the whole package is refused as damaged.
- `SqlNames.cs` has an explicit `Of` and `Parse…` for 11 of the 14 (lines 100-145, 157-193, 245-385). Compared by reading, every name equals the derived one today.
- The other three: `SummaryLinkOrigin` in `SqliteSummaryLinkStore.cs:213-225`, `ToolFindingKind` inline in `SqliteConversationStore.cs:613-616`, `CitationKind` by `ToString()` in `SqliteConversationStore.cs:535, 649` (C2-1 of this batch), by `SharePage.KindOf` (`SharePage.cs:357-363`) and by a switch in `ManualBackupReader.cs:412-419`.
- `docs/design/sharing-backup.md:193` chose code names and says a test pins them. The test, `ManualBackupDocumentTests.Stored_values_have_fixed_names_in_the_format` (lines 75-84), pins 6 of the 62 values.
- C2-1 of this batch says its three cases are the only stored values derived from identifiers. This is a fourth, and the largest.

**Cost.** Nothing broke yet. After 1.0.0 other people rename members, and backups made by 1.0.0 stay on users' disks. Rename one of the 56 values no test pins: the database is safe (`SqlNames` is explicit), every test passes, the read-back of D-050 passes (writer and reader derive alike), and every older backup that holds the old name is refused whole as damaged. The newcomer is told that `SqlNames` and `StoredNamesTests` guard stored names; they do not guard this file.

**Better shape.**

- `SqlNames` is the one table. It gains `SummaryLinkOrigin`, `ToolFindingKind` and `CitationKind` (which closes the first case of C2-1 and the two inline switches).
- `ManualBackupJson` writes `SqlNames.Of(value)`. `ManualBackupReader` reads with the matching `SqlNames.Parse…` and refuses a name that does not write back to itself, because some of those parsers are lenient for the database (`ParseErrorKind`, `ParseRisk`, `ParseResultStatus`).
- `SharePage.Name<T>` and `Parse<T>` go. The format does not change: the names are the same today.

**Size and protection.** S. First a test that lists the name of every value of the 14 enumerations as the format writes it today (62 lines), so the change is shown to alter none. Then `ManualBackupDocumentTests`, `ManualBackupFlowTests`, `ManualBackupImportFlowTests`, `SqlNamesTests` and `StoredNamesTests`.

### C4-2: Searching a workspace by keyword and by meaning is written four times, with different halves

**Problem.** "Find the things of one kind that match a query: rank by keyword, rank by meaning, merge by rank, cut an excerpt" is one operation per kind of thing (questions and answers, summaries, attachment parts). It has no type. The user's search writes it for all three kinds in one method, and each of the model's three search tools writes it again for its kind. Only `RankFusion.Merge` and the store calls are shared.

**Evidence.**

- The four places: `MeaningSearch/PassageSearch.cs:78-161` (all three kinds), `Tools/SearchConversationsTool.cs:77-113`, `Tools/SearchSummariesTool.cs:74-115`, `Tools/SearchAttachmentsTool.cs:146-181`.
- Two rules for a query's terms. `SearchTerms.QueryTerms` (`SearchTerms.cs:33-37`) drops a lone CJK character and stops at 64 terms; `PassageSearch.cs:87` and `SearchConversationsTool.cs:81` use it. `ToolArguments.Terms` (`ITool.cs:373-374`) does neither; `SearchSummariesTool.cs:78` and `SearchAttachmentsTool.cs:184` use it.
- Two keyword scores for the same summaries. `SearchSummariesTool.cs:88-101` weighs each term by how rare it is and a title match three times. `PassageSearch.cs:97-104` counts the terms that occur anywhere. The user's search and the model's search rank one workspace's summaries differently.
- Two excerpt cutters: `PassageSearch.Cut` (`PassageSearch.cs:191-232`, starts at a sentence, strips Markdown marks) and `ToolArguments.Snippet` (`ITool.cs:346-370`).
- "The closest part of each owner" is grouped three ways: `SearchConversationsTool.cs:90-94`, `SearchSummariesTool.cs:104-105`, `PassageSearch.cs:107-111`.
- The scope is given to the two halves in different ways. The tools pass it to the meaning half (`meaning.ChunksAsync(workspace, inScope, …)`, `meaning.MessagesAsync(…, excluded)`). `PassageSearch` asks the meaning half for everything and filters after the cut.

**Cost.**

- Now: P8-4 of this batch (stored tool results take the places of passages by meaning and are then dropped) is a defect of the one copy that does not scope its meaning half. The attachment tool, written a day earlier, scopes it.
- Past: search by meaning came in three steps, and each wrote the merge again: `94ed612` (two tools), `4cc2aab` (the passage search), `edd5d98` (the conversation tool).
- Next: `STATUS.md` lists "there is no similarity threshold, so the results nearly always fill 8 hits". A threshold, or any tuning of the merge, is four edits that must agree, and nothing fails when one is missed.

**Better shape.**

- `WorkspaceFinder` in `Application/MeaningSearch`, with one method per kind: `MessagesAsync(workspace, query, excluded, take)`, `SummariesAsync(workspace, query, take)`, `ChunksAsync(workspace, resources, query, take)`. Each returns ranked `Found(Key, MeaningHit? Part, bool ByKeyword)` and the `MeaningOutcome`. Each takes its scope once and gives it to both halves.
- One rule for terms (`SearchTerms.QueryTerms`), one keyword score for summaries, one cutter (`PassageSearch.Cut`, with the length as a parameter, as the conversation tool already calls it).
- `PassageSearch` merges the three lists and builds passages. Each tool calls one method and keeps what is its own: numbering, the text for the model, sources and findings.

**Size and protection.** M. Held by the tests of the three tools, of `PassageSearch` and of `MeaningSearchService`. The summary score changes for one of its two users, so a test that pins the order of a small set of summaries comes first, and the owner sees which score stays. P8-4 is fixed first, by its own failing test; this change then keeps the fix in one place.

### C4-3: Asking a model on the user's behalf has five gates and three outcome vocabularies, and the pages disagree on which failure leads to Settings

**Problem.** A request outside a conversation (recommended questions and nodes, Extend, link suggestions, workspace names, recaps) goes through the same steps before and after `TryRequestTransientAsync`: no model set, storage paused, the request, then the refusal or failure turned into the feature's outcome. The 0.7 check moved the request itself into one call and left the steps around it to each caller. Two features have arrived since, and each wrote the steps again.

**Evidence.**

- The gate "no model: not configured; storage paused: say so", six times: `RecommendationService.cs:632-655`, `RecommendationService.Extend.cs:125-162`, `LinkSuggestionService.cs:259-278`, `WorkspaceNameSuggestions.cs:100-118`, `RecapService.cs:309-322` and `:389-393`.
- The mapping of `TransientResult`, three times: `RecommendationService.Refusal` (`RecommendationService.cs:715-723`, also used by links and Extend), `WorkspaceNameSuggestions.cs:124-141`, `RecapService.cs:345-354`.
- Three vocabularies with the same four members (`NotConfigured`, `StoragePaused`, `Unavailable`, `Failed`): `RecommendationProblem` (`RecommendationService.cs:14-42`), `NameSuggestionProblem` (`WorkspaceNameSuggestions.cs:18-37`), `RecapRequestProblem` (`RecapService.cs:17-42`).
- Four places in Desktop decide "retry" and "open Settings" from them: `HintRequest.cs:130-142`, `LinkSuggestionsPanel.cs:241-252`, `SummaryNetworkHomeViewModel.Recaps.cs:186-194`, `WorkspacesViewModel.cs:641-661`.
- They disagree. A key the service refuses (`Unauthorized`, `CredentialUnavailable`) leads to Settings for recommendations and links (`Credentials`, `RecommendationService.cs:719`) and for recaps (`Recaps.cs:191`). For workspace names it shows only "retry": `WorkspacesViewModel.cs:659` links to Settings for `NotConfigured` alone.

**Cost.** The disagreement is visible today: after 换一批 for a workspace's name with a refused key, the user is offered a retry that cannot work and no way to the key. Recaps (`66b5ac0`, `5b31264`) and Extend (`c063527`) each added a gate and, for recaps, a vocabulary and a mapping. The next request of this kind adds a sixth gate and a fifth mapping.

**Better shape.**

- In `Application/Conversations`: `AskProblem` with what all share (`NotConfigured`, `StoragePaused`, `Unavailable`, `Deferred`, `Credentials`, `Failed`) and `AskResult` (the text, or the problem with its error kind).
- `GenerationCoordinator.AskAsync(model, request, priority, attribution, stop)` does the storage gate, the request and the one mapping. The caller still reads the model first and selects its input, so its own refusals (`NoContent`, `UpToDate`, `EmptyWorkspace`) keep their order.
- Each feature's outcome holds an `AskProblem?` beside its own cases. The three `Refusal` switches go.
- Desktop: `HintNote.Of(AskProblem, error, text)` is the one place that decides retry and Settings. The four mappings keep only their texts.

**Size and protection.** S to M, one service at a time. Held by `RecommendationTests`, `RecommendedNodeTests`, `LinkSuggestionTests`, `WorkspaceNameSuggestionTests`, the recap tests and the UI tests of the four hosts. First one failing test: a name request refused for its key offers Settings.

### C4-4: The recap service writes one recap in two methods

**Problem.** "Write the recap of one conversation" is one step: read the messages, the earlier recap and the dismissed questions, select the input, ask, parse, save unless a newer answer came, announce. `RecapService` has it twice, once for the hourly check and once for 写回顾.

**Evidence.**

- `RecapService.WriteAskedAsync` (`RecapService.cs:307-384`) and `WriteAsync` (`:386-437`). The same eight statements in the same order: lines 330-334 and 396-400 (reads and `SelectInput`), 340-344 and 405-409 (the request), 356 and 416 (`Parse` with the same normalised set), 365 and 424 (`SaveAsync`), 370-374 and 429-433 (the storage failure), 382 and 435 (the change event).
- They differ in three things only: the priority, what a refusal is called (`RecapRequestOutcome` or the private `Written`), and that the asked path notes the time in `_askedAt`.
- From `66b5ac0` (2026-12-05), which added the second method beside the first.

**Cost.** Later work, and soon. P9-3 of this batch (a question left open stays open after the conversation answered it) is fixed in what a recap is written from and how its questions are saved: both methods. A change made in one compiles and passes the tests of that path. The same pattern in the recommendation service is C2-4.

**Better shape.** One private `WriteOneAsync(workspace, item, model, priority, stop)` that returns `RecapRequestOutcome`. `WriteAskedAsync` keeps its checks before it (archived, gone) and records `_askedAt` on success. The check maps the outcome to save, skip or stop in three lines; `Written` goes.

**Size and protection.** S. Held by the recap tests for both paths (the check, 写回顾, the limit per day, a newer answer while writing).

## Seen and left

Below the bar, or the better shape would not pay:

- **Three dialogs that save a file** (`ShareViewModel.cs:299-350`, `ManualBackupViewModel.cs:134-185`, `DiagnosticPackageViewModel.cs:110-142`) repeat about 25 lines: busy, pick a file, the same two catches, `Say`. No fix was made in one and missed in another.
- **"Refuse while storage is paused, report a failure"** is a private `CommitAsync` in four services (`ConversationService.cs:808`, `SummaryService.cs:486, 500`, `SummaryLinkService.cs:179`, `LinkSuggestionService.cs:314`) and written by hand in about ten more. C2 lists it too. One `StorageHealth.CommitAsync` would be right, but nothing has gone wrong for lack of it.
- **The sidebar's row menu** (`ConversationListViewModel.cs:383-570`, handed over by C3) calls the same services as the page for five actions and maps each outcome to its own notice. The reasons a row's entry is disabled (`ConversationItemViewModel.cs:143-180`) restate the services' rules, and the services still decide. No disagreement found.
- **The command key** (`OperatingSystem.IsMacOS() ? Meta : Control`) is written four times in views and three times as text (`ConversationListView.axaml.cs:364`, `ZoomKeys.cs:12`, `ShellView.axaml.cs:117`, `ConversationView.axaml.cs:78`; `UiText.cs:32`, `UiText.Conversation.cs:71`, `UiText.ViewSizes.cs:27`).
- **One request for JSON with a time limit** is written in `EmbeddingsClient.cs:61-99` and `ChatCompletionsClient.ListModelsCoreAsync` beside `AiHttp.SendAsync`. C2-5 covers the model list.
- **`CopyOriginalsAsync`** twice, as in the table above.

## Not looked at

- The tests, and the helpers they share.
- `SummaryNetworkHomeViewModel`, the canvas and the layout code (C3); `GenerationCoordinator` beyond the result types (C2); composition (C1).
- `SchemaMigrations`, `SqliteBackupFiles`, `SqliteDatabase` (P1).
- `McpServersPanel`, `ModelConnectionsViewModel` and `ModelSettingsViewModel` as a family of "a list with an edit form and a secret": only their outlines.
- The charts (`Desktop/Charts/`), `UsageChart` against `UsageCalendar`, `ContextRing` against `ContextUsageBar`.
- `ChatCompletionsClient.cs` after line 330, `SearchAttachmentsTool.cs` before line 100, `LinkSuggestionService.cs` and `WorkspaceNamePreparation.cs` outside the parts named above.
- Whether the names of all 62 values equal those of `SqlNames`: 11 enumerations were compared by reading, and the test proposed in C4-1 is what proves it.
- Nothing was built or run. The refusal of an older backup after a rename (C4-1) and the missing Settings link (C4-3) are read from code, not tried.
