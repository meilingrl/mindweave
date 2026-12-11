# P9: return and review

Audited commit: `0bb7a90` (version 0.9.0). Reading only: nothing was built, run or tested. Every claim about Windows is read from code; nothing here depends on the platform.

## The promise

What the app tells the user about their past conversations is true: recaps and key points, what a summary covers, later-content marks, Extend, the marks on dots.

The one question: where can this promise break?

## What was read

Whole files:

- `src/Mindweave.Application/Recaps/` (all four files), `Storage/IRecapStore.cs`, `Infrastructure/Sqlite/SqliteRecapStore.cs`.
- `src/Mindweave.Application/Summaries/`: `SummaryService.cs`, `BranchedSummary.cs`, `ISummaries.cs`, `MatchingSummaries.cs`; `Core/Summaries/Summary.cs`, `SummaryRules.cs`; `Infrastructure/Sqlite/SqliteSummaryStore.cs`.
- `src/Mindweave.Application/Recommendations/`: `RecommendationService.Extend.cs`, `RecommendationService.Nodes.cs`, `ExtendPrompt.cs`, `Recommendation.cs`; `Infrastructure/Sqlite/SqliteRecommendationStore.cs`.
- `src/Mindweave.Application/SummaryNetwork/` (`SummaryNetworkService.cs`, `ConversationWeights.cs`), `Storage/ISummaryNetworkStore.cs`, `Infrastructure/Sqlite/SqliteSummaryNetworkStore.cs`.
- `src/Mindweave.Application/SummaryLinks/`: `SummaryLinkService.cs`, `SummaryLink.cs`, `LinkSuggestionService.cs` (without its doc comments).
- `src/Mindweave.Desktop/ViewModels/Pages/`: `SummaryViewModel.cs`, `SummaryNetworkHomeViewModel.Recaps.cs`, `SummaryNetworkHomeViewModel.Extend.cs`; `ViewModels/Conversations/ConversationSummaryPanel.cs`; `Text/UiText.Summaries.cs`, `Text/UiText.Recaps.cs`; `SummaryNetwork/SummaryNetworkLayout.cs`.
- `src/Mindweave.Core/Conversations/ConversationRules.cs`, `ConversationJoin.cs`; `Application/Export/SummaryMarkdown.cs`; `Application/Share/ShareContentFilter.cs`.
- `docs/design/return-and-review.md` (whole), `docs/design/session-network.md` (the rules on marks and size), requirements §10.10.6, the earlier batch's README, STATUS.md "Not verified yet", the requirements-trace and timing READMEs and the verified gap lists.

In part (the paths a trail led to):

- `SummaryNetworkHomeViewModel.cs`: the subscriptions, the reload, the list items, `BuildViews`, `Detail`, the recommendation views.
- `ConversationViewModel.cs` (the open question in the input, marking it asked, the branch recaps, the reload triggers), `NewConversationViewModel.cs` (the open questions), `ConversationListViewModel.cs` (写回顾 in the row menu), `MessageItemViewModel.cs` (the branch entry's recap), `SummaryView.axaml` (the header and the later-content note).
- `SqliteManualBackupImportStore.cs` (the apply step, `Renumber`), `SqliteImportStore.cs` (how an arriving message is numbered), `SqliteBranchStore.ListVisibleDescendantsAsync`, `SqliteArchive.HiddenCondition`, `SummaryExportService.cs` (`ReadAsync`), `SchemaMigrations.cs` (v25, v27, v30).
- Tests, by name and the parts that matter: `RecapTests`, `RecapScheduleTests`, `RecapNetworkUiTests`, `RecapReturnUiTests`, `SummaryWithBranchesFlowTests`, `SummaryWithBranchesUiTests`, `SummaryStoreTests`, `SummaryRulesTests`, `ExtendTests`, `SummaryExportFlowTests`, `SummaryMarkdownTests`, `ManualBackupJoinFlowTests`.

The trail left the starting list three times: to the manual backup import (P9-1), to the Markdown export (P9-2), and to taking a question back (P9-5).

Not read: the layouts and the canvas drawing (`SpatialLayout.*`, `TimelineLayout`, `SummaryNetworkCanvas`), `SummaryDrafts`, `SummaryNaming`, `RecommendationService.cs` (the automatic part), `LinkSuggestionPrompt`, the prompt files. Whether a recap or a summary written by a real model says true things about the conversation was not judged; that is the model's and is tracked in STATUS.md.

## Tried and found sound

- **A recap is never saved over a newer conversation.** `SqliteRecapStore.SaveAsync` checks, inside the write, for a complete answer after what the request read and for a recap that already covers more. A request that lost the race saves nothing.
- **"Older" in the details.** `IsOlder` is read with the recap on every load, from complete answers after `covers_seq`; a regenerated answer is a new message with a higher number, so it counts. The details reload on `RecapChange` and on every network reload.
- **Open questions.** A dismissed question stays as a row and is compared by its normalized text, so a newer recap does not bring it back. A question counts as asked only when a question is actually accepted from the page that filled it in. The mark on the dot and the count come from the same rows as the list in the details. Archived conversations' questions leave the new exploration page.
- **What a summary covers is fixed when it is accepted.** The conversation's range and each branch's range are read once, the request text is built from those same reads, and the version stores them. A branch answering at that moment refuses the request. An edit copies its baseline's range and branches.
- **Later content with branches.** A covered branch's finished message after its range, a branch with no range that now has one, and a visible branch under the conversation or any covered branch that the version does not cover all turn the mark on; a deleted or archived covered branch does not. A version of the conversation alone ignores branches, as the design says.
- **Later content on open pages.** The summary page watches the source and every covered branch and reloads on visibility changes; the conversation page and the network page reload too. (STATUS.md still lists the summary page as not refreshing; the code and `SummaryWithBranchesUiTests.An_open_summary_page_marks_later_content_when_it_arrives` say it does.)
- **A manual backup import keeps a summary's range true.** `Renumber` moves `summary_version.to_seq`, the branch rows and the task's range with `JoinedLine.Coverage`, which ends a range before the first message the version did not know.
- **Extend.** The basis is the dot's own summary, or its recap when it has none; the rows cascade with the summary or the conversation; a second request replaces only that dot's pending nodes; nodes asked for hold no automatic slot. The "延伸自" name is the summary's name or the dot's title.
- **Marks on dots.** The ring is "has a summary node", the unread dot is the current version's own read record, "↻" is a pending candidate, the dashed ring or small circle is "open questions > 0", hollow is "received and not explored". Each has its words in the details.
- **Summary links.** Links are only made by the user, by accepting a suggestion, or with the first summary of a conversation started from a recommendation whose basis summary still exists. A suggestion on one line of descent is never offered.
- **Matching summaries (R6).** A conversation with a summary is searched by its summary only; recaps go with their key points and are named as unchecked in the prompt.

## Findings

### P9-1: a manual backup import that renumbers a conversation leaves its recap pointing at the wrong message

**What the user does.** They use two devices and exchange manual backups. A conversation exists on both. On this device it has a recap. The other device asked a question in it that is older than this device's last one. The user imports the other device's backup here.

**What goes wrong.** The import joins the two lines by the time of each question and numbers the messages anew. It moves everything that names a place by number, except the recap. Example: here Q1 A1 Q2 A2 Q4 A4 (numbers 0 to 5), recap covers 5. The other device has Q3 A3, asked before Q4. After the import the line is Q1 A1 Q2 A2 Q3 A3 Q4 A4, and the recap still says "covers 5", which is now A3: a message it never read. Then:

- The next recap (automatic or 写回顾) sends the earlier recap and "messages since then", which are Q4 and A4 again. Q3 and A3 are never sent to any recap. The new recap is saved as covering the whole conversation, and the details say "回顾已是最新".
- A question the old recap left open, and that A3 answered, has no reason to leave: it stays on the new exploration page, on the branch entry and as the mark on the dot.
- A summary with branches that reads this branch as its recap sends the key points and "its messages after that" (Q4, A4). Q3 and A3 are left out of the request, while the version records the branch as covered to its end.

**The path.** `SqliteManualBackupImportStore.Renumber` (lines 252 to 290) updates `message.seq`, `branch_context_range.max_seq`, `summary_version.to_seq`, `summary_version_branch.to_seq` and `generation_task.summary_to_seq`, and deletes the context summaries. `recap.covers_seq` (migration v25, `SchemaMigrations.cs` line 882) is not touched, and nothing else in the file names recaps. The stale number is then read by `SqliteRecapStore.Read` (lines 152, 175 to 178), `RecapPrompt.SelectInput` (lines 70 to 79), `SqliteRecapStore.SaveAsync` (lines 265 to 268) and `SummaryService.BranchMaterialAsync` (line 636) with `BranchedSummary.Render` (line 109). No test under `tests/Mindweave.Infrastructure.Tests/ManualBackup/` has a recap.

**How bad.** It needs two devices and an interleaved line, so it is rare. When it happens nothing shows it, and the next recap makes it permanent: the recap claims a conversation of which it never saw a part. The summary's range got the right rule (`JoinedLine.Coverage`); the recap was left out of the same list.

### P9-2: an exported summary says it covers one conversation when it covers the conversation and its branches

**What the user does.** They summarize a root conversation "连同全部分支一起总结", open the summary and export it as Markdown with the source note (the default).

**What goes wrong.** The file's source line reads "来源会话：<root> · 覆盖到第 N 条消息 · 第 k 版（生成）…". It names the root alone and a message number in the root. The body was written from the root and every branch. The same line is written for a version whose earlier messages reached the model as context summaries (health-0.7 P5-1) and for one whose branches were read as their summary or recap. Inside the app the version's label says "含 N 个分支（…）" and "较早的对话按压缩摘要读入"; the file that leaves the app does not.

**The path.** `SummaryExportService.ReadAsync` (line 75) builds `ExportSource(name, saved.ToSeq + 1, saved.Seq, saved.Origin, …)`: no field for `saved.Branches` or `MadeFromContextSummaries`. `SummaryMarkdown.SourceLine` (lines 53 to 71) writes only those fields. In the app the same version is described by `UiText.VersionCoverage` and `CoveredBranches` (`UiText.Summaries.cs` lines 200 to 232). `SummaryExportFlowTests` and `SummaryMarkdownTests` have no version with branches.

**How bad.** It happens on every export of such a version. The note exists to say where the text came from, and for these versions it understates it; the file is what the user gives to other people or keeps outside the app. Nothing is lost, and the note can be left out.

### P9-3: a question left open stays "未解决" after the conversation answered it, and for some recaps nothing ever replaces it

**What the user does.** A conversation has a recap with a question left open. The user goes back to the conversation and types that question, or a follow-up that covers it, without clicking the listed question. It is answered. Common variant: the recap was written with 写回顾 for a conversation the automatic rule would not choose (acceptance scenario 14 of the design: one question, no actions), or "自动写回顾" is off.

**What goes wrong.** The question is still listed under "未解决的问题" on the new exploration page, still printed as "未解决：…" on the branch's entry under the parent's answer, and the dot still wears the mark. Only the network details add "写于最近的回答之前". The design's failure case says "a new one replaces it after the next rest". That holds only for a conversation that is due again: `RecapSchedule.IsDue` asks for an action count of 2 or more and more than one question of its own. A recap written on request for any other conversation, and every recap while the switch is off, is never replaced by the app; its open questions stay until the user dismisses them or asks for a recap again.

**The path.** An open question ends only in `RecapService.EndQuestionAsync`, called from `ConversationViewModel.AskAsync` (lines 404 to 413) when the page was opened with that question in the input (`_asking`), or from the two "不感兴趣" commands. Nothing compares a sent question with the open ones. `SqliteRecapStore.OpenQuestionsAsync` (lines 121 to 147) and `MarksAsync` (lines 206 to 225) read `state = 'open'` only and do not look at `IsOlder`; `BranchRecap.Of` (`MessageItemViewModel.cs` lines 36 to 39) and `NewConversationViewModel.LoadOpenQuestionsAsync` show them as they are. `IsOlder` reaches one binding, `SummaryNetworkHomeView.axaml` line 323. The automatic replacement: `RecapSchedule.IsDue` (lines 80 to 94) and `RecapService.CheckOnceAsync` (line 228: nothing while the switch is off).

**How bad.** The app keeps telling the user that something is unresolved which the conversation has resolved, in the two places they see without opening the details. A click refills the answered question. No data is wrong and one click on "不感兴趣" removes it, but the owner's trial of 2026-12-04 named exactly this ("have actually already been answered").

### P9-4: the summary page's later-content note speaks of "this version" but is computed for the current one

**What the user does.** A summarized conversation has gone on, so the summary shows "有后续内容". They click 重新总结, then open the candidate on the summary page ("查看候选") to decide whether to adopt it.

**What goes wrong.** Under the candidate the page shows the badge "有后续内容" and the note "来源会话在这个版本之后还有新的内容，未纳入总结", next to the candidate's own label "覆盖到第 N 条消息" that reaches the last message. The note is false for the version on screen: the candidate covers everything. The reverse also happens: with an up-to-date current version, an older version opened from the history shows no note, though it lacks the later messages. The wording with branches follows the current version too, so a candidate made with branches is described with the sentence for the conversation alone.

**The path.** `SummaryViewModel.LoadAsync` sets `HasLaterContent = markers.HasLaterContent` and `LaterContentNote` from `detail.Current` (lines 668 to 671); `detail.Markers` is computed for the node's current version (`SqliteSummaryStore.Detail`, lines 423 to 425; `SummaryRules.Markers`). `Show(id)` (lines 709 to 739) changes the shown version and never these two. `SummaryView.axaml` lines 101 to 108 bind the badge and the note to `HasLaterContent` whatever version is shown; `UiText.LaterContentNote` says "这个版本" / "this version". The read tag on the same line was made per shown version on purpose (the comment at line 89); the later-content tag was not.

**How bad.** It is wrong at the moment the user compares a candidate with the current version, which is what the candidate step is for. It can lead them to discard a complete candidate. The version label beside it states the true range, so a careful reader can tell.

### P9-5: a question taken back counts as later content

**What the user does.** In a summarized conversation they ask one more question. The answer fails or they stop it. They take the question back (D-061) and do not send it again.

**What goes wrong.** The conversation's standing content is exactly what the summary covers, but the summary keeps "有后续内容" on the conversation page, in the network details and list, and on the summary page with the note "来源会话在这个版本之后还有新的内容，未纳入总结". It clears only by summarizing again, which makes a candidate from the same content. The same class reaches recaps in a rarer case: when the turn taken back holds a complete answer (an answer regenerated, the new attempt failed, then the question taken back), the details say "写于最近的回答之前" and offer 写回顾, and the request returns "up to date" with nothing said, because the request itself leaves the turn out.

**The path.** `SqliteSummaryStore.LastFinishedSeq` (lines 428 to 429) and the branch query in `LaterInBranches` (lines 462 to 465) take `max(seq)` over every message in a final state; neither excludes a turn taken back (`message.taken_back_at`, migration v27). `SqliteRecapStore.Read` (lines 175 to 177) and `TimesAsync` (line 74) count complete answers the same way. What reads the conversation as history does exclude it: `ConversationRules.Standing`, used by `RecapPrompt.SelectInput` (line 69), `BranchedSummary.Covered` (line 47) and the share. `SummaryNetworkHomeViewModel.Recaps.cs` `RecapNote` (line 184) returns no note for `UpToDate`, so the click shows nothing.

**How bad.** Small. The mark is wrong only when the user abandons the question taken back, and it costs them one needless summary or a moment of doubt. It is written down because requirements v0.50 say a turn taken back leaves everything that reads the conversation as history, and these marks still read it.
