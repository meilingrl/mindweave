# Slow tests outside Desktop, 2026-12-08

Scope: the Infrastructure classes over 20 s and every non-desktop test over the 3 s budget of `docs/design/testing.md`, from `timings.md`, `class-times.csv` and `slow-tests.csv` (commit 905dfce). Core and Architecture have nothing over budget (0.5 s and 7.8 s in all).

Method: reading only. Nothing was run, so nothing here is measured beyond the three timing files. Each "where the time goes" is worked out from the test, its harness and the product code it calls. Each saving is an estimate.

Two facts about the numbers:

- The seconds are summed test times of a parallel run. Infrastructure classes run side by side, so 1,277 s summed is far less on the wall. A saving of 30 s here is not 30 s of waiting.
- The numbers hold on the development Mac. CI runners differ.

## What the timings say before any single test

Three figures explain most of the list.

1. **A harness costs about 0.6 to 0.8 s, whatever the test does.** Classes whose tests do almost nothing after `ChatHarness.StartAsync` still average that: `ModelConnectionsTests` 0.75 s per test, `ReadingStateTests` 0.84 s, `ModelCapabilitiesTests` 0.86 s. The source has 772 calls of `ChatHarness.StartAsync` in Infrastructure tests.
2. **One question answered through the real pipeline costs about 0.15 s.** `SummaryBudgetTests` takes 3.95 s for 20 turns and 4.5 s for 24; `VeryLongConversationTests` takes about 10 s for 60.
3. **No large fixed wait was found in the shared helpers.** `WaitForAnswerAsync`, `UntilAsync` and `SettleAsync` poll every 10 or 20 ms and return when the state is reached. Their deadlines scale through `TestWaits`.

So the slow classes are slow for two reasons: setup that is built again in every test, and real waits in a few single tests. The table follows from that.

## Proposals, ordered by expected saving

"Seeded folder" in the table means one mechanism, described once below the table.

| Class or test | Seconds | Where the time goes | Proposal | What it must not lose | Expected saving |
| --- | --- | --- | --- | --- | --- |
| `ManualBackup.ManualBackupJoinFlowTests` (one theory, 40 seeds) | 129.7 | Per seed: two harnesses, 5 to 12 real answers each with a title wait, 5 packages written and read back, 8 package reads with plans and imports. About 3.2 s a seed, all of it real work. Nothing waits idle. The cost is the number of seeds. | Owner's decision: run about 12 seeds instead of 40. The join rule itself is `ConversationJoin` in Core, and `Core.Tests.ConversationJoinTests` already runs it over 400 seeds in two theories. The store calls that same function (`SqliteManualBackupImportStore`, `ManualBackupImportRules`). What only this test shows is that the stores and the package carry the result: rows renumbered, branch ranges, summary coverage, a second exchange changing nothing. Pick the seeds by what they draw, not the first twelve. If the owner prefers all 40, the class stays as it is; no other change helps much. | Each kind of turn (retry, question in the empty branch, new branch, adopted summary, plain question) on each side, through real stores. A retry and a summary in one case. Both directions of the exchange. The second exchange. | About 90 |
| `Chat.ConversationDeleteFlowTests` (17) and `Chat.WorkspaceDeleteFlowTests` (15), plus the other users of `WorkspaceSeed.FillAsync` (`Faults.TransactionKillTests` 3 calls, `WorkspaceArchivedCountTests` 2, `WorkspaceRenameTests` 1) | 36.1 + 28.4 | `WorkspaceSeed.FillAsync` is called 33 times. Each call runs 4 answers, 3 summaries and 4 `SettleAsync` waits: about 1.5 s. Tests with one fill take 2.0 s, tests with two take 3.2 to 3.7 s. The delete itself is quick. | Seeded folder: build the filled workspace once, copy it for each test. A test that needs a second tree or a second workspace still calls `FillAsync` for that one. | The seed stays built by the real services, so it holds every kind of row a real workspace has. That is the point of "no row left behind". Each test still deletes in its own database. | 35 to 40 |
| `Chat.VeryLongConversationTests` (5 rows) | 52.6 | Each row writes the same 60-turn conversation through the pipeline, about 9 s, then does the measured step in 1 to 2 s. The conversation is identical in all five rows. | Seeded folder: write the 60 turns once, copy the folder for each row, then set the capacity and run the step. A live harness cannot be shared: each row stores context summaries for its own capacity, and the next row would find them. | The conversation is written by the pipeline on the default capacity, as in the owner's hand test. All five rows stay, the 10,000 row included (`inventory-infra-chat-b.md` gives its reason). | About 35 |
| `ManualBackup.ManualBackupImportFlowTests` (11) | 57.2 | `MakeAsync` runs in 9 of 11 tests: about 8 answers, 3 summaries, a web run, and a third harness only to make one shared conversation. About 3.5 s of each 5 to 7 s test. The package of the made folder is also saved again in each test. | Seeded folder for the made folder, and its first package saved once and treated as read-only. Tests that change a package copy it first; `An_original_that_does_not_match_its_hash_arrives_as_missing` rewrites it in place today and would need the copy. | Folder A stays a live harness of the test's own in the tests that go on in it (later backup, what differs, the two held imports). The received conversation stays received. The byte-for-byte document comparison stays. | About 25 |
| `Chat.LinkSuggestionTests` (18) | 30.9 | `FourAsync` is called 12 times: four conversations answered, settled and summarized, about 1.3 s each time. | Seeded folder with the four summaries. Lowest priority of the four; do it only once the mechanism exists. | The four summaries keep their names, bodies and order by age (oldest first), which the tests name. | About 12 |
| `RunEval.RunEvalTests` (35) | 39.8 | About 35 scripted scenario runs at about 1.1 s, one fresh harness each. Eight of them repeat a run the theory already made: the report test reruns 3, the side-by-side test 3 of the current edition, the summary test 1, the branch test 1. | Keep results of scripted runs by scenario and edition in a class fixture, and let the report tests read them. Safe: a scripted run is fixed by its script, each run has its own folder, and the results are records nobody changes. Not safe for runs with a changed scenario (`with { … }`); those keep running. `inventory-infra-features.md` candidates 3 and 4 remove two of the eight another way; take one route, not both. | Every scenario still runs once against the scripted model. The input-token difference between editions stays computed from real runs. | About 8 |
| `Platform.WindowsSelectionTests.An_application_that_gives_nothing_is_nothing_given` | 6.0 | A real wait. The test's `Reader` helper sets `FirstReadWait` to 2 s. Three of the five cases (`NoFocus`, `NoTextPattern`, `Empty`) are first readings that give nothing, so each waits the full 2 s on a `Stopwatch`. | Let `Reader` take the first-read wait, and pass a few milliseconds in this test. The 2 s stays the default for the tests that need a second reading to arrive in time. | The five cases and their outcome. `An_application_seen_for_the_first_time_is_asked_again_for_a_moment_and_later_once` keeps the long wait; it is the test of asking again. | About 5.9 |
| `Chat.WorkspaceNameSuggestionTests.The_input_is_bounded_and_prefers_the_most_recent_root_conversations` | 5.35 | 24 conversations started through the pipeline, each waited for, settled and renamed. The rule under test is what the suggester reads: 25 titles, 20 sent, newest first. | Write the 24 roots through the store with their titles and explicit times, the way `PerfSeed` writes turns. Explicit times also make "most recent" exact instead of clock order. | More than `WorkspaceNamePrompt.MaxConversations` roots, the title lengths that reach the character bound, the branch that is newest and still not sent. | About 4 |
| `SqliteDatabaseTests.A_database_locked_by_another_program_is_reported_in_use_not_damaged` | 4.24 | A real-clock deadline in the product. `SqliteDatabase.OpenCore` retries a busy open for `TransientOpenWindow`, 3 s, on `Environment.TickCount64`. The test's 100 ms `BusyTimeout` does not shorten it. | Make the window a value of `SqliteDatabaseOptions`, next to `BusyTimeout`, and pass about 300 ms here. This touches product code, so it is a change of its own. | The app keeps 3 s. The test still goes through the retry loop and ends as `InUse`, not `Unreadable`. | About 3 |

Sum, if all are taken: about 220 s of summed time, of which 90 s is the owner's decision on seeds.

### The seeded folder

Four rows above ask for the same thing, so it should be one helper, not four.

- **What it is.** A seed is built once per test run in its own data folder, by the real services, and its harness is disposed. Each test copies that folder and starts its harness on the copy. `ChatHarness.StartAsync(directory:)` already opens an existing folder; 37 calls use it for restart tests.
- **What makes it safe.** The folder is closed before it is copied: `DisposeAsync` drains the writes and empties the log, so the database is one whole file. Every test gets its own copy, so no test sees another's writes. Identities are the same in every copy, which is harmless across separate databases. Originals are files under the same folder and are copied with it.
- **What it must handle.**
  - The key store is in memory and per harness. The copy's harness has no key until the model is saved again.
  - `StartAsync` adds a workspace named 测试 on every start. A copy needs a start that adds none and takes the seed's workspace, or tests that count or order workspaces change meaning.
  - Rows carry the time the seed was built, earlier than the test's own rows. A test that depends on "just now" must write that row itself.
  - Nothing in memory is carried: drafts not yet saved, running tasks. The seed must be settled before it is closed.
  - A seed that fails to build fails every test that uses it, with one message. That is acceptable, but the message must name the seed.
- **What it costs.** The seed's flow runs once instead of 33 times. These tests are not there to exercise that flow; `ConversationFlowTests`, `SummaryFlowTests` and `BranchFlowTests` are.
- **When not to use it.** Setup that differs per test, or that one test alone needs. Then nothing is shared and the helper only hides the setup.

## One thing to measure first

The harness itself is the largest cost in the project and no timing file splits it. Before or beside the proposals above, time `ChatHarness.StartAsync` and `DisposeAsync` once (a `Stopwatch` summed in a static, printed at the end of one class). The candidates, from reading:

- `BuildServices` builds the whole app wiring with `ValidateOnBuild` and `ValidateScopes` for every harness.
- `SqliteDatabase.CreateNew` runs every migration from version 0 for every harness, then renames and reopens the file.
- The write connection uses `synchronous = FULL` and `checkpoint_fullfsync = ON`. On macOS the checkpoint at close waits for the drive (`F_FULLFSYNC`), once per harness, while ten classes do the same.
- `StartAsync` then writes a workspace and saves a model, three or four more commits.

No proposal is made here, on purpose. Which part costs is not known, and two of the candidates are product durability settings that tests should not bend without a reason. If the measurement shows the migrations or the wiring check dominate, a new database copied from one migrated once, or a wiring check done once per run, would cut every harness test. That would be worth more than everything in the table. It is a guess until measured.

## Leave alone

Slow for a stated reason, or slow only because the rule needs the work.

- **`ErasingTests.A_reader_holding_the_log_fails_the_rewrite_within_seconds_and_nothing_changes` (6.64 s).** A real lock wait: the rewrite tries the checkpoint 20 times with short waits, "about six seconds in all" in the product's own comment. The bound is the rule.
- **`Chat.RunEndingTests`, the three tests cut off at the run duration (3.9 s each).** The run duration is a real `Stopwatch` and a real cancellation in `AnswerRunner`; `ManualTime` cannot reach it without a product seam. The 3 s leaves a tool step time to finish before the limit on a slow runner. Shortening it trades 6 s for an intermittent failure.
- **`Chat.ChatCompletionsClientTests`, `Keep_alive_comments_keep_a_silent_stream_alive` and `Reasoning_keeps_a_long_thinking_stream_alive` (3.4 s each).** A stream paced 200 ms for 3.2 s against a 2 s idle limit. The comment gives the reason for the ratio: 250 ms against 1 s stalled on a Windows runner (2026-11-21).
- **`Chat.McpRunFlowTests` (24.8 s, 22 tests) and `A_call_that_hangs_times_out_and_the_server_stays_usable` (3.99 s).** A real child process per test, and a real 3 s call timeout. Both are reasons `testing.md` names.
- **`Tools.McpServerTests`, the two start-limit tests (2.7 and 2.8 s).** Real child processes and real start limits. Under budget.
- **`Faults.TransactionKillTests` and `Faults.BusyWriterTests`.** Exempt from the budget: killed processes and real busy waits. `TransactionKillTests` gains from the seeded folder without being changed in kind.
- **`SqliteDatabaseTests` as a class (32.9 s, 32 tests).** About 1 s a test of real opens, upgrades with verified backups, and restores. The two rotation tests (4.95 and 4.87 s) run seven real upgrade rounds, because five backups are kept and the test must pass that number. `inventory-infra-root.md` candidate 1 removes one of the two as a duplicate; nothing more is proposed.
- **`Chat.SummaryBudgetTests`, the long-conversation tests (4.5, 3.95, 2.75 s).** 20 to 24 turns through the pipeline at about 0.15 s. The three setups differ in length, so nothing is shared. One of them asserts that writing on the default model stored no context summary, which only a pipeline-written conversation can show.
- **`Recaps.RecapTests.A_recap_asked_for_does_not_count_against_the_limit_per_day` (3.16 s).** Ten recaps written on request, because the limit per day is ten. The work is the rule.
- **`ManualBackup.ManualBackupFlowTests.The_package_holds_the_ticked_workspaces_in_full_and_nothing_that_stays_home` (3.22 s), `Share.ShareContentFlowTests.The_file_holds_what_was_said_and_nothing_that_stays_home` (3.58 s), `Resources.RestoreKeepsOriginalsReproTests.An_in_app_restore_leaves_the_originals_its_before_restore_backup_names` (3.84 s).** Each builds one rich folder for one test and checks the whole result. Nothing repeats, so nothing can be shared.
- **`Chat.RunLoopTests`, `RunFlowTests`, `WebRunFlowTests`, `MeaningSearch.MeaningSearchTests`, `Import.ImportFlowTests`, `Chat.WorkspaceNamePreparationTests`, `ContextCompressionTests`, `SummaryFlowTests` (21 to 28 s each).** Over 20 s only by their number of tests: 0.9 to 1.6 s a test, one harness and a few answers each, no test over budget. `WorkspaceNamePreparationTests` and the recommendation tests already run their 30 s wait on `ManualTime` (`ChatHarness.PreparationTime`). They get faster only if the harness does.
- **`RunEval.RunEvalTests`, the theory over every scenario.** One run per scenario is the point: it keeps each script and its checks alive.
