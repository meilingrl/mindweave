# C1: Structure

Health check before 1.0.0. Reviewer C1, code area, lens "structure": layers, MVVM in fact, dependency webs inside a project, composition. Audited commit `0bb7a90` (version 0.9.0), 2026-12-08. Method: `docs/history/design/health-check-0.7.md` §2, §4, §5.3, §7.

Nothing was built or run. Every statement here is read from code and from git history. A statement about Windows or Linux is marked "read from code".

Two findings. Both are about the same gap from two sides: what lives as long as the session, but is neither a service nor a page, has no place in the composition.

## What was read

Facts, whole: `facts/namespace-deps.csv`, `facts/cycles.txt`, `facts/fan-in.csv`; `facts/types.csv` and `facts/hotspots.csv` for the composition files and for choosing the sample.

Whole files:

- Composition: `src/Mindweave.Desktop/CompositionRoot.cs`, `AppHost.cs` (`AppHost`, `AppSession`), `App.axaml.cs`, `Navigation/PageFactory.cs`, `Navigation/IPageFactory.cs`, `src/Mindweave.Infrastructure/ApplicationServices.cs`, `InfrastructureServices.cs`.
- Start, end and view replacement: `Desktop/Services/AppStartup.cs`, `Services/LanguageSwitch.cs`, `Services/QuotingShortcut.cs`, `Services/DesktopLog.cs`, `Views/MainWindow.axaml.cs`, `ViewModels/RootViewModel.cs`, `ViewModels/IWindowDialog.cs`, `Application/Startup/StartupCoordinator.cs`, `Application/Storage/SaveBeforeClose.cs`, `Application/Conversations/BackgroundTasks.cs`, `Application/Credentials/KeyHolders.cs`, `Application/Languages/CurrentLanguage.cs`.
- Quoting from outside, chosen from the facts (the only `Views` namespace that imports four Application namespaces): `Views/Quotes/OutsideQuoting.cs`, `Views/Quotes/QuotePanelWindow.axaml.cs`, `ViewModels/Quotes/QuotePanelViewModel.cs`.
- The rules that guard the structure: `tests/Mindweave.Architecture.Tests/ViewModelBoundaryTests.cs`, `LayeringTests.cs`, `InterfaceBoundaryTests.cs`.
- Architecture §2, §2.1, §2.2, §12.3, §15.15, §18.1 to §18.3.

In part: `ViewModels/BackupDialogs.cs` (the restore dialog), the request bridges, `ExitCoordinator.cs` (outline), `RecapService.cs`, `MeaningIndex.cs`, `LinkSuggestionService.cs`, `RecommendationService.cs`, `WorkspaceNamePreparation.cs` (start, stop and dispose only), `ChatHarness.cs` (composition and teardown), `CompositionTests.cs` (test names), `OutsideQuoteUiTests.cs` (how the tests drive the class), the outlines of `ConversationListView.axaml.cs`, `WorkspacesView.axaml.cs` and `SettingsHomeView.axaml.cs`.

By search over all of `src/Mindweave.Desktop`: every use of an Avalonia type outside the view layer; every Application import in `Views`; every `GetRequiredService` and `IServiceProvider`; every view model made with `new`; every optional service parameter; every Infrastructure-implemented contract a Desktop class names.

Git history: the commits of `OutsideQuoting.cs`; the commits that added the start and stop of recaps and of the index; for thirteen shared files, the commits since `f8b0463` and the merges in which both sides changed the file.

## The earlier findings in this lens

| Earlier finding | Verdict | Evidence at `0bb7a90` |
| --- | --- | --- |
| C1-1, change events raised by hand (replaced EXC-4) | Done | `Application/Notify.cs`; 85 calls of `Notify.All`; no event is raised by hand in `src/Mindweave.Application` (search for `?.Invoke(`: four hits, all delegates, none an event); `CatchPolicyTests.Application_events_are_raised_through_Notify` |
| C1-2, three hand-kept composition lists | Done, and the lists no longer cost | `PageFactory` has 2 constructor parameters (was 44) and builds by type; `CompositionTests.Every_route_builds_its_page` and `Pages_take_only_required_parameters` exist. Since `f8b0463`: `PageFactory.cs` 3 commits and no merge with both sides changed; `ApplicationServices.cs` 19 commits, 2 such merges; `CompositionRoot.cs` 9 and 1. `ConversationViewModel.cs` (6) and `ConversationService.cs` (5) now lead that count, and they are C3's and C2's |
| C1-3, `AppStartup` takes concrete services and an Infrastructure type | Done as settled | `AppStartup.cs:41-61` takes interfaces and `AppEnvironment`; `ViewModelBoundaryTests.cs:34-46` exempts adapter types, not the folder; `LayeringTests.cs:63-77` checks compiled types; `StorageHealth.Start` is in `AppSession.Build` (`AppHost.cs:282`). The part the settlement left alone ("`EndAsync` stays") has grown since: see C1-2 below |
| C1-4, who holds a key is listed three times | Done | `Application/Credentials/KeyHolders.cs` is the one list; `KeySweep` and `StoredKeys` ask it. Search by meaning added no new holder: its model is a connection |
| C1-5, the window's dialogs named in five places | Done | `IWindowDialog`; `CompositionRoot.WindowDialogs`; `LanguageSwitch.cs:357` asks `root.Dialogs`; `CompositionTests.Every_dialog_the_root_holds_is_a_window_dialog_in_the_list`; the four inline dialogs are views (`641bb5e`). A dialog is still named in four places, and a test catches the one that matters |
| C1-6, "closed" as `InvalidOperationException` (replaced EXC-3) | Done | `StorageClosedException`; `InvalidOperationAsSignal` is gone from `CatchPolicyTests` |
| STATUS.md, "ranked code findings" entry | Stale for this lens | It still says "C1-5 when a dialog is added". C1-5 is done (`220d8b0`, `641bb5e`, 2026-12-07), as the table in `docs/reviews/health-0.7/README.md` says. Nothing of C1 is open in that entry; its C2 and C3 items are for those reviewers |

## What is sound

- **Layers.** The four projects depend one way and the tests check compiled types. The only Desktop types that use Infrastructure are the five composition types.
- **MVVM in fact.** No file under `ViewModels`, `Navigation`, `SummaryNetwork` or `Text` uses an Avalonia type. No view model has an optional service parameter except `QuotePanelViewModel` (finding C1-1). Views import Application only for values. The three code-behind files sampled hold keys, focus and scrolling, nothing else. `Views` holds one class that is not a view: `OutsideQuoting` (C1-1).
- **Composition.** The root provider and the view provider, the session replaced whole for a restore or an erase, pages built by type with a test that builds every route. One list each for what is saved before closing, who holds a key and which dialogs lie over the window.
- **Dependency webs.** The group of 25 in Application is one knot through `Application.Storage`: store contracts name feature records, and `SaveBeforeClose` names the owners. The other pairs have one or two files on the thin side. No pair was found that made a change harder. The Core group of four and the Infrastructure and Desktop root pairs are as the 0.7 check judged them.
- **Fan-in.** The most used types are Core values. `DesktopLog` (53 files) and `CurrentLanguage` are static on purpose and documented. `Charts` in Desktop only is a written decision (architecture §15.15).

## Findings

### C1-1: Quoting from outside is a second surface of the application that the composition does not know

**The problem.** The menu-bar item, the box near the pointer and the panel are a second surface beside the main window. They have their own flow and their own lifetime. All of it is one class in the view layer, `Views/Quotes/OutsideQuoting.cs` (427 lines). It is made by hand in `App.StayRunning`, not by a provider. It finds its services by asking the current view provider each time. It follows a language switch and a restore by comparing three services by reference. It is started from inside a property-changed handler of the root page. The class is in `Mindweave.Desktop.Views`, which `ViewModelBoundaryTests` exempts by folder, so nothing checks it. This is the hole the 0.7 check closed for `Desktop.Services` (C1-3) by exempting types instead.

**The evidence.**

- `OutsideQuoting.cs` calls `GetRequiredService` 26 times for 12 types. None is a constructor parameter, so `ValidateOnBuild` and `CompositionTests` never see what it needs.
- It holds presentation logic. `PressedAsync` (`:194-235`) decides between the box and the rectangle from the reading's failure, the capture's availability and a stored setting, and writes that setting. `CaptureAsync` (`:241-287`) chooses among four outcomes and names the workspace a picture belongs to. `OpenPanel` (`:325-354`) builds `QuotePanelViewModel` by hand with eight arguments; two of that view model's services are optional because of it (`QuotePanelViewModel.cs:39-40`), the only such parameters left after C3-8.
- It starts Application state. `IPendingQuotes.LoadAsync` has one caller in the product, `OutsideQuoting.cs:145`. The composer's offer of waiting quotes (`ViewModels/Quotes/WaitingQuotesOffer.cs`) reads that list, so a page part depends on a window class having run. `p7-quoting.md` (P7-1) meets the same line from the promise side. Read from code: on Linux `StayRunning` returns at `App.axaml.cs:92-95`, the class is never made, and the list is never loaded.
- `Rebind` (`:125-171`) swaps the waiting quotes, the shortcut and the selection reader by `ReferenceEquals`, and closes the box and the panel when the view changed. `App.axaml.cs:112-145` watches `RootViewModel.Current` of whichever view is current to call it.
- `ViewModelBoundaryTests.cs:21-27` exempts `Mindweave.Desktop.Views` whole. A search of `Views` for classes that are not controls, converters or attached properties finds this one class with a flow in it.
- The tests make the class themselves (`OutsideQuoteUiTests.cs:382`). No test runs `App.StayRunning`, so the watching, the start on the first workbench page and the catch around it are not covered.

**What it costs.**

- Two of the eight commits on this file, both from the owner's hand test on 2026-12-04, are costs of where it sits. `9d99c98`: "The item lives outside the view a language switch rebuilds", so half the menu kept the old language and an open panel held released pages. `0128864`: the item is started inside showing the workbench, so one exception from the native item failed the whole start and the recovery page came up on good data. The second fix is a catch in `App`.
- Later work: Linux for ask from anywhere is on the roadmap as "later". It adds a third platform to a class that already branches on Windows in three places and has no seam between flow and windows. After 1.0.0 a newcomer who changes what a press does looks for a view model, finds none, and can only test through windows.
- The language switch asks dialogs and composers whether they are busy (`LanguageSwitch.cs:352-372`). It cannot ask the panel. Today the panel closing is harmless (the send goes on and the notes are saved); nothing keeps it so.

**The better shape.**

- `ViewModels/Quotes/OutsideQuotingViewModel`, registered in `AddView` like the dialogs. It takes its services by constructor: the waiting quotes, `QuotingShortcut`, the selection reader, the screen capture, the recognizer, the image processor, the quote settings, `IConversations`, `IResources`, the workbench, the dispatcher, the exit coordinator. It owns the flow: `PressAsync` returns what to show (a `QuoteBoxViewModel`, or nothing); `OpenPanel` returns the `QuotePanelViewModel`, whose two services become required; the menu's lines and count are its properties. It subscribes in its constructor and unsubscribes in `Dispose`, as every dialog does, so a new view brings a new one in the new language and `Rebind` goes.
- `Views/Quotes/MenuBarItem` keeps only what is a view: the `TrayIcon`, the two windows, the pointer position, the Windows click and colour handling. It takes the view model of the current view and takes the next one on `AppSession.ViewReplaced`, the way `MainWindow.Follow` does.
- Loading the waiting quotes leaves this class (see C1-2).
- `ViewModelBoundaryTests` then checks the flow, and `CompositionTests` resolves it.

**Size and protection.** M. Behaviour is held by the ten tests of `OutsideQuoteUiTests`, `QuotingSettingsUiTests`, `ViewRebuildTests` (handler counts after a rebuild) and `LanguageSwitchTests`. First add one test that goes through `App.StayRunning` (the item appears when the workbench first shows, and again after a restore), since that path has none. The tray on Windows is read from code and needs the owner's Windows hand test again (12 steps, last passed 2026-12-06).

### C1-2: What a session starts and stops beside generation is listed by hand in three Desktop classes, and Application has no list

**The problem.** A session has work that runs with no page open: the recap checks, the index builder, the waiting quotes, and three older helpers that ask the model in the background. When that work starts, and what must have stopped before the database closes, is a rule of the Application. It is written in Desktop: starting in a view-provider class and in a window class, stopping by concrete type in the static end of the composition file. `SaveBeforeClose` is the one list of what is saved. There is no such list of what runs. The 0.7 check settled C1-3 with "`EndAsync` stays"; two features later that is no longer the right cut.

**The evidence.**

- Start: `Desktop/Services/AppStartup.cs:322-323` and `:330-333` call `_recaps.Start()` and `_meaningIndex.Start()`, once in each of two arms. `Views/Quotes/OutsideQuoting.cs:145` loads the waiting quotes and `:160` starts the shortcut. `Application/Startup/StartupCoordinator.cs:135-143` already starts three other things after the data opens (the resource clean-up, the key sweep, the marks).
- Stop: `AppHost.cs:308-317` names `GenerationCoordinator`, `StorageHealth`, `RecapService`, `MeaningIndex` and `ISaveBeforeClose` in order. `AppSession` is a composition type, so no boundary test asks it for interfaces.
- Each of the last two features edited both files: `20aaf73` (recaps, 2026-12-04) and `94ed612` (search by meaning, 2026-12-06) each added a `Start` to `AppStartup` and a `StopAsync` to `AppSession.EndAsync`.
- Five Application classes own a `BackgroundTasks` tracker: `RecapService`, `MeaningIndex`, `LinkSuggestionService`, `RecommendationService`, `WorkspaceNamePreparer`. Two are stopped and awaited before the database closes. The other three are stopped only in `Dispose` (`LinkSuggestionService.cs:345`, `RecommendationService.cs:748`, `WorkspaceNamePreparation.cs:510`), which runs when the root provider is disposed, after the database closed (`AppHost.cs:323`, `:340`), and nothing awaits them. Read from code: their model request goes through `GenerationCoordinator` (`LinkSuggestionService.cs:286`), whose shutdown ends it first, so the gap is only the helper's own steps after the request returns. A step that touches a store in that gap fails on a closed database and is logged as crashed; no data is at risk. Whether they belong in the list is written nowhere.
- A third ending: `tests/Mindweave.Infrastructure.Tests/Chat/ChatHarness.cs:573-590` ends a session in its own order (generation, MCP, storage health, reading, drafts, database). It names neither worker and does not call `ISaveBeforeClose`. The Infrastructure tests therefore never run the order the product uses.

**What it costs.** No defect was found. The cost is paid per feature and by whoever comes next. A background worker added after 1.0.0 (the free trial, audio in phase 6, anything that indexes or checks on a timer) has to be started in `AppStartup` twice and stopped in `AppHost.cs`, and its author has no rule to read that says so. A worker whose stop is forgotten still passes every test, because the container disposes it; it then touches a closed database only during a restore or an erase of all data, the two flows where the session is replaced under a running window.

**The better shape.**

- One class in `Application.Startup`, written like `SaveBeforeClose` and `KeyHolders` as an explicit list: `SessionWork` behind `ISessionWork`, with `Start()` and `StopAsync()`.
- `Start()` starts the recap checks and the index builder and loads the waiting quotes. `AppStartup.ApplyAsync` calls it once in place of the four lines, at the same two points, so nothing starts earlier than today.
- `StopAsync()` stops and awaits the recap checks and the index builder, and awaits the three helpers' `SettledAsync` after stopping them, or says in one comment why they need not be awaited. `AppSession.EndAsync` calls it between the generation shutdown and the save. `ChatHarness.DisposeAsync` calls the same method.
- A new worker is then added in one Application file, and the list is the rule.

**Size and protection.** S. Held by `ExitStopTests`, `BackupRestoreUiTests`, `EraseAllUiTests`, `StartupFailureTests`, `RecapNetworkUiTests`, `MeaningSearchTests` and `LanguageSwitchTests` (a switch must not start anything again). One test is added first: after `StopAsync` no owner of a `BackgroundTasks` tracker has work in flight.

## Seen, and not reported as findings

- `LanguageSwitch.Busy` (`LanguageSwitch.cs:364-371`) names two page types to find a composer that is sending. No page was found whose work a switch loses, so this stays a list of two.
- Pages reach dialogs in two ways: five request bridges in the root provider and one dialog view model passed by `PageFactory`. The bridges were made to avoid a constructor cycle that building pages by type has since removed. Both ways work and `ViewRebuildTests` guards the subscriptions.
- Five view models take a contract that Infrastructure implements directly (`IBackupFiles`, `IDatabaseBackup`, `IRequestList`, `IFailureDetailsSource`, `ISharedFileReader`). Each is a narrow read or one step; a forwarding Application service would break the rule in architecture §2 against interfaces that only forward.
- The in-app restore runs through five classes in three layers (the dialog, `ExitCoordinator`, `AppSession`, `AppStartup`, `StartupCoordinator`). The 0.7 challenger argued against a session holder for it, and nothing since has changed that.
- Four of the Application contracts of quoting are registered in `CompositionRoot` although their implementations are in `Infrastructure.Platform`. No Application service takes them, so the harnesses do not miss them.

## Not looked at

- The hot view models and views beyond the grep-level checks and three outlines (C3), the hot Application and Infrastructure files (C2), duplicated blocks (C4).
- `Program.cs`, `ViewLocator.cs`, `Workbench.cs`, `ExitCoordinator.cs` and `ShellViewModel.cs` were not read whole in this pass.
- `Infrastructure.Platform` and the Windows code paths: every statement about Windows here is read from code.
- No merge was replayed. The counts of merges with both sides changed do not say how many conflicted.
- Nothing was built or run. No claim here rests on a test result.
