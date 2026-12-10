# P4: a run always ends in a state the user can read and continue

Health check before 1.0.0. Audited commit `0bb7a90` (version 0.9.0). Reading only: nothing was built, run or tested. Claims about a model service's behaviour come from its documentation and are marked so.

## The promise

Whatever happens during a run (a tool fails, the model returns nothing, a limit is reached, the user stops, the app quits or dies), the answer ends in a state the user can read, with a true reason, and the user can retry or ask a follow-up.

## What I read

Whole files unless a range is given.

- Design and history: `docs/history/design/health-check-0.7.md`, `docs/reviews/health-0.7/p4-runs.md` and `README.md`, `STATUS.md`, `docs/changes.md` (0.7.x to 0.9.0), `docs/requirements.md` §10.4.4, D-052 in `docs/design/decisions.md`, `docs/design/agent-loop.md`.
- Run loop: `src/Mindweave.Application/Conversations/AnswerRunner.cs`, `AnswerRunner.Run.cs`, `AnswerRunner.Compose.cs`, `GenerationCoordinator.cs`, `TerminalWrites.cs`, `LiveAnswer.cs`, `GenerationRequests.cs`, `RequestNote.cs`, `GenerationWork.cs`, `ContextBudgets.cs`, `ConversationService.cs`.
- Runs: `src/Mindweave.Application/Runs/RunServices.cs`, `src/Mindweave.Core/Runs/Runs.cs`, `src/Mindweave.Infrastructure/Sqlite/SqliteRunStore.cs`, `SqliteConversationStore.cs:225-400` (startup recovery).
- Tools: `src/Mindweave.Application/Tools/ITool.cs`, `SearchConversationsTool.cs`, `SearchSummariesTool.cs`, `WebTools.cs`, `WebRun.cs:1-140`, `Mcp/McpTool.cs`, `Mcp/McpServerManager.cs`, `src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs`, `MeaningSearch/MeaningSearchService.cs`, `EmbeddingRequests.cs`.
- Model adapters: `src/Mindweave.Infrastructure/Ai/ChatCompletionsClient.cs`, `MessagesClient.cs`, `ResponsesClient.cs`, `AiHttp.cs`, `SseReader.cs`; `ChatContracts.cs` (`IsTransient`, `HasTools`, `WithheldTools`).
- Exit: `src/Mindweave.Desktop/ViewModels/ExitCoordinator.cs`, `src/Mindweave.Desktop/AppHost.cs` (session end), `src/Mindweave.Application/Storage/SaveBeforeClose.cs`.
- Tests: `tests/Mindweave.Infrastructure.Tests/Chat/RunEndingTests.cs` (whole); the tool and last-request cases of `MessagesClientTests.cs`, `RealMessagesTests.cs` and `RunLoopTests.cs`.

## What I tried and found sound

- **Every branch of the loop reaches a verdict.** I followed each exit of `AnswerRunner.RunAsync`: answer, limit, cut-off round, empty reply, failure, stop, time limit, unexpected exception. Each ends the answer as complete, stopped, failed or interrupted, with a reason. The outer catch ends the answer when anything else throws.
- **Stopping.** Stop during a model request, a tool call, an approval, the pause before a retry and the key read all end the answer as stopped and keep the text written so far. A run parked for an approval gives its slot back and takes it again correctly.
- **Limits.** The last request is sent without tools. A cut-off round's tool calls are not handed on (old P4-4 holds). An empty reply gets one last request (old P4-3 holds). The run's time limit no longer leaves two answers (old P4-2 holds as written; see P4-2 below for its side effect).
- **Transport.** `AiHttp` tells the run's deadline from a stop and from its own first-byte and idle limits. The three adapters turn a malformed stream or body into a scrubbed failure, not an exception. The `reasoning` and `reasoning_content` fields of 0.8.21 are read on both the streamed and the whole reply and a reasoning-only reply is treated as empty, which takes the empty-reply path.
- **Tools.** A tool that throws, times out or returns too much becomes a failed step and a result the model can read. A tool is withdrawn after three failures in a row. The search tools' embedding request has its own limit and takes no generation slot, so it cannot deadlock the run. MCP start, list and call each have a limit and honour the stop.
- **Quit and crash.** The exit stops runs, waits 5 seconds, then saves; `ShutdownAsync` can be called twice. At startup, pending and streaming answers become interrupted and running steps become stopped or unknown. A checkpoint cannot overwrite a terminal write (state and revision guard).
- **Terminal writes.** A write storage refuses is kept and retried; a write that fails for another reason is kept for the exit to report.

Two small things, not findings:

- After an empty reply and then an empty last reply, with no limit reached, the stored reason says "After the run reached its limit, the model gave no answer" (`AnswerRunner.Run.cs:301-310`). The state is right; the wording names a limit that was not reached.
- A side-effect MCP call that reaches the tool's own backstop (185 seconds for a command server since 0.8.18, `McpTool.cs:161`) is recorded as timed out, not unknown. The gap is the one health-0.7 noted; it stays very narrow.

## Findings

### P4-1: On the Messages protocol, a run whose tools are all withdrawn fails on its next request (old P4-1, fix incomplete)

**What the user does.** Uses a model service set to the Messages protocol (the Anthropic preset). Asks a question in a run that offers one tool, or few: for example one MCP tool whose server answers with an error each time, or a local search tool the model calls three times with bad arguments. The tool fails three times in a row.

**What goes wrong.** The tool is withdrawn (`AnswerRunner.Run.cs:845-849`). Withdrawal does not make the next request the last one (`AnswerRunner.Run.cs:141`). So the composer builds a middle request: `offered` is empty because every tool is withdrawn, and `withheld` is empty because the request is not final (`AnswerRunner.Compose.cs:93-97`, `:112-113`). `MessagesClient` then writes no `tools` (`MessagesClient.cs:289-299`) but still writes the earlier `tool_use` and `tool_result` blocks (`:304-350`). Anthropic refuses a request with tool blocks and no tool definitions with HTTP 400 (from its documentation, as in health-0.7 P4-1; not run here). A 400 is not transient (`ChatContracts.cs:195-200`), so there is no retry. The answer ends as failed, with advice about the address or the model name, after the tool work was done. Retry repeats the same path while the tool keeps failing.

**Why it is the old finding.** Health-0.7 P4-1 named both ways to reach a request with tool history and no tools: the last request, "or every tool withdrawn after three failures in a row". The fix (D-052, `WithheldTools` with `tool_choice: none`) covers the last request only. The tests cover the last request only (`MessagesClientTests.cs:226-228`, `RealMessagesTests.cs:125`); none withdraws every tool.

**How bad.** The state is readable, but the reason is wrong and retry does not help. The model never gets to say "the tool did not work, here is what I know". Chat Completions and Responses are not affected by the code as read: they accept tool history without tool definitions.

### P4-2: The time limit ends the run with only a lead line when the model writes before its tool calls

**What the user does.** Asks a question that needs several tool calls, with a model that writes a line before each call ("我先查一下附件", the requirements' own example). The run reaches its time limit (5 minutes by default) while a middle request is streaming, after that request has written its lead line and before its tool call is complete.

**What goes wrong.** On the deadline the runner asks only whether this request has written text (`AnswerRunner.Run.cs:245-261`). `text.Length > 0` cannot tell a lead line from the answer. So the run ends as stopped with "The run reached its time limit while the answer was being written". No last request is sent. The answer the user sees is the lead lines; the tool results gathered over five minutes are never answered from. `LimitReached` is not set, so the limit note under the answer does not appear either.

**Against the requirements.** §10.4.4 item 3: when a limit is reached the app asks the model to answer one last time, and text written before a tool call is not an answer. `docs/design/agent-loop.md:26` describes the fix of old P4-2 for the case where the answer itself was being written; that case is right. The tests hold answer text (`RunEndingTests.cs:140-186`) or nothing; none holds a lead line followed by a tool call.

**How bad.** The promise holds in the narrow sense: the state is readable and retry or a follow-up works. But the reason is untrue, and the work of the whole run is lost exactly when the run was longest. This is a side effect of the fix for old P4-2, not the old finding come back.

## Not looked at

- `GuardedPageFetcher.cs`, `HtmlText.cs`, `AddressGuard.cs`, `TavilySearchProvider.cs`, `SearchAttachmentsTool.cs`, `TaskRunners.cs`, `ContextCompressor.cs` (beyond the unsummarized path), `McpServerSettings.cs`, the Desktop view models that draw a run.
- Whether strict chat templates (llama.cpp with `--jinja`, templates that check turn alternation) accept the app's note as a user turn after tool results. This needs one real request; it cannot be settled by reading.
- Real services. `STATUS.md` already tracks the open checks for Ollama, OpenRouter and Responses, so they are not repeated here.
