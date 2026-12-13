# C2: Hotspots in Application and Infrastructure

Health check before 1.0.0. Reviewer C2, at commit `0bb7a90` (version 0.9.0), 2026-12-08.
Method: [health-check-0.7.md](../../history/design/health-check-0.7.md) §2, §4, §5.3, §7.
This stage was reading only. Nothing was built and no test was run.

## 1. What I read

Facts: `facts/hotspots.csv` and `facts/types.csv` of this batch. The first twelve rows of the hotspot table that lie in Application or Infrastructure set the reading list.

Earlier batch: `docs/reviews/health-0.7/README.md` and `c2-hotspots-core.md`; the "Next steps" entry about ranked code findings in `STATUS.md`; `docs/changes.md` for what each version says it changed.

Read whole:

- Application: `Conversations/ConversationService.cs`, `IConversations.cs`, `AnswerRunner.cs`, `AnswerRunner.Run.cs`, `AnswerRunner.Compose.cs`, `GenerationCoordinator.cs`, `GenerationWork.cs`, `TaskRunners.cs`, `GenerationRequests.cs`, `ContextCompressor.cs`; `Summaries/SummaryService.cs`; `Models/IModelSettings.cs`, `ModelSettingsService.cs`; `Recommendations/RecommendationService.cs`, `RecommendationService.Extend.cs`; `Tools/Mcp/McpServerSettings.cs`; `Quotes/GlobalShortcut.cs`.
- Infrastructure: `Sqlite/SqliteDatabase.cs`, `SqliteConversationStore.cs`, `SqlNames.cs`, `SqliteModelSettingsStore.cs`; `Ai/AiHttp.cs`, `ChatCompletionsClient.cs`, `ProtocolChatClient.cs`; `ApplicationServices.cs`.
- Tests, as the guard of stored names: `tests/Mindweave.Infrastructure.Tests/Migrations/StoredNamesTests.cs`, `stored-names.txt`.

Read in part: `Sqlite/Migrations/SchemaMigrations.cs` (head, the version list, v21 to v32; v3 to v20 by outline); `MessagesClient.cs` and `ResponsesClient.cs` (construction and model listing only).

Git history: the commits on each hotspot file since 2026-12-03, and for each of the 55 merges into `main` since then whether both sides changed the same hotspot file.

Not read: `RecommendationService.Nodes.cs`, `RecapService`, `MeaningIndex`, `WorkspaceNamePreparation`, `LiveAnswer`, `TerminalWrites`, the bodies of the Messages and Responses adapters. Nothing here is a claim about Windows.

## 2. Verdict on the earlier findings

### C2-1 (0.7): request copies and the ending of a run

Done where it cost.

- The run decides its ending once (`AnswerRunner.Run.cs` 233-310, then record and step at 312-317; commit `aa162c3`).
- The composing state is one type, `RunRequests` (`AnswerRunner.Compose.cs`, commit `3a8fdd7`).
- The answer without tools (`AnswerRunner.cs` 185-257) and the run now agree on every ending I compared.

Two parts of the settled shape were not built:

- A pure "after reply" rule with a grid test. **No longer the right cut.** The file has had one small change since 2026-12-03 (`b152297`). Quotes, pictures, take back, recaps and web search all landed without touching the run loop. The cost that justified the extraction is gone.
- The context compressor asking through `RequestCompleteTextAsync`. **Still holds, small.** See C2-5.

### C2-2 (0.7): accepting a question three times

Done. `ConversationService.PrepareAsync` (536-556) and `AcceptAsync` (563-599) are the one path; the row is read once; a question travels as the `Question` record (0.7.1, 0.7.5). Since then eleven commits changed the service and each changed one place (quotes `715bf89`, pictures `551a3ed`, take back `632df0e`).

Left over:

- "The short forms the tests use become extension methods" was not done. See C2-3.
- "The summary path's note guard is a small fix of its own" was not done. See C2-5.
- Planning (about 300 lines, `PlanAsync` 911 to `WebRunAsync` 1162) still lives in the service. The move is **no longer the right cut** as a task of its own: nothing since 0.7 was harder for it. It is worth doing only when planning next changes shape.

### C2-3 (0.7): transport inside the Chat Completions adapter

Done. `AiHttp.cs` is the one transport for the three protocols (`SendAsync`, `Guarded`, `ThrowIfFailedAsync`, `WholeJson`, `WithinOutputLimitAsync`, `Events`). `docs/changes.md` records it with the id C2-3, and the two defects the finding predicted (whole JSON error body, refused output limit) are fixed for Messages and Responses.

**The records are stale.** `STATUS.md` "Next steps" still lists "with search by meaning: the transport of C2-3" as open, and the table in `docs/reviews/health-0.7/README.md` says "Open". A reader who trusts them would plan work that is finished.

Left over: the model catalog was not split out. See C2-5.

### The "ranked code findings" entry in STATUS.md

Right about C2-1 and C2-2. Wrong about C2-3 (above). It should drop the C2-3 line; what is left of the three findings is C2-3 and C2-5 below.

## 3. What is sound

- **`SqliteDatabase`**: one owner of the connection, one lifecycle gate, a single writer, snapshot reads. Hot because it is central, not because it is unclear.
- **`SqliteConversationStore`**: guarded writes recheck their condition inside the transaction.
- **`SqlNames` and `SchemaMigrations`**: append-only catalogs. Every feature adds rows; no feature rewrites old ones. `StoredNamesTests` pins the names.
- **`AiHttp` and the three adapters**: transport in one place, protocol in the adapters.
- **`ConversationService`**: prepare and accept; one `Question`.
- **The run loop**: one verdict per reply; `RunRequests` holds the composing state.
- **`GenerationCoordinator`**: still one scheduler with one lock and one pump. `TaskRunners.RunTaskAsync` is one life for every background task. C4-1, C4-4 and C1-6 of 0.7 are in.
- **`SummaryService`**: one job.
- **`ApplicationServices`**: a flat registration list, 54 commits because every feature adds a line.

Hot files do not cost parallel work: of 55 merges into `main` since 2026-12-03, none had both sides changing `ConversationService.cs`, `GenerationCoordinator.cs`, `SchemaMigrations.cs` or `ApplicationServices.cs`.

## 4. Findings

Ordered by cost. Five findings; I found no more that have a better shape.

### C2-1: Three stored names are derived from C# identifiers

**Problem.** The rule is "stored names do not follow code renames" (AGENTS.md, naming rule 2). `SqlNames` exists so that every stored value is written by an explicit switch and pinned by a test. Three places go around it and store whatever the C# member is called.

**Evidence.**

- `src/Mindweave.Infrastructure/Sqlite/SqliteConversationStore.cs:535` writes `citation.Kind.ToString().ToLowerInvariant()`; line 649 reads with `Enum.Parse<CitationKind>(d.Kind, ignoreCase: true)`. A renamed member makes `ReadMessages` throw, so the whole conversation fails to open.
- `src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:103-107` uses `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)` for `McpServerKind`. `Parse` (393-408) returns an empty list on `JsonException`. A renamed member makes every saved MCP server read as none, and the next save overwrites the list.
- `src/Mindweave.Application/Quotes/GlobalShortcut.cs:41, 56` writes `m.ToString()` and reads with `Enum.TryParse<ShortcutModifiers>`. A rename makes the saved shortcut parse as nothing.
- `StoredNamesTests` sees `SqlNames`, the JSON property names of `…Data` and `…Row` types and preference keys. Its own header says values written elsewhere are not seen. `SqlNamesTests.Every_stored_enumeration_value_round_trips` covers none of the three.
- These are the only `Enum.Parse` or `ToString` stored values in Core, Application and Infrastructure.

**Cost.** Nothing broke yet. After 1.0.0 other people rename things, and the guard they are told to trust stays green while users' data stops reading. In two of the three cases the failure is silent.

**Better shape.** `SqlNames.Of(CitationKind)` and `ParseCitationKind`, like every other stored enumeration. An explicit string map for `McpServerKind` and for `ShortcutModifiers`, next to their types. All three get a round-trip test and a row in `stored-names.txt`, with today's values, so no data changes. `McpServerSettings.Parse` skips one server of unknown kind instead of returning none.

**Size.** S. Protected by `SqlNamesTests`, `StoredNamesTests`, the MCP settings tests and the shortcut tests; stored values stay as they are.

### C2-2: The coordinator tells work kinds apart by type, and the newest kind needed a fake request

**Problem.** `GenerationWork` is a base record with a request and a priority. What a kind of work does when it runs, when it is cancelled in the queue and when it must yield is not on the work. It is in switches inside `GenerationCoordinator`. A new kind means a new arm in each.

**Evidence.**

- `src/Mindweave.Application/Conversations/GenerationCoordinator.cs`: `CancelQueuedAsync` switch (596-619, default throws), `RunAsync` switch (763-791, default throws), yielding in `Pump` (681, 689-690, `as TransientWork` and `as SlotWork`), the `finally` (802-803), `TryEnqueue` (260). Application has 27 type tests on work kinds.
- `src/Mindweave.Application/Conversations/GenerationWork.cs:211-217`: `SlotWork` passes `new ChatRequest(Snapshot, [])` because the base requires a request, though only the model is read.
- `TryRequestTransientAsync` (283-319) and `RunInSlotAsync` (327-358) are two copies of "enqueue, wait, map a refusal". Storage admission for these two kinds is checked in two places (`GenerationRequests.RequestCompleteTextAsync` and `RunSlotAsync` 830-853).
- `StopAsync` (361-384) and `StopTaskAsync` (389-412) have the same body shape.

**Cost.** Commit `94ed612` (2026-12-06, search by meaning) added `SlotWork` with edits at five places in the coordinator, 73 lines. The 0.7 review said the next kind would meet this. A missed arm does not fail to compile; it throws `InvalidOperationException` at run time, in the pump.

**Better shape.** `GenerationWork(ModelSnapshot Model, GenerationPriority Priority)` with virtual `RunAsync(runners, stop)`, `CancelQueuedAsync()`, and one property that says how it yields. The coordinator calls them and has no switch. `TransientWork` and `SlotWork` share one caller-awaited base, and one `AwaitInSlotAsync` maps refusals and checks storage admission.

**Size.** M. Protected by the coordinator and scheduling tests, `RecommendationTests`, `MeaningSearchTests` and the exit tests. Worth doing before the next kind of work, not as a release blocker.

### C2-3: Two public interfaces carry forms only tests call, some with bodies that state wrong behaviour

**Problem.** `IConversations` and `IModelSettings` are what Desktop and a newcomer read to learn what the application can do. Both still carry the forms from before the feature that replaced them.

**Evidence.**

- `src/Mindweave.Application/Conversations/IConversations.cs`: eight text overloads of `StartAsync`, `AskAsync` and `RetryAsync` (lines 43-69). Five members have default bodies: three drop their `SendOptions` (72-73, 76-78, 81-82), `TakeBackAsync` returns null (88-89), `DecideApproval` returns false (92). `ConversationService` is the only implementer and overrides all of them.
- The product calls only `StartAsync(workspace, Question)` (`NewConversationViewModel.cs:84`, `QuotePanelViewModel.cs:141`), `AskAsync(id, Question)` (`ConversationViewModel.cs:407`, `QuotePanelViewModel.cs:140`) and `RetryAsync(id, answer, options)` (`ConversationViewModel.cs:458`). Tests call the text forms about 530 times.
- `src/Mindweave.Application/Models/IModelSettings.cs:86-102`: six "the current model's connection" forms from before several connections. Desktop calls only the forms that name a connection (`ModelSettingsViewModel.cs:455, 554, 577, 784, 848`).
- The settled shape of C2-2 (0.7) said the short forms become extension methods. That part was not done.

**Cost.** Later work. A second implementer, or a stand-in in a test, that leaves out a defaulted member compiles, silently drops the user's options and refuses every approval. A reader cannot tell which of four `StartAsync` forms is the real one.

**Better shape.** Each interface keeps one form per operation. The short forms move to extension methods in the tests' support project. The default bodies go, so the compiler names what an implementer lacks.

**Size.** S, mechanical. The compiler and the full suite protect it.

### C2-4: The recommendation service wrote its request shell a second time

**Problem.** "One request per key, started after the workspace's last one, with the credentials rule and the failure log" is one idea. `RecommendationService` has it twice since "extend" arrived.

**Evidence.**

- `src/Mindweave.Application/Recommendations/RecommendationService.Extend.cs:23-123` (`ExtendAsync`, `ExtendAfterAsync`) mirrors `RecommendationService.cs:535-630` (`RunAsync`, `ExecuteAfterAsync`): the chaining on `_tails`, swallowing the previous request's failure, the `_credentialsRefused` rule (613-620 and Extend 106-113), the failure log.
- `ExtendNowAsync` repeats the avoid set (cs 671-686, Extend 173-188), the paused-storage check and the stored-result switch (cs 706-711, Extend 208-213).
- From commit `c063527` (2026-12-06). The copies agree today.

**Cost.** Later work. The service holds nine dictionaries and sets under one lock (152-163). A change to the ordering rule or the credentials rule must now be made twice, and nothing fails if it is made once. A third kind of request would be a third copy.

**Better shape.** One private `StartOrJoinAsync(key, workspace, body)` that chains on `_tails`, maps exceptions, applies the credentials rule and notifies. One `AvoidSet(...)` helper and one mapping of the stored result. `RunAsync` and `ExtendAsync` each become a key and a body.

**Size.** S. Protected by the recommendation tests and the extend tests.

### C2-5: Three small parts of the earlier findings were left, and the records say otherwise

**Problem.** Each earlier C2 finding has one small part that was settled and not built. None is recorded as open. `STATUS.md` instead lists a part that is finished (section 2).

**Evidence.**

- Personal note guard: `src/Mindweave.Application/Summaries/SummaryService.cs:230` awaits `_personalNote.GetAsync` with no guard. `ConversationService.PersonalNoteAsync` (955-966) catches and logs. A note that cannot be read fails the summary but not the answer.
- Compressor's own request: `ContextCompressor.RequestSummaryAsync` (383-431) is a near copy of `GenerationRequests.RequestCompleteTextAsync` (170-229): send, collect, trace, judge usable. "Collect a stream into text" now exists five times (`AnswerRunner.cs:188`, `AnswerRunner.Run.cs:188`, `ContextCompressor.cs:397`, `GenerationRequests.cs:184`, `ModelSettingsService.cs:607`).
- Model catalog: `ChatCompletionsClient.cs:145-212` lists and describes models for every protocol, with `IsAnthropic` and `MessagesClient.Version` inside. `MessagesClient.cs:44-45` and `ResponsesClient.cs:39-40` build a `ChatCompletionsClient` only to forward `ListModelsAsync`, which the product never reaches (`ProtocolChatClient.cs:25-29`).

**Cost.** The note guard is a real difference in behaviour between two paths the user sees as one feature. The other two are reading cost: a newcomer finds a Chat Completions client inside the Messages adapter and must work out that it is dead.

**Better shape.** `SummaryService` reads the note through the same guarded helper as the conversation path (one shared method on the note service). The compressor calls `RequestCompleteTextAsync`. `ModelCatalog` in `Ai/` owns listing and describing; the adapters lose `ListModelsAsync`. `STATUS.md` drops the C2-3 line when this batch merges.

**Size.** S each. The note guard needs one new test; the other two are protected by the compression tests and the model settings tests.

## 5. Seen and left

Below the bar, or without a better shape I can state:

- The "refuse while storage is blocked, report a failure" rule is written by hand in about thirteen files (private `CommitAsync` copies in four services). No fix in history came from a missed half.
- `ModelSettingsService` writes sibling models by hand though the store keeps one connection row; `TestAsync` and `TestEmbeddingAsync` are near copies. Redundant, harmless.
- If a run throws, the checkpoint loop in `AnswerRunner.cs` is disposed without cancel and keeps waking until the process ends.
- `ConversationService` computes "the previous question" twice and reads the web default twice.
- `AnswerRunner.RunAsync` is about 350 lines and its helpers take eight or nine parameters. Quiet since 0.7; left.
- A comment in `ApplicationServices.cs` cites "course requirement C3", which means nothing to a reader after 1.0.0.

## 6. Not verified

No build, no test run. The claims that a renamed member breaks reading (C2-1) and that a missed switch arm throws (C2-2) come from reading the code, not from trying it. Counts of test calls are from text search.
