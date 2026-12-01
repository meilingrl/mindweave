# C2 Hotspots in Application and Infrastructure

Audited commit `f8b0463` (0.6.53). Read-only review; nothing was built or run. Three findings, ordered by cost. Line numbers are those of the audited commit. None of the three breaks a rule written in `docs/architecture.md`.

The maintainability items of STATUS.md: "splitting `AnswerRunner.RunAsync`" holds, and C2-1 gives its cut. "The ConversationService extraction" holds, and C2-2 gives its cut. EXC-3 and EXC-4 hold; C1-6 and C1-1 give their cuts, and nothing read here speaks against them. The items of the 2026-11-06 structure review in these two projects were carried out, except one shared skeleton for the three task runners, which belongs to C4.

## C2-1: One model request is written four times, and the run decides how it ended inside a 344-line method

**The problem.** "Admit, send one request, stream it, trace it, decide how it ended, record it" has no type of its own. It is written out four times: for internal requests, for compression, for an answer without tools, and for one step of a run. The copies decide the ending differently and record it differently. The fourth copy sits in the middle of `AnswerRunner.RunAsync`. There the decision is 78 lines of `if`, `continue` and `return` over eight flags, mixed with the loop's other state. The rule "what happens after a reply" can be tested only by driving a whole run through a fake client.

**The evidence.**
- The four copies: `GenerationRequests.RequestCompleteTextAsync` (`GenerationRequests.cs:170-229`), `ContextCompressor.RequestSummaryAsync` (`ContextCompressor.cs:214-259`), `AnswerRunner.RunCoreAsync` (`AnswerRunner.cs:179-257`), `AnswerRunner.RunAsync` (`AnswerRunner.Run.cs:177-318`). `facts/clones.md` lists the first pair (`ContextCompressor.cs:225` and `GenerationRequests.cs:184`). The class comment of `GenerationRequests` says it holds "streaming, tracing each request" for the runners; the three other copies trace on their own.
- They disagree on the record. A stream that closes with no finish event, in an answer without tools, is recorded as a failed request (`AnswerRunner.cs:224-228`, then `:257`). The same stream in a run is recorded as completed: the record is made at `AnswerRunner.Run.cs:241`, before the check at `:291`. The step row is `completed` too (`:244-246`), where architecture §15.10 says that step fails. The answer then fails with "The service closed the stream without finishing the answer." So the request list of the diagnostics page shows a completed request under a failed answer. A reply with no text is the same (`:312-317`). Read from the code; no test asserts a request's outcome inside a run (`RequestTraceTests` has four tests, all of an answer without tools).
- `RunAsync` is one method from `AnswerRunner.Run.cs:82` to `:425`. It declares 26 locals before the loop that live through it. Eleven are reassigned inside the loop, and so is the parameter `run`, by the local function `Next` (`:407-424`). The helpers take the loop's state as parameters: `RunToolAsync` 9, `Compose` 9, `RunToolsAsync` 8, `BeginToolAsync` 8.
- Three findings of P4 in this batch are in the 78 lines `:241-318`: a reply cut by the run's deadline after it wrote text (P4-2, `:253-259`), "empty" measured on the whole answer and not on this reply (P4-3, `:290` against `:187`), and a branch of L6 that no adapter can reach (P4-4, `:297`). I followed each path in the code.
- The test of L6 passes because the fake client sends calls together with a cut-off end, a shape no adapter produces (P4-4). A rule that could be tested as a table is tested only through `RunLoopTests`, with scripted streams.
- `facts/hotspots.csv`: `AnswerRunner.Run.cs` 990 lines, 29 commits by 12 tasks since 2026-11-17, the day it was created. `facts/types.csv`: `AnswerRunner` 1,257 lines.
- The same rule reached one copy after another. Cut-off and empty answers: `2dee9dc` (2026-11-13), in the answer without tools only. Inline reasoning: `87aadee`, the same one-line edit in two copies. "One more request after a cut-off": in the compressor since 2026-10-27; attachment digests, written on 2026-11-17, got it on 2026-11-27 (`0dbef0b`), after a real comparison saw a digest cut off. In the run loop, `ac6b9d9` (L5), `87c9506` (L6) and the fix `c4f58a8` (the last request allowed was tried again) all went into the same lines.

**What it costs.**
- Now: three defects of P4, and the wrong request and step records above. Each is a rule one copy has and another lacks, or a case the 78 lines did not list.
- Past: `c4f58a8`, `0dbef0b` and the double edit of `87aadee`.
- Roadmap 0.7.x: quoting puts numbered material into the user turn, and "answers that build on recaps" adds a part to the request. Both change how a request is composed, which today means `Next` and `Compose` inside the loop. Roadmap 0.9.0: "the agent, from the to-dos of agent-loop.md" is tuning of exactly these rules against `scripts/real-api.sh eval`.

**The better shape.**
- `GenerationRequests.SendAsync(task, request, key, stop, deadline, onText, onReasoning)` returns a `Reply`: the text of this reply, the calls, how it ended (`Finished`, `CutOff`, `Filtered`, `NoEnd`, `Stopped`, `TimedOut`, `Failed` with the exception), and the request record, already written with that same ending. It is the only place that admits, streams, traces and records.
- `RequestCompleteTextAsync` and the compressor's request become a few lines over it. The answer without tools becomes `SendAsync` and one map from the ending to the answer's state.
- `RunState`: the turns, the results sent and shortened, the counters, the limit reached, the calls seen. It has `NextRequest(final)`, `Shorten()` and `Add(reply, outcomes)`. The tool methods take it in place of eight or nine parameters.
- `RunRules.After(reply, state)`, pure: returns `Answer(state, error)`, `LastRequest(reason)`, `RetryOnce(pause)` or `RunTools(calls)`. One row per rule of the design (R6, R8, L5, L6, the deadline). Table-tested without a client.
- `RunAsync` is then the loop: ask the state for the next request, send, ask the rules, run the tools.
- This is the cut for the STATUS item "splitting `AnswerRunner.RunAsync`". Splitting by length into more partial files would not help: `Run.cs` is already a partial file, and the state stays shared.

**Size and protection.** M. Protected by `RunLoopTests` (26 tests), `RunFlowTests` (21), `WebRunFlowTests` (22), `McpRunFlowTests` (22), `ConversationFlowTests`, `ThinkingPhaseTests`, `ContextCompressionTests`, `UnexpectedFailureTests`, `StreamDropTests` and `RequestOrderTests`. One test of `RunLoopTests` fixes that each request of a run begins with what the previous one sent. First step, before any move: a table test of today's endings and records, with the P4 cases written as they behave now. The refactoring then changes nothing, and each fix is a commit of its own.

## C2-2: Accepting a question is written three times, and what grows with every feature is request planning

**The problem.** `ConversationService` is the file of the two projects that most tasks touch. It is not large because conversations have many use cases. It is large because it holds a second job: deciding what an answer request will contain (context plan, instructions, personal note, matching summaries, tools, web state, attachments, room for a run). That job has no type. So start, ask and retry each walk through it step by step, and every new input to a request is threaded through three methods, a growing list of overloads and a hand-made size estimate.

**The evidence.**
- `facts/hotspots.csv`: 1,119 lines, 39 commits by 25 tasks, the most tasks of any file in Application and Infrastructure. `facts/types.csv`: 18 constructor parameters. Both sides changed it in 5 merges since 2026-11-01.
- The three accept paths: `ConversationService.cs:323-389` (start), `:412-484` (ask), `:491-551` (retry). Each walks the same sequence: check, model, attachments (not in retry), budget, plan, run plan, room for the run, task with the background model, store, catches, enqueue, raise. The block "run plan, room, task" stands at `:354-361`, `:450-457` and `:517-524`; the catches at `:368-379`, `:464-479` and `:531-546`.
- Commits that made one change three times: `f7135ec` (the run plan), `9ee63c9` (L8, room for the run), `dfa7e1b` (the background model: the same five lines in three hunks).
- A fourth accept path of the same shape is `SummaryService.SummarizeAsync` (`SummaryService.cs:155-243`). It reads the personal note without the guard the answer path has (`:195` against `ConversationService.cs:874-885`).
- Planning is about 300 of the file's lines: `PlanAsync`, `PersonalNoteAsync`, `MatchingTitlesAsync`, `WithRoomForRun`, `AttachmentBlocksAsync` (`:830-972`), `RunPlanAsync`, `WebRunAsync` (`:999-1074`) and `ContextUsageAsync` (`:250-300`). Seven of the 18 constructor parameters serve only these.
- Nothing carries what was already read. One question reads the conversation row up to four times (`:417`, `:897`, `:1008`, `:1069`). The model is checked at `:795` and read again with `!` at `:333`, `:433` and `:507`; between the two, ask may wait up to five seconds (`:810`). A model removed in that time is a null reference in the send path. Read from the code.
- `ContextUsageAsync` builds the size of a request by hand from the parts the runner composes (`:263-272`). `a82d311` and `5d82132` each had to change the runner and this estimate together.
- Three operations have nine public overloads (`IConversations.cs:43-76`). The product calls only the fullest of each (`NewConversationViewModel.cs:71`, `ConversationViewModel.cs:332`, `:376`). Three of the nine are default methods that drop the options (`IConversations.cs:66-76`), so a stand-in that forgets one loses the web search switch without a word.
- After the 2026-11-06 review titling was taken out (`c5d0b1a`), and the file went from 701 lines to 623. It has grown by about 500 lines since, most of it planning.

**What it costs.**
- Recent: every feature that added something to a request paid three times: the commits above, and `da696f4` (personal note and matching summaries, 86 lines into this file).
- Roadmap 0.7.x, three lines in three worktrees. Quoting sends quotes with a question: a new input through start and ask, two more overloads, the question's blocks, the plan, the size estimate. "Answers that build on recaps" adds a part to the plan and to the estimate. Ask from anywhere sends a question from a panel outside the window: one more caller of the same paths. All three meet in this file.

**The better shape.**
- `QuestionPlanner`, internal, in `Application.Conversations`. It takes the dependencies only planning needs. `PlanAsync(draft)` returns a `PlannedAnswer` or a `SendRejection`. The draft holds the conversation with its workspace and title, the history with the question, the chain when the caller has it, the model and the options. The `PlannedAnswer` holds the model, the background model, the plan, both budgets, the inputs and the run plan.
- The planner also has `UsageAsync` for the context ring and `Replan` for the runner after attachment digests (`GenerationRequests.cs:143`). The call of `ContextPlanner.Plan` and its arguments then have one home.
- `ConversationService.AcceptAsync(planned, store)` is the one place that builds the task, calls the store, maps the exceptions, enqueues and raises. Start, ask and retry read their history, build their messages and pass their store call.
- One `Question` record (text, attachments, options, the recommendation it came from; quotes later) replaces the overloads: `StartAsync(workspace, question)`, `AskAsync(id, question)`. The short forms the tests use become extension methods over it.
- The service keeps reads, branches, archive, rename and its events. Its constructor falls from 18 parameters to about 12.
- This is the cut for the STATUS item "the ConversationService extraction". The item has no written scope. The 2026-11-06 review named archive and restore as an optional second extraction; that part is about 110 lines and has not grown. Planning is what to take out.

**Size and protection.** M. Protected by `ConversationFlowTests`, `BranchFlowTests`, `ContinueInBranchFlowTests`, `AttachmentFlowTests`, `RunFlowTests`, `WebRunFlowTests`, `MatchingSummariesTests`, `PersonalNoteTests`, `ModelRolesTests`, `TokenCalibrationFlowTests` and `RequestOrderTests`. Two steps: the planner first, with the three paths still separate and calling it; then the one accept path and the `Question` record. Neither step changes behaviour.

## C2-3: The transport every protocol needs lives inside the Chat Completions adapter, and the two new adapters copied its skeleton without its hardening

**The problem.** `ChatCompletionsClient` is two things in one class: the HTTP transport any protocol needs (time limits, error mapping, key scrubbing, reading a stream of events) and the Chat Completions protocol with the quirks of its many relays. The Messages and Responses adapters were written beside it by copying the skeleton and calling its statics. What the first adapter learned from real services is tied into its own methods, so the copies did not get all of it.

**The evidence.**
- `MessagesClient` and `ResponsesClient` call eight static members of `ChatCompletionsClient` between them: `Redacted`, `Unexpected`, `ProviderRequestId`, `ReadAsync`, `ThrowIfFailedAsync`, `Unreachable`, `SchemaOf`, `AnthropicVersion` (`MessagesClient.cs:32-327`, `ResponsesClient.cs:50-286`).
- `facts/clones.md`: `MessagesClient.cs:211` and `ResponsesClient.cs:170` (32 lines, the send), `:37` and `:32` (30 lines, the guard round the stream), `ChatCompletionsClient.cs:38` and `MessagesClient.cs:35` (21 lines), and five smaller pairs among the three files.
- Not inherited, each read from the code:
  - A 200 answer that is JSON and not a stream (a relay's error, or an endpoint that ignored `stream`). Chat Completions reads it (`ChatCompletionsClient.cs:76-99`; finding ai-client-5 of 2026-11-12). The two others hand the body to `SseReader`, which finds no `data:` line, and the answer fails as "closed the stream without finishing", with the relay's message lost (`MessagesClient.cs:75-91`, `ResponsesClient.cs:70-88`).
  - An error answer whose body stalls. Chat Completions reads it within the first-byte limit (`ChatCompletionsClient.cs:366`). The two others pass the caller's token (`MessagesClient.cs:219`, `ResponsesClient.cs:177`), and the HTTP client has no timeout of its own (`InfrastructureServices.cs:87`), so nothing ends the read but a stop.
  - An output limit the service refuses. Chat Completions sends the request once more within the stated limit (`ChatCompletionsClient.cs:290-297`; item 8 of 2026-11-12). Messages always sends a limit, 32,000 when none is set (`MessagesClient.cs:304`). Responses sends the one it is given (`ResponsesClient.cs:266-269`), and summaries and compression ask for up to 16,384. Neither has the second try.
- Both new adapters implement `ListModelsAsync` by constructing a `ChatCompletionsClient` (`MessagesClient.cs:67-68`, `ResponsesClient.cs:62-63`). The product never reaches these: `ProtocolChatClient.cs:25-29` sends listing and describing to the Chat Completions adapter itself.
- The tests follow the code: `ChatCompletionsClientTests` has 55 tests, `MessagesClientTests` 11, `ResponsesClientTests` 9. The transport cases are tested through one adapter only.
- `facts/hotspots.csv`: `ChatCompletionsClient.cs` 953 lines, 22 commits by 12 tasks, the most fix commits of any file in the two projects. At least five of the commits hardened the transport half: `9b5d759` (the guard round the stream), `87aadee` (keep-alives, answers that are not a stream), `2a3ae6e` (late connection drops), `40a9106` (scrubbing before cutting, bodies read within limits), `3bdcc05` (a line read with a limit).

**What it costs.**
- Now: the three gaps above, on the two protocols STATUS.md lists as least verified ("Messages beyond three real checks"; Responses on OpenAI's own service). The first gap is how a relay fails, and the owner's relay is where Responses is to be checked.
- P4-1 of this batch has the same root from the other side. "No more tool calls" is said the Chat Completions way in the neutral request (`Tools = null`, `AnswerRunner.Run.cs:444`), and no adapter has a place to say it in its own protocol.
- Roadmap 0.8.x: search by meaning "sends embedding requests ... through the protocol adapters" (architecture §18.1). An embedding request needs the transport and nothing of chat. As the code stands it becomes a fourth copy of the send, or one more caller of the statics.

**The better shape.**
- `AiHttp`, internal, in `Infrastructure.Ai`. `SendAsync(message, baseUrl)` has the first-byte limit, the error mapping with the body read inside the limit, and the unreachable case. `EventsAsync(response)` has the idle limit, the tolerance after completion and the hand-over of a body that is JSON and not a stream. `Guarded(events, key)` scrubs every failure. The statics move here.
- Three protocol classes, each only its protocol: the body, the headers, a reader of one event, a reader of a whole JSON answer or error. The second try after a refused output limit takes the body builder as a parameter, so every protocol has it.
- `ProtocolChatClient` stays the only `IChatClient`. Listing and describing models move out of the Chat Completions class into `ModelCatalog`, which it calls. The two forwarding `ListModelsAsync` go.
- `ChatRequest` keeps the tools of a run on its last request and says that none may be called; each protocol states that in its own way. This is where the fix of P4-1 lands.
- The embedding client of 0.8.x is then `AiHttp` and one body.

**Size and protection.** M. Protected by `ChatCompletionsClientTests`, `MessagesClientTests`, `ResponsesClientTests`, `LocalServerClientTests` and `SseReaderTests`; the bodies are asserted directly (`Body` is internal) and do not change. First step: one set of transport tests run over the three protocols, written as each behaves today. The move keeps them green. The three gaps are then closed in one commit that changes those expectations, as one class of defect.

## Well built

- `GenerationCoordinator` after the 2026-11-06 split: the scheduler with `TerminalWrites`, `GenerationRequests`, `AnswerRunner` and `TaskRunners` round it. It has grown from 510 lines after the split to 769, but every addition is scheduling: idle work that yields, runs parked for an approval, work found by its key. It is still one thing, and that review's advice not to split it further is right.
- `SqliteDatabase`: one owner of the file, one gate for open, restore and close, one writer, reads in a snapshot. Each failure branch says in a comment which case it is for. `SqliteBackupFiles` is out of it, as the 2026-11-06 review asked.
- `SqliteConversationStore`: every guarded write checks the state in its own statement, and the rules are checked again inside the transaction. The static helpers other stores call keep one import or one delete in one transaction.
- `SqlNames` and `SchemaMigrations`: catalogs. They are hot because every feature adds a name or a step, which is their job. `SchemaMigrations.cs` was changed on both sides of one merge; a file per migration would not remove the shared number.
- `ModelSettingsService` and `SummaryService`: long, each one job. Keys change by a new reference and the old one is retired; naming and drafts are out of the summary service.
- The boundary at `IChatClient`: a neutral request and neutral events, and no protocol type above the adapters (architecture §7.5 holds).

## Not looked at

- `SchemaMigrations.cs`, `SqliteBackupFiles.cs` and `SqlNames.cs` beyond their outline, their history and their first part. P1 reads them for the promise.
- `ApplicationServices.cs` and `InfrastructureServices.cs`: C1-2 covers them.
- The tools (`ITool`, the registry, web, MCP), `LiveAnswer`, `ResourceContext`, `TerminalWrites`, `StorageHealth` beyond its head, `SummaryDrafts`, `ReadingStateService`: not read whole.
- `RecommendationService`, `LinkSuggestionService`, `WorkspaceNamePreparation` and the skeleton that `TaskRunners` writes three times: they are in `facts/clones.md` and on C4's list. So are the content block kinds, which 15 files switch on.
- The rule that a core write reports its failure to `StorageHealth`: 23 report sites in 15 files and the same `CommitAsync` in four services. Consistent where I read; not audited.
- Seen and left below the bar. `GenerationCoordinator` has five stop methods of one shape (`:277`, `:305`, `:347`, `:392`, `:431`) and tells work kinds apart by type (`:684-701`, `:526-541`); the index builder of 0.8.x, a kind with no chat request, will meet the second. `ModelSettingsService` writes a connection's shared fields once per sibling model (`:351-357`, `:492-495`), though the store keeps one connection row; redundant, harmless.
- Nothing was built or run. The wrong records of C2-1 and the three gaps of C2-3 are read from the code and await a test.
