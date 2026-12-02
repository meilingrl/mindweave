# C1 Structure: layers, MVVM in fact, dependency webs, composition

Audited commit `f8b0463` (0.6.53). Read-only review; nothing was built or run. Six findings, ordered by cost. Line numbers are those of the audited commit.

## C1-1: Every service delivers its change events by hand, and most do it unguarded

**The problem.** Application services tell the view layer about changes through C# events raised on worker threads. There is no one way to raise them. Each service decides for itself whether a subscriber's exception is caught, and most do not catch it. So an exception thrown by one view model's handler lands inside whatever service code happened to raise the event: a generation run, a send, a settings save. EXC-4 names this for `GenerationCoordinator` only. It holds, but the cut is too narrow: the coordinator is one of fifteen files with the same hole.

**The evidence.**
- `src/Mindweave.Application` declares 27 public events in 15 files and raises them at 75 places (`grep -rn "?.Invoke(this" src/Mindweave.Application`).
- Three files guard a raise, each with its own copy of the same try/catch and its own log method: `Conversations/ConversationService.cs:155-168` and `:1097-1109`, `Storage/StorageHealth.cs:289-301`, `Tools/Mcp/McpServerManager.cs:509-521`. All other raise sites invoke directly.
- The guards that exist wrap the whole invocation, so the first subscriber that throws still stops the later ones from being told.
- `ConversationService.ActivityChanged` (`ConversationService.cs:224-228`) is not an event of its own: `add` and `remove` hand the view model's handler straight to `GenerationCoordinator.Changed`. Four view models subscribe through it (`ConversationListViewModel.cs:65`, `ConversationDeletionViewModel.cs:74`, `ShareViewModel.cs:163`, `WorkspaceDeletionViewModel.cs:55`). The guard in `ConversationService` does not cover them.
- `GenerationCoordinator.Changed` is raised unguarded in the `finally` of every run (`GenerationCoordinator.cs:728-729`) and right after work is queued (`:244-245`). A throwing subscriber faults the run's `Completion`, which `StopAsync` (`:298`), `StopTaskAsync` (`:326`), `StopUsingAsync` (`:378`) and `CancelBackgroundAsync` (`:417`) await, or reaches the caller of `Enqueue` after the work is already queued.
- `SummaryService.Changed` is raised unguarded from the coordinator's `SummaryTaskFinished` on the worker (`Summaries/SummaryService.cs:120-124`).
- Commits of this class: `e14cbf8` (2026-11-14: a throwing subscriber ended the process, skipped the title, and stopped storage recovery for good), `39b1797` (2026-11-09: `OnAnswerFinished` kept `async void` so exceptions were routed as before), `309e2cc` (2026-11-19: the MCP panel stayed subscribed after its page closed), `a129f1d` (2026-11-21: eight view-layer classes patched to unsubscribe).
- `docs/design/failure-handling.md`, "Not covered by the test": events raised from worker threads are left to "when that code is next changed" (EXC-4).

**What it costs.** Four commits in three weeks went into this one mechanism, one of them for a process that ended and a storage pause that never lifted. Each patched the service where the failure was seen and left the others as they were. Every new background service copies one of the two habits. The roadmap adds more of them: the index builder for search by meaning (0.8.x), recaps (0.7.x), pending quotes (0.7.x). Each will raise events from a worker into view models.

**The better shape.**
- One small static helper in Application, beside `IClock`: `Notify.All(handlers, sender, args, logger)`. It walks the invocation list, calls each subscriber in its own try, and logs a failure with the owner's logger. One log method, in one place.
- Every raise site in Application calls it. `ConversationService.RaiseFromWorker`, `StorageHealth.RaiseChanged` and `McpServerManager.Raise` lose their own try/catch. The six raises in `GenerationCoordinator.cs:733-745` go through it, which closes EXC-4.
- `ConversationService.ActivityChanged` becomes a real event of the service, raised through the helper from one handler on `GenerationCoordinator.Changed`.
- One test in `CatchPolicyTests`, which already parses the source: no event in `src/Mindweave.Application` is invoked outside the helper.
- The Desktop half (41 subscriptions, each marshalled and unsubscribed by hand) can stay. `ViewRebuildTests.Rebuild_leaves_service_handler_counts_unchanged` already guards the unsubscribing.

**Size and protection.** S. One new file, about 75 mechanical edits, one test. Events stay C# events, so no interface and no view model changes. Protected by `UnexpectedFailureTests` (extended in `e14cbf8`), `ViewRebuildTests`, `SidebarStatusTests`, `ExitStopTests`, and the new source test.

**Challenged** ([repro/C1-1.md](repro/C1-1.md)): stands. Strongest objection: No subscriber has ever thrown; the one fix of this class came from an audit that called it latent, and two of the four cited commits are about unsubscribing, which the shape leaves alone.

**Settled** (the session, 2026-12-02). The reviewer's shape, with the challenger's adjustments: one helper that calls each subscriber in its own try and logs, every raise in Application through it, and one source test. Leave `ActivityChanged` as it is; include `GenerationCoordinator.cs:536` and `:540`; the test harness fails a test when the helper logs, except where a test throws on purpose; `failure-handling.md` states both halves (raise through the helper; a handler only checks a flag and posts). Rated as latent. Size: S. Class: ranked. Read against the code at `health-0.7-audited`: 27 events in 15 files and 75 raises (the same `grep`); `GenerationCoordinator.cs:728-745` raises unguarded.

## C1-2: Three hand-kept lists that every feature must edit

**The problem.** Composition is correct, but it is written as three long hand-kept lists, and every new page, dialog or service has to edit them: the constructor of `PageFactory`, the body of `AddMindweaveApplication`, and `CompositionRoot`. Two of them are the source files most often changed on both sides of a merge. The repository rules name the migration number and the version as "resources of which there can be only one" (AGENTS.md, Parallel agents, rule 3). These lists are a third such resource, and nothing manages them.

**The evidence.**
- `facts/types.csv`: `PageFactory` has 44 constructor parameters, the most of any type. `src/Mindweave.Desktop/Navigation/PageFactory.cs:14-58` is the list; `:60-82` passes them on to eleven pages; `:85-94` also builds seven child view models by hand.
- `facts/hotspots.csv`: `CompositionRoot.cs` 37 commits by 25 tasks; `ApplicationServices.cs` 35 by 22; `InfrastructureServices.cs` 30 by 20; `PageFactory.cs` 23 by 17, for a file of 95 lines. Only `SettingsHomeView.axaml` (26) was touched by more tasks than `CompositionRoot.cs`.
- Merges since 2026-11-01 in which both sides had changed the file (`git log --merges --cc --name-only -- <file>`): `ApplicationServices.cs` 11, `PageFactory.cs` 7 (all between 2026-11-28 and 11-30), `CompositionRoot.cs` 4, `InfrastructureServices.cs` 4. Of the other hot source files checked, the highest are at 5 (`ConversationService.cs`, `SettingsHomeView.axaml`, `SettingsHomeViewModel.cs`).
- Adding one service that a page uses means four edits in two shared files: the class and its interface forward in `ApplicationServices.cs`, then a parameter in `PageFactory` and the argument in the page's `new`.
- Three Application services are registered in Desktop, not with the others: `CompositionRoot.cs:82-84` (`ShareContentService`, `ManualBackupService`, `SaveBeforeClose`). They need `IShareMarkdown`, which the harnesses already supply themselves (`ChatHarness.cs:438`, `TestHost/Program.cs:130`).
- Because of that, `tests/Mindweave.Infrastructure.Tests/ManualBackup/ManualBackupFlowTests.cs:322-335` builds `ManualBackupService` (15 parameters) and `ShareService` by hand. This is the duplicate service assembly that the 2026-11-06 review (tests.md) found in `ChatHarness` and that was removed there.

**What it costs.** No defect; steady friction, and it scales with parallel work. In the three days when the diagnostics, key, connections and personal-note tasks ran side by side, `PageFactory.cs` was changed on both sides of seven merges. Stage 0.7.x is planned as three lines in three worktrees (STATUS.md, Roadmap 2): quoting adds a composer part and a panel, return and review adds recaps to the summary network and the new exploration page, collapsing changes the sidebar. Each will add parameters to the same constructor and lines to the same method, and whoever merges later resolves it.

**The better shape.**
- Pages are built by type. `IPageFactory` stays. Its implementation holds a map from route type to page type, filled by `services.AddPage<ConversationRoute, ConversationViewModel>()` in `AddView`, and creates the page with `ActivatorUtilities.CreateInstance(view, pageType, route, context)`. Every page takes its route and the `PageContext`, then names its own dependencies, and a new dependency changes that page only. The seven child view models become transient registrations.
- `AddMindweaveApplication` stays the one entry but becomes a list of calls, one per Application namespace (`AddConversations`, `AddSummaries`, `AddTools`, ...), each in its own file beside `ApplicationServices.cs`. Two tasks that work in different namespaces then edit different files.
- The three services of `CompositionRoot.cs:82-84` move into those calls. `ManualBackupFlowTests` takes them from the harness.

**Size and protection.** M. `CompositionTests` resolves every registration of both providers and both are built with `ValidateOnBuild` (`CompositionRoot.cs:25`). Pages built by type are not covered by that, so one test is added first: every `ContentRoute` type has a page and it builds. `GalleryTests` renders the pages; `ViewModelBoundaryTests` keeps checking their constructors.

**Challenged** ([repro/C1-2.md](repro/C1-2.md)): stands with a different shape. Strongest objection: Replayed, only `PageFactory.cs` really collides; `ApplicationServices.cs` conflicted once in eleven merges. Pages built by type lose the compile-time check and bring back what architecture-4 removed.

**Settled** (the session, 2026-12-02). The challenger's: now, move the three registrations of `CompositionRoot.cs:82-84` into `AddMindweaveApplication`, and the two flow tests take them from the harness. `AddMindweaveApplication` stays one list. `PageFactory` changes only before the 0.7.x lines start, after C3-8 makes the page parameters required: the route switch stays, each arm builds its page with `ActivatorUtilities`, and one test builds every route's page. Size: S, then M. Class: ranked. Read against the code at `health-0.7-audited`: `PageFactory.cs:14-58` (44 parameters); `CompositionRoot.cs:82-84`.

## C1-3: A session of services is started by a view-layer class and ended by the composition file

**The problem.** The order in which the services of a session start and stop is not in Application. Starting is in `AppStartup`, a class of the view provider that also shows pages. Stopping is a static method in `AppHost.cs`. Application has `StartupCoordinator` for opening the data, but no holder of "this session, started, with this outcome". `AppStartup` sits in `Desktop/Services`, a folder the boundary tests skip as adapters, and there it breaks two rules of architecture §2 unseen.

**The evidence.**
- `src/Mindweave.Desktop/Services/AppStartup.cs:164-180`: `RunAsync` starts storage health, opens and upgrades the database through `StartupCoordinator`, loads the marks and preferences (`:285-320`), and then shows the root page (`:322-343`). `CompositionRoot.cs:148` registers the class in the view provider.
- It has four entry points for one job: `RunAsync` (`:164`), `RestoreAsync` (`:240`), `RestoreInPlaceAsync` (`:258`) and the view-only `Resume` (`:129`).
- What the start came to is kept nowhere but in the page shown. `Snapshot` reads it back from the page's type (`AppStartup.cs:114-120`). Architecture §2.2 asks for one holder per piece of state, with other layers reading a projection.
- A restore and an erase start the new session's services by calling the new view's object: `AppHost.cs:191` and `:219`.
- The end of a session is `AppSession.EndAsync`, `AppHost.cs:282-312`: it names `GenerationCoordinator`, `StorageHealth`, `ISaveBeforeClose` and `SqliteDatabase` and fixes their order.
- `facts/types.csv`: `AppStartup` has 22 constructor parameters. Six are concrete Application services (`StartupCoordinator`, `WorkspaceService`, `AppearanceService`, `StorageHealth`, `ConversationMarksService`, `WorkspaceNamePreparer`; `AppStartup.cs:40-52`). Architecture §2: "The Desktop reaches each Application service through one interface."
- `AppStartup.cs:29` and `:53` take `Infrastructure.Hosting.AppPaths`, used at `:207` for two paths that `AppEnvironment` (`:35`) already carries. Architecture §2: Desktop "references Infrastructure only at startup composition".
- Neither is caught. `ViewModelBoundaryTests.cs:23-29` exempts the whole namespace `Mindweave.Desktop.Services`, written for platform adapters. `LayeringTests.cs:44-58` searches the text for `Mindweave.Infrastructure`, and the code writes the name relative.
- `WorkspaceNamePreparer` is a parameter only so that it is created early (`AppStartup.cs:72-73`). Since the root and view split, every root singleton is created when the first view is built (`CompositionRoot.cs:173-176`), so the parameter does nothing.
- `facts/cycles.txt`: `Desktop.Services` pairs both ways with `ViewModels` (3 and 15 files), `ViewModels.Pages`, `ViewModels.Conversations` and `Navigation`.

**What it costs.**
- Recent: the language switch (`6a4508d`, 2026-11-21) had to add a second, view-only start and the rule that the startup path is never run again, because it would mark running answers as interrupted (`LanguageSwitch.cs:53-54`). That rule exists only because one method starts both the services and the view. `a129f1d` then had to make `AppStartup` disposable. The in-app restore (`a1b559a`) added `RestoreInPlaceAsync`, and erase all (`cbc0a8e`) added a second caller of `RunAsync` in `AppHost`.
- Roadmap: quoting step 2 in 0.7.x is "Staying running" (ask-anywhere.md §7; architecture §18.3). The window closes and opens again while the session of services goes on, and starting at login is a planned setting. A window that opens later needs to ask what the start came to. Today only a page knows.

**The better shape.**
- Application gets the session: `Application.Startup.Session` behind `ISession`. `StartAsync(progress)` does what `AppStartup.RunAsync` does before it shows anything (health, open and upgrade, marks) and keeps the `StartupOutcome`. `RestoreAsync` and `RestoreInPlaceAsync` move with it. `EndAsync(wait)` holds the order now in `AppSession.EndAsync`, closing the data through `IDatabaseLifecycle`, which gains `CloseAsync`.
- `AppStartup` keeps only the showing: from `ISession.Outcome` to the root page, theme and sidebar. The first start, a language switch and a window opened later become the same call. `ViewSnapshot` no longer needs to carry the recovery result.
- `AppStartup` moves beside the view models, so the boundary test checks it, and takes interfaces. `AppPaths` and `WorkspaceNamePreparer` leave its constructor.
- `ViewModelBoundaryTests` exempts the adapter types, not the namespace. `LayeringTests` checks the types that Desktop classes hold and take against the Infrastructure assembly, not the text.

**Size and protection.** M. Protected by `StartupFailureTests`, `LanguageSwitchTests`, `ViewRebuildTests`, `CompositionTests`, the restore, erase-all and exit desktop tests, and `ExitStopTests` for the end order. The two test changes come first and fail on today's code, which shows they see it.

**Challenged** ([repro/C1-3.md](repro/C1-3.md)): stands with a different shape. Strongest objection: A kept start outcome is true for one moment, so a session holder in Application would not unify the entry points; the workbench and the root navigator stay the true holders.

**Settled** (the session, 2026-12-02). The challenger's, with no new class: the two tests by type first (`ViewModelBoundaryTests` exempts adapter types, not the namespace; `LayeringTests` checks against the Infrastructure assembly), both failing today. `AppStartup` takes `AppEnvironment`, `IWorkspaces` and `IAppearance`, and drops `AppPaths` and `WorkspaceNamePreparer`. `StartupCoordinator` goes behind one interface and also loads the marks. `health.Start()` moves to `AppSession.Build`. `EndAsync` stays. This is one fix with P6-1. Size: S (was M). Class: architectural, architecture §2: the Desktop reaches each Application service through one interface, and references Infrastructure only at startup composition. Read against the code at `health-0.7-audited`: `AppStartup.cs:40-54` (concrete services, `AppPaths` at `:53`); `ViewModelBoundaryTests.cs:21-27`; `LayeringTests.cs:53`.

## C1-4: Who holds a key is written down three times, inside `Application.Credentials`

**The problem.** `Application.Credentials` is the lowest part of key handling, yet it must know every feature that stores a key reference. The list of holders (model connections, the web search key, MCP servers, unfinished tasks) is written out three times. Each copy reads the holders' storage its own way, and two of them read another feature's raw preference instead of asking that feature.

**The evidence.**
- `src/Mindweave.Application/Credentials/KeySweep.cs:141-154` (`ReferredAsync`): the models store, the raw preference `WebSearchSettingsService.CredentialKey`, the raw preference `McpServerSettings.Key` parsed with `McpServerSettings.Parse`, then the conversations store.
- `src/Mindweave.Application/Credentials/StoredKeys.cs:102-114` (`ReferencesAsync`): the models store, the same raw web search preference, then `IMcpServers.ListAsync`. The unfinished tasks are not in this copy.
- `src/Mindweave.Application/Credentials/KeyRemovalService.cs:28-53`: `IModelSettings` connection by connection, `IWebSearchSettings.RemoveKeyAsync`, then the sweep for "the rest".
- `facts/cycles.txt`: `Application.Credentials` pairs both ways with `Models`, `Preferences`, `Tools`, `Tools.Mcp` and `Diagnostics`. These pairs are real: the three files above import the holders, and the holders import `ICredentialStore`.
- Fix commit `417e59f` (2026-11-30): several connections (`b78670d`) changed one holder; "Remove all keys" still marked one connection and was corrected afterwards, in `KeyRemovalService` only.

**What it costs.** One fix already, two days after the lists were written. A list that misses a holder fails silently and in the worst direction: the start-up sweep deletes a key that something still uses, or the diagnostic package does not scrub one. Nothing in 0.7.x to 0.9.0 is certain to add a holder; the free trial (later, evolution D9) and any tool or search provider that takes its own key would. Whoever adds one must find three lists in a namespace it does not otherwise touch.

**The better shape.**
- `Application.Credentials.ICredentialHolder`: `ReferencesAsync` (every reference this feature has stored) and `ForgetKeysAsync` (its own "remove key"; a holder that keeps its settings, as MCP does, does nothing).
- Implemented by `ModelSettingsService`, `WebSearchSettingsService` and `McpServerSettings`, each over its own storage, and by one small class for the keys of unfinished tasks. Registered as `ICredentialHolder` in `ApplicationServices`, the connections before the tasks, which keeps the read order the sweep relies on (`KeySweep.cs:14-17`).
- `KeySweep`, `StoredKeys` and `KeyRemovalService` take `IEnumerable<ICredentialHolder>` and lose their imports of `Models`, `Preferences` and `Tools.Mcp`. The pairs with those namespaces in `cycles.txt` go away.
- `SaveBeforeClose` (`a3c1c61`) is the precedent: one list of owners, used by every path.

**Size and protection.** S. Protected by `KeySweepTests`, the key removal tests and the diagnostic package tests, with `SeamTests.Only_the_request_paths_read_credentials` as it is. One test is added: a holder registered in a test is seen by the sweep, the scrubbing and Remove all keys.

**Challenged** ([repro/C1-4.md](repro/C1-4.md)): stands with a different shape. Strongest objection: An interface would put the read order of the sweep, which deletes keys, into registration order in another project; the precedent cited, `SaveBeforeClose`, is one class with an explicit list.

**Settled** (the session, 2026-12-02). The challenger's: one class in `Application.Credentials` holds the one explicit list (connections, web search, MCP servers, unfinished tasks) and reads storage as the sweep does now. `KeySweep` and `StoredKeys` ask it. One test: one key of each kind is kept by the sweep and known to the scrub. Do it with the fix of P3-2, which changes the same sweep. Size: smaller than S. Class: ranked. Read against the code at `health-0.7-audited`: `KeySweep.cs:141-154` and `StoredKeys.cs:102-114`: two reads of the holders, the second without unfinished tasks.

## C1-5: The window's dialogs are listed by name in five places

**The problem.** There is no notion of "a dialog of the window". Each dialog is a named property of `RootViewModel`, a named block of `RootView.axaml`, a registration, and, for some, named code-behind and a named line in the language switch. The lists are kept in step by hand, and they have started to differ.

**The evidence.**
- `src/Mindweave.Desktop/ViewModels/RootViewModel.cs:8-18`: eleven constructor parameters, ten of them dialogs.
- `src/Mindweave.Desktop/Views/RootView.axaml:25-182`: thirteen `dialog-scrim` blocks. Four dialogs are drawn inline there; six are views of their own.
- `src/Mindweave.Desktop/Views/RootView.axaml.cs:16-19` and `:206-287`: four fields and three handlers give four of the dialogs their focus on opening. `EraseView.axaml.cs:32` and `EraseAllView.axaml.cs:32` do the same in a second way.
- `src/Mindweave.Desktop/Services/LanguageSwitch.cs:352-368` (`Busy`): nine dialogs by name. `DiagnosticPackage` is not among them. It joined `RootViewModel` in `ffb3cb2` (2026-11-28); the five other dialogs of that week were added to `Busy` in their own commits (`9f4c033`, `0e610e7`, `c3d2103`, `020db19`, `cbc0a8e`). It cannot be reached today, because the page that opens it is not the page a language is chosen on, but nothing says it was left out on purpose.
- `src/Mindweave.Desktop/CompositionRoot.cs:132-142` registers them one by one. A page opens a dialog in two ways: through a request bridge in the root provider (`CompositionRoot.cs:78-86`, five of them) or by taking the dialog's view model (`PageFactory.cs:57`).

**What it costs.** Six dialogs were added between 2026-11-25 and 11-30. Each edited the same five places, three of them files that parallel tasks collide on (`RootViewModel.cs` and `RootView.axaml`: 9 tasks each in `facts/hotspots.csv`; `CompositionRoot.cs`: 25). The seventh pays the same and is one more chance to miss a list. A list that decides whether a view may be rebuilt under an open dialog should not be one that can be missed.

**The better shape.**
- Step 1: `IWindowDialog` in Desktop, with `IsOpen` and `IsBusy`. The dialog view models implement it and are registered as `IWindowDialog` in `AddView`, in drawing order. `RootViewModel` takes `IEnumerable<IWindowDialog>` and exposes `Dialogs`. `LanguageSwitch.Busy` asks `root.Dialogs.Any(d => d.IsOpen || d.IsBusy)`. The list that matters for safety is then one list.
- Step 2: `RootView.axaml` draws one scrim per item with an `ItemsControl`, and the `ViewLocator` picks the view. The four inline dialogs become views, as the six newer ones are. First focus is declared by each dialog's view (one attached property), and the named fields and handlers in `RootView.axaml.cs` go.
- A page opens a dialog in one way. The request bridges stay where a constructor cycle needs them.

**Size and protection.** Step 1 is S, step 2 is M. Protected by the dialogs' UI and gallery tests, the keyboard tests of `a05b5e2`, `LanguageSwitchTests` and `CompositionTests`. In step 2 the ten test lookups of a scrim by name (`"ShareDialog"` and the like) move with the names into the dialogs' views. The look does not change; the owner sees screenshots of each dialog before and after.

**Challenged** ([repro/C1-5.md](repro/C1-5.md)): stands with a different shape. Strongest objection: Drawing the dialogs with an `ItemsControl` is the costly, risky step: the exit prompts sit between the dialogs in drawing order, and the tests find scrims by name. Step 1 alone adds a hand-kept list.

**Settled** (the session, 2026-12-02). The challenger's: `IWindowDialog` with `IsOpen` and `IsBusy`, `Busy` asks the list, and a `CompositionTests` check that every registered dialog is in it. The named scrims stay in `RootView.axaml`. The four inline dialogs move into views of their own, and the redundant focus handlers go. No change to the look. Size: S, then S to M. Class: ranked. Read against the code at `health-0.7-audited`: `LanguageSwitch.cs:352-368` names nine dialogs and not `DiagnosticPackage`, which `RootViewModel.cs:51` holds.

## C1-6: EXC-3 holds, but "closed" is two states in two layers, and one of them needs no exception

**The problem.** `InvalidOperationException` is caught as a signal in five places (`CatchPolicyTests.InvalidOperationAsSignal`). EXC-3 plans one dedicated exception "for a closed or shutting-down state". The five catches wait for two different things: generation refusing new work, and the database not being open. They are thrown in different projects and mean different things to the caller. One shared type would join them again.

**The evidence.**
- Thrown by `GenerationCoordinator.Enqueue` (`src/Mindweave.Application/Conversations/GenerationCoordinator.cs:222`), also through `RequestTransientAsync` (`:260-266`). Caught at `ConversationTitler.cs:141`, `RecommendationService.cs:670`, `LinkSuggestionService.cs:317`, `WorkspaceNameSuggestions.cs:133`.
- Thrown by `SqliteDatabase` at `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:252`, `:265`, `:289`, `:307` and `SqliteDatabase.Erase.cs:76`. Caught at `FileResourceBlobStore.cs:275`.
- The titler's catch (`ConversationTitler.cs:141-146`) repeats by hand what `GenerationCoordinator.EnqueueOrCancelAsync` (`:196-213`) already does: cancel the stored row and report the title abandoned, which the titler already listens for (`ConversationTitler.cs:60`).
- The three other Application catches turn any `InvalidOperationException` from inside the request into "unavailable", a defect included. `docs/design/failure-handling.md` rule 6 forbids exactly this.

**What it costs.** A programmer error inside a recommendation, a link suggestion or a name suggestion is shown as "unavailable" and logged nowhere, so it cannot be diagnosed from a diagnostic package. The list in `CatchPolicyTests` blocks any new catch of this kind, so the next background request that goes through `RequestTransientAsync`, such as recaps in 0.7.x, has no allowed way to ask "is generation closed" until this is done.

**The better shape.**
- `ConversationTitler` calls `EnqueueOrCancelAsync` and drops its catch. No exception is involved.
- `GenerationClosedException` in `Application.Conversations`, thrown by `Enqueue` and so by `RequestTransientAsync`; the three callers catch it.
- `StorageClosedException` in `Application.Storage`, beside `StorageWriteException`, thrown at the five `SqliteDatabase` sites; `FileResourceBlobStore.SweepAsync` catches it.
- `CatchPolicyTests.InvalidOperationAsSignal` becomes empty and is removed, with the test now refusing every such catch.

**Size and protection.** S. Protected by `ExitStopTests` (titles after an exit began), the flow tests of recommendations, link suggestions and name suggestions, the tests of the blob sweep, and `CatchPolicyTests` itself.

**Challenged** ([repro/C1-6.md](repro/C1-6.md)): stands with a different shape. Strongest objection: The five entries of the test's list are not the whole class: `SummaryNaming.cs:170` stores a row and calls the throwing `Enqueue`, and the write queue signals "closing" as `ObjectDisposedException`.

**Settled** (the session, 2026-12-02). The challenger's, joined with C4-1 and C4-4: the titler and summary naming call `EnqueueOrCancelAsync`, a defect fix of its own with one test per kind. The three transient callers get a result value from `TryRequestTransientAsync` (C4-1), so generation needs no exception type. Storage gets `StorageClosedException`, thrown at the five `SqliteDatabase` sites and the two `SqliteWriteQueue` sites. `InvalidOperationAsSignal` then goes. Size: S. Class: ranked. Read against the code at `health-0.7-audited`: `GenerationCoordinator.cs:222`; `ConversationTitler.cs:141`; `SummaryNaming.cs:170`; `SqliteWriteQueue.cs:27`, `:42`.

## Well built

- The four projects depend one way, and the tests read real assembly references. View models use no Avalonia type and no store; views import Application only for values. A grep over `ViewModels`, `Navigation` and `SummaryNetwork` finds neither.
- The root provider and the view provider (`CompositionRoot.cs`), and a new session for a restore or an erase instead of resetting some twenty singletons one by one (`AppHost.cs`). A view gets the root's own instances, so it can never dispose a service.
- `Workbench`: one owner of navigation state, routes that are values with stable identities, pages disposed when they leave. It is long but it is one thing.
- `GenerationCoordinator` after the 2026-11-06 split: the scheduler core with `TerminalWrites`, `GenerationRequests`, `AnswerRunner` and `TaskRunners` around it. That review's advice not to split the core further is still right. Its other items (titler, naming, backup files, `UiText` and `App.axaml` split, shared test composition) were all carried out.
- `SaveBeforeClose`: one list of what is saved, used by the exit, a restore and the end of a session. It is the shape C1-4 and C1-5 ask for.
- The namespace circles in `facts/cycles.txt` other than those named above were examined and carry no cost: the group of 22 around `Application.Storage` is store contracts naming feature records plus `SaveBeforeClose`; the `Infrastructure` root pairs are the registration file; the `Desktop` root pairs are child namespaces seeing their parent; the `Core.Context` pairs come from `IModelPhrases` and the token estimator living there.

## Not looked at

- `ConversationService.cs` and `AnswerRunner.Run.cs` beyond an outline. The ConversationService extraction and the split of `AnswerRunner.RunAsync` are C2's to judge. One note from the outside: titling and naming are already out, and what grows with each feature now is request planning (18 constructor parameters, 25 tasks).
- The Desktop hotspots (view models, views, the summary network) beyond the grep-level MVVM check; C3.
- Infrastructure internals (`Sqlite`, `Ai`) and `facts/clones.md`; C2 and C4.
- `InfrastructureServices.cs`, `Program.cs`, `ViewLocator.cs`, `MainWindow` and `InterfaceBoundaryTests` were read in an earlier pass of this review and not read again.
- Seen and left below the bar: `Workbench.OpenSettings` and `OpenRequestList` (`Workbench.cs:131-145`) set state on the page after navigating, where architecture §3.4 wants the intent in the request. Two call sites, no cost yet.
- Nothing was built or run. No claim here rests on a test result.
