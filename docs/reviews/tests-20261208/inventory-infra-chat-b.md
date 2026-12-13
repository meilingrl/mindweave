# Inventory: Infrastructure.Tests/Chat, files N to Z

Reader's area: `tests/Mindweave.Infrastructure.Tests/Chat`, files whose names start with N to Z. Reading only; nothing was built or run.

## What was read

53 test files, each whole (OutputLimitTests to WorkspaceRenameTests). Also parts of `LiveAnswer.cs` and `AnswerRunner.cs`, the commit message of be558bf, and the three timing files.

## State of the area

The area is in good shape. Almost every test guards one stated rule, and many name the finding, decision or requirement section they came from. Theories are used where rows differ in outcome, not for count. The opt-in real-service files (Real*) cost nothing in a normal run. True redundancy is rare: two candidates below, about one second together. The seconds in this area come from slow setup (long conversations, filled workspaces), not from repeated tests; that belongs to the reader of slow tests. The real weight here is copied helpers, listed under "Also noticed".

Considered and kept, because each was not clearly redundant:

- `VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 10000)` (11.2 s). It sits between the 8,000 and 12,000 rows, but the owner's hand test failed at 8,000 to 10,000, so the row records a real failure.
- `WorkspaceDeleteFlowTests.A_storage_error_in_the_delete_keeps_the_backup_unless_the_disk_is_full`, rows 10 and 11 (2.1 s each). Both keep the backup, but D-050 names I/O error and corruption separately.
- `RecommendedNodeTests.Eleven_and_thirty_one_summaries_get_two_and_three_nodes`. It overlaps the tier theory, but it alone runs many summaries through the default reply.
- `ThinkingPhaseTests.Reasoning_after_text_has_arrived_does_not_change_the_phase`. The phase after text is not shown, but it guards the `!_turnText` condition in `LiveAnswer.AppendReasoning`.
- `WorkspaceNamePreparationTests.A_background_request_that_gives_no_names…`, both rows: a failed request and an unusable answer take different paths.

## Candidates

| Id | Tests | Kind | Reason | Survivor and the break | Seconds |
| --- | --- | --- | --- | --- | --- |
| infra-chat-b-1 | `RecommendationTests.Without_a_model_the_background_asks_nothing_and_asks_once_a_model_is_there` | duplicate | The same class already checks that the background sends nothing without a model and sends one request once a model is saved. | `RecommendationTests.Without_a_model_stored_recommendations_are_not_shown_and_the_background_never_seems_to_prepare` (request count stays at 2 without a model, becomes 3 after one is saved). Break: background preparation skips the model check. | 1.09 |
| infra-chat-b-2 | `ThinkingPhaseTests.A_reasoning_model_is_thinking_until_its_text_arrives` | duplicate | It asserts the internal `Phase`. The stage the UI reads is derived from it and is asserted for the same scenario elsewhere. | `ReasoningAndStatusTests.The_reasoning_streams_into_the_running_answer_and_is_gone_and_unstored_once_it_ends` (stage Thinking with empty text, then Complete with text). Break: `AppendReasoning` no longer moves to Thinking. Before removing, check that the survivor also covers `State == Streaming` while thinking. | 0.8 |

## Also noticed

- `ToolModel`, `Query`, `Material`, `PasteAsync`, `AskWithAttachmentAsync` are copied in RunEndingTests, RunFlowTests and RunLoopTests; `ToolModel` also in WebRunFlow, QuoteFlow, PreSearchAttachmentOnly, ReasoningAndStatus, RunLanguage, RealMcp.
- Four gated test tools do the same job: `RunFlowTests.GatedTool`, `RunLanguageTests.GatedTool`, `ReasoningAndStatusTests.HeldTool`, `RunLoopTests.CountingTool`.
- `RedSquare`, `YearTool` and `Recorder` are copied in RealChatCompletions, RealMessages and RealResponses. RealApiTests reports to `MINDWEAVE_REAL_API_REPORT`, the others to `MINDWEAVE_REAL_REPORT`.
- `RequestsForAsync`/`RecordsAsync` are copied in RequestTrace, ThinkingPhase, RunEnding and RealCache. `TextThenReasoningClient` is identical in ThinkingPhaseTests and ReasoningAndStatusTests.
- `DeleteSummaryAsync` is copied in RecommendedNodeTests and StartingRecommendationTests; `AdvanceAsync` in Recommendation, RecommendedNode and WorkspaceNamePreparation; `Fits`/`LongConversationAsync` in SummaryBudgetTests and VeryLongConversationTests.
- Two store wrappers refuse writes the same way: `ReadingStateTests.FailingStore` and `StorageRecoveryTests.RefusingReadingStore`. `UnexpectedFailureTests.RefuseOnce` is a third, public and declared between tests.
- Misleading name: `SummaryFlowTests.Adopting_a_candidate_with_a_new_title_renames_the_node_unless_named_by_hand` never checks the "named by hand" case.
- `WebRun.PreSearchQuery` is tested in two places: PreSearchReferringTests and the L9 rows of RunLoopTests.
- `WorkspaceSeed` (160 lines, used by other test files) lives at the end of WorkspaceDeleteFlowTests.cs; `EndlessLine` is a second top-level type in SseReaderTests.cs.
- UnexpectedFailureTests has grown past its name: it also holds output-limit, content-filter, subscriber-failure, exit and title-length tests.
