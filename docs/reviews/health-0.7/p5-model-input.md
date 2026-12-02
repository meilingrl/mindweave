# P5: the model receives what the user thinks it receives

Reviewed at `health-0.7-audited` (0.6.53) by reading code and tests. Nothing was built or run.

## P5-1: A summary of a longer conversation is written from context summaries of its earlier parts, and nothing says so

**What the user does.** Explores for a while, then presses 总结 (Summarize). The model's context capacity is not filled in (the default), or is a small one read from a local server.

**What goes wrong.** Three things, from one cause: the summary request reserves 16,384 tokens for its output, and that reserve comes out of the input space.

1. With the default capacity of 32,000 the input space is 32,000 − 16,384 − 3,200 = 12,416 estimated tokens, about 12,000 Chinese characters with the prompt taken off. An answer in the same conversation has 24,704. So a conversation of ten to fifteen full answers is already too long for its summary while the context ring still shows about half. The planner then replaces the oldest chunks, 4,000 tokens or a little more each, by context summaries of at most 600 characters (400 words in English), until the rest fits. A conversation of 20,000 tokens reaches the summary model as about three such digests and roughly its last quarter in full.
2. The digests are written with the `compression` prompt, which says "It is not a summary for a reader" and asks for a few points each of background facts, the user's rules, open questions and references. The explanations in the answers are what it leaves out. They are written by the model for background work when one is set, while Settings says "Summaries use the current model" (`UiText.Connections.cs:115`).
3. Nothing tells the user. An answer sent this way carries the note 较早的对话已压缩为摘要发送; a summary version only says 覆盖到第 N 条消息, as if the model had read all N.

And on a model with a declared capacity of 18,204 or less, the input space is zero: every 总结 is refused with 会话太长，压缩较早内容后也超出模型容量, even for a two-message conversation. 0.6.53 fixed this refusal for answers only.

**The path.**
- `SummaryService.SummarizeAsync` (`src/Mindweave.Application/Summaries/SummaryService.cs:191`): `active with { MaxOutputTokens = SummaryOutputTokens }` (16,384), then `BudgetForAsync(model)` (line 206) and the plan in `budget.Available` minus the prompt (line 207). No plan: `TooLongForModel` (lines 208-211).
- `ContextBudget.For` (`src/Mindweave.Core/Context/ContextBudget.cs:188-197`): capacity 32,000 when none is declared; the reserve is `model.MaxOutputTokens` when set ("A limit the user sets is kept as it is", but here the app set it); `AvailableTokens` is capacity − reserve − margin, never below zero (line 166).
- `SummaryService.PlanAsync` (lines 480-488) plans with `ContextPlanner.Plan`; only the request line is required, so chunks are summarized from the oldest on (`ContextPlanner.cs:119-131`).
- `TaskRunners.RunSummaryAsync` (`src/Mindweave.Application/Conversations/TaskRunners.cs:101-106`) writes the missing context summaries (`ContextCompressor.SummarizeAsync`, prompt `compression`, sent to `task.Background` through `GenerationRequests.BackgroundOfAsync`) and puts them in place of the messages.
- The summaries used are recorded for the task (`RecordCompressedInputAsync`), but only answers are read back: `SqliteContextSummaryStore.CompressedAnswersAsync` filters `kind = 'answer'` (`SqliteContextSummaryStore.cs:81-84`), and the only note is on a message (`ConversationView.axaml:354`).
- The ring uses the answer's budget (`ConversationService.ContextUsageAsync`, line 252).

That a summary reuses compression when over budget is decided (`docs/history/design/s4-summaries.md` line 21). How early that is, that it is silent, and the refusal on a small model are not in any document I found. No test summarizes a conversation that needs compression, and none expects `TooLongForModel`.

**How bad.** The summary is the thing the user keeps and builds the network from. For any conversation past about 12,000 characters, on default settings, most of it is a summary of digests made for another purpose, and it looks the same as one made from the whole text. Filling in the real capacity (64,000 or more) moves the line out but does not remove it.

**Reproduced and read.** Reproduced by a failing test: [repro/P5-1.md](repro/P5-1.md). The session read the path against the code at `health-0.7-audited` and it holds: `SummaryService.cs:191` asks for `SummaryOutputTokens` (16,384) of output, and the plan at `:206-211` fits the input into what the budget leaves after that reserve, or refuses.

## P5-2: A question that is only an attachment, with web search 开, searches the web with the opening of the attachment

**What the user does.** Starts a new exploration with web search set to 开 (On). Attaches a file, or pastes a long text (which becomes a 粘贴的文字 attachment), types nothing, and sends.

**What goes wrong.** The app's own search before the first request has no question to search with. It falls back to the whole text of the question turn. By then that turn holds the attachment's material. The first 400 characters go to the search service as the query: the `<attachment name="…" type="…" form="whole">` tag, the material header, and about 300 characters of the document's opening. The user's private text leaves for a third party that the user never pointed at it. The model then gets the results of that meaningless search as "the app has already searched the web with this question".

**The path.**
- `ConversationService.WebRunAsync` (`src/Mindweave.Application/Conversations/ConversationService.cs:1069-1073`) builds `PreSearch` with `WebRun.PreSearchQuery(question, title, quote, previous)`. For an empty question it joins title or previous question, and the quote (`src/Mindweave.Application/Tools/WebRun.cs:78-93`). A new root conversation has no title, no previous question and no quote, so the result is the empty string. (`StartAsync` calls `RunPlanAsync` before the conversation is stored, so the title read returns nothing.)
- `AnswerRunner.RunAsync` (`src/Mindweave.Application/Conversations/AnswerRunner.Run.cs:123`): `web.PreSearch is { Length: > 0 } terms ? terms : string.IsNullOrWhiteSpace(web.Question) ? turns[question].Content : web.Question`. Both are empty, so the query is `turns[question].Content`.
- `turns` are the prepared turns (`AnswerRunner.cs:124-125`). `ContextCompressor.Turn` (`ContextCompressor.cs:150-153`) writes a question with attachments as `materials + "\n\n" + text`, and `ResourceMaterial.Whole` (`src/Mindweave.Core/Context/ResourceMaterial.cs:17-22`) writes the material as the tagged section with the whole text.
- Line 124 cuts it to `WebSearchTool.MaxQuery` (400) and line 126 runs `web_search` with it; `WebSearchTool.ExecuteAsync` (`src/Mindweave.Application/Tools/WebTools.cs:122`) hands it to the provider.
- A question with no text always has attachments (`ConversationService.CheckAsync`, line 770), so this fallback never sees anything else.

The same happens on a retry of such a question, and on a second attachment-only question asked before the conversation has a title.

**How bad.** The promise breaks in both directions: text the user did not send as a search leaves the app, and the model answers with search results the user's question never asked for. It needs 开 and an empty question together, so it is not the common case; pasting a long text and sending it as it is, is. No test asks an attachment-only question with 开 (`WebRunFlowTests`, `RunLoopTests`).

**Reproduced and read.** Reproduced by a failing test: [repro/P5-2.md](repro/P5-2.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `AnswerRunner.Run.cs:123`: when the typed question is empty, the query falls back to the question turn's content, which holds the attachment's text.

## P5-3: An answer that failed or was interrupted with text on screen is not sent with the next question; after a failed regenerate, neither is the complete answer before it

**What the user does.** Two cases.
- An answer stops half way: the network drops, the service closes the stream, or the app ends before it could stop the answer. The text that came is kept and shown, with 失败 or 已中断 under it. The user reads it and asks the next question instead of pressing retry.
- The user regenerates a complete answer. The new attempt fails, or is stopped, before any text arrives. The user asks the next question.

**What goes wrong.** The request for the next question holds the earlier question and no answer to it. The model has not seen the text the user is looking at, so "explain the second step" has nothing to refer to. In the second case the complete first answer is still on the page, only dimmed, and it is not sent either.

**The path.**
- `Message.CountsAsContext` (`src/Mindweave.Core/Conversations/Message.cs:71-73`): an answer counts only when it is `Complete`, or `Stopped` with text. `Failed` and `Interrupted` never count, whatever text they kept.
- `ConversationRules.SelectContext` (`src/Mindweave.Core/Conversations/ConversationRules.cs:25-55`) keeps, for each question, the latest attempt and only when it counts. An older attempt is never taken in its place.
- `ConversationService.AskAsync` (`ConversationService.cs:427-444`) plans from that selection through `BranchContext.Assemble` (`src/Mindweave.Core/Branches/BranchContext.cs:55`).
- The page: a failed answer shows its text and a status line (`UiText.AnswerState`, `src/Mindweave.Desktop/Text/UiText.Conversation.cs:209-218`); a replaced attempt is drawn at 0.55 opacity (`ConversationView.axaml:242`). Nothing says which of them the model gets.

The app does not treat such text the same way elsewhere:
- An answer the user stopped, and one the service cut off at its output limit (stored as `Stopped`), are sent.
- A branch made from a failed answer with text does send it (`BranchContext.cs:56-60`, "the branch is about it").
- A share shows "the latest attempt that ended with any text", and after a retry that failed without text "the attempt before it is shared, rather than the question without an answer" (`docs/design/sharing.md` line 285). The reader of a shared page sees an answer the model was never given.

The rule itself is intended: `ConversationRulesTests` fixes both cases (`Context_takes_each_question_and_only_its_latest_usable_attempt`, `A_failed_latest_attempt_is_not_replaced_by_an_older_successful_one`). What is missing is that the user can tell.

**How bad.** Nothing is lost and retry is one click away. But this is the plainest case of the promise: text is on the page, in the conversation, and the model answers as if it were not there, with no sign. A dropped connection late in a long answer is an ordinary event.

**Reproduced and read.** Reproduced by a failing test: [repro/P5-3.md](repro/P5-3.md). The session read the path against the code at `health-0.7-audited` and it holds: `Message.CountsAsContext` leaves out failed and interrupted answers whatever text they hold.

## P5-4: A current attachment larger than the budget turns the whole earlier conversation into summaries first, even a short one

**What the user does.** Talks for a few turns, then attaches a document longer than the model can take (with the default capacity and tools on, more than about 18,000 Chinese characters or 18 pages of English) and asks about it in the light of what was said.

**What goes wrong.** The planner works in a fixed order: older attachments to digests, then older conversation to summaries, then the current attachment to digest and parts. Each step runs "while the request still does not fit". When the current attachment alone is over the budget, steps one and two can never make it fit, so they run to the end: every older attachment longer than its digest becomes its digest, every older image is left out, and every chunk of the conversation, the latest exchange included, becomes a context summary. Only then is the attachment cut, and its parts then fill all the room that is left.

A chunk is replaced without asking whether that saves anything. A 550-token exchange is replaced by a summary counted at 800 tokens and more, and written by one more model request. For three short turns before the attachment, the model gets a 600-character digest of them in place of the turns. The digest is counted larger than the turns were, so the attachment gets less room too.

**The path.**
- `ContextPlanner.Plan` (`src/Mindweave.Core/Context/ContextPlanner.cs:115-137`): `ReduceOlder`, then the loop over all chunks (lines 121-131) with `if (total <= budget) break` as its only exit, then `ReduceCurrent`.
- `SummaryTokens` for a summary not written yet is its framing plus `UnknownSummaryTokens` = 800 (lines 74, 181-182); the loop adds it and subtracts the chunk whatever their sizes.
- `ResourceLayer.ReduceCurrent` and `Grow` (`src/Mindweave.Core/Context/ResourceLayer.cs:119-161`, `241-260`) give the attachment `budget − rest`, so nothing goes back to the conversation.
- `ContextCompressor.PrepareAsync` (`ContextCompressor.cs:83-97`) then writes each missing summary with its own request before the answer starts.

The order is the one architecture §15.4 gives. It does not say what happens when only step 3 can help. `ResourceLayerTests` covers an over-large attachment only as the first question, and older attachments only with a short current one. Row requirements-6 of the 2026-11-12 batch (the planner may summarize the latest exchange first; low, never verified, 待决定 in the low triage) is the same weakness seen without attachments.

**How bad.** The answer carries both notes (较早的对话已压缩为摘要发送, and the attachment note), so the user is told that something was shortened. What the user is not told is that it was avoidable: the conversation would have fitted. The cost is one answer made from digests of the last few turns, and a wait for one summary request per chunk.

**Reproduced and read.** Reproduced by a failing test: [repro/P5-4.md](repro/P5-4.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: `ContextPlanner.cs:119-131` summarizes chunks while the total is over the budget, and only after that loop reduces the current attachment, so the older conversation is summarized first.

## Found sound

- **Branch context.** A branch sends each ancestor only up to the answer it left from, with the quoted passage on its first question, and the source answer with its question is never summarized (`BranchRules.RangesForChild`, `SqliteBranchStore.CreateAsync` and `GetAncestorContextAsync`, `BranchContext.AddSegment`, `ContextPlanner.Required`). Regenerating in the parent later changes nothing in an existing branch; a branch from an earlier attempt sends that attempt.
- **The plan.** Nothing is cut silently: what does not fit is refused. A context summary is reused only for the same messages (the key hashes their IDs), and one that came back cut off or empty is never used.
- **Attachments.** The material sent is the text the planner counted. The note under an answer follows the plan that was sent, after it was made again with real digest sizes. An older image is either sent or replaced by a line that says so. The tools reach only the resources of the frozen chain.
- **Order and cache points.** The request stands in the stated order; at most four marks, none on an empty block. The three adapters carry every turn of a request.
- **Summary coverage.** What a summary covers and what it was sent are both fixed when the request is accepted.
- **The composer.** It sends the text and the attachment chips on screen, the switch's position, and the saved current model.

Left out because decided or tracked: a branch follows the line after a manual backup joins it (owner, 2026-11-27, sharing-backup.md); context summaries sent as system turns in the middle of a request (row ai-client-8, low triage). One detail is newer than that row: the Messages adapter puts such a summary after the text of the user turn that follows it (`MessagesClient.cs:268-272`), so in a branch it can stand after the current question.

## Not looked at

- Nothing was run. Every path above is from reading; each finding still needs its failing test.
- Whether real services accept these request shapes, and estimates against real billing.
- Import and manual backup, beyond how they set a branch's context (P2).
- Third-party tools and what goes to their servers (P3). The run loop's limits and endings, except where they build the request (P4).
- How a selection becomes the quote (`Desktop/Markdown/SourceAnchors.cs`): only the hand-over was read.
- Titles, names, recommendations and link suggestions: only the title request was read.
- The context ring's figures were read, not checked against a request.
- A lead outside P5, not followed: the images of a tool result are stored as resources that no message block refers to (`RunServices.cs:31-45`), and the clean-up at start deletes resources with no block and no draft (`SqliteResourceStore.cs:286-293`, `StartupCoordinator.cs:133`).
