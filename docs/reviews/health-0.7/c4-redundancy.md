# C4 Redundancy and missing abstractions

Audited commit `f8b0463` (0.6.53). Read-only review; nothing was built or run. Six findings, ordered by cost. Line numbers are those of the audited commit. Where a finding names a defect, it was read from the code and not run.

The items given as inputs, where they fall under this lens:

- EXC-3 holds. C1-6 gives it a dedicated exception type. Under this lens the better cut is in C4-1: the request returns its refusal as a value, so the three copies of the catch go instead of being renamed.
- The 2026-11-06 structure review, coordinator step 6, second half (one skeleton for the three task runners) was not done. It still holds, and C4-4 gives the cut. Step 7 (one cancel of queued work) was done; what is left of it is in C4-4. The duplicates that review named in the desktop (`TitlesAsync`, `PendingConfirmation`) each have one home now.
- "The ConversationService extraction" and "splitting `AnswerRunner.RunAsync`" hold. C2-2 and C2-1 give their cuts. Both are duplicated logic (three accept paths, four copies of one request), and cutting by behaviour, not by length, is right.
- EXC-4 and the transport the three protocol adapters share are C1-1 and C2-3. I read the adapters whole and found the same gaps; I add nothing.

## C4-1: Every background AI helper rebuilds its own scheduling shell

**Problem.** A piece of best-effort AI work for a workspace has one shape: wait a little, check that it may run, run once per workspace, ask through the coordinator, turn every refusal into a quiet outcome, stop when the workspace is deleted. That shape has no type. `RecommendationService`, `LinkSuggestionService` and `WorkspaceNamePreparer` with `WorkspaceNameSuggester` each write it again. `LinkSuggestionService` borrows the outcome type and the store of the recommendations so as not to write a third outcome.

**Evidence.**
- Clone report, the largest Application rows: `RecommendationService.cs:729` ↔ `WorkspaceNamePreparation.cs:538` (42 lines), `RecommendationService.cs:663` ↔ `LinkSuggestionService.cs:310` (25), `LinkSuggestionService.cs:367` ↔ `WorkspaceNamePreparation.cs:540` (26), `LinkSuggestionService.cs:109` and `RecommendationService.cs:206` ↔ `WorkspaceNamePreparation.cs:323` (20 each).
- In-flight tracking (`_inFlight`, `Track`, `SettledAsync`), three copies: `RecommendationService.cs:206-223, 731-754`; `LinkSuggestionService.cs:109-126, 367-390`; `WorkspaceNamePreparation.cs:323-340, 540-563`.
- The restartable wait (`StrongBox<ITimer?>`, and `Fire` checks that the timer is still the current one), two copies: `RecommendationService.cs:408-462`; `WorkspaceNamePreparation.cs:385-433`.
- The gate before a request (stopped, `_generation.IsClosed`, `_health.IsBlocked`, the setting), three copies: `RecommendationService.cs:470-472`; `RecommendationService.Nodes.cs:189-190`; `WorkspaceNamePreparation.cs:464-465`.
- The request and its catch ladder (`GenerationPreemptedException`, `InvalidOperationException`, `StorageAdmissionRefusedException`, `ChatClientException`), three copies: `RecommendationService.cs:656-685`; `LinkSuggestionService.cs:303-332`; `WorkspaceNameSuggestions.cs:120-145`. These are three of the five entries of `CatchPolicyTests.InvalidOperationAsSignal`.
- One request per workspace (a `Run` record, `_running`, the clean-up after it), two copies: `RecommendationService.cs:532-627`; `LinkSuggestionService.cs:152-176, 235-274`.
- Two result vocabularies for one thing: `RecommendationProblem` (`RecommendationService.cs:14-42`) and `NameSuggestionProblem` (`WorkspaceNameSuggestions.cs:18-37`) both have NotConfigured, StoragePaused, Unavailable and Failed. `LinkSuggestionService` returns `RecommendationOutcome` and reads summaries through `IRecommendationStore` (`LinkSuggestionService.cs:60, 71, 286`), so `SummaryLinks` depends on `Recommendations` for plumbing only.
- The two older members keep the same kind of marks by hand, with task rows: `ConversationTitler._titleRequested` (`ConversationTitler.cs:41`, removed at five places) and `SummaryNaming._namingQueued` with `_namingTasks` (`SummaryNaming.cs:41-42`). The 2026-11-06 review already called naming a mirror of titling.

**Cost.**
- `dfa7e1b` (the model for background work) changed the same call in six places of five files: `ConversationTitler`, `SummaryNaming`, `RecommendationService` (twice), `LinkSuggestionService`, `WorkspaceNameSuggester`.
- Review fixes reached one copy at a time: `7818833` (recommendations), `5131b43` and `e466ab4` (link suggestions), `a0156ee` and `55cc805` (names). `55cc805` taught the name preparer not to ask again after a request that gave nothing; recommendations have that rule in their own form (`_tried`, `RecommendationService.cs:502-524`).
- EXC-3 is this duplication seen from the side: three of its five catches are the same lines.
- Roadmap. Recaps (0.7.x, return-and-review R2) are exactly this shape: a check at start and once an hour, at most 3 per check, queued behind the user's work, quiet on failure, one switch in Settings. Extend (0.8.x, R7) is one more kind of recommendation request. The index for search by meaning (0.8.x) is built in the background, interrupted and continued. As the code stands each is another copy of the shell.

**Better shape.**
- `GenerationCoordinator.TryRequestTransientAsync(request, stop, priority, attribution, yields)` returns a `TransientResult`: the text, `Refused(Unavailable | StoragePaused | Preempted)`, or `Failed(GenerationErrorKind)`. It never throws for an expected state; a defect still throws and is logged. The three catch ladders go, and three EXC-3 entries with them.
- `BackgroundProblem` in `Application/Conversations` holds what the two problem enums share (NotConfigured, StoragePaused, Unavailable, Credentials, Failed, Cancelled). Each feature adds only its own cases. `LinkSuggestionService` stops depending on `Recommendations`; the list of summary excerpts both read moves to `ISummaryStore`.
- `WorkspaceBackgroundWork`, internal, in `Application/Conversations`: the stop token, the in-flight set with `SettledAsync`, the restartable wait per key, one run per key that a second caller joins, the gate, and `ForgetAsync(workspace)`. A service hands it "what to do for this workspace" and keeps only its rules: when it is due, what to send, how to parse, what to store.
- Recaps, Extend and the index then write their rules and nothing else.

**Size and protection.** M. Held by `RecommendationTests`, `RecommendedNodeTests`, `LinkSuggestionTests`, `WorkspaceNamePreparationTests`, `WorkspaceNameSuggestionTests`, `WorkspaceDeleteFlowTests` and `CatchPolicyTests` (its list shrinks). Three steps, each with the full suite: the request that returns its refusal; then the shell under `LinkSuggestionService`, the smallest; then the other two.

**Challenged** ([repro/C4-1.md](repro/C4-1.md)): stands with a different shape. Strongest objection: Only the in-flight tracking and the catch ladder are three real copies. The waits, gates and runs each have two users with different keys and rules, so a shared shell would take hooks. The work it is meant for (recaps, Extend, the index) does not fit it.

**Settled** (the session, 2026-12-02). The challenger's: `TryRequestTransientAsync` returns a result value, and each caller maps it in its own short switch; three ladders and three EXC-3 entries go. One small internal type holds the stop token, the in-flight set and `SettledAsync`. The waits, runs and gates stay. Refused-path tests for recommendations and link suggestions come first. Size: S. Class: ranked. Read against the code at `health-0.7-audited`: `GenerationCoordinator.cs:262-266` builds a made-up task row for every transient request; `:222` throws `InvalidOperationException`.

## C4-2: A value kept per workspace is hand-built four times, and two of the copies break when a workspace comes back

**Problem.** Five values are kept per workspace in the preference store. There is no type for "a value of a workspace": each owner builds its key, its copy in memory, its removal, and its guard against a write that lands after the workspace was deleted. Removal happens in two ways, and the guards differ. Two of them assume that a workspace's identity never returns. That stopped being true when a manual backup could be imported.

**Evidence.**
- The five key families: `workspace.names:` (`WorkspaceNamePreparation.cs:42`), `recommend.nodes.plan:` and `recommend.nodes.hidden:` (`RecommendationService.Nodes.cs:50, 53`), `summary.links.hidden:` (`SummaryLinkService.cs:52`), `draft.new-exploration:` (`ReadingStateService.cs:42`).
- Two ways to remove them. The draft goes in the delete's own transaction: `SqliteWorkspaceStore.cs:125` builds the key with `ReadingStateService.NewDraftKey`, so Infrastructure knows one Application key by name. The other four go after the commit, one service at a time (`WorkspaceDeletion.cs:133-146`); a crash in between leaves them.
- Four guards against a late write, each different: `WorkspaceNamePreparation.cs:77-109` (a set of forgotten workspaces, checked before and after the write); `RecommendationService.Nodes.cs:113-155, 297-321` (the same idea, written again); `SummaryLinkService.cs:126-155` (the set is emptied by the next write, line 131); `ReadingStateService.cs:193-210` (waits for the writer, then writes empty).
- The forgotten sets of `WorkspaceNameCache` and `RecommendationService` are never emptied: a search for `_forgotten` finds no removal in either. The comment says why: "Ids are never reused" (`WorkspaceNamePreparation.cs:44-45`). Since 0.6.27 a manual backup re-creates a workspace under its own identity (`ManualBackupImportRules.cs:121`, `SqliteManualBackupImportStore.cs:154-157`), and nothing tells these services.
- What follows. Delete a workspace, then import the backup that holds it, in one run. `WorkspaceNameCache.SetAsync` returns at line 80, so prepared names are never kept. Once three conversations have titles, `WorkspaceNamePreparer` finds none kept and asks again after each new title (`WorkspaceNamePreparation.cs:476-490`): a billed request whose result is dropped, every time. `ConsiderNodesAsync` returns at `RecommendationService.Nodes.cs:198`, so no nodes are prepared by themselves; `SetNodesHiddenAsync` returns at `:117`, so 隐藏推荐 does nothing. All of it lasts until the app restarts. Links are not affected, because their copy empties the set.
- `StoredNamesTests` records every preference key that is a constant named `…Key`. These five are prefixes or a method, and none of them is in `stored-names.txt`, so the guard of D-042 does not see them.
- `WorkspaceDeletionService` takes each owner by its concrete type: 11 constructor parameters (`types.csv`) and five calls in a row (`WorkspaceDeletion.cs:133-146`).

**Cost.**
- Now: the defect above. It is of the class of the low finding gap-unprompted-5 (a billed request thrown away for every title), which `55cc805` closed for another cause.
- Past: the guard against a late write was found in review for names (`a0156ee`), then written again for recommendations (`3558693`) and for links (`baf1d00`). Each new value of a workspace also edited `WorkspaceDeletion.cs`: `59d2157`, `c75c215`, `baf1d00`, `4e0d121`, `0a22bdd`.
- Roadmap 0.7.x: collapsing branches in the sidebar may keep its folded state over a restart (evolution D1 leaves that open). If it does, as a preference like the values above, it is one more key family, one more guard and one more parameter of the deletion.

**Better shape.**
- `IWorkspaceState` in `Application/Storage`, beside `IPreferenceStore`: `GetAsync(workspace, name)`, `SetAsync(workspace, name, value)`, `RemoveAsync(workspace, name)`. The SQLite implementation keeps the same `app_state` rows under the same keys, so nothing stored changes and no migration is needed. `SetAsync` writes only while the workspace exists, in one statement, as `SqliteReadingStateStore.SavePositionAsync` already does for a message.
- `SqliteWorkspaceStore.DeleteAsync` removes every such row of the workspace in its transaction. Its reference to `ReadingStateService.NewDraftKey` goes.
- The three forgotten sets and their second checks go. A workspace that comes back simply has no rows. The names are constants again, so `StoredNamesTests` sees them.
- `IWorkspaceForgetter { Task ForgetAsync(WorkspaceId) }` for what is held in memory (running requests, waits). `WorkspaceDeletionService` takes `IEnumerable<IWorkspaceForgetter>`. This is one internal interface that is not a replacement boundary (architecture §2); it replaces five concrete parameters.

**Size and protection.** S. Held by `WorkspaceDeleteFlowTests`, `WorkspaceNamePreparationTests`, `RecommendedNodeTests`, `SummaryLinkFlowTests` and `StoredNamesTests`. First a failing test of the defect: delete a workspace, import its manual backup, set a title, and expect kept names and prepared nodes. Rule touched: architecture §3.4 says a workspace's "layouts and workspace state are deleted in one transaction"; four of the five values go after it.

**Challenged** ([repro/C4-2.md](repro/C4-2.md)): stands with a different shape. Strongest objection: The forgotten sets do two jobs: they keep a late row out of the store and a late value out of each owner's copy in memory. A store that refuses the write removes only the first. `IWorkspaceForgetter` is a separate change against architecture §2.

**Settled** (the session, 2026-12-02). The challenger's: `IWorkspaceState` with `SetAsync` that says whether it wrote; the SQLite class owns the key form and removes every row of a workspace in the delete's transaction. The sets go only together with a rule for the copies in memory. The deletion keeps its explicit calls. `StoredNamesTests` takes `…KeyPrefix` constants. Two failing tests first: delete, import and title; a hidden recommendation after import. Size: S to M. Class: architectural, architecture §3.4: a workspace's "layouts and workspace state are deleted in one transaction" (`architecture.md:186`), and four of the five values go after the commit. The challenger notes that the text does not name these preferences as workspace state; you can reclassify. Read against the code at `health-0.7-audited`: `WorkspaceNamePreparation.cs:46`, `:80`, `:90`, `:124` (the set is never emptied); `SummaryLinkService.cs:131` empties its own.

## C4-3: The exchange document has one writer, two readers and two sets of rules, and no writer checks what it writes

**Problem.** A share and a manual backup carry the same form, the exchange document (architecture §2.3, seam E5). Writing it is one piece of code. Bringing it in is two parallel pipelines, written a day apart: reader, rules, snapshot of the store, store, service, and two flows inside one dialog. The rule "what a document may say" lives only in the two readers. The writers never ask it, so the app can write a file that its own reader refuses.

**Evidence.**
- One writer: `SharePage.Data` and its `Write` methods (`Infrastructure/Share/SharePage.cs:127-360`), with `ManualBackupJson` for the stored parts.
- Two readers of that JSON: `SharedFileReader.cs` (321 lines) and `ManualBackupReader.cs` (531). Each has its own conversation, message, source and link readers, and its own copy of the checked primitives (`Number`, `Body`, `Identity`, `Guid`, `Name`, `Text`, `Instant`), which is where the size and character limits are enforced. Clone report: `SharedFileReader.cs:299` ↔ `ManualBackupReader.cs:509` (16 lines), `:162` ↔ `:282`, `:290` ↔ `:498`, `:314` ↔ `:524`.
- Two rule sets: `ImportRules.cs` (336 lines) and `ManualBackupImportRules.cs` (236). The same rule twice: parents first (`ImportRules.cs:318-335` ↔ `ManualBackupImportRules.cs:218-235`, identical); what may arrive below a number that is here (`:270-280` ↔ `:194-201`); a quoted sentence is an answer's (`:101` ↔ `:205-208`); nothing here is another conversation's (`:217-219` ↔ `:156-160`); depth and numbering in the two `IsSound` (`:27-36, 63-70` ↔ `:45-52, 75-76`).
- Two snapshots of the store, read by near-identical SQL: `StoredContents` (`SqliteImportStore.cs:218-248`) and `ManualBackupStored` (`SqliteManualBackupImportStore.cs:82-118`).
- Two services that end with the same notifications (`ImportService.cs:56-66`, `ManualBackupImportService.cs:107-120`); the second builds an `ImportResult` by hand to reuse one of them (line 114).
- One dialog with both flows side by side: `ImportViewModel.cs:219-361` (backup) and `:363-450` (share). Clone report: `ImportViewModel.cs:422` ↔ `:342` and `:535` ↔ `:265`.
- `IsSound` is called by the two readers and by tests, nowhere else: `SharedFileReader.cs:152`, `ManualBackupReader.cs:151`. `ShareContentService`, `ShareContentFilter` and `ManualBackupService` build a document and hand it to the writer unchecked.

**Cost.**
- Now: P2-1 and P2-2 of this batch. Each is a file the app writes and its own reader calls damaged: a backup whose branch cites the parent's material, and a share whose branch left from an answer without text. The user learns it when the file is needed. Had the writers asked the readers' rule, both would have failed at save time, in the first test that saved such data.
- Past: the two review rounds fixed one pipeline each (`91db74b` the share, `4ea9325` the backup).
- Roadmap 0.7.x: a quote sent with a question is a content block of its own (`QuoteBlock`, architecture §2.3). A manual backup must write and read it, and a share must say what stands for it: one writer, then two readers and two rule sets to extend.

**Better shape.**
- `ExchangeReader` in Infrastructure: the one reader of the document's JSON, with the checked primitives once. `SharedFileReader` finds the data block in the page and calls it. `ManualBackupReader` opens the package and calls it per workspace, then reads what only a backup has.
- `ExchangeRules` in `Application/Exchange`: `IsSound(document)` with the checks both kinds share and a part per kind; `ParentsFirst`; the rule for what may arrive below a stored number. `ImportRules` and `ManualBackupImportRules` keep only how each compares with the store.
- Every writer calls `ExchangeRules.IsSound` on its document before it writes, and refuses to save an unsound one, with the reason logged. A file the app writes is then a file it reads.
- One snapshot type of the store for both plans, read by one query; the backup's plan adds its fields.
- The dialog keeps one flow that takes a plan; the two plan types share what the dialog shows.

**Size and protection.** M. Held by `ImportRulesTests`, `ImportContentRulesTests`, `SharedFileReaderTests`, `ImportFlowTests`, `ImportContentFlowTests`, `ManualBackupFlowTests`, `ManualBackupImportFlowTests`, `ManualBackupDocumentTests` and the dialog's UI and gallery tests. The first step is S and worth doing alone: the writers call the readers' rule, with a round-trip test that saves and reads the cases of P2-1 and P2-2. That step turns both defects into failing tests.

**Challenged** ([repro/C4-3.md](repro/C4-3.md)): stands with a different shape. Strongest objection: Checking with `IsSound` in the writers misses the limits that live in the readers, and harms the backup: in P2-1 the rule is wrong, so a writer that refused would block every backup.

**Settled** (the session, 2026-12-02). The challenger's: fix P2-1 and P2-2 first. Then check by reading back: the real reader runs on the written file before it is moved into place. What a failed read-back does is your choice (the challenger proposes: save anyway and say so, never refuse a backup). The readers give a reason for the log. Share only the kernel (the checked JSON primitives, the common rules). Architecture §16 says "one importer": either that sentence or the code changes, as a commit for you. Size: S to small M. Class: ranked; needs your choice on a failed read-back. Read against the code at `health-0.7-audited`: `IsSound` is called only by `SharedFileReader.cs:152` and `ManualBackupReader.cs:151`.

## C4-4: The three task runners are one method written three times, and the coordinator tells work kinds apart by type tests

**Problem.** A task with a row has one life: mark running, read the key, ask, use the output, write the final state, and end the row whatever happens. `TaskRunners` writes that life once per kind. What a kind of work does differently is not behaviour of the work: the coordinator asks `is AnswerWork`, `is TitleWork or NamingWork`, `is TransientWork` wherever kinds differ.

**Evidence.**
- Clone report: `TaskRunners.cs:199` ↔ `:148` (23 lines), `:83` ↔ `:30` (18), `:170` ↔ `:30` (18), `:152` ↔ `:69` (13), `:194` ↔ `:58` (7).
- The prelude (mark running, read the key, finish on a key error): `TaskRunners.cs:35-45`, `88-98`, `175-185`. The catch ladder: `61-80`, `142-163`, `197-214`.
- 30 type tests on the work kind in `GenerationCoordinator.cs`, lines 110 to 712. Among them the dispatch (`684-701`), the cancel of queued work (`204-211`, `363-370`, `448-456`, `526-541`), what the exit prompt counts (`128-130`), and which idle work yields (`603`). The stop methods repeat one sequence around them (`StopUsingAsync` and `CancelBackgroundAsync`: clone report `GenerationCoordinator.cs:410` ↔ `:371`).
- Work without a row still needs a made-up row. `RequestTransientAsync` builds a `GenerationTaskRecord` of kind `NameSuggestion` with an empty conversation for every transient request, recommendations and link suggestions included (`GenerationCoordinator.cs:264`). `SqlNames.Of` cannot name that kind, and `SqlNamesTests.cs:32` leaves it out by hand.
- Four call sites store a task row and then queue it, and they treat a closed queue in three ways. `ConversationService.cs:991` and `SummaryService.cs:240` use `EnqueueOrCancelAsync`. `ConversationTitler.cs:133-146` catches `InvalidOperationException` and cancels the row by hand. `SummaryNaming.cs:168-170` does neither: a naming row stored while an exit closes the queue stays queued until the next start, and if the exit is called off its group cannot be named again in that run.
- The 2026-11-06 structure review, coordinator step 6: "first as a verbatim move; then, in a separate commit, introduce the shared skeleton template". The move was made (`bb7bdbe`). The template was not.

**Cost.**
- `9b5d759` (an unexpected failure ends the task) and `70a13e3` (the final write is kept) each made one change three times in `TaskRunners.cs`; `70a13e3` changed 58 lines for one rule.
- `76984e7` added a fourth runner and a fifth work kind, and with it new type tests in `CancelQueuedTaskAsync`, `Pump` and `RunAsync`.
- Roadmap 0.7.x. A recap records the task that wrote it (architecture §4.1, `ConversationRecap`). As a task with a row it is a fourth copy of the runner, a new name in `SqlNames`, and an edit at each type test that decides cancel, exit and "busy". As a request without a row it goes through C4-1.

**Better shape.**
- `GenerationWork` carries an identity, a model and a priority, and what the coordinator now asks by type: `abstract Task RunAsync(RunContext, CancellationToken)`, `abstract Task CancelQueuedAsync(RunContext)`, `virtual bool IsUserWork`, `virtual bool StopsWithItsConversation`, `virtual bool Yields`. Only `TaskWork` and `AnswerWork` hold a `GenerationTaskRecord`; `TransientWork` does not, and `GenerationTaskKind.NameSuggestion` goes.
- `GenerationCoordinator` calls those members. The switch and the type tests go, and the stop methods become one `StopWhereAsync(predicate)`.
- `TaskRunners.RunAsync(TaskWork, stop)` is the one skeleton. `TitleWork`, `SummaryWork` and `NamingWork` supply three hooks: `PrepareAsync` (the summary's compression), `UseAsync(output)` returning the final state, and `Ended` (the event to raise). The catch ladder is written once.
- `GenerationCoordinator.AcceptAsync(work, addRow)` stores the row and queues, or cancels the row when the queue is closed. All four call sites use it. `Enqueue` that throws goes, and the titler's EXC-3 entry with it.

**Size and protection.** M. `UnexpectedFailureTests`, `SummaryFlowTests`, `ExitStopTests`, `ArchiveFlowTests`, `ConversationDeleteFlowTests` and `WorkspaceDeleteFlowTests` hold each kind's behaviour. `SchedulerTests` (step 0 of the 2026-11-06 plan, three tests) guards order, slots and the cancel of a queued summary; add one test per kind for a queue closed between the row and the enqueue before the change.

**Challenged** ([repro/C4-4.md](repro/C4-4.md)): stands with a different shape. Strongest objection: About half of the type tests ask about answers and summaries as such and would stay. The two real gaps need no new type, and `Enqueue` cannot simply go while work without a row must hear that the queue is closed.

**Settled** (the session, 2026-12-02). The challenger's: first the defect, with C1-6: summary naming and the titler call `EnqueueOrCancelAsync`. Transient work holds no task row, and `NameSuggestion` leaves `GenerationTaskKind`. One private skeleton in `TaskRunners` with the three bodies in place. `CancelQueuedTaskAsync` takes the answer case, the stop methods share `StopWhereAsync`, and the dispatch gets a default that throws. Size: S, then S to M. Class: ranked, with C1-6. Read against the code at `health-0.7-audited`: `GenerationCoordinator.cs:264` (the made-up `NameSuggestion` row); 32 tests on the work type in that file by `grep`.

## C4-5: One switch costs 22 lines in four files, and every settings section lives in one view file

**Problem.** "A setting" has no type in the desktop. A switch is a property, a status property, a change handler, a line that reads it and a line that shows it in the page's view model, then a row and a status line in the view, then a pair of methods on an Application interface. Sections with a panel of their own (tools, web search, MCP, personal note) each copied the load and save code. All six sections share one XAML file.

**Evidence.**
- One switch, `PreparesNames`: 22 lines in four files to declare, store, load, save and show it (`NewsAlerts.cs` 6, `SettingsHomeViewModel.cs` 8, `SettingsHomeView.axaml` 4, `UiText.Settings.cs` 4).
- `SettingsHomeViewModel` holds eight settings in this way and two more (language, text width) in other ways: 62 public members and 13 constructor parameters (`types.csv`). Its helpers `SaveAfterAsync` and `ReadAsync` (`:566-600`) and the guard that a choice made during a load wins (`_chosen`, `:33, 635-680`) are private to it.
- The panels have their own copies of "do not save while loading, save in the background, show a status": `ToolSettingsPanel.cs:19, 118-131, 152, 180-194`; `PersonalNotePanel.cs:15, 48-90`; `WebSearchSettingsPanel.cs:17, 149-190`; `McpServersPanel.cs:612-692`. None has the guard: in `ToolSettingsPanel` a switch flipped while the page loads is not saved (line 152) and is then overwritten by the load (line 123).
- `29fb868` (2026-11-22) replaced "six copies" of the background save inside the page's view model with one helper. The panels were left out.
- `SettingsHomeView.axaml` is 681 lines with six sections: appearance (from line 54), hints (167), model (208), personal note (337), tools with web search and MCP servers (354 to 638), data (639). The row of a switch with its status line is the same seven lines four times (`:170-176`, `:177-183`, `:184-190`, `:197-203`).
- `hotspots.csv`: `SettingsHomeView.axaml` was touched by 26 tasks since 2026-11-01, more than any other file; `UiText.Settings.cs` by 12, `SettingsHomeViewModel.cs` by 9. C1-2 counts five merges in which both sides had changed the view.
- The language choice is written twice (clone report: `OnboardingViewModel.cs:127` ↔ `SettingsHomeViewModel.cs:318`, 22 lines).

**Cost.**
- Every feature with a switch pays the 22 lines and meets every other feature in the same three files: `59d2157`, `c75c215`, `dfa7e1b`, `8a3897e`, `b78670d` all edited `SettingsHomeView.axaml`.
- Roadmap. 0.7.x runs three lines in three worktrees, and at least one adds a switch (return-and-review R2: "Settings has one switch for recaps, on by default, beside the automatic preparation of recommendations"). 0.8.x adds the model for search by meaning, and zoom and font size. Each lands in the same view file and the same view model.

**Better shape.**
- `SettingChoice<T>` in `Desktop/ViewModels/Pages`: `Value`, `Status`, `Loaded`. It is built from a read, a write, a fallback and the text for a failed save. It owns what `SaveAfterAsync`, `ReadAsync` and `_chosen` do now: the choice applies at once, saves go one after another, a failed save shows beside the setting, a choice made during a load wins.
- Sections are panels, as tools and the personal note already are: `AppearancePanel` (theme, language, bold colour, text width) and `HintsPanel` (the six switches) join them, each holding `SettingChoice` members. `OnboardingViewModel` uses the language choice of `AppearancePanel`. `SettingsHomeViewModel` keeps the categories, the navigation and the carried view state.
- One view file per section under `Views/Pages/Settings/`. `SettingsHomeView.axaml` keeps the category list and the find box and hosts them. `SettingRow` gets a `Choice` property that draws the switch and its status line, so a switch is one line of XAML.
- The Application interfaces stay as they are.

**Size and protection.** M. Held by `SettingsSaveFailureTests`, `SettingsNewsHintTests`, `SettingsFindingTests` (the find box walks the rows, so it must still see them in their new files), `SettingsPolishTests`, `PersonalNoteSettingsTests`, `OnboardingTests` and `SettingsPagesGalleryTests`. The look must not change: the owner sees screenshots of each section before and after. Do the view model part first; it changes no XAML but the bindings.

**Challenged** ([repro/C4-5.md](repro/C4-5.md)): stands with a different shape. Strongest objection: The type fits five of the ten settings and removes about 8 of the 22 lines per switch. The one defect, the missing guard in the panels, is not fixed by a shape that gives the type only to the two new panels.

**Settled** (the session, 2026-12-02). One shape with C3-3; see there. The type goes into the panels too, which closes the missing guard. Size: S per step. Class: ranked, with C3-3. Read against the code at `health-0.7-audited`: `ToolSettingsPanel.cs:19`, `:112-114`; the language choice written twice (`OnboardingViewModel.cs:127`, `SettingsHomeViewModel.cs:318`, from `facts/clones.md`).

## C4-6: Deleting with a backup first is written twice, and the two copies have drifted

**Problem.** Deleting conversations and deleting a workspace are one sequence: look, back up, copy the originals, delete in one transaction, drop the backup if nothing was deleted, stop background work, sweep the originals. It is written once per service, and the SQL that removes the rows is written once per store.

**Evidence.**
- `ConversationDeletion.cs:48-127` and `WorkspaceDeletion.cs:67-153`. Clone report: `ConversationDeletion.cs:135` ↔ `WorkspaceDeletion.cs:153` (17 lines, `CopyOriginalsAsync`, identical).
- They differ where they should not. When the delete fails with a storage error, the conversation path drops the backup it made (`ConversationDeletion.cs:105-110`); the workspace path keeps it (`WorkspaceDeletion.cs:109-113`). The storage page then lists a backup "before deleting a workspace" for a workspace that is still there, which the code's own comment calls misleading (`WorkspaceDeletion.cs:115-116`). The workspace path was written on 2026-11-03 (`0c7d9cb`); the other was written a day later as its copy, with the fix (`08ba1a2`).
- The rows: `SqliteArchiveStore.cs:79-86, 126-148` and `SqliteWorkspaceStore.cs:104-126` list the same tables in the same order (`node_layout`, `summary_edit_draft`, `summary_version`, `summary_node`, `generation_task`, `branch_source`, `branch_context_range`, the retry links, `message`, `conversation`), each under its own long comment on why that order.

**Cost.** `8121b57` (attachments) added the copying of originals to both services, line for line. The drift above is a wrong entry on the storage page after a failed delete. Roadmap 0.9.0: dropping `node_layout` (D-038) edits both SQL lists, and any new table that restricts a message or a conversation must be added to both, in the right place.

**Better shape.**
- `BackedUpDelete`, internal, in `Application/Storage`: `RunAsync(reason, hashes, delete)` makes the backup, copies the originals, runs the delete, and drops the backup when the delete threw or deleted nothing. Both services call it and keep only their own checks and what they announce afterwards.
- `SqliteArchive.DeleteScope(connection, transaction, conversations, summaries)`: the one ordered list. The workspace delete calls it with all its conversations and summaries, then removes the workspace's own rows.

**Size and protection.** S. Held by `ConversationDeleteFlowTests` and `WorkspaceDeleteFlowTests`. Two tests of the first already assert that a refused delete drops its backup; the same two are added for a workspace, and one for a storage error on each path. The foreign-key check at commit and `TransactionKillTests` guard the order of the rows.

**Challenged** ([repro/C4-6.md](repro/C4-6.md)): stands with a different shape. Strongest objection: The row lists have not changed since 2026-11-04. The drift does not say which copy is right: dropping the backup suits a full disk, but after an I/O or corruption error it removes the one copy just verified.

**Settled** (the session, 2026-12-02). The challenger's: first you choose the rule for the backup when a delete fails with a storage error (drop always, or keep it after an I/O or corruption error); both paths follow it, one test each. Then `BackedUpDelete` in `Application/Storage`, with an optional backup. The two row lists stay. Size: S. Class: ranked; needs your choice of the rule. Read against the code at `health-0.7-audited`: `ConversationDeletion.cs:105-110` drops the backup; `WorkspaceDeletion.cs:109-113` keeps it.

## Well built

- The SQLite stores. One way to make a command (`SqliteCommands`), one way to read and write (`SqliteDatabase.ReadAsync`, `WriteAsync`), and static helpers that other stores call inside their own transaction (`SqliteConversationStore.AddReceived`, `SqliteBranchStore.SetSource`, `SqliteSummaryLinkStore.Insert`). An import writes through the same inserts as normal use. A store base class would add nothing.
- `SqlNames`. Pairs of switches look like repetition, but `SqlNamesTests` round-trips every value and `StoredNamesTests` pins every stored name to the schema version. The explicitness is the point.
- `PreferenceChoice` and the small preference services. One on/off value is already one line there; the two layout services are 30 lines each and not worth joining.
- `GenerationRequests`, `TerminalWrites` and `ContextBudgets`: what the runners share was taken out once and is used by all of them. C4-4 asks for the same step one level up.
- `ProtocolChatClient` and the neutral `ChatRequest` and `ChatStreamEvent`: three adapters behind one contract, and nothing above them names a protocol.
- The prompts of the three helpers (`RecommendationPrompt`, `LinkSuggestionPrompt`, `WorkspaceNamePrompt`): each a static class with the same three steps (select the input, build the request, parse the output) and its own rules. They look alike and should stay apart; C4-1 is about the shell round them, not about them.

## Not looked at

- The tests. The 2026-11-06 review found about 85 duplicated test helpers; whether that was carried out is P6's.
- The dialogs of the window as a family (share, import, manual backup, erase, erase all, the two deletions): their view models share a shape (open, look, typed confirmation, problem, busy, run). C1-5 covers how they are listed; I did not judge their insides.
- `SummaryNetworkHomeViewModel`, `SummaryNetworkCanvas` and the layout code, including the three clone pairs inside `SpatialLayout.Forces.cs` and its pair with `SummaryNetworkGeometry.cs`; `SummaryLinksPanel` against `LinkSuggestionsPanel`; `UsageChart` against `UsageCalendar`; `ContextRing` against `ContextUsageBar`. Small pairs in C3's files.
- `UiText`: the three confirm-text clones (`UiText.Backups.cs:200`, `UiText.EraseAll.cs:83`, `UiText.cs:149`) are wording.
- `SchemaMigrations`, `SqliteBackupFiles` and `SqliteDatabase.Erase.cs` beyond their outline; P1 reads them.
- Whether a share or a manual backup should carry recaps; the sharing design leaves it open, so C4-3 does not count it.
