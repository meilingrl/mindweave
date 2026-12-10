# Timings of the full suite, 2026-12-08

Commit 905dfce (0.8.25), the development Mac, 2 desktop shards, run alone (load average 3 to 4 from other applications). `scripts/test.sh timings`: 4,661 results, 4,436 passed, 225 not executed, 0 failed. The desktop shards took 968 s and 1,578 s. The first inventory for tuning the suite; the per-class timings for sharding were refreshed in the same commit.

```
4661 results: NotExecuted 225, Passed 4436

Time per project (summed; projects and parallel classes overlap in wall time):
  Architecture            48 tests      7.8 s
  Core                   970 tests      0.5 s
  Desktop               1547 tests   2499.8 s
  Infrastructure        2096 tests   1276.8 s

Slowest 15 classes:
   1211.7 s   66  Mindweave.Desktop.Tests.CutOffPagesTests
    640.9 s   21  Mindweave.Desktop.Tests.LanguageSwitchTests
    129.7 s   40  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests
     74.4 s    8  Mindweave.Desktop.Tests.LanguageChoiceUiTests
     72.2 s    7  Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests
     57.2 s   11  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests
     52.6 s    5  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests
     39.8 s   35  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests
     36.1 s   17  Mindweave.Infrastructure.Tests.Chat.ConversationDeleteFlowTests
     32.9 s   33  Mindweave.Infrastructure.Tests.SqliteDatabaseTests
     30.9 s   18  Mindweave.Infrastructure.Tests.Chat.LinkSuggestionTests
     30.3 s    8  Mindweave.Desktop.Tests.ChartRenderingTests
     28.4 s   15  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests
     27.9 s   32  Mindweave.Infrastructure.Tests.Chat.RunLoopTests
     24.8 s   22  Mindweave.Infrastructure.Tests.Chat.McpRunFlowTests

Slowest 15 tests:
   97.57 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Failed_rebuild_keeps_the_old_view_language_and_choice
   85.59 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: en-14px)
   80.91 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: en-24px)
   72.19 s  Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Smoke
   68.05 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Every_visible_text_is_English_after_switch
   67.00 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: zh-24px)
   61.96 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: zh-24px)
   55.38 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_draft_reading_position_and_settings_subpage
   44.89 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: zh-24px)
   43.24 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_leaves_root_handler_counts_unchanged
   42.43 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: en-24px)
   41.68 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: en-24px)
   41.14 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Failed_detach_shows_the_old_view_again
   35.61 s  Mindweave.Desktop.Tests.CutOffPagesTests.Onboarding(language: zh-24px)
   33.98 s  Mindweave.Desktop.Tests.CutOffPagesTests.Settings(language: en-24px)

Over the 3 s budget (Faults and Performance exempt): 158
   97.57 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Failed_rebuild_keeps_the_old_view_language_and_choice
   85.59 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: en-14px)
   80.91 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: en-24px)
   68.05 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Every_visible_text_is_English_after_switch
   67.00 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: zh-24px)
   61.96 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: zh-24px)
   55.38 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_draft_reading_position_and_settings_subpage
   44.89 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: zh-24px)
   43.24 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_leaves_root_handler_counts_unchanged
   42.43 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: en-24px)
   41.68 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: en-24px)
   41.14 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Failed_detach_shows_the_old_view_again
   35.61 s  Mindweave.Desktop.Tests.CutOffPagesTests.Onboarding(language: zh-24px)
   33.98 s  Mindweave.Desktop.Tests.CutOffPagesTests.Settings(language: en-24px)
   32.88 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: zh-14px)
   32.57 s  Mindweave.Desktop.Tests.CutOffPagesTests.Settings(language: zh-24px)
   28.29 s  Mindweave.Desktop.Tests.ChartRenderingTests.A_larger_text_size_lays_the_chart_out_again_with_larger_text
   27.03 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Elapsed_time_continues_across_a_switch
   26.04 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_a_pending_approval
   25.65 s  Mindweave.Desktop.Tests.CutOffPagesTests.Statistics(language: en-24px)
   25.62 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_leaves_no_handler_of_the_network_page_behind
   24.59 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_network_viewport
   23.32 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: en-14px)
   23.17 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_source_and_tool(language: zh-14px)
   22.93 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Waiting_switch_gives_up_after_a_while
   22.79 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_starts_no_recommendation_request
   22.76 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Waiting_switch_says_so_then_switches
   22.75 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_carries_a_protocol_chosen_alone
   22.62 s  Mindweave.Desktop.Tests.CutOffPagesTests.Menus_and_tips(language: zh-24px)
   22.31 s  Mindweave.Desktop.Tests.CutOffPagesTests.Statistics(language: zh-24px)
   22.03 s  Mindweave.Desktop.Tests.CutOffPagesTests.Onboarding(language: zh-14px)
   21.87 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.Two_quick_choices_end_in_the_last
   21.67 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_carries_unsaved_model_form_input
   21.62 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_summary_generation_running
   21.17 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_tool_server(language: en-24px)
   21.05 s  Mindweave.Desktop.Tests.CutOffPagesTests.Menus_and_tips(language: en-24px)
   20.31 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_waits_for_a_send_and_shows_the_started_conversation
   20.04 s  Mindweave.Desktop.Tests.CutOffPagesTests.Workspaces_and_archived(language: zh-14px)
   19.96 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_summary_edit_mode_and_unsaved_text
   19.82 s  Mindweave.Desktop.Tests.CutOffPagesTests.Summary(language: en-24px)
   19.42 s  Mindweave.Desktop.Tests.CutOffPagesTests.Summary(language: zh-24px)
   19.18 s  Mindweave.Desktop.Tests.CutOffPagesTests.Storage(language: en-24px)
   18.93 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_a_streaming_answer
   18.91 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_the_web_search_choice
   18.46 s  Mindweave.Desktop.Tests.LanguageSwitchTests.Switch_keeps_the_network_view_viewport_and_selection
   17.99 s  Mindweave.Desktop.Tests.CutOffPagesTests.Onboarding(language: en-14px)
   17.75 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_tool_server(language: zh-24px)
   17.27 s  Mindweave.Desktop.Tests.CutOffPagesTests.Settings(language: zh-14px)
   17.25 s  Mindweave.Desktop.Tests.CutOffPagesTests.Storage(language: zh-24px)
   16.96 s  Mindweave.Desktop.Tests.CutOffPagesTests.New_conversation(language: zh-24px)
   16.92 s  Mindweave.Desktop.Tests.CutOffPagesTests.New_conversation(language: en-24px)
   16.65 s  Mindweave.Desktop.Tests.CutOffPagesTests.Share(language: en-14px)
   15.39 s  Mindweave.Desktop.Tests.CutOffPagesTests.Settings(language: en-14px)
   15.11 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_workspace_and_titles(language: en-24px)
   14.62 s  Mindweave.Desktop.Tests.CutOffPagesTests.Network(language: en-24px)
   13.43 s  Mindweave.Desktop.Tests.CutOffPagesTests.Import(language: en-24px)
   13.03 s  Mindweave.Desktop.Tests.QuotingSettingsUiTests.A_permission_not_allowed_says_where_to_allow_it_once
   12.54 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_workspace_and_titles(language: zh-24px)
   11.51 s  Mindweave.Desktop.Tests.SpatialLayoutTests.Same_input_same_output
   11.37 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.Write_failure_switches_with_a_notice
   11.29 s  Mindweave.Desktop.Tests.SummaryNetworkPageTests.Nothing_offers_to_arrange_or_save_and_the_legend_explains_the_marks(theme: \"Dark\")
   11.22 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 10000)
   10.79 s  Mindweave.Desktop.Tests.CutOffPagesTests.Network(language: zh-24px)
   10.67 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_can_be_continued_on_a_small_window(capacity: 8000)
   10.67 s  Mindweave.Desktop.Tests.CutOffPagesTests.Statistics(language: en-14px)
   10.63 s  Mindweave.Desktop.Tests.CutOffPagesTests.Menus_and_tips(language: en-14px)
   10.63 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_can_be_continued_on_a_small_window(capacity: 12000)
   10.62 s  Mindweave.Desktop.Tests.UpgradeUiTests.Data_a_restore_replaced_is_restored_from_the_storage_page_like_a_backup
   10.61 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.A_choice_made_during_a_write_is_written_after_it
   10.57 s  Mindweave.Desktop.Tests.CutOffPagesTests.Statistics(language: zh-14px)
   10.30 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 8000)
   10.29 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.Onboarding_choice_keeps_the_keyboard_focus
   10.17 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.Choosing_in_settings_switches_and_saves
   10.09 s  Mindweave.Desktop.Tests.CutOffPagesTests.Import(language: zh-24px)
    9.81 s  Mindweave.Infrastructure.Tests.Chat.VeryLongConversationTests.A_conversation_of_60000_tokens_is_summarized_on_a_small_window(capacity: 12000)
    9.67 s  Mindweave.Desktop.Tests.CutOffPagesTests.Menus_and_tips(language: zh-14px)
    9.64 s  Mindweave.Desktop.Tests.LanguageChoiceUiTests.Choosing_on_onboarding_rebuilds_the_first_step
    9.33 s  Mindweave.Desktop.Tests.CutOffPagesTests.Summary(language: en-14px)
    9.27 s  Mindweave.Desktop.Tests.CutOffPagesTests.Summary(language: zh-14px)
    9.17 s  Mindweave.Desktop.Tests.WorkspaceNameSuggestionUiTests.While_storage_is_paused_nothing_is_sent_and_it_is_said
    8.47 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_tool_server(language: zh-14px)
    8.41 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_tool_server(language: en-14px)
    8.33 s  Mindweave.Desktop.Tests.CutOffPagesTests.Storage(language: en-14px)
    8.10 s  Mindweave.Desktop.Tests.WebSearchUiTests.An_answer_with_sources_shows_its_citations_as_links_and_a_list_that_opens_the_passage(theme: \"Dark\")
    8.04 s  Mindweave.Desktop.Tests.BackupRestoreUiTests.Restoring_brings_back_the_backups_data_keeps_the_current_data_as_a_backup_and_says_so
    7.78 s  Mindweave.Desktop.Tests.CutOffPagesTests.Storage(language: zh-14px)
    7.77 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_workspace_and_titles(language: en-14px)
    7.59 s  Mindweave.Desktop.Tests.CutOffPagesTests.New_conversation(language: en-14px)
    7.56 s  Mindweave.Desktop.Tests.CutOffPagesTests.New_conversation(language: zh-14px)
    7.48 s  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests.The_side_by_side_report_has_both_editions_their_costs_and_times_and_the_hints
    7.08 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_recommended_question(language: en-24px)
    6.92 s  Mindweave.Desktop.Tests.CutOffPagesTests.Conversation(language: en-24px)
    6.91 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_later_backup_adds_only_what_is_new
    6.85 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_recommended_question(language: zh-24px)
    6.71 s  Mindweave.Desktop.Tests.CutOffPagesTests.Conversation(language: zh-24px)
    6.64 s  Mindweave.Infrastructure.Tests.ErasingTests.A_reader_holding_the_log_fails_the_rewrite_within_seconds_and_nothing_changes
    6.54 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 27)
    6.41 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_summary_being_written_where_the_line_would_be_joined_holds_the_import
    6.37 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 4)
    6.32 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 12)
    6.28 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 35)
    6.26 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 33)
    6.19 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.An_answer_being_written_where_messages_would_arrive_holds_the_import
    6.19 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 36)
    6.16 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 11)
    6.16 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 19)
    6.10 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 14)
    6.10 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 9)
    6.05 s  Mindweave.Desktop.Tests.CutOffPagesTests.Onboarding(language: en-24px)
    6.02 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 8)
    6.01 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 26)
    6.00 s  Mindweave.Infrastructure.Tests.Platform.WindowsSelectionTests.An_application_that_gives_nothing_is_nothing_given
    5.94 s  Mindweave.Desktop.Tests.SidebarKeyboardTests.Tab_walks_every_row_of_a_long_sidebar_and_back
    5.92 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 13)
    5.89 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 31)
    5.81 s  Mindweave.Desktop.Tests.CutOffPagesTests.Import(language: zh-14px)
    5.66 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.What_differs_keeps_this_devices_value
    5.60 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_backup_imported_into_an_empty_folder_holds_everything_it_held
    5.58 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 38)
    5.57 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.The_same_backup_again_changes_nothing
    5.53 s  Mindweave.Desktop.Tests.SpatialLayoutTests.Growing_one_conversation_at_a_time_never_overlaps_and_leaves_unchanged_explorations_in_place
    5.52 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 16)
    5.48 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 29)
    5.45 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_conversation_deleted_here_comes_back
    5.42 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 18)
    5.36 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.A_damaged_package_another_file_and_a_newer_format_are_refused
    5.35 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceNameSuggestionTests.The_input_is_bounded_and_prefers_the_most_recent_root_conversations
    5.33 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 22)
    4.99 s  Mindweave.Desktop.Tests.CutOffPagesTests.Longest_workspace_and_titles(language: zh-14px)
    4.96 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupImportFlowTests.An_original_that_does_not_match_its_hash_arrives_as_missing
    4.95 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.Only_the_newest_migration_backups_are_kept
    4.87 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.Backups_made_before_a_workspace_delete_are_never_rotated_out_and_never_push_upgrade_backups_out
    4.76 s  Mindweave.Desktop.Tests.BackupRestoreUiTests.A_restore_that_fails_while_swapping_reopens_the_current_data_and_says_so
    4.50 s  Mindweave.Infrastructure.Tests.Chat.SummaryBudgetTests.A_conversation_too_long_for_the_summary_is_read_partly_from_context_summaries_and_the_version_says_so
    4.35 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 20)
    4.24 s  Mindweave.Infrastructure.Tests.SqliteDatabaseTests.A_database_locked_by_another_program_is_reported_in_use_not_damaged
    4.12 s  Mindweave.Desktop.Tests.ProgressiveOpenTests.A_reading_position_in_the_middle_stays_put_while_the_answers_above_render
    3.99 s  Mindweave.Infrastructure.Tests.Chat.McpRunFlowTests.A_call_that_hangs_times_out_and_the_server_stays_usable
    3.98 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.A_slow_first_request_cut_off_at_the_run_duration_is_one_incomplete_answer
    3.95 s  Mindweave.Infrastructure.Tests.Chat.SummaryBudgetTests.A_conversation_too_long_even_compressed_refuses_the_summary_before_anything_is_sent
    3.93 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.A_round_cut_off_at_the_run_duration_before_it_wrote_anything_still_goes_to_the_last_request
    3.91 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupJoinFlowTests.Two_folders_that_went_on_alike_reach_one_line_and_a_second_exchange_changes_nothing(seed: 39)
    3.90 s  Mindweave.Infrastructure.Tests.Chat.RunEndingTests.An_answering_round_cut_off_at_the_run_duration_leaves_one_answer_not_a_broken_one_and_then_another
    3.84 s  Mindweave.Infrastructure.Tests.Resources.RestoreKeepsOriginalsReproTests.An_in_app_restore_leaves_the_originals_its_before_restore_backup_names
    3.67 s  Mindweave.Infrastructure.Tests.Chat.ConversationDeleteFlowTests.Deleting_a_conversation_with_branches_and_summaries_removes_every_row_of_the_scope_and_nothing_else
    3.59 s  Mindweave.Infrastructure.Tests.RunEval.RunEvalTests.A_branch_scenario_branches_from_a_passage_of_the_answer_it_got_and_catches_a_restated_parent
    3.58 s  Mindweave.Infrastructure.Tests.Share.ShareContentFlowTests.The_file_holds_what_was_said_and_nothing_that_stays_home
    3.42 s  Mindweave.Infrastructure.Tests.Chat.ChatCompletionsClientTests.Keep_alive_comments_keep_a_silent_stream_alive
    3.41 s  Mindweave.Infrastructure.Tests.Chat.ChatCompletionsClientTests.Reasoning_keeps_a_long_thinking_stream_alive
    3.39 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceArchivedCountTests.Archived_counts_archived_conversations_and_the_branches_hidden_under_them
    3.32 s  Mindweave.Infrastructure.Tests.Chat.ConversationDeleteFlowTests.A_selection_of_a_parent_and_its_child_is_the_parent_scope_once
    3.22 s  Mindweave.Infrastructure.Tests.ManualBackup.ManualBackupFlowTests.The_package_holds_the_ticked_workspaces_in_full_and_nothing_that_stays_home
    3.20 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests.Deleting_a_workspace_removes_every_row_of_it_and_leaves_every_other_row_as_it_was
    3.17 s  Mindweave.Desktop.Tests.SummaryLinksUiTests.The_summary_page_links_through_its_picker_lists_its_links_quietly_and_opens_the_other_summary
    3.16 s  Mindweave.Infrastructure.Tests.Recaps.RecapTests.A_recap_asked_for_does_not_count_against_the_limit_per_day
    3.12 s  Mindweave.Desktop.Tests.CutOffPagesTests.Network(language: zh-14px)
    3.04 s  Mindweave.Infrastructure.Tests.Chat.WorkspaceDeleteFlowTests.Deleting_a_workspace_announces_each_of_its_conversations_as_deleted
    3.03 s  Mindweave.Desktop.Tests.SummaryLinksUiTests.A_double_click_in_pick_mode_links_once_and_keeps_the_note_editor_instead_of_opening_the_summary
test-shards: recorded 188 classes in /Users/meilingluo/Developer/Projects/mindweave.worktrees/test-tuning/tests/Mindweave.Desktop.Tests/shard-timings.json
```
