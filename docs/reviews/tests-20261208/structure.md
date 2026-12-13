# Structure of the test code, 2026-12-08

Commit 905dfce (0.8.25). Read only: nothing was built or run. Counts and times come from `timings.md` and `class-times.csv` in this folder. Paths are under `tests/` unless they start with `src/` or `scripts/`.

The structure is mostly sound. There is one harness per layer, one fake per outside service, and the test names are sentences that say what is tested. The proposals below are few. Most are small moves of code that is already written twice.

## 1. What kind of test is where

Passed tests only (4,436). The 225 not executed are the opt-in ones: gallery scenes, full-size performance cases, real-service tests, and tests for another platform (174 in Desktop, 51 in Infrastructure).

| Kind | Project and part | Classes | Tests | Seconds (summed) |
| --- | --- | ---: | ---: | ---: |
| Unit | `Mindweave.Core.Tests`, all of it | 11 | 970 | 0.2 |
| Unit | `Mindweave.Infrastructure.Tests`: classes that open no database and start no harness (protocol clients over a fake handler, address guard, readers of shared files, text rules) | 52 | 857 | 18.7 |
| Unit | `Mindweave.Desktop.Tests`: plain `[Fact]` classes with no window (layout maths, Mermaid reader, `Text/`) | 23 | 172 | 27.4 |
| Rules on source | `Mindweave.Architecture.Tests`, all of it (layering, text, docs, catch policy) | 13 | 48 | 7.9 |
| Functional, real storage | `Mindweave.Infrastructure.Tests`: flows on `ChatHarness` (real SQLite, the app's own wiring, fake AI) | 100 | 1,004 | 1,111.1 |
| Functional, real storage | `Mindweave.Infrastructure.Tests`: database, files or a child process without the harness (migrations, backup, restore, single instance) | 37 | 153 | 103.7 |
| Functional, fault injection | `Mindweave.Infrastructure.Tests/Faults`, category `FaultInjection` | 9 | 28 | 38.5 |
| Functional, headless UI | `Mindweave.Desktop.Tests`: `[AvaloniaFact]` and `[AvaloniaTheory]` on `DesktopHarness` | 148 | 1,199 | 2,398.5 |
| Performance, smoke size | `Infrastructure.Tests/Performance` (3 tests, 4.3 s) and `Desktop.Tests/Performance` (2 tests, 74.0 s) | 5 | 5 | 78.3 |
| Total | | 398 | 4,436 | |

Unit 1,999. Functional 2,384. Rules 48. Performance 5.

Notes on the table:

- The split inside Infrastructure and Desktop is by what a class uses, read from the source (harness, database, Avalonia attributes). It is not a category in the code. A few classes mix both kinds; each class is counted once.
- The full-size performance cases are not in the suite. Thirteen places carry `Category=Performance`; they run only through `scripts/perf.sh`. Three of them sit outside the `Performance` folders: `SpatialLayoutTests`, `SummaryNetworkSpatialTests` and `TimelineLayoutTests`, each beside the layout it measures.
- 15 of the 1,199 headless UI passes are empty: opt-in screenshot tests that return at once (proposal 5).
- There is no test project for `Mindweave.Application`. Its tests live in `Mindweave.Infrastructure.Tests`, because they run on real storage. This is deliberate and works; it is why the `Chat` folder is large.

## 2. Proposals, ranked by benefit against churn

### 1. Let the shards split the two largest desktop classes. Size S to M.

Evidence: `scripts/test-shards.py` balances by class, and a class cannot be split over shards. `Mindweave.Desktop.Tests.CutOffPagesTests` took 1,211.7 s of the 2,499.8 s of desktop time; `LanguageSwitchTests` took 640.9 s. With three shards on CI an even share is about 830 s, so the shard that gets `CutOffPagesTests` is longer than that whatever else is done. The local run with two shards took 968 s and 1,578 s.

Change:

- `CutOffPagesTests.cs`: every scene is a theory over four looks (two languages, two text sizes). Make the scenes an abstract base and add one small class per look. Each test keeps its body; its name changes from `Onboarding(language: zh-24px)` to the class of the look plus `Onboarding`.
- `LanguageSwitchTests` is one class in four files (`.cs`, `.ModelForm.cs`, `.Robustness.cs`, `.SummaryNetwork.cs`). Make the files classes of their own; the shared private steps (`SwitchAsync`, `AskAsync`, `SettleAsync`) move to one internal static class beside them.

What it makes easier: the slowest shard is no longer set by one class. It also makes a slow look or a slow group visible in `class-times.csv`.

Caution: the class times were measured while other classes waited for the same UI thread, so they overstate the work. If the speed review shrinks these two classes a great deal, this proposal loses most of its value. Do it after that review, not before. `shard-timings.json` needs one `scripts/test.sh timings` afterwards.

### 2. One copy of the repeated desktop steps. Size S.

Evidence, all in `Mindweave.Desktop.Tests/`:

- `SettleAsync(Window)`: nine private copies of the same loop (run background jobs, update layout). `CutOffPagesTests.cs:546`, `TextWidthTests.cs:267`, `PersonalNoteSettingsTests.cs:85`, `SettingsNewsHintTests.cs:125` and `UiPointsGalleryTests.cs:130` loop four times; `StreamingScrollTests.cs:200` and `SettingsFindingTests.cs:168` three times; `ShareContentGalleryTests.cs:111` five times; `GalleryTests.cs:2325` is shared by five more callers. The same loop is written inline 13 times in 11 files.
- `OpenSettingsAsync`: twelve private copies. Four are the same to the letter (`MessagesConnectionUiTests.cs:21`, `ModelRolesUiTests.cs:30`, `MeaningSearchUiTests.cs:31`, `ModelConnectionsUiTests.cs:39`); three more are the same as each other (`QuotingSettingsUiTests.cs:266`, `LanguageChoiceUiTests.cs:328`, `LanguageSwitchTests.Robustness.cs:445`). Opening Settings is written inline 87 times in 39 files.
- `AskAsync(DesktopHarness, HeldReply)`: the same in `StreamingIndicatorTests.cs:164`, `AnswerTimerTests.cs:242` and `LanguageSwitchTests.cs:454`; `StreamingSelectionTests.cs:262` differs in its last wait.

Change: add `UiWait.LayoutSettledAsync(window)` to `Support/UiWait.cs`, an `OpenSettingsAsync` extension on `DesktopHarness` (beside `Support/ConversationScenario.cs`, which already holds `StartWithConversationAsync`, used 67 times), and an `AskHeldAsync` there too. Replace only the copies that are the same. A copy that waits for something else stays where it is. The inline uses change only when their file is touched.

What it makes easier: testing.md lists "waited too little" as the first cause of intermittent failures. Today a fix to the settle loop reaches one of nine copies. The loop counts of 3, 4 and 5 are a sign that this has already happened.

### 3. One copy of the repeated steps on `ChatHarness`. Size S.

Evidence, all in `Mindweave.Infrastructure.Tests/`:

- `SummarizeAsync(h, id, reply)`: the same four lines in `ManualBackup/ManualBackupImportFlowTests.cs:483`, `ManualBackup/ManualBackupFlowTests.cs:348`, `Share/ShareContentFlowTests.cs:180` and `Import/ImportContentFlowTests.cs:633`.
- `AskAsync(h, id, question, reply)`: `ManualBackup/ManualBackupFlowTests.cs:342` and `Share/ShareContentFlowTests.cs:170` are the same; `ManualBackupImportFlowTests.cs:473` and `Import/ImportContentFlowTests.cs:616` also wait for the title.
- `PasteAsync`: the same line in `Chat/RunLoopTests.cs:746`, `Chat/RunFlowTests.cs:503`, `MeaningSearch/MeaningSearchTests.cs:50` and `RunEval/EvalWorld.cs:178`. `AskWithAttachmentAsync` is built on it four times: `Chat/RunLoopTests.cs:749`, `Chat/RunFlowTests.cs:506`, `Chat/MessagesRunLimitTests.cs:79`, `Chat/RunEndingTests.cs:189`.
- `LongConversationAsync(h, turns)`: the same in `Chat/SummaryBudgetTests.cs:175` and `Chat/ContextCompressionTests.cs:261`; `Chat/VeryLongConversationTests.cs:80` adds one loop before it.
- `HashAsync(path)`: the same line in `SqliteDatabaseTests.cs:737`, `InPlaceRestoreTests.cs:313`, `Faults/RestoreFailureTests.cs:126` and `Faults/InPlaceRestoreFailureTests.cs:141`.
- `MedianAsync(action)`: the same 12 lines in `Performance/StatisticsPerformanceTests.cs:158`, `Performance/MeaningSearchPerformanceTests.cs:67` and `Performance/StoragePerformanceTests.cs:73`.
- `RepositoryRoot()`: four copies with two bodies: `Migrations/StoredNamesTests.cs:165`, `Migrations/MigrationFingerprintTests.cs:58`, `Mindweave.Desktop.Tests/IconResourceTests.cs:259`, `Mindweave.Architecture.Tests/LayeringTests.cs:94`.

Change: `Chat/ChatFlow.cs` was made for this ("instead of a private copy in every file") and 22 files use it. Add the reply-taking `AskAsync` and `SummarizeAsync`, `PasteAsync`, `AskWithAttachmentAsync` and `LongConversationAsync` to it. `MedianAsync` goes to `Mindweave.Testing/PerfCase.cs`, which already defines how a case is measured. `HashAsync` goes to `TempDataDirectory`. `RepositoryRoot` goes to `Mindweave.Testing` for the Infrastructure and Desktop tests; the Architecture tests do not reference that project and keep their own.

What it makes easier: a change to how a summary or an attachment is waited for is made once. The files lose about 150 lines that test nothing.

### 4. Shared steps move out of test classes. Size M.

Evidence: helpers that other files call through the name of a test class.

- `BranchFlowTests.Selection(…)`: 32 calls from 19 files in six folders. `Chat/ChatFlow.cs:34` itself calls it.
- `ManualBackupImportFlowTests.Importer`, `ReadAsync`, `StateAsync`, `SummarizeAsync` and `ManualBackupFlowTests.Backups`, `Entries`: 51 calls from other files.
- `GalleryTests` (2,419 lines, 76 scenes, opt-in) holds 15 internal helpers that `CutOffPagesTests` calls: `SeedAsync`, `SeedStatisticsAsync`, `OpenConversationAsync`, `OpenSummaryAsync`, `OpenStatisticsAsync`, `OpenRecommendationsAsync`, `LinkGalleryAsync`, `GalleryBackupsAsync`, `SettleAsync` and others. So the class that blocks CI, and takes the most time, builds its scenes inside a class that never runs on CI.
- In Desktop: `BackupRestoreUiTests.OpenStorageAsync` (14 calls), `SummaryNetworkPageTests.SeedAsync` (15), `WorkspaceSwitcherTests.AddAsync` (10), `RecommendedNodesUiTests.PrepareAsync` (9). `Support/SummaryNetworkScenario.cs` exists already and is the place for the second.

Change: move, do not rewrite. `Selection` goes to `ChatFlow`. The manual-backup steps go to one `ManualBackup/ManualBackupFlow.cs`. The scene seed and the page openers of `GalleryTests` go to one `Support/Scenes.cs`, used by the gallery and by `CutOffPagesTests`. The four desktop helpers go to `Support`.

What it makes easier: a gallery scene can change without a thought for the blocking test, and the reverse. A reader finds a shared step in `Support` or a `…Flow` file, not by knowing which test class owns it. Do the `GalleryTests` part first; it carries most of the benefit.

### 5. Opt-in tests say they did not run. Size S.

Evidence:

- Fifteen tests return at once without `MINDWEAVE_SCREENSHOT_DIR` and are reported as passed in 0.0 s: `DetailsPanelShots` (2), `ExtendShots` (2), `PassageSearchShots` (3), `PassageSearchPanelShots` (4), `SummaryNetworkShots` (2), `ReasoningGalleryTests` (1), `WeavingGalleryTests` (1). Every other gallery scene uses `Assert.SkipWhen` and is reported as not executed.
- `Trial` has two meanings: a migration tried on a copy of real data (`RealDataUpgradeTests`, `SummaryNetworkShots`) and screenshots for a design being tried (`DetailsPanelShots`, `ExtendShots`, `PassageSearchShots`, `PassageSearchPanelShots`, all added 2026-12-05 and 12-06).
- By-hand measurements have no category: `Performance/HealthRowMeasurements.cs` (`MINDWEAVE_PERF_ROWS`) and `Performance/QueryPlanAudit.cs` (`MINDWEAVE_SQL_AUDIT`).
- `Faults/DiskFailureClassifyTests.cs` is a unit test (13 tests, 0.0 s) in the fault-injection folder with no category. That is correct, since `quick` should run it; it only looks like an omission.

Change: the fifteen use `Assert.SkipWhen` like the rest. The four design-trial classes become `Category=Gallery`, since that is what they are; the review of stale tests should also ask whether their trials are over. `docs/design/testing.md` gets one line per category saying what it means and what turns it on; today it lists the names only.

What it makes easier: "passed" means a test ran. The 225 not executed and the categories account for each other.

### 6. One HTTP handler fake, one list logger. Size S to M.

Evidence, all in `Mindweave.Infrastructure.Tests/`:

- `Tools/FakeHttp.cs` has `FakeHandler`: answers from a function and records method, address, headers and body. Three files use it. Six private handlers do a part of the same: `StubHandler` in `Chat/ChatCompletionsClientTests.cs:1035` and `MeaningSearch/EmbeddingsClientTests.cs:124` (the same to the letter), and `Recorder` in `Chat/ResponsesClientTests.cs:216`, `Chat/MessagesClientTests.cs:360`, `Chat/LocalServerClientTests.cs:92` and `Chat/TransportTests.cs:188`.
- A second `Recorder`, around `IChatClient`, is the same in `Chat/RealResponsesTests.cs:193`, `Chat/RealMessagesTests.cs:211` and `Chat/RealChatCompletionsTests.cs:280`. `RedSquare()` is in the same three files.
- `ListLogger`: four private copies in `Tools/McpServerTests.cs:277`, `Chat/KeySweepTests.cs:338`, `Diagnostics/LogLinesTests.cs:129` and `Platform/WindowsPicturesAndLoginTests.cs:135`.

Change: `FakeHttp.cs` moves from `Tools/` to `Support/`. The two `StubHandler` copies and the four `Recorder` copies are replaced by it; the tests read `Requests[i].Body` and parse where they need JSON. The three real-service files share one `Recorder` and one `RedSquare` in a file beside them. One `ListLogger<T>` goes to `Mindweave.Testing`.

What it makes easier: a new protocol client test starts from the handler that exists. The handlers that misbehave on purpose (`Silent`, `Unreachable`, `StalledError`, `DroppingHandler`, `SlowHandler`, `ScriptedService`, `MessagesService`) stay private: each is one test's subject.

### 7. Folders that do not match. Size S.

Evidence and change:

- `Mindweave.Infrastructure.Tests/Migrations/` holds two files. The 24 `SchemaV…MigrationTests.cs` and `SummaryBranchCoverageMigrationTests.cs` sit in the project root, in the root namespace. Move the 25 into `Migrations/` with its namespace. Nothing keys on these names: sharding is for the desktop project only, and `quick` matches by part of a name.
- `TempDataDirectory.cs` and `ChildProcess.cs` are support code in the Infrastructure root. Move them to `Support/`. No namespace changes (next point).
- The 28 files in the two `Support` folders use the project's root namespace, not `….Support`. That is consistent, and it keeps `using` lines out of a few hundred test files. Do not change it. Write the exception down in `docs/design/testing.md` in one sentence, because AGENTS.md says folders are namespaces.
- `Mindweave.Infrastructure.Tests/Support/UsageSeed.cs` has the namespace `Mindweave.Testing.Usage` and is compiled into the desktop tests as a linked file. It writes rows through `SqliteDatabase`, which `Mindweave.Testing` cannot see (it references only Application). Leave it; the comment in the project file explains it.

What it makes easier: the Infrastructure root drops from 39 files to 12, and what is left there is the database itself.

### 8. The `Chat` folder. Size M. Optional, lowest rank.

Evidence: `Mindweave.Infrastructure.Tests/Chat/` has 90 files and 22,125 lines. No `Chat` folder exists in `src/`. It holds two things: flows of the application layer on `ChatHarness` (about 74 files), and tests of the protocol clients in `src/Mindweave.Infrastructure/Ai` (16 files: `ChatCompletionsClientTests`, `MessagesClientTests`, `ResponsesClientTests`, `LocalServerClientTests`, `LocalServerProxyTests`, `SseReaderTests`, `TransportTests`, `ErrorBodyFirstByteTests`, `ServiceAddressTests`, `CutOffCallThroughAdapterTests`, and the six `Real…Tests`).

Change: move the 16 to `Ai/`, mirroring `src/`. `ChatHarness` and `ChatFlow` stay, though 14 other folders use them; moving them would touch 120 files for a name.

What it makes easier: the client tests, which are the unit tests of that folder, are found where the code is. The gain is modest. Do it only together with proposal 6, which touches the same files.

## 3. Looked at and not proposed

- **Grouping the 190 files of the Desktop test root by feature.** `src/Mindweave.Desktop` is grouped by layer (`ViewModels`, `Views`, `Services`), and a UI test covers a view and its view model together, so there is no `src/` layout to mirror. The file names already group by prefix: `SummaryNetwork…` 13, `Workspace…` 8, `Settings…`, `Language…`, `Conversation…` and `View…` 5 each. New folders would rename about 166 classes in `shard-timings.json` and break the calls between classes listed in proposal 4. This would be churn. The one grouping with a reason is a `Gallery/` folder for the 24 review-only files (5,314 lines: `*GalleryTests`, `*Shots`), so that the root shows only tests that block. It is worth doing only after proposal 4 has taken the shared scenes out of `GalleryTests`, and it can wait.
- **Two harnesses.** `ChatHarness` (Infrastructure) and `DesktopHarness` (Desktop) do different jobs. Both build on the app's own wiring (`AddMindweaveInfrastructure`, `AddMindweaveApplication`, the desktop composition) and both take their fakes from `Mindweave.Testing`. `ChatHarness.UntilAsync` and `UiWait.UntilAsync` look alike but differ on purpose: the second runs the UI thread while it waits.
- **`PinChinese.cs` in three projects.** A module initializer must exist in each assembly. The desktop one also reads the gallery language.
- **Small clocks** (`FixedClock`, `StepClock`, `MovingClock` twice, `FixedTime`, `SteppingTime`) beside `ManualTime`. Each is three to five lines and steps in its own way. Unsure, so they stay.
- **Class names from a work stage**: `ConversationPolishTests` (13 tests), `SettingsPolishTests` (11), `RestoreKeepsOriginalsReproTests` (4), `ManualBackupParentCitationReproTests` (3), `UiPointsGalleryTests`. The class name says when the tests were written, not what they guard. Every test method in them does say what it guards, and those are the names a failure shows. A rename gains little.
- **`…UiTests` against `…Tests` in Desktop.** Both suffixes are used for headless UI classes with no rule. Renaming gains nothing.
- **Test method names.** Read across both projects: they are sentences about behaviour (`A_reader_holding_the_log_fails_the_rewrite_within_seconds_and_nothing_changes`). No proposal.
- **`tests/Directory.Build.props` and `.targets`.** Twelve lines together: warnings that do not fit tests are off, and `Xunit` is a global using. Nothing to change.
- **`Mindweave.Testing`** (16 files, 1,568 lines). Each file is one fake or one rule (`FakeChatClient`, `FakeWeb`, `FakeEmbeddingClient`, `ManualTime`, `TestWaits`, `PerfCase`, `Quarantined`). No two do the same job. It gains three small things from proposals 3 and 6 and loses nothing.
