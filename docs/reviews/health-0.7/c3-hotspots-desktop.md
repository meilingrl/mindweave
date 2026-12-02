# C3 Hotspots in Desktop: view models and views

Audited commit `f8b0463` (0.6.53). Read-only review; nothing was built or run. Findings are ordered by cost. Line numbers are those of the audited commit.

## C3-1: A message row is one template that builds every part any message could have

**The problem.** A question and an answer are one view model type and one row template. The template holds every optional part of both (attachments, reasoning, tool steps, the approval card, the status line, notes, citations, the failure notice, actions, branch entries) and hides what a row does not need. So each row pays for all parts, a question pays for a whole answer, and every new feature of an answer adds one more hidden part to every row of every conversation.

**The evidence.**
- `src/Mindweave.Desktop/Views/Conversations/ConversationView.axaml:214-477`: one `DataTemplate` for `MessageItemViewModel`. At row level it declares about 85 controls; 30 of them carry an `IsVisible` binding. Nested item templates are not counted.
- The answer part (`:242-473`) is inside a panel hidden for questions. It is still built for each question. `Views/Conversations/AnswerView.axaml.cs:214` says so: "The message template hosts this view for questions too (hidden)". Its constructor (`:54-102`) makes a Markdown renderer, a guard, a button and eight handlers each time.
- The list is a plain `ItemsControl` in a `ScrollViewer` (`ConversationView.axaml:212-214`), so every row of the conversation is built on opening.
- `facts/types.csv`: `MessageItemViewModel` has 86 public members, the most of any view model. `ViewModels/Conversations/MessageItemViewModel.cs:116-118` tells the two kinds apart with `IsUser` and `IsAnswer`; nearly all other members are for answers only.
- An item is filled from three sides: its constructor with five optional callbacks (`MessageItemViewModel.cs:59-68`), the page (`ConversationViewModel.cs:697-706`), and the reconciler (`AttachmentInputs`, `Run`, `WasCompressed`, `IsSuperseded`, `IsArchived`).
- `facts/hotspots.csv`: `ConversationView.axaml` 31 commits by 23 tasks; `MessageItemViewModel.cs` 17 commits by 16 tasks. Reasoning (`6cea822`), tool steps (`9657ed8`), the approval card and citations (`c7b1d45`), the attachment note (`bf5fa90`), the failure block (`e75d480`) and the received marks (`8f9f827`) each added a hidden part.
- Fix commit `ffb3cb2` (2026-11-28): "a hidden block in every message made opening a long conversation heavier (a double-click test timed out under full load)". It made one part lazy (`ConversationView.axaml:291` and `:421`). The other parts are as they were.
- `mechanical.md` M-1: `AnswerRenderPerformanceTests.Opening_a_conversation_with_many_turns_stays_within_budget` is red on `main`. Whether the row template is the cause was not measured here.
- The 2026-11-12 check (performance-2) deferred the Markdown of answers away from the reading position (`ConversationView.axaml.cs:47-50`, `:119-127`). It did not touch what each row builds.
- The 2026-11-06 review (product-files.md, item 1) split the page view model, and that was carried out. It cut the page, not the row; what has grown since is the row.

**What it costs.** One fix already (`ffb3cb2`), found by a test timing out, and a red budget on `main`. Three roadmap items add parts to the row: quoting step 1 puts numbered quotes with notes above a question (ask-anywhere.md §7), return and review increment 2 puts a recap into the branch entry under an answer (R3), and charts, if they stay in the stage to 0.9.0, add a block kind to answers. Each will be one more hidden panel in all rows, and one more group of members on the same type.

**The better shape.**
- `MessageItemViewModel` keeps what both kinds share (id, text, time, copy). `QuestionItemViewModel` adds attachments, and later quotes. `AnswerItemViewModel` adds state, the live answer, retry and branches. `MessageListReconciler` picks by the message's role.
- The optional parts of an answer are small view models held as nullable properties: reasoning, activity (`RunStepItem` is already one), approval, citations, the attachment note, the failure (`FailureViewModel` is already one). A part that is absent is null.
- Two row views, `QuestionRow.axaml` and `AnswerRow.axaml`, chosen by type. A part is shown through a `ContentControl` bound to its view model, which is the form `ConversationView.axaml:421` already uses for the failure block: null builds nothing. `AnswerView` is made for answers only.
- The list stays as it is, not virtualized, with the deferred Markdown: anchors and reading positions depend on rows being laid out.

**Size and protection.** M. The look does not change; the owner compares gallery pictures before and after. Protected by the conversation, branch, run and import UI tests and `GalleryTests`, which find the parts by the names they keep. `Opening_a_conversation_with_many_turns_stays_within_budget` gives the number before and after.

**Challenged** ([repro/C3-1.md](repro/C3-1.md)): stands with a different shape. Strongest objection: The cost was not measured: the red budget may track runner speed. The shape puts most of its risk into the view model, where about 150 test reads would need casts.

**Settled** (the session, 2026-12-02). The challenger's: measure first (the opening budget alone, then without the answer panel in question rows), which also settles M-1 for this budget. Then two row templates on one view model, chosen by role, and one host that builds a part only when it is first needed. Split the view model only where a part already has a value of its own. Size: S to M. Class: ranked. Read against the code at `health-0.7-audited`: `AnswerView.axaml.cs:214` (built hidden for questions); 64 `IsVisible` in `ConversationView.axaml`.

## C3-2: The sidebar shows a tree but keeps a flat list, and answers each tree question by rebuilding the tree

**The problem.** The conversations of a workspace are a tree. The sidebar builds it once, flattens it to rows with a depth number, and throws it away. Every later question about the tree (what is below this row, which selected rows stand for the others, what runs below) is answered from the rows, by making the parent map again. The list also has no view of its own: its row, menu, rename box and selection code sit inside the shell view.

**The evidence.**
- `src/Mindweave.Desktop/ViewModels/Conversations/ConversationListViewModel.cs:631-674`: `AsTree` returns `(summary, depth)` pairs. Rows keep `ParentId` and `Depth` (`ConversationItemViewModel.cs:77`, `:82`); the view indents by depth (`Views/ShellView.axaml:118`).
- `ConversationListViewModel.cs:303-312`: `Ancestors` makes a dictionary of all rows on each call. It is called once per running row in `UpdateMarks` (`:597-598`), once per selected row in `SelectionRoots` (`:295-299`), and inside two nested loops through `IsBelow` (`:269-270`).
- `UpdateMarks` runs after each reload and each page change (`:521-527`, `:584`). A reload is asked for on every conversation change of any workspace (`:100-104`).
- `ViewModels/Pages/ArchivedViewModel.cs:259` takes its tree from `ConversationListViewModel.AsTree`, a static of another view model.
- The same tree is made from parent ids in four more places, each for itself: `SummaryNetwork/TimelineLayout.cs:61-64`, `Views/Pages/SummaryNetworkGeometry.cs:243`, `ViewModels/ShareViewModel.cs:508`, `Mindweave.Application/SummaryNetwork/ConversationWeights.cs`. `ConversationWeights` avoids recursion "so a very deep chain of branches cannot overflow the stack"; `AsTree` recurses (`:650-673`).
- The list's view is part of `ShellView`: the row template with its menu and rename box (`ShellView.axaml:114-200`) and the handlers for menu, rename, double click and modified clicks (`ShellView.axaml.cs:91-212`, `:228-270`). The workspace switcher was moved out as `SidebarHeader`; the list was not.
- `facts/hotspots.csv`: `ShellView.axaml` 29 commits, 3 fix commits, 19 tasks, for 288 lines; `ConversationListViewModel.cs` 13 commits by 12 tasks.
- The 2026-11-06 review (product-files.md, item 9) left the list as it was: "It is not needed now". That held then. It does not hold for the roadmap.

**What it costs.** "Collapsing branches in the sidebar" is one of the three lines of 0.7.x (STATUS.md, Roadmap 2; evolution D1). Its open questions are tree questions: what a mark inside a folded branch shows on its parent, multi-select over folded rows, unfolding the parents of a branch opened from elsewhere. On today's shape folding can be built two ways, and each breaks a rule without touching it. If folded rows leave `Items`: `Ancestors` reads the parent map from `Items` (`:305`), so the busy-below rule (`:596-602`), `SelectionRoots` and `IsBelow` stop seeing folded branches, and a folded parent's menu offers archive and delete while a hidden branch runs. If they stay in `Items` and are only hidden: a Shift click (`:195-214`) ticks every row between two indices, hidden ones included, and archive or delete then act on rows the user cannot see. The line would have to find and repair each of these while it builds the feature, in the file that 12 tasks already share.

**The better shape.**
- `ConversationTree` in `Mindweave.Application.Conversations`, pure, built once from the listed rows, without recursion: roots (newest activity first), `Children`, `Parent`, `Depth`, `Ancestors`, `Descendants`, and the depth-first order.
- `ConversationListViewModel` keeps the tree of the last load. Its rows are a projection of it; later, minus the rows under a folded one. `SelectionRoots`, `IsBelow`, the busy-below marks and "what a folded row shows" are queries on the tree, not on the rows.
- `ArchivedViewModel` takes the same type. The timeline layout and the share dialog can follow once dots are keyed by conversation (C3-4).
- `ConversationListView.axaml` with its code-behind holds the row, the menu, the rename box and the selection gestures. `ShellView` keeps the splitter, the page host and the hints.

**Size and protection.** M: the tree is S and can go first, the view move is S to M. Protected by `MultiSelectUiTests`, `SidebarStatusTests`, the archive and delete UI tests and `ConversationTreeTests`, which move to the new type. The look does not change.

**Challenged** ([repro/C3-2.md](repro/C3-2.md)): stands with a different shape. Strongest objection: Nothing in the list's tree code has broken, and folding, the only cost named, has interaction questions the owner has not settled.

**Settled** (the session, 2026-12-02). The challenger's, as the first commits of the folding line, not before 0.7.0: `AsTree` moves out of the view model into a small pure type, iterative, which also returns each row's parent. The list keeps the last load's tree. `ConversationListView` takes the whole list out of `ShellView`. The timeline, share dialog, geometry and weights stay as they are. Size: S. Class: ranked. Read against the code at `health-0.7-audited`: `ConversationListViewModel.cs:303-312` builds the parent map again on each call; `ArchivedViewModel.cs:259` calls the sidebar's static.

## C3-3: A setting is written in five places of one view model, and all of Settings is the one view file most tasks edit

**The problem.** All of Settings is one view file and one page view model. Six sections share the file, and a stored choice has no type: each one is a property, a status property, a change handler, a read and an assignment, spread over the page view model. So a new setting is a five-place edit in the view model, and a block in the view file that more tasks change than any other. C4-5 reaches the same cut from the side of redundancy; the two are one change.

**The evidence.**
- `facts/hotspots.csv`: `Views/Pages/SettingsHomeView.axaml` 681 lines, 39 commits, 26 tasks, the most tasks of any source file. `SettingsHomeViewModel.cs` 682 lines, 11 commits, 9 tasks; `facts/types.csv` gives it 62 public members and 13 constructor parameters.
- Six sections in the one file: `AppearanceSection` (`SettingsHomeView.axaml:54`), `HintsSection` (`:167`), `ModelSection` (`:208`), `NoteSection` (`:337`), `ToolsArea` (`:354`, with web search at `:399` and MCP at `:454`), `DataSection` (`:639`).
- Model, tools, web search, MCP and the note already have view models of their own (`Navigation/PageFactory.cs:88-94`). Their markup is still in this file.
- The sections are listed by name in three more places: the category buttons (`SettingsHomeView.axaml:33-38`), the pairs in `SettingsHomeView.Finding.cs:27-31`, and the jump from a link (`SettingsHomeView.axaml.cs:98-102`).
- One stored choice in `ViewModels/Pages/SettingsHomeViewModel.cs`, for example the hint sound: the property (`:372`), its status (`:376`), the handler with the `_loading` guard, `_chosen.Add` and the save (`:529-538`), the read (`:622`), the assignment (`:662-665`). Eight choices are written this way.
- `29fb868` (2026-11-22, "one background save and one read helper instead of six copies") gave the save and the read a helper each. The five places per choice are still there.

**What it costs.** No defect; steady friction that grows with parallel work. All three lines of 0.7.x add a setting: the switch for recaps (return-and-review.md, increment 1), the hotkey and start at login (ask-anywhere.md §7, "Staying running"), and collapsing if its state is a preference. 0.8.x adds the model for search by meaning, and zoom and font size. Each edits the same two files, and whoever merges later resolves it.

**The better shape.**
- `StoredChoice<T>` in `ViewModels/Pages` (C4-5 calls it `SettingChoice<T>`): the value, the status line, the read with its fallback, the save after the previous one, and "a choice made while loading wins". A setting is then one field and one row. `_chosen`, `_loading` and the per-choice handlers go.
- One view and one small view model per section: `AppearanceSettings`, `HintSettings`, `DataSettings`, beside the panels that exist. Each implements `ISettingsSection` (its title, whether it is offered).
- `SettingsHomeViewModel.Sections` is the list. The view draws the category buttons and the sections from it; the find box and the jump from a link work on the list, not on six names. A task that adds a setting to one section edits that section's files.

**Size and protection.** M. The choice type first (S), then one section per commit. Protected by `SettingsFindingTests`, `SettingsSaveFailureTests`, `SettingsNewsHintTests`, `SettingsPolishTests`, `SettingsPagesGalleryTests` and the language switch tests that carry the page's state. The look does not change; the owner compares gallery pictures.

**Challenged** ([repro/C3-3.md](repro/C3-3.md)): stands with a different shape. Strongest objection: Since the redesign, 11 of 13 commits to the view changed only the model, tools, note or data markup, so a typed choice and new section view models aim at the part that is not changing; a list-driven page replaces six compile-checked names.

**Settled** (the session, 2026-12-02). One shape with C4-5: (1) move the markup that already has a view model (model connection, tools with web search and MCP, the note) into views of their own, hosted in the named sections, with no `ISettingsSection`; (2) `SettingChoice<T>` (C4-5's name), with a delayed-read test, used for the switches, theme, bold colour, the tools switch, the web search default mode and the note; (3) `SettingRow.Status`; (4) `HintsPanel` before the recap switch is built. Size: S per step. Class: ranked, with C4-5. Read against the code at `health-0.7-audited`: `SettingsHomeViewModel.cs:529-538` is one choice's handler; `ToolSettingsPanel.cs:19` and `:112-114` have the load flag but no "a choice made while loading wins".

## C3-4: A dot of the summary network is keyed by a summary node id, which most dots do not have

**The problem.** Since requirements v0.25 every conversation is a dot, and a summary is something a dot may have. The code kept the older key: a dot's identity is a `SummaryNodeId`. For a conversation without a summary the projection makes one up from the conversation's id. So one type now means two things, each user of the id must first ask whether it is real, and a dot changes its identity when its conversation gets its first summary. This breaks architecture §2.3: a concept has one name in code, and a glossary word is not used for another meaning (AGENTS.md, "Naming and structure", rule 1). §4.1 defines the summary node as "unique per summarized conversation".

**The evidence.**
- `src/Mindweave.Application/SummaryNetwork/SummaryNetworkService.cs:14`: "for a conversation without a summary, an id made from the conversation's"; `:106`: `new SummaryNodeId(id.Value)`. Since `ffd1585` (2026-11-20).
- `src/Mindweave.Desktop/SummaryNetwork/SummaryNetworkSession.cs:245-258`: `KeepSelection` exists because "a conversation's dot changes its id with its first summary (and back when the last one is deleted)".
- The made-up id travels as far as the real one: 19 files of `Mindweave.Desktop` use `SummaryNodeId`; positions, selection, trail, search matches, hover and the canvas offsets are keyed by it. `HasSummary` is on 42 lines of Desktop, to tell the two apart.
- The page's records still default to the older meaning: `HasSummary = true` in `ViewModels/Pages/SummaryNetworkHomeRecords.cs:17`, `:39`, `:90`.
- `SummaryNetwork/SpatialLayout.cs:13`: `SpatialNode` takes the made-up id and, beside it, the conversation's id again as a `Guid`.
- `ViewModels/ShareViewModel.cs:498-504`: the share dialog has only conversations, so it dresses each `ConversationId` as a `SummaryNodeId` three times to use the timeline layout.
- `ViewModels/Pages/SummaryNetworkHomeViewModel.cs:438-452`: the selected dot's id goes to the links panel whether or not it is a summary; only the section's visibility (`:292`) hides the result.
- Fix commits of this class: `073771a` (2026-11-23), two of its items: a click in "link to" on a dot without a summary handed the made-up id to the link use case ("Linking to a conversation without a summary says why it cannot"), and "The selection stays on a conversation when it gets its first summary". `77feb52` (2026-11-22): "建议关联 counts summaries, not dots".

**What it costs.** Three fixes in the first four days. Each new use of a dot has to remember the question. The roadmap adds uses on the side that has no summary: the recap of a dot in the details and the ring for open questions (return and review, increment 1, 0.7.x) belong to a conversation. Extend (increment 4) makes a recommendation's basis "a summary or a conversation with a recap"; today the page finds a basis among the dots by `SummaryNodeId` (`SummaryNetworkHomeViewModel.cs:969-978`), and `RecommendedNodeView`, `NewConversationRoute` and `StartingRecommendation` all carry one. On this shape the shortest way to build Extend would be one more made-up id, this time beside a stored column.

**The better shape.**
- `SummaryNetworkNode` is keyed by `Conversation`. `Summary` is a `SummaryNodeId?` and replaces `Id` and `HasSummary`. `SummaryNetworkEdge` joins two `ConversationId`s.
- In Desktop everything about a dot is keyed by `ConversationId`: the session's positions and selection, `NodeView`, `EdgeView`, `GroupCaption`, trail, matches, the canvas's hover and offsets, `SpatialNode` and `TimelineNode`. `SpatialNode` loses its second id.
- What is about a summary keeps `SummaryNodeId`: `LinkEdgeView`, `SuggestionEdgeView`, a recommendation's basis, `SummaryRoute`. The page turns one into a dot through one map built from the projection.
- `KeepSelection`, the three `HasSummary = true` defaults and the casts in `ShareViewModel` go. "Open" and "link to" read `Summary` and need no second lookup.

**Size and protection.** M: wide but mechanical, and the compiler finds every place. Nothing stored changes: exploration places are keyed by the root conversation already. Protected by the summary network suites (`SummaryNetworkPageTests`, `SummaryNetworkSessionTests`, `SummaryNetworkCanvasTests`, `SummaryNetworkUiTests`, `SpatialLayoutTests`, `TimelineLayoutTests`), `ShareUiTests`, and `SummaryNetworkProjectionTests` in Infrastructure.

**Challenged** ([repro/C3-4.md](repro/C3-4.md)): stands with a different shape. Strongest objection: The proposal keeps `SummaryNodeId` on link and suggestion ends and on a recommended node's basis, yet all their reads are in the canvas, which would then hold both keys and translate on every frame.

**Settled** (the session, 2026-12-02). The challenger's: everything drawn is keyed by `ConversationId`, link and suggestion ends and the basis included. The summary ids stay in the Application records, and the page owns the one map from summary to conversation. A structure test holds that `Views/Pages` and `SummaryNetwork/` never name `SummaryNodeId`. Keep a derived `HasSummary`. One commit, before the 0.7.x worktrees and before C3-5 and C3-6. Size: M. Class: architectural, architecture §2.3: one name per concept; the made-up id gives `SummaryNodeId` a second meaning, a conversation's dot. Read against the code at `health-0.7-audited`: `SummaryNetworkService.cs:106`; `SummaryNetworkSession.cs:245-249` (`KeepSelection`); 19 Desktop files name `SummaryNodeId`.

## C3-5: The network canvas works out each frame in six separate passes, and each pass has its own idea of what is in the way

**The problem.** The canvas has no frame. What is drawn is worked out by six methods (edges, dots, recommended nodes, links, suggestions, dates) that share nothing: each makes its own lookups, and each that places words makes its own list of what those words must not cover. Hit testing does not ask what was drawn; it runs the passes again. So every "X must never cover Y" is a rule of one pass, found and fixed one at a time, and where a label sits is written three times.

**The evidence.**
- `src/Mindweave.Desktop/Views/Pages/SummaryNetworkCanvas.cs`: `PaintRecommendations` (`:197`), `PaintNodes` (`:243`), `PaintEdges` (`:376`), `PaintLinks` (`:416`), `PaintSuggestions` (`:464`), `PaintCaptions` (`:562`). `Render` calls all six (`:692-696`, `:793`); `PaintSuggestions` calls `PaintLinks` again (`:476`); `PaintNodes` calls `PaintCaptions` again for a hovered dot (`:333`); `LinkFocus` is worked out five times a frame (`:259`, `:387`, `:426` twice over, `:724`).
- What is in the way, per pass: link notes avoid the dots' hit boxes (`:427`); suggestion words avoid link notes and hit boxes (`:476-478`); a hovered dot's date avoids other dots (`:365-373`), and the day captions in one of its two branches (`:333-335`) but not in the other (`:301-313`); dates avoid nothing; recommended nodes are kept clear in the view model, from boxes worked out a second time at zoom 1 (`ViewModels/Pages/SummaryNetworkObstacles.cs`).
- Where a label and its date sit is written three times, with the same numbers by hand: `SummaryNetworkCanvas.SpatialDateOrigin` (`:622-629`: `- 9 - 0.5`, `+ 3`, `- 9 - 2`), `SummaryNetworkGeometry.LabelOrigin` (`Views/Pages/SummaryNetworkGeometry.cs:83-97`: `- 9`, `- 3`, `+ 3`), `SummaryNetworkObstacles` (`:13`, `:42-44`: `TitleHalfLine = 9`, `- 2`, `+ 3`).
- Hit tests rebuild the paint lists: `HitTestRecommendation` (`:193-194`), `HitTestSuggestion` (`:555-556`, which builds the links too), `HitTestLink` (`:507`). `SetPointer` runs up to four of them on every pointer move (`:1146-1149`). The order in which things take a click is written twice: there and in `OnPointerPressed` (`:983-1025`).
- Fix commits, each in one pass: `5131b43` ("suggestion words never cover a summary"), `cc3c813` ("Link notes move along their line off a summary's ring or name"), `d45bf3e` ("a hovered label and its date never cover another dot"), `dcf2ac8` ("recommendations keep clear of big dots, rings and dates as drawn"), `ed450b8` ("a big dot and its ring are clickable at every zoom").
- `facts/hotspots.csv`: 1,260 lines, 30 commits, 4 fix commits: the third hottest source file. The 2026-11-06 review (product-files.md, item 7) called it "mixed but stable" at 6 commits and moved the pure functions out. That was done, and it was the right cut then. It is not stable any more.

**What it costs.** Five fixes of one class in one week, each found by a review looking at pictures. The next mark is agreed: a dashed ring for open questions that "must stay easy to tell from" the summary ring and a recommended node (return-and-review.md R5, increment 1, 0.7.x). Wherever it is drawn, it has to agree with how far a dot reaches, and that reach is taken by hand in the hit test (`:168`), the arrow inset (`:401`), the hover date (`:369`), three label placements (`:281`, `:295`, `:599`), the obstacles and the layout's input (`SummaryNetworkSession.cs:147`).

**The better shape.**
- `SummaryNetworkFrame` in `Views/Pages`: built once per change of page state, viewport, hover or pull, by a pure builder. It holds each dot as drawn (centre, reach, label box, date box), the lines, the overlays' marks, and one list of taken boxes.
- Words are placed through one function of the frame: given the candidate places in order, take the first that is free and record it. Link notes, suggestion words, hover dates and day captions all use it. A new mark states what it must keep clear of in one call.
- `Render` draws the frame. One `HitTest(point)` asks the frame and returns what was hit, in the one order of precedence.
- One function says where a dot's label and date go. The frame uses it at the drawn zoom, and `SummaryNetworkObstacles` at zoom 1.
- The control keeps what it is for: pointer input, the viewport, the pull's timer.

**Size and protection.** M to L. The `Paint…` methods stay as thin readers of the frame, so `SummaryNetworkCanvasTests`, `SummaryNetworkClearanceTests`, `SummaryNetworkDateLabelTests`, `SummaryNetworkDotCanvasTests` and `SummaryNetworkPointerTests` keep working unchanged. The picture must not change: the owner compares `SummaryNetworkShots` before and after, in both views and both themes.

**Challenged** ([repro/C3-5.md](repro/C3-5.md)): stands with a different shape. Strongest objection: The marks do not follow one rule; the evidence is a three-day rebuild that has not changed since 11-26; a kept frame adds a way to be stale that the code does not have.

**Settled** (the session, 2026-12-02). The challenger's: no kept frame. `Render` builds the lists once, in one order. One helper places words on a line, one places the hover date, one `Reach` serves the dashed ring, and one `Hit(point)` serves both pointer paths. `SpatialDateOrigin` goes after a test pins every spatial label. Gaps seen by reading go to the owner as questions with pictures. Size: S to M. Class: ranked. Read against the code at `health-0.7-audited`: `SummaryNetworkCanvas.cs:1146-1149` runs up to four hit tests per move; `:622-629` places the date by hand-written numbers.

## C3-6: The network page keeps three overlays and the selection as loose fields of one view model

**The problem.** The page view model is the dots, the links overlay, the recommended nodes overlay, the wiring of the suggestions overlay and a cache of which conversations belong to the workspace, in one class. What is selected is one fact held in five fields. The "ask the model for hints" state (running, a note, retry, open settings) is written out here, again on the new exploration page, and a third time in the suggestions panel.

**The evidence.**
- `facts/hotspots.csv`: `SummaryNetworkHomeViewModel.cs` is the hottest source file: 1,272 lines, 36 commits, 12 tasks. `facts/types.csv`: 1,412 lines with its partial, 64 public members, 13 constructor parameters.
- In `src/Mindweave.Desktop/ViewModels/Pages/SummaryNetworkHomeViewModel.cs`: links and the "link to" mode (`:137-184`, `:319-555`), recommended nodes (`:216-269`, `:557-685`, `:861-1008`), workspace membership (`:1010-1112`). 40 calls of `OnPropertyChanged(nameof(…))` and 15 of `ViewChanged?.Invoke` keep the parts in step by hand.
- The selection: `Session.Selected`, `Selected` (`:289`), `_selectedRecommendation` with `SelectedRecommendation` (`:37`, `:228`), `HighlightedSuggestion` (`SummaryNetworkHomeViewModel.Suggestions.cs:27`), `IsPicking` with `PickRefusal` (`:168`, `:176`). `Select` clears the others one by one (`:301-317`). `SelectRecommendation` (`:561-571`) does not clear `HighlightedSuggestion`: by reading, a suggestion's line stays drawn as active (`Views/Pages/SummaryNetworkCanvas.cs:483`) while a recommended node is selected. Not run.
- `ShowsDetails` (`:193`) depends on four of those fields and is raised by hand in five places (`:211`, `:310`, `:460`, `:1166`, `.Suggestions.cs:47`).
- The hint request, three times: `ViewModels/Conversations/NewConversationViewModel.cs:237-275` with `:531-555`; `SummaryNetworkHomeViewModel.cs:615-652` with `:927-960`; `ViewModels/Pages/LinkSuggestionsPanel.cs:129-159` with `:241-259`. The same catch, the same reload before the flag goes, the same mapping of a problem to the note, retry and settings. Its view is written three times too: `Views/Pages/SummaryNetworkHomeView.axaml:109-120`, `:122-133`, `Views/Conversations/NewConversationView.axaml:77-92`.
- The membership cache was patched three times: `2483197` (added), `e466ab4` (other workspaces' summaries and archives), `5a97434` (a conversation deleted elsewhere and brought back by import).
- The suggestions overlay shows the other shape: its state is `LinkSuggestionsPanel`, and the page only wires it.

**What it costs.** `6a0c81e` and `073771a` each fixed a selection case (a double click in "link to"; the selection after a first summary). Return and review adds to this class twice: the recap and its open questions in the details (increment 1), and Extend, one more request for hints with its running line, note and retry, started from the selected dot (increment 4). Increment 2 puts open questions with "not interested" on the new exploration page, beside the recommended questions that carry the first copy.

**The better shape.**
- `NetworkSelection` in `Desktop/SummaryNetwork`: nothing, a dot, a recommended node, a suggestion; and beside it whether "link to" waits. The session holds one value. `Selected`, `SelectedRecommendation` and `HighlightedSuggestion` are read from it, and one assignment replaces the clearing by hand.
- `HintRequest` in `ViewModels`: running, the note, whether retry and settings are offered, the quiet background failure; `RunAsync(ask, reload)`. One small view draws its two lines. The new exploration page, the recommended nodes and the suggestions each hold one.
- `RecommendedNodesPanel` and `SummaryLinksOverlay`, as `LinkSuggestionsPanel` is: each owns its service, its reload and its views of the dots. The page composes them.
- The membership cache is one small class the page holds, with the tests it has.

**Size and protection.** M, in steps that each merge alone: `HintRequest` (S), `NetworkSelection` (S), then one overlay per commit. Protected by `RecommendedNodesUiTests`, `RecommendedQuestionsUiTests`, `SummaryLinksUiTests`, `LinkSuggestionsUiTests`, `SummaryNetworkPageTests` and `SummaryNetworkDetailsTests`.

**Challenged** ([repro/C3-6.md](repro/C3-6.md)): stands with a different shape. Strongest objection: `LinkSuggestionsPanel`, the shape to copy, needs 173 lines of wiring, and both stale-selection cases sit in such wiring. The hint mapping has not changed since it was written.

**Settled** (the session, 2026-12-02). The challenger's: selection first, one `NetworkSelection` value with one setter, with or after C3-4, plus the two missing tests. `HintRequest` for the two recommendation hosts. `RecommendedNodesPanel` comes with Extend. No links overlay class now. Size: S, then M. Class: ranked. Read against the code at `health-0.7-audited`: `SummaryNetworkHomeViewModel.cs:301-317` clears every other selection field; `SelectRecommendation` (`:561-571`) clears neither `HighlightedSuggestion` nor `IsPicking`.

## C3-7: The model form has no value for "what is typed", so its fields are listed by hand in six places

**The problem.** The connection form keeps what the user typed as about a dozen separate observable properties. Everything that treats the form as a whole (reset, load, "unchanged since read", carry over a language switch, restore) lists those properties by hand, and three flags stop the change handlers from firing while a list is being applied. A field added to the form has to be added to each list, and nothing says when one is missed.

**The evidence.**
- `src/Mindweave.Desktop/ViewModels/Pages/ModelSettingsViewModel.cs`: the lists are `ResetAndLoadAsync` (`:112-136`), the `Input` record (`:153-168`), `CaptureViewState` (`:171-175`), `RestoreAsync` (`:192-218`), the `_shownValues` tuple with its two comparisons and two assignments (`:144`, `:173`, `:221-222`, `:767`, `:786`), and `LoadAsync` (`:773-786`).
- The flags: `_applyingPreset`, `_settingModel`, `_loading` (`:39-41`), set and cleared round assignments at `:115-123`, `:195-203`, `:554-556`, `:686-688`, `:702-704`, `:774-782`.
- The protocol picker (`3a0c206`, 2026-11-28) and the cache lifetime (`5d5bb83`, 2026-11-30) were added to reset, `Input`, restore and load. Neither was added to `_shownValues`.
- By reading, not run: `SettingsHomeViewModel.Refresh` (`ViewModels/Pages/SettingsHomeViewModel.cs:151-165`) calls `ReloadIfUnchanged` each time Settings is shown again. A changed cache lifetime does not count as a change. Neither does a changed protocol on a saved model whose capabilities were declared: `FillCapabilities` (`:641-655`) then keeps the two capability switches as shown. `LoadAsync` puts the saved value back (`:775-776`), while any other unsaved field is kept. For the same reason `CaptureViewState` returns null for a protocol change alone while the advanced part is closed, and a language switch drops it.
- `facts/hotspots.csv`: 863 lines, 17 commits, 11 tasks.

**What it costs.** Two fields in three days, and both missed the same list. The result is small and quiet: a choice the user made is put back without a word. The form is where the next property of a model lands; search by meaning (0.8.x) brings a model that embeds and does not answer.

**The better shape.**
- `ModelFormDraft`, an immutable record of everything typed: name, address, protocol, cache lifetime, model, key, context window, output limit, the two declared capabilities.
- The view model holds two of them: `_shown`, what the last read filled in, and `Draft`, what is there now. "Unchanged" is one comparison of the two. Capture hands out `Draft`; reset, restore and load assign it. A new field is one member of the record, and no list can miss it.
- The bound properties stay and write `Draft = Draft with { … }`. What follows a change (a preset fills the address, another host drops the fetched models, another model fills the capabilities) becomes one function from the draft before to the draft after. It runs for user edits only, so the three flags go.

**Size and protection.** S to M. First a test that fails today: change only the cache lifetime, show the page again, the choice is still there. Protected by `ModelCapabilitySettingsTests`, `ModelConnectionsUiTests`, `ModelKeyRemovalTests`, `OnboardingTests` and the language switch tests that carry the form.

**Challenged** ([repro/C3-7.md](repro/C3-7.md)): stands with a different shape. Strongest objection: The evidence shows one weak list, not a defect from the three flags; a reducer rewrites about 250 lines of the form's most delicate rules to fix what one snapshot record closes.

**Settled** (the session, 2026-12-02). The challenger's: a private `ModelFormDraft` record with `Snapshot()` and `Apply()`; the shown values are a draft, and both comparisons are `Snapshot() == _shown`. The properties and handlers stay. Tests first, failing today: change only the cache lifetime, or only the protocol, then show Settings again or switch the language. Size: S. Class: ranked. Read against the code at `health-0.7-audited`: `ModelSettingsViewModel.cs:144`, `:173`, `:221`, `:767`, `:786`: the tuple has no protocol and no cache lifetime.

## C3-8: Page view models still take optional services, though one place builds them and always passes all

**The problem.** The page view models declare most of their services as optional parameters with `null` as the default. Only `PageFactory` builds a page, and it passes every one. So the pages carry guards, branches and view flags for an app that lacks its links, its recommendations or its dispatcher, an app that cannot exist. architecture-4 of the 2026-11-12 check ("optional constructor parameters hide a forgotten registration") was fixed for the classes the container builds; its cut stopped before the pages.

**The evidence.**
- No test constructs a page: a search of `tests/` for `new ConversationViewModel(`, `new SummaryNetworkHomeViewModel(`, `new NewConversationViewModel(`, `new SettingsHomeViewModel(` and `new SummaryViewModel(` finds nothing. Each is built once, in `src/Mindweave.Desktop/Navigation/PageFactory.cs:62-70` and `:91`.
- Optional services: nine in `ConversationViewModel.cs:69-77`, eight in `NewConversationViewModel.cs:42-49`, eight in `SettingsHomeViewModel.cs:42-49`, five in `SummaryNetworkHomeViewModel.cs:58-63`, two in `SummaryViewModel.cs:56`.
- What they leave behind: 39 lines that guard the five optional services of the network page alone; two branches that run a handler on the caller's thread when there is no dispatcher (`NewConversationViewModel.cs:384-391`, `:403-410`), which would be a worker thread; eight flags that are always true (`SettingsHomeViewModel.cs:118-131`, `:201`, `:312`, `:365`, `:401`), each bound in the view to show or hide a row or a whole section (`Views/Pages/SettingsHomeView.axaml:34-37`, `:88`, `:149`, `:168`, `:191-197`, `:285`, `:337`, `:355`, `:666`).
- `PageFactory` passes up to fifteen arguments by position (`:65`). A forgotten last one compiles, and the feature is silently absent: `share` is the thirteenth argument of the network page, and `_share?.Open` (`SummaryNetworkHomeViewModel.cs:728`) would do nothing.
- `3520e4d` (2026-11-27) made the classes the container builds, and one parameter of the network page, take required parameters; a test now resolves every registration (D-042: "An architectural problem is never left"). Pages are built by hand, so that test does not see them.

**What it costs.** No defect today. The cost is reading: the hottest files of this review each describe states that cannot happen, and each feature added to a page copies the habit (`failures = null` came into the conversation page with `e75d480`, on the day of that fix). It becomes a real hole with C1-2: if pages are built by type from the container, a default of `null` is what a missing registration gets, without an error. That is the fault architecture-4 was fixed for.

**The better shape.** Every service parameter of a page view model is required and its field is not nullable. The guards, the two no-dispatcher branches and the eight flags go. `PageContext.Replayed` is read from the context the page already takes, not passed as one more positional `bool`. `MessageItemViewModel`, which tests do build, is settled with C3-1.

**Size and protection.** S: the compiler points at every `?.` and `is null`. Protected by the build, `GalleryTests` and the pages' UI tests. Do it before C1-2.

**Challenged** ([repro/C3-8.md](repro/C3-8.md)): stands with a different shape. Strongest objection: A page built with `new` cannot meet the fault architecture-4 fixed, and the one "silently absent" example has a UI test that would fail. What is left is a reading cost.

**Settled** (the session, 2026-12-02). The challenger's: all seven pages and the parts only pages build take required services; `PageContext.Workspaces` becomes required; `Replayed` is read from the context; one reflection test refuses an optional parameter on a page constructor. One commit when no task branch has these files open, before the 0.7.x lines and before C1-2's page step. Size: S to M. Class: ranked. Read against the code at `health-0.7-audited`: `ConversationViewModel.cs:69-77` (nine optional services).

## Well built

- The 2026-11-06 structure review was carried out where it touched Desktop, and its cuts were right: `ConversationLifecycleActions`, `ConversationSummaryPanel` and `MessageListReconciler` out of the conversation page; `UiText` as partial files; `App.axaml` into `Themes/` and `Styles/`; the canvas's palette, paint records and pure geometry in their own files. Reconciling in place is what lets a selection and a highlighted source survive a reload.
- `SerialRefresh` and `UiThrottle` (`Services/IUiDispatcher.cs`): one reload at a time, the last request always wins, bursts are joined, and a failed reload is reported once for the whole app. Every page uses them the same way.
- The scroll and reading-place code of `ConversationView.axaml.cs`. It is long and full of state, but it is geometry of the view, where architecture §2 puts it, and each rule in it says which decision of the owner it keeps.
- `SummaryNetworkSession`: positions, viewport and selection outlive the page, as architecture §11.3 asks, and the layouts under it are pure. The canvas's rule that "the render pass and the tests read the same list" is why its tests are worth having; C3-5 keeps it.
- `Composer`, shared whole by the conversation page and the new exploration page, and `LinkSuggestionsPanel` and `SummaryLinksPanel`, which C3-6 takes as its model.
- `SummaryViewModel`: the edit draft is owned by `SummaryDrafts` in Application, and the page keeps only the generation and revision it opened under.
- The four maintainability items of STATUS.md (EXC-3, EXC-4, the ConversationService extraction, splitting `AnswerRunner.RunAsync`) are Application code; C1-6 and C2 judge them. Seen from Desktop, EXC-4 holds and no view model makes it worse: every handler on those events only asks a throttle for a reload (`ConversationListViewModel.cs:100-104`, `ConversationViewModel.cs:566-582`, `ShareViewModel.cs:370-381`).

## Not looked at

- `SpatialLayout` (2,239 lines in five files) beyond its inputs and outputs. Two of the three red budgets of `mechanical.md` M-1 are its own; nothing here explains them.
- Read in outline only (names, comments, bindings): `SettingsHomeView.axaml`, `SummaryNetworkHomeView.axaml`, `AnswerView.axaml.cs` past its constructor and data-context handling.
- Not read: `WorkspacesViewModel`, `McpServersPanel`, `UsageStatisticsViewModel`, `ShareViewModel` and `ImportViewModel` beyond the lines cited, `WorkspaceNewsViewModel`, `SummaryLinksPanel`, the styles and themes, `Markdown/`. `ExitCoordinator` is P1's; `Workbench`, `PageFactory` as a list, `AppStartup` and the dialogs are C1's.
- Seen and left below the bar: the conversation page reads its content in about a dozen awaited calls on each reload (`ConversationViewModel.cs:595-657`), one of them the whole workspace's list for the titles of continuations (`:686-693`). No cost was measured. `NewConversationViewModel` guards its reloads with a counter of its own (`:481-499`) where the other pages use `SerialRefresh`.
- Whether the row template of C3-1 is what broke the open budget was not measured: nothing was built or run. No claim here rests on a test result.
