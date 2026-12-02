# P4: a run always ends in a state the user can read and continue

Audited commit `f8b0463` (0.6.53). Read-only review; nothing was built or run, and no real service was called.

## P4-1: On Anthropic's Messages protocol, the last request of a run that used tools is refused, and the answer fails

**What the user does.** Asks a question with tools on, using a connection whose protocol is Messages (the "Anthropic (Claude)" preset, `src/Mindweave.Desktop/ViewModels/Pages/ProviderPresets.cs:34`). The run calls tools for some rounds and then reaches a point where its next request offers no tools: a limit (model requests, tool calls, duration, tokens), no room for another round, a middle round cut off at its length limit, or every tool withdrawn after three failures in a row.

**What goes wrong.** That request is sent without `tools`, but with the tool calls and results of the earlier rounds still in its history. Anthropic's API refuses such a request with HTTP 400 ("Requests which include `tool_use` or `tool_result` blocks must define tools"). The answer ends as failed. The answer the requirements promise ("the model answers from the results it has", §10.4.4 item 3) is never written, and what the tools found is not used. The failure block advises checking the service address and the model name, which is not the cause. A retry runs the same loop and fails the same way when it reaches the limit again.

**Path.**
- `src/Mindweave.Application/Conversations/AnswerRunner.Run.cs:416`: `var offered = final ? [] : run.Tools.Where(t => !withdrawn.Contains(t.Name)).ToList();`. Line 444: `Tools = offered.Count == 0 ? null : ...`.
- The history keeps the assistant turn with its calls and the tool turns (lines 325, 373, 382, 394, 403).
- `src/Mindweave.Infrastructure/Ai/MessagesClient.cs:321`: `tools` is written only when `request.HasTools`. Lines 338-341 and 369-377 still write the `tool_result` and `tool_use` blocks.
- The 400 becomes a `ChatClientException` of kind `InvalidResponse` (`ChatCompletionsClient.cs:803-846`). It is not transient, so `AnswerRunner.Run.cs:286` ends the run as `Failed`. The advice for that kind is `UiText.Failures.cs:41`.
- Design decision R8 (`docs/design/runs-and-tools.md:18`) was made for Chat Completions ("does not send `tools`"). D-049 (`docs/design/decisions.md:337`) looked at R8 on Messages only for the cache.
- No test covers it. `MessagesClientTests.A_run_sends_system_first_the_thinking_back_with_its_calls_and_every_result_in_one_user_turn` builds exactly this body (tool history, no tools) and does not look at `tools`. The real check `RealMessagesTests.A_run_calls_a_tool_and_answers_from_its_result` ends before any limit. The evaluation scenario with two model requests (`EvalScenarios.cs:137`, `limit-two`) is on record only for DeepSeek over Chat Completions.

**How bad.** The run ends and the failure can be read, so the user is not stuck. But on this protocol every run that reaches a limit after using tools loses its answer after the time and tokens were spent, and retrying does not help. The refusal is the provider's known behaviour (the error text is listed in public error references); it was not run against the real service in this review, and one real check settles it (a run with a request limit of 2). STATUS.md lists "Messages beyond three real checks" as not verified; this is one concrete case behind that line.

**Reproduced and read.** Reproduced by a failing test: [repro/P4-1.md](repro/P4-1.md). The session read the path against the code at `health-0.7-audited` and it holds: `AnswerRunner.Run.cs:444` leaves `Tools` null when no tool is offered, as on the last request; `MessagesClient.cs:321` then writes no `tools` while the history still holds tool blocks.

## P4-2: A model request cut by the run's time limit while it writes the answer leaves half an answer, and a second answer starts after it

**What the user does.** Asks a question that becomes a run (tools are on by default, the model declares tool calls, some tool has something to find). The run's duration (5 minutes by default, `src/Mindweave.Core/Runs/Runs.cs:70`) is reached while a model request is still writing answer text. Two ways to get there: a slow model, for example a server on this machine, that needs more than 5 minutes for one long answer; or a run with several tool rounds whose answering round is under way when the 5 minutes end.

**What goes wrong.** The request is cancelled. The text it had written stays in the answer. The run then sends its last request, which does not contain that text and asks the model to "answer the user's question directly from the tool results already obtained". The model starts the answer again from the beginning. The stored answer is the first attempt, broken off in the middle of a sentence, then a blank line, then a second answer. If the second attempt ends within its extra minute, the answer is stored as complete. If not, it is stored as "Incomplete: timed out", with two broken-off halves. For a slow model a retry gives the same result every time: an answer that needs more than 5 minutes cannot be finished while it is a run.

**Path.**
- `AnswerRunner.Run.cs:183-185`: every model request of a run gets a deadline of `limits.Duration - elapsed`.
- Lines 201-204: each text delta goes to the live answer (`live.Append`) as it arrives. `LiveAnswer` has no way to take text back.
- Lines 221-224 and 253-259: a timed-out request that is not the last one sets `reached = RunLimit.Duration` and continues. Nothing checks whether the request had written text.
- Lines 154-155 and 407-423: the last request is built from `turns`. The cut-off reply was never added to `turns` (that happens only at line 325, for a reply that called tools).
- `LiveAnswer.cs:197-207` and `175-178`: the next text is appended after a blank line.
- Lines 312-315: a last reply with text ends the run as `Complete`.
- The design saw this danger in the two neighbouring cases and guarded them. L5 retries "only when this request has received nothing yet ... to avoid duplicating the body". L6 says "when answer text has already been written, truncation ends the run as before (otherwise there would be two answers)" (`docs/design/agent-loop.md:194-195`). The timeout case has no such guard (`agent-loop.md:26`: "timeout → go to the final request").
- No test reaches it. `docs/design/runs-and-tools.md` §6 says the duration limit has "no integration tests", and no test sets a duration.

**How bad.** The answer ends and can be read, but what the user reads is a broken-off answer followed by the same answer again, and it can be marked complete. Requirements §10.4.4 item 2 says a whole run produces one answer. With a slow model the user cannot get past it by retrying. The ways out are a longer time limit in Settings › Tools (30 minutes at most) or turning tools off; the note under the answer names the time limit but says the model "answered from the results it already had", and does not say where the limit is set.

**Reproduced and read.** Reproduced by a failing test: [repro/P4-2.md](repro/P4-2.md). The session read the path against the code at `health-0.7-audited` and it holds: `AnswerRunner.Run.cs:221-224` and `:253-259`: a request cut by the run's deadline that is not the last sets `reached` and continues, and nothing checks whether it had already written text into the live answer.

## P4-3: An empty reply after tool results ends the run as complete when an earlier round wrote a line

**What the user does.** Asks a question that becomes a run. The model writes a line before calling a tool (the requirements' own example: "我先查一下附件"), the tool runs, and the model's next reply has no text and calls no tool.

**What goes wrong.** The run ends as complete. The answer is only the line written before the tool call. Nothing says the model gave no answer: no failure block, no "incomplete" mark, and the tools' results are not used. The answer counts as complete everywhere: a title may be made from it, and later questions send that line as the answer. When no earlier round wrote text, the same empty reply ends the run as failed ("the service returned content that couldn't be read", with the advice to check the service address and model name), and the tool work is lost without a second try.

**Path.**
- `AnswerRunner.Run.cs:290`: `var empty = string.IsNullOrWhiteSpace(live.Snapshot().Text);`. This is the whole answer so far, not this reply (`text`, line 187).
- Lines 312-318: a reply without calls ends the run as `Complete` when `!empty`, else as failed (or stopped, for the last request).
- An empty reply is not an exception, so the retry of L5 (line 266, `failure is { IsTransient: true }`) does not apply.
- On the Messages protocol the app's own request shape invites such replies. After tool results it adds its note as text in the same user turn (`RequestNote.cs:54-61`, `MessagesClient.cs:285-290`; `MessagesClientTests` asserts `tool_result, tool_result, text`). Anthropic's documentation ("Handling stop reasons", empty responses with `end_turn`) names text placed right after tool results as a cause of empty replies. D-049 made the notes a user turn on every service.
- No test sends an empty reply inside a run; the two messages of lines 316-317 appear in no test.
- For the last request, requirements §10.4.4 item 3 does say "the answer still has no text after it", so a body with an earlier line counts as an answer there by the written rule. For a reply before the limit nothing is written down.

**How bad.** The user can read the answer and regenerate it, so the run is not stuck. But the state is wrong: "complete" for an answer that was never given. How often a real model does this with the app's requests was not measured. Together with P4-2 it also means a broken-off half answer followed by an empty last reply is stored as complete.

**Reproduced and read.** Reproduced by a failing test: [repro/P4-3.md](repro/P4-3.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `AnswerRunner.Run.cs:290` measures "empty" on the whole answer, not on this reply, so the check at `:312-318` lets an earlier line stand as the answer.

## P4-4: A round cut off while calling a tool ends the run when the model wrote a line first; the design sends it to the last request

**What the user does.** Asks a question that becomes a run. In a middle round the model writes a line ("I'll look this up."), starts a tool call, and the service stops the reply at the output limit before the call is whole. This needs a small output limit or a model that spends most of its output on thinking.

**What goes wrong.** Decision L6 says such a round goes to the last request, which answers from what the run has. In the app the run ends there: the answer is the one line, marked "Incomplete" with the output limit as the reason. A retry is likely to end the same way.

**Path.**
- All three adapters drop the calls of a cut-off reply: `ChatCompletionsClient.cs:176-185`, `MessagesClient.cs:181-184`, `ResponsesClient.cs:124-134`.
- `AnswerRunner.Run.cs:297`: the L6 branch needs `asked is { Calls.Count: > 0 }` or an empty text. With the calls dropped, `asked` is null whenever `end.Truncated` is true, so only the empty-text half can ever hold.
- Lines 307-310: with text and no calls the run ends as `Stopped` with `OutputLimit`.
- The test of this case passes because the fake client sends a shape no adapter produces: calls together with a cut-off end (`tests/Mindweave.Testing/FakeChatClient.cs:264-265`, used by `RunLoopTests.A_middle_round_cut_off_while_calling_a_tool_goes_to_the_last_request_without_running_the_call`).

**How bad.** Small for the promise: the answer ends, the reason is true, and the user can retry or raise the output limit. It is listed because the green test hides that half of L6 cannot happen in the app.

**Reproduced and read.** Reproduced by a failing test: [repro/P4-4.md](repro/P4-4.md). The session read the path against the code at `health-0.7-audited` and it holds: The adapters drop calls from a cut-off reply (`ChatCompletionsClient.cs:176-185`, `MessagesClient.cs:179-185`, `ResponsesClient.cs:122-135`), so the branch at `AnswerRunner.Run.cs:297` cannot be reached; `FakeChatClient.CutOffCalling` sends calls with `Truncated = true`, a shape no adapter produces.

## Found sound

- **Every end of the run loop reaches a terminal state.** Stop during a model request, a tool, an approval wait or the retry pause; a tool's failure or timeout going back to the model; storage refusing a write; an exception nobody foresaw (the outer catch of `AnswerRunner.RunAsync`). The coordinator frees the slot in `finally`.
- **Steps and blocks.** Each step is written when it starts and when it ends. Rows left `running` by an unexpected end are shown as stopped (the page derives the state from the blocks) and are fixed by recovery at the next start. A side effect stopped or lost under way is recorded as unknown. One narrow gap: a side-effect call that goes out only after a slow restart of its server can reach the tool's own 95-second backstop first, and is then recorded as timed out, not as unknown (`McpTool.cs:161`, `AnswerRunner.Run.cs:791-797`).
- **Approval.** The slot is given up and taken back correctly; stop, exit and restart each end the wait and withdraw the card.
- **Calls run at once.** Results are taken in call order; a stop settles every started call; outcomes stay aligned with their calls.
- **Adapters.** First-byte and idle limits, a stream that ends without a finish, an error event, a response of an unexpected shape: each becomes a failure with a reason, with the key scrubbed. The run's own deadline is told apart from a stop.
- **MCP.** Start, list and call each have a limit; a lost connection or a timeout becomes a failed call, or unknown for a side effect; cancellation is honoured.
- **After the run.** Later questions carry the answer's text and never its tool turns. A retry starts a new run and keeps the old answer and its steps. Retry or regenerate is offered for every terminal state of the last answer.
- **Desktop.** An item bound to the live answer shows the end before the terminal write lands. A language switch rebuilds the view only; runs go on.
- The input readers of the built-in tools (`Describe`, `TargetOf`, `ApprovalFor`), which the loop calls outside its catch, handle wrong-typed arguments themselves.

## Not looked at

- No real service and no Windows machine. P4-1 and the frequency of P4-3 need a real check.
- The Responses protocol on OpenAI's own service with a tool history and no tools (the same R8 request as P4-1); STATUS.md lists that service as not verified.
- Whether every service accepts two user turns in a row. The context sends that after an answer with no usable text (failed, or stopped before any text): `ConversationRules.SelectContext`, `Message.CountsAsContext`. This is P5's ground.
- Unfinished answers that arrive by restore, import or manual backup (P1, P2), and the session hand-over of restore and erase.
- `ExitCoordinator` beyond its stop wait; the write queue and `StorageHealth` beyond what the runner calls.
- Page fetching and HTML extraction beyond their time and size limits; `AddressGuard`; `TavilySearchProvider` beyond its timeout.
- `ConversationTitler`, `ConversationMarksService`, `LooseJson`, `ResourceContext` beyond how a failed digest ends the answer.
- The views (`.axaml`) and the composer.
- Tracked already and so left out: guards on the coordinator's events (EXC-4 in STATUS.md), summaries sent as system turns in the middle of a request (ai-client-8 in the low triage), a locked keychain during a key read.
