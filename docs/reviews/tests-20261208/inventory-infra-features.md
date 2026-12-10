# Test inventory: Infrastructure feature folders

Date: 2026-12-09. Area: `tests/Mindweave.Infrastructure.Tests`, folders Share, Import, ManualBackup, Export, Diagnostics,
Languages, MeaningSearch, Recaps, Tools, Platform, RunEval, Performance.

## What was read

The area has 76 files and 15,239 lines. 65 files were read whole: every file that holds tests the normal pass runs.
Two opt-in measurement files were skimmed (`Performance/HealthRowMeasurements.cs`, `Performance/QueryPlanAudit.cs`).
The nine RunEval support files (`Eval*.cs`, no tests) were not read. Product code was read where a candidate needed it:
`Share/SharePage.cs` and `Sqlite/SqliteConversationStore.cs` (`RequireOwn`). Nothing was run.

## State of the area

The area is in good shape. Most tests name a rule and assert it directly, and the pure rules (readers, address guard,
HTML text, passages, shortcuts, login items) cost almost nothing. The time sits in a few flow classes that pay a full
harness, real answers and a saved package per test: `ManualBackupJoinFlowTests` (129.7 s, 40 seeds),
`ManualBackupImportFlowTests` (57.2 s, about 5 s of setup per test) and `RunEvalTests` (39.8 s). Those are slow, not
redundant, and are not listed here. True duplicates are few. They come from two sources: a structure-only class and its
content twin asserting the same thing, and diagnosis tests left behind after a fix. Seven candidates follow; nothing
else in the area met the bar.

## Candidates

Seconds come from `slow-tests.csv`. Tests under one second are not in that file; their figure is the class average.

| Id | Tests | Kind | Reason | Survivor and the break | Seconds |
| --- | --- | --- | --- | --- | --- |
| infra-features-1 | `ManualBackupImportFlowTests.The_same_backup_again_changes_nothing` | merge-into-one | It pays the same setup as the first test of the class: `MakeAsync`, save, import into an empty folder. Its checks (empty plan, 3 already here, `NothingNew`, state unchanged) fit right after that first import, before the test goes on. | Survivor: `ManualBackupImportFlowTests.A_backup_imported_into_an_empty_folder_holds_everything_it_held`, with the second import added. `ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing` also fails. Break: a second import of the same package writes rows. | 5.57 |
| infra-features-2 | `ManualBackupParentCitationReproTests.Control_the_same_backup_without_the_citation_is_imported` | duplicate | A control left from the diagnosis: a backup with a tool result and no citation imports. The main import test already imports a branch with tool runs. | Survivor: `ManualBackupImportFlowTests.A_backup_imported_into_an_empty_folder_holds_everything_it_held`. Break: import refuses a branch whose answer holds a tool result. | 2.62 |
| infra-features-3 | `RunEvalTests.The_previous_edition_runs_without_the_answer_instructions_and_with_run_instructions_3` | merge-into-one | The side-by-side test already runs three scenarios in both editions and already asserts that the current edition sends more input. Only the two system-prompt checks are new; they need the recording harness factory, which can serve the side-by-side test. | Survivor: `RunEvalTests.The_side_by_side_report_has_both_editions_their_costs_and_times_and_the_hints`, with the system-prompt checks added. Break: `EvalEdition.Previous` runs with the current answer instructions. | 1.92 |
| infra-features-4 | `RunEvalTests.The_summary_scenario_measures_the_summary_with_its_gist_and_terms` | merge-into-one | It runs `summary-jumps`, which the theory runs once and the side-by-side test runs twice. Its checks (title, check names, "2 个术语", one request, no tool call) fit on the current-edition result the side-by-side test already holds. | Survivor: `RunEvalTests.The_side_by_side_report_has_both_editions_their_costs_and_times_and_the_hints`, with those checks on `current[2]`. Break: a summary scenario measures the answer, not the summary, or loses a check. | 1.51 |
| infra-features-5 | `MeaningSearchTests.The_statistics_count_the_requests_under_search_by_meaning` | merge-into-one | Same setup as the build test: a summary, an embedding model, one build. The build test already counts the embedding rows of `ai_request`; the statistics check is one more assert there. | Survivor: `MeaningSearchTests.Building_indexes_summaries_and_attachments_once_each_and_records_every_request`, with the statistics check added. Break: embedding requests are not counted under `UsagePurpose.MeaningSearch`. | 1.05 |
| infra-features-6 | `ShareFlowTests.A_conversation_without_a_title_has_no_name_neither_its_quote_nor_its_first_question` | duplicate | Same setup and the same assert (every name is null) as the content twin, which also checks that both conversations are in the file. | Survivor: `ShareContentFlowTests.A_conversation_without_a_title_goes_by_its_quote_or_first_question_only_with_content`. The pure layer: `ExchangeContentTests.A_structure_only_share_of_the_same_source_has_neither_content_nor_the_apps_fallback_names`. Break: `ShareService.ReadAsync` fills a name from the quote or the first question. | 0.9 |
| infra-features-7 | `ImportFlowTests.No_message_can_be_stored_in_a_received_conversation` | duplicate | One guard, `SqliteConversationStore.RequireOwn`, refuses the question. The content class asks the same store call and also covers the retry. | Survivor: `ImportContentFlowTests.A_received_conversation_refuses_a_question_and_a_retry_at_the_store_and_a_retry_in_the_service`. Break: `AppendQuestionAsync` no longer calls `RequireOwn`. | 0.9 |

Total: about 14.5 s. No test in this area repeats a storage rule in Desktop, and none was found stale.

## Also noticed

- `ShareService` construction (`Shares(h)`) is copied in seven files; `SummarizeAsync` in five; the row dump `StateAsync` and the backup `SaveAsync` in three each.
- `ImportFlowTests.Until` duplicates `ChatHarness.UntilAsync`.
- `ImportFlowTests.Summarizing_the_users_branch_of_a_received_conversation_has_no_quoted_background` asserts only that a summary appears; nothing checks the background.
- `ReproP22Tests` and `ManualBackupParentCitationReproTests` are named after findings, not rules. The P22 `Control_…` test holds real assertions and deserves a rule name.
- `WindowsSelectionTests.An_application_that_gives_nothing_is_nothing_given` takes 6.0 s because the helper sets `FirstReadWait` to 2 s; three of its cases wait it out. A wait of 50 ms would test the same rule.
- `RecapRealCheckTests` and `HealthRowMeasurements` are one-off opt-in measurements; they guard no rule.
- `FailureDetailsTests.A_completed_answer_records_the_status_request_id_and_the_usage_sent_after_the_finish` is not about failures.
- The `LanguageTests` collection definition sits at the bottom of `BilingualTests.cs`.
- The first three `MeaningSearchTests` are model-settings rules; the `Local` constant and the add-embedding-model helper are copied in three files.
- `MedianAsync` is copied in all three Performance test classes.
