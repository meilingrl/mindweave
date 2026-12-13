# Evidence: a second hang, 2026-12-08

Seen while line B's readers were running. A full suite with timings (`scripts/test.sh timings`, 2 desktop shards, commit 905dfce, 0.8.25) ran on the development Mac while about 14 reading agents were also working; the load average was about 10 afterwards, so the machine was not quiet.

- Shard 0 was ended: no test finished for 300 s. `HUNG: Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Smoke (running for 301 s)`.
- Shard 1 passed, but took 1,022 s against an estimate of about 140 s.
- Core 970, Architecture 48 and Infrastructure 2,045 passed (51 skipped).

What it adds to puzzle SMOKE: the first hang was `WorkspacePerformanceTests.Smoke`; this one is another class's `Smoke` in the same `Performance` namespace. Two hangs, two classes, both a performance smoke test in a full suite under load. The readers did not have this.

The last lines of the shard's log:

```
    Mindweave.Desktop.Tests.ChartRenderingTests.Only_a_complete_mermaid_block_becomes_a_chart [FINISHED] Time: 0.0013735s
    Mindweave.Desktop.Tests.OnboardingTests.Skip_goes_straight_to_the_workspace_and_is_kept [STARTING]
    Mindweave.Desktop.Tests.OnboardingTests.Skip_goes_straight_to_the_workspace_and_is_kept [FINISHED] Time: 0.0806693s
    Mindweave.Desktop.Tests.LinkSuggestionsUiTests.Words_of_suggestions_whose_middles_meet_move_along_their_lines_instead_of_covering_each_other_or_a_note [STARTING]
    Mindweave.Desktop.Tests.LinkSuggestionsUiTests.Words_of_suggestions_whose_middles_meet_move_along_their_lines_instead_of_covering_each_other_or_a_note [FINISHED] Time: 0.7889128s
    Mindweave.Desktop.Tests.NavigationTests.Restart_restores_the_last_workspace_and_section_but_not_back_history [STARTING]
    Mindweave.Desktop.Tests.NavigationTests.Restart_restores_the_last_workspace_and_section_but_not_back_history [FINISHED] Time: 0.2001105s
    Mindweave.Desktop.Tests.PageRefreshTests.A_changed_cache_lifetime_is_kept_when_the_settings_page_is_shown_again [STARTING]
    Mindweave.Desktop.Tests.PageRefreshTests.A_changed_cache_lifetime_is_kept_when_the_settings_page_is_shown_again [FINISHED] Time: 1.0846177s
    Mindweave.Desktop.Tests.DuplicatePageDraftTests.Forgetting_a_page_shown_in_network_stays_in_network [STARTING]
    Mindweave.Desktop.Tests.DuplicatePageDraftTests.Forgetting_a_page_shown_in_network_stays_in_network [FINISHED] Time: 0.6791871s
    Mindweave.Desktop.Tests.InterfaceFontsTests.A_chinese_character_the_interface_font_lacks_comes_from_the_first_installed_chinese_face [STARTING]
    Mindweave.Desktop.Tests.InterfaceFontsTests.A_chinese_character_the_interface_font_lacks_comes_from_the_first_installed_chinese_face [FINISHED] Time: 0.0011495s
    Mindweave.Desktop.Tests.ConversationActionsTests.Clicking_the_floating_action_creates_the_branch_with_the_same_anchor_as_the_selection [STARTING]
    Mindweave.Desktop.Tests.InterfaceFontsTests.The_font_manager_is_given_the_chinese_faces_to_try_first [STARTING]
    Mindweave.Desktop.Tests.InterfaceFontsTests.The_font_manager_is_given_the_chinese_faces_to_try_first [FINISHED] Time: 0.0014145s
    Mindweave.Desktop.Tests.ConversationActionsTests.Clicking_the_floating_action_creates_the_branch_with_the_same_anchor_as_the_selection [FINISHED] Time: 0.5561877s
    Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Opening_a_very_long_conversation_stays_within_budget [STARTING]
    Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Opening_a_very_long_conversation_stays_within_budget [SKIP]
      Run through scripts/perf.sh.
    Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Opening_a_very_long_conversation_stays_within_budget [FINISHED] Time: 0.0009259s
    Mindweave.Desktop.Tests.RowMenuUiTests.New_branch_continues_the_conversation_from_its_end_and_opens_the_branch [STARTING]
    Mindweave.Desktop.Tests.RowMenuUiTests.New_branch_continues_the_conversation_from_its_end_and_opens_the_branch [FINISHED] Time: 0.9295054s
    Mindweave.Desktop.Tests.ChartRenderingTests.Copy_puts_the_text_on_the_clipboard_and_the_picture_is_drawn_at_twice_the_size [STARTING]
    Mindweave.Desktop.Tests.ChartRenderingTests.Copy_puts_the_text_on_the_clipboard_and_the_picture_is_drawn_at_twice_the_size [FINISHED] Time: 0.4480516s
    Mindweave.Desktop.Tests.OnboardingTests.Skip_through_the_real_controls [STARTING]
    Mindweave.Desktop.Tests.OnboardingTests.Skip_through_the_real_controls [FINISHED] Time: 0.2227496s
    Mindweave.Desktop.Tests.LinkSuggestionsUiTests.Accepting_with_an_edited_note_makes_a_confirmed_link_marked_in_the_details_the_list_view_and_the_summary_page [STARTING]
    Mindweave.Desktop.Tests.LinkSuggestionsUiTests.Accepting_with_an_edited_note_makes_a_confirmed_link_marked_in_the_details_the_list_view_and_the_summary_page [FINISHED] Time: 1.138625s
    Mindweave.Desktop.Tests.NavigationTests.First_run_asks_for_a_workspace_then_opens_new_exploration_over_its_home [STARTING]
    Mindweave.Desktop.Tests.NavigationTests.First_run_asks_for_a_workspace_then_opens_new_exploration_over_its_home [FINISHED] Time: 0.0701744s
    Mindweave.Desktop.Tests.PageRefreshTests.The_settings_page_shows_settings_changed_elsewhere_but_keeps_what_is_being_edited [STARTING]
    Mindweave.Desktop.Tests.PageRefreshTests.The_settings_page_shows_settings_changed_elsewhere_but_keeps_what_is_being_edited [FINISHED] Time: 1.3629419s
    Mindweave.Desktop.Tests.DuplicatePageDraftTests.Going_back_to_an_older_page_of_the_same_conversation_shows_the_draft_typed_on_the_newer_one [STARTING]
    Mindweave.Desktop.Tests.DuplicatePageDraftTests.Going_back_to_an_older_page_of_the_same_conversation_shows_the_draft_typed_on_the_newer_one [FINISHED] Time: 0.9611454s
    Mindweave.Desktop.Tests.ContextUiTests.While_older_turns_are_summarized_the_answer_says_so_then_thinks_then_streams [STARTING]
    Mindweave.Desktop.Tests.ContextUiTests.While_older_turns_are_summarized_the_answer_says_so_then_thinks_then_streams [FINISHED] Time: 0.8437479s
    Mindweave.Desktop.Tests.ConversationActionsTests.Stop_is_an_icon_with_its_name_and_tooltip [STARTING]
    Mindweave.Desktop.Tests.ConversationActionsTests.Stop_is_an_icon_with_its_name_and_tooltip [FINISHED] Time: 0.5023094s
    Mindweave.Desktop.Tests.Performance.AnswerRenderPerformanceTests.Smoke [STARTING]
```
