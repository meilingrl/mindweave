# P5: the model receives what the user thinks it receives

Reviewed at `0bb7a90` (0.9.0) by reading code and tests. Nothing was built or run. Every path below is read from code, on every platform; none is specific to Windows.

## The promise

The model receives what the user thinks it receives: branching, context, summaries, quotes, caching.

The question: where can this promise break?

## What I read

Whole files:

- `src/Mindweave.Core/Context/`: `ContextPlanner.cs`, `ContextBudget.cs`, `ResourceLayer.cs`, `ResourceMaterial.cs`, `IModelPhrases.cs`.
- `src/Mindweave.Core/Branches/`: `BranchContext.cs`, `BranchSource.cs`.
- `src/Mindweave.Core/Conversations/`: `ContentBlock.cs`, `ConversationRules.cs` (the context rules), `Message.cs`.
- `src/Mindweave.Application/Conversations/`: `ContextCompressor.cs`, `CachePoints.cs`, `AnswerPrompt.cs`, `RunPrompt.cs`, `RequestNote.cs`, `AnswerRunner.cs`, `AnswerRunner.Compose.cs`, `GenerationRequests.cs`, `ResourceContext.cs`, `ContextBudgets.cs`.
- `src/Mindweave.Application/Summaries/`: `BranchedSummary.cs`, `MatchingSummaries.cs`.

In large part (the paths that build a request):

- `ConversationService.cs` lines 215 to 600 and 820 to 1221 (start, ask, retry, take back, plan, run plan, web run).
- `AnswerRunner.Run.cs` lines 1 to 700 (the run loop and how a step's request is composed).
- `SummaryService.cs` lines 150 to 704, `TaskRunners.cs` (the summary task), `GenerationWork.cs` (`ContextInputs`).
- `Tools/WebRun.cs` (the queries), `Tools/SearchAttachmentsTool.cs` (its scope), `Runs/RunServices.cs` (the index of earlier material).
- `Infrastructure/Sqlite/SqliteBranchStore.cs` (create, continue, ancestor context), `SqliteConversationStore.TakeBackAsync`, `SqliteRecapStore.KeyPointsAsync`.
- `Infrastructure/Ai/MessagesClient.cs` (body and cache marks), and how `ChatCompletionsClient.cs` and `ResponsesClient.cs` place a system turn.
- `Desktop`: `Composer.cs` (send), `QuotePanelViewModel.cs` (send), `MessageItemViewModel.CanBranch`, the two callers of `ContinueInBranchAsync`.

Tests read for what they pin: `TakeBackFlowTests`, `SummaryWithBranchesFlowTests`, `PreSearchAttachmentOnlyTests`, the list of `Mindweave.Core.Tests`. Documents: `health-check-0.7.md` §2, §4, §5.3, §7; the 0.7 batch (`p5-model-input.md`, `README.md`); `docs/changes.md` for what was fixed since; requirements §6.2 (taking back), §10.9, §10.10.6, §10.10.7; D-061; `return-and-review.md` R8; `STATUS.md`; the requirements trace and its two verified-gap files.

A trail that led out of the list: taking a question back (0.8.0, D-061). It started in `BranchContext` and led to the tool scope, the 开 (On) search and the store.

## What I tried and found sound

- **The four findings of the 0.7 batch.** P5-1 (总结 reads the conversation whole while it fits; the output floor), P5-2 (an attachment-only question searches nothing), P5-3 (an answer that did not complete goes out marked as cut off; an attempt with no text leaves the one before it) and P5-4 (a current attachment is cut before older conversation is summarized; no summary that is not smaller) are in the code as `docs/changes.md` says. None is back.
- **Branch context.** An ancestor goes up to the answer the branch left from. The source answer and its question are required and never summarized. A branch from an older attempt sends that attempt. The first question of a branch carries the quoted passage, and its own quotes with notes after it.
- **Quotes with notes.** A question's quotes go first as one numbered section with each note; text inside cannot close the section; a note is the user's and is sent. The same text goes into history, into a context summary's input and into a 总结 of the conversation alone. A picture quote goes as an image or as its recognized text. The run's sources are numbered after the quotes.
- **The plan.** Nothing is cut silently: what does not fit is refused. A context summary is reused only for the same messages. A cut-off or empty context summary is never used. Joined runs are written from the messages, not from summaries. Older images are left out before any conversation is summarized, so a summarized message never claims an image it does not carry.
- **The stable start and cache points.** The system turn holds the answer instructions and the personal note; what belongs to one request goes last in the app's notes. A run keeps the note it sent where it stood, so the next step begins with the request before it. At most four marks. A mark can stand a few turns early when ancestors are partly summarized; that costs cache reads, not content.
- **The personal note.** It is read when the question is accepted and goes with every answer and summary request; one that cannot be read is left out of an answer.
- **Answers that build on recaps.** At most three matches; a recap gives its title and key points, marked as written by the app; the conversation's own chain is left out; a failed search leaves them out.
- **A 总结 of one conversation.** It reads questions with their quotes, attachments as their digests, and the latest attempt of each answer.

Weak leads, not written as findings because I could not name a failure that matters:

- A context summary is stored by its messages' IDs, not by the text it was written from. A 总结 of a branch plans the branch's first question without the quoted passage; a context summary written then can be reused later for a branch below it, where the same messages are planned with the passage. Both need a conversation past the budget and the same chunk boundaries.
- With tools on, the matches of §10.9 are dropped "before anything is compressed" only against the whole budget; the second plan, with room for the run, keeps them (`ConversationService.cs:940-947`, `:1004-1015`). They are a few lines.
- Recaps of archived conversations are searched too (`SqliteRecapStore.cs:185-190`). Requirements §10.10.7 says "recaps in the workspace".

## Not looked at

- Nothing was run. Each finding still needs its failing test.
- Whether a real service accepts a request that opens with an assistant turn (P5-1).
- How a selection becomes the quote and its anchor (`Desktop/Markdown/SourceAnchors.cs`); anchors on Windows are in STATUS.md.
- Titles, names, recaps' own input, recommendations, Extend.
- Import and manual backup, beyond a continuation's context.
- The second half of `AnswerRunner.Run.cs` (tool execution, approval), which is P4's.

## P5-1: A branch still sends the answer of a question that was taken back, without the question; a new branch from the end brings a taken-back answer back

**What the user does.** Two cases.

1. An answer is on the page: stopped with text, or complete and then regenerated, with the new attempt stopped or failed. The user selects a sentence in it and creates a branch, and perhaps asks there. Back in the parent, the last answer did not complete, so the pencil “撤回并编辑” is offered. The user takes the question back, edits it and sends it again. Later the user asks in the branch.
2. The user stops an answer that went wrong and takes its question back. Before sending anything new, the user chooses “新建分支” (a branch that continues from the end), and asks there.

**What goes wrong.**

1. Every later request of the branch holds the source answer and not the question it answered. The question's quotes and attachments go with it: the material is no longer sent. The answer now follows the answer before it, or opens the request when the question was the first one. Before the take-back the same branch sent the question, its attachments and the answer.
2. The new branch sends the text of the answer that was taken back, marked as cut off, as the last thing said in the parent. The page shows that turn folded as “已撤回的提问”. Requirements §6.2: "From then on they are not sent to the model as history".

Nothing on either page says so. In case 1 the branch can be weeks old and full of answers; one click in the parent changes what all its later questions send.

**The path.**

- `ConversationRules.CanTakeBack` (`src/Mindweave.Core/Conversations/ConversationRules.cs:66-72`) looks only at the last question and its last answer. `SqliteConversationStore.TakeBackAsync` (`src/Mindweave.Infrastructure/Sqlite/SqliteConversationStore.cs:194-236`) checks nothing about branches made from the turn.
- A branch may be made from any finished answer with text, an older attempt included (`BranchRules.CheckSource`, `src/Mindweave.Core/Branches/BranchSource.cs:72-86`; `MessageItemViewModel.CanBranch`, `src/Mindweave.Desktop/ViewModels/Conversations/MessageItemViewModel.cs:503`).
- The branch's ancestor segment is every message of the parent up to the source answer, taken-back ones included (`SqliteBranchStore.GetAncestorContextAsync`, `src/Mindweave.Infrastructure/Sqlite/SqliteBranchStore.cs:278-290`).
- `BranchContext.AddSegment` (`src/Mindweave.Core/Branches/BranchContext.cs:54-61`): `SelectContext` drops the whole taken-back turn (`ConversationRules.cs:33-37`, `:79-109`). Then `keepSource` puts the segment's last message back when it is an answer with text and was not selected. It puts back the answer alone.
- `ContextPlanner.Required` (`src/Mindweave.Core/Context/ContextPlanner.cs:300-311`) marks the source answer and "its question" as always sent; with the question gone, the item before the answer is the earlier answer, and nothing is added.
- The question's attachments are planned only for messages that are in the items (`ResourceLayer`, `src/Mindweave.Core/Context/ResourceLayer.cs:81-87`), so they leave too.
- Case 2: `SqliteBranchStore.ContinueAsync` (`SqliteBranchStore.cs:82-86`) takes the parent's last message by number as the source, whatever its turn; `keepSource` then sends it as above.
- No adapter reorders turns: Messages joins two assistant turns into one message (`src/Mindweave.Infrastructure/Ai/MessagesClient.cs:250-256`), and a request can open with an assistant turn.

`TakeBackFlowTests` has no branch in it. The requirements trace lists only that no test checks the branch entry stays readable (ch04-06-G4); what the branch sends is not there.

**How bad.** This is the branching promise itself: the planner's own rule is that the source answer goes with its question (`ContextPlanner.cs:63-68`). In case 1 the model loses the question and its material and nothing tells the user. In case 2 text the user withdrew is sent as context. Taking back is new (0.8.0) and is offered exactly on answers that stopped or failed, which are also answers a user may already have branched from.

## P5-2: A question taken back still feeds the tools and the 开 search of the questions after it

**What the user does.** Attaches a file and asks. It is the wrong file, or the wrong question, so the user stops the answer and takes the question back. The attachment returns to the input box; the user removes it, writes the question again and sends. Tools are on.

**What goes wrong.** Three things, from one cause: the context leaves the taken-back turn out, but what is built beside the context reads all stored messages.

1. The withdrawn attachment stays in the run's scope. “检索附件” (`search_attachments`) searches its text with every other attachment and can read any part of it, and the answer can cite it. The same holds for every later question, and for the tool results of the withdrawn attempts, which the app lists to the model as "Material found earlier in this conversation".
2. With web search “开” (On) and no title yet (a conversation gets its title only after a complete answer), a new question shorter than 30 characters, or one that points back, is searched together with "the previous question". That is the question just taken back. Up to 100 characters of the withdrawn question go to the search service, and the model gets the results as a search made with the user's question.
3. Addresses in the withdrawn question and its attachment stay readable without asking.

**The path.**

- `ConversationService.RunPlanAsync` (`src/Mindweave.Application/Conversations/ConversationService.cs:1124-1133`) collects the scope's resources from `inputs.Ancestors` and `inputs.Own` over `segment.Messages`: every `AttachmentBlock` with text and every `ToolResultBlock`. `inputs.Own` is the whole history (`AskAsync`, `:449`; `PlanAsync`, `:921`). `ConversationRules.Standing` is applied only inside `SelectContext`.
- `SearchAttachmentsTool` searches and reads `scope.Resources` (`src/Mindweave.Application/Tools/SearchAttachmentsTool.cs:63-68`, `:106-110`, `:149`).
- `RunServices.EarlierMaterialAsync` (`src/Mindweave.Application/Runs/RunServices.cs:75-111`) lists the tool results in scope; `AnswerRunner.RunAsync` sends the list with the first request (`AnswerRunner.Run.cs:94-101`).
- `ConversationService.WebRunAsync` (`ConversationService.cs:1190-1192`): `questions` are all user messages of `inputs.Own`, and `previous` is `questions[^2]`. `WebRun.PreSearchQuery` (`src/Mindweave.Application/Tools/WebRun.cs:78-93`) puts it before a short question when there is no title. `AnswerRunner.RunAsync` searches with it (`AnswerRunner.Run.cs:107-113`).
- The allowed addresses: `ConversationService.cs:1170-1186`, over the same unfiltered messages.
- The take-back keeps the attachment block on the folded question (`SqliteConversationStore.cs:207-231`), so the resource stays.

No test asks a second question with tools after a take-back with an attachment.

**How bad.** Requirements §6.2 says a question taken back is not sent to the model. Here the model can still read all of its attachment on its own choice, and a search service can receive its words. It needs tools on, and for the search the switch at 开 and a short next question. The first case is the plain one: a wrong file taken back is the reason the feature exists.

## P5-3: A summary with branches reads a branch's questions as typed words only

**What the user does.** Works in branches the way quoting invites: quotes one or two passages, writes what is wanted in the notes, and sends with little or no typed text; or attaches a file to a question in a branch. Then chooses “连同全部分支一起总结” on the root.

**What goes wrong.** The conversation itself is read with its quotes, notes and attachment digests. Its branches are not:

- A branch question's quotes and their notes are left out. The notes are the user's own words.
- A question that is only quotes or only an attachment is left out whole. Its answer then stands after the answer before it, with no question.
- An attachment of a branch question is not named at all.
- The passage a branch left from is cut to 200 characters; a selection may be 4,000.

The version still records each branch as covered up to its last message, and the page says 含 N 个分支. The design says each branch goes with "the passage it left from, then its questions and answers" and requirements §10.10.6 says "in full".

**The path.**

- `BranchedSummary.Render` (`src/Mindweave.Application/Summaries/BranchedSummary.cs:120-123`) writes each message as `message.Text`. `Message.Text` is `ContentBlocks.TypedTextOf` (`src/Mindweave.Core/Conversations/Message.cs:72`): text blocks only.
- `BranchedSummary.Covered` (`BranchedSummary.cs:44-47`) keeps a message only when `m.Text.Trim().Length > 0`, so a question without typed words is dropped. A question may be its quotes or attachments alone (`ConversationService.CheckAsync`, `ConversationService.cs:841-845`).
- `QuoteLength = 200` (`BranchedSummary.cs:38`, used at `:99`).
- The conversation's own messages go through `BranchContext.Assemble` and `ContentBlocks.ContextTextOf` (`SummaryService.cs:597-598`; `ContentBlock.cs:214-227`, `:270-276`), which write the quote section, and through `WithAttachmentNotesAsync` (`SummaryService.cs:566-584`), which writes the digests.
- The coverage is recorded from `ToSeq` (`BranchedSummary.Coverage`, `BranchedSummary.cs:82-87`).

`SummaryWithBranchesFlowTests` has no branch question with a quote or an attachment.

**How bad.** The summary is what the user keeps. A summary of the whole exploration that misses what the branch questions were about reads as complete and is not. It needs quotes or attachments in a branch, which 0.8.0 made an ordinary way to ask. Nothing is lost from the conversations; the fix is in what one request reads.
