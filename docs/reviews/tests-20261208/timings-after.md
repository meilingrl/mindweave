# Timings after the harness closes its windows, 2026-12-09

Commit 63adbf8 on `task/test-tuning`, the development Mac, 2 desktop shards, run alone. Same counts as before: 4,661 results, 225 not executed. The one failure was `DocsRulesTests.Every_review_batch_is_in_the_reviews_index`, for this batch's missing row in the index; the row is added in this commit and the architecture tests pass (48).

| | Before ([timings.md](timings.md)) | After |
| --- | --- | --- |
| Desktop tests, summed | 2,499.8 s | 387.3 s |
| Desktop shard 0 | 968 s | 89 s |
| Desktop shard 1 | 1,578 s | 288 s |
| `CutOffPagesTests` | 1,211.7 s | 55.6 s |
| Infrastructure, summed | 1,276.8 s | 1,243.7 s |

The two shards were uneven in this run because they were still balanced on the old times; the per-class timings are refreshed in this commit.

```
4661 results: Failed 1, NotExecuted 225, Passed 4435

Time per project (summed; projects and parallel classes overlap in wall time):
  Architecture            48 tests      7.3 s
  Core                   970 tests      0.4 s
  Desktop               1547 tests    387.3 s
  Infrastructure        2096 tests   1243.7 s

Slowest 15 classes:
     97.4 s   40  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests
     56.2 s   11  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests
     55.6 s   66  Mindweave.Desktop.Tests.CutOffPagesTests
     52.1 s    5  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests
     38.1 s   18  Mindweave.Infrastructure.Tests.Chat.LinkSuggestionTests
     34.7 s   17  Mindweave.Infrastructure.Tests.Chat.ConversationDeleteFlowTests
     33.4 s   35  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests
     32.8 s   33  Mindweave.Infrastructure.Tests.SqliteDatabaseTests
     28.4 s   15  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests
     24.8 s   19  Mindweave.Infrastructure.Tests.Import.ImportContentFlowTests
     24.6 s   22  Mindweave.Infrastructure.Tests.Chat.McpRunFlowTests
     24.2 s   23  Mindweave.Infrastructure.Tests.Chat.RunFlowTests
     22.6 s   24  Mindweave.Infrastructure.Tests.Import.ImportFlowTests
     21.8 s   24  Mindweave.Infrastructure.Tests.Chat.WebRunFlowTests
     21.6 s   13  Mindweave.Infrastructure.Tests.Chat.ContextCompressionTests

Slowest 15 tests:
   10.62 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 10000)
   10.53 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 8000)
   10.38 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_can_be_continued_on_a_small_window(capacity: 12000)
   10.29 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_can_be_continued_on_a_small_window(capacity: 8000)
   10.25 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 12000)
    7.23 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_later_backup_adds_only_what_is_new
    6.90 s  Mindweave.Infrastructure.Tests.ErasingTests.A_reader_holding_the_log_fails_the_rewrite_within_seconds_and_nothing_changes
    6.85 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 33)
    6.71 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 12)
    6.61 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 4)
    6.43 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.An_answer_being_written_where_messages_would_arrive_holds_the_import
    6.37 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 14)
    6.22 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 26)
    6.22 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_summary_being_written_where_the_line_would_be_joined_holds_the_import
    6.12 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 29)

Over the 3 s budget (Faults and Performance exempt): 58
    6.07 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 8)
    6.00 s  Mindweave.Infrastructure.Tests.Platform.WindowsSelectionTests.An_application_that_gives_nothing_is_nothing_given
    5.96 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 19)
    5.74 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 16)
    5.65 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 36)
    5.63 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 9)
    5.52 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.What_differs_keeps_this_devices_value
    5.50 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_backup_imported_into_an_empty_folder_holds_everything_it_held
    5.49 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 18)
    5.42 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceNameSuggestionTests.The_input_is_bounded_and_prefers_the_most_recent_root_conversations
    5.41 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 13)
    5.38 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 11)
    5.27 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.The_same_backup_again_changes_nothing
    5.15 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_damaged_package_another_file_and_a_newer_format_are_refused
    5.03 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.Backups_made_before_a_workspace_delete_are_never_rotated_out_and_never_push_upgrade_backups_out
    5.03 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.An_original_that_does_not_match_its_hash_arrives_as_missing
    4.91 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_conversation_deleted_here_comes_back
    4.74 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.Only_the_newest_migration_backups_are_kept
    4.50 s  Mindweave.Infrastructure.Tests.Import.ImportContentFlowTests.A_share_arrives_as_it_was_said_and_a_newer_one_adds_only_what_is_new
    4.34 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.A_database_locked_by_another_program_is_reported_in_use_not_damaged
    4.33 s  Mindweave.Infrastructure.Tests.Chat.SummaryBudgetTests.A_conversation_too_long_for_the_summary_is_read_partly_from_context_summaries_and_the_version_says_so
    3.99 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.A_round_cut_off_at_the_run_duration_before_it_wrote_anything_still_goes_to_the_last_request
    3.96 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.An_answering_round_cut_off_at_the_run_duration_leaves_one_answer_not_a_broken_one_and_then_another
    3.92 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.A_slow_first_request_cut_off_at_the_run_duration_is_one_incomplete_answer
    3.89 s  Mindweave.Infrastructure.Tests.Chat.McpRunFlowTests.A_call_that_hangs_times_out_and_the_server_stays_usable
    3.82 s  Mindweave.Infrastructure.Tests.Chat.ConversationDeleteFlowTests.Deleting_a_conversation_with_branches_and_summaries_removes_every_row_of_the_scope_and_nothing_else
    3.81 s  Mindweave.Infrastructure.Tests.Resources.RestoreKeepsOriginalsReproTests.An_in_app_restore_leaves_the_originals_its_before_restore_backup_names
    3.76 s  Mindweave.Infrastructure.Tests.Chat.SummaryBudgetTests.A_conversation_too_long_even_compressed_refuses_the_summary_before_anything_is_sent
    3.65 s  Mindweave.Infrastructure.Tests.Share.ShareContentFlowTests.The_file_holds_what_was_said_and_nothing_that_stays_home
    3.58 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 38)
    3.52 s  Mindweave.Desktop.Tests.SpatialLayoutTests.Growing_one_conversation_at_a_time_never_overlaps_and_leaves_unchanged_explorations_in_place
    3.45 s  Mindweave.Infrastructure.Tests.Chat.ChatCompletionsClientTests.Keep_alive_comments_keep_a_silent_stream_alive
    3.44 s  Mindweave.Infrastructure.Tests.Chat.ChatCompletionsClientTests.Reasoning_keeps_a_long_thinking_stream_alive
    3.41 s  Mindweave.Infrastructure.Tests.Chat.LinkSuggestionTests.A_new_request_replaces_the_pending_ones_only_once_it_stored_some_and_says_so_quietly_when_none_is_new
    3.40 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests.Deleting_a_workspace_removes_every_row_of_it_and_leaves_every_other_row_as_it_was
    3.40 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests.Deleting_a_workspace_announces_each_of_its_conversations_as_deleted
    3.39 s  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests.The_side_by_side_report_has_both_editions_their_costs_and_times_and_the_hints
    3.37 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceArchivedCountTests.Archived_counts_archived_conversations_and_the_branches_hidden_under_them
    3.33 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupFlowTests.The_package_holds_the_ticked_workspaces_in_full_and_nothing_that_stays_home
    3.25 s  Mindweave.Desktop.Tests.SidebarKeyboardTests.Tab_walks_every_row_of_a_long_sidebar_and_back
    3.18 s  Mindweave.Infrastructure.Tests.Recaps.RecapTests.A_recap_asked_for_does_not_count_against_the_limit_per_day
    3.07 s  Mindweave.Infrastructure.Tests.Chat.SummaryBudgetTests.A_conversation_that_an_answer_still_sends_whole_is_summarized_from_its_whole_text
    3.04 s  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests.A_branch_scenario_branches_from_a_passage_of_the_answer_it_got_and_catches_a_restated_parent
test-shards: recorded 188 classes in /Users/meilingluo/Developer/Projects/mindweave.worktrees/test-tuning/tests/Mindweave.Desktop.Tests/shard-timings.json
```
