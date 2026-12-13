# C3: Hotspots in Desktop

Health check before 1.0.0. Reviewer C3, code area, lens "hotspots in Desktop". Audited commit `0bb7a90` (version 0.9.0), 2026-12-08. Method: `docs/history/design/health-check-0.7.md` §2, §4, §5.3, §7.

Nothing was built or run. Every statement here is read from code and from git history. Nothing in it is a claim about Windows behaviour.

## What was read

The first twelve Desktop rows of `docs/reviews/health-1.0/facts/hotspots.csv`, each file whole, with its history since 2026-11-01:

| File | Lines | Commits | Fix commits | Tasks |
| --- | --- | --- | --- | --- |
| `ViewModels/Pages/SummaryNetworkHomeViewModel.cs` | 1,375 | 49 | 3 | 23 |
| `Views/Pages/SummaryNetworkCanvas.cs` | 1,404 | 40 | 5 | 13 |
| `ViewModels/Conversations/ConversationViewModel.cs` | 1,000 | 51 | 3 | 36 |
| `Views/Conversations/ConversationView.axaml` | 661 | 46 | 2 | 33 |
| `Views/Pages/SummaryNetworkHomeView.axaml` | 709 | 39 | 1 | 19 |
| `ViewModels/Pages/ModelSettingsViewModel.cs` | 923 | 21 | 1 | 15 |
| `ViewModels/Conversations/ConversationListViewModel.cs` | 946 | 20 | 1 | 17 |
| `ViewModels/Conversations/MessageItemViewModel.cs` | 626 | 29 | 0 | 24 |
| `Views/Pages/SettingsHomeView.axaml` | 358 | 48 | 1 | 33 |
| `Views/Conversations/ConversationView.axaml.cs` | 741 | 18 | 1 | 11 |
| `ViewModels/Conversations/NewConversationViewModel.cs` | 621 | 20 | 2 | 13 |
| `Views/Conversations/AnswerView.axaml.cs` | 631 | 19 | 1 | 11 |

Also whole: the three other parts of the network page's view model (`SummaryNetworkHomeViewModel.Extend.cs`, `.Recaps.cs`, `.Suggestions.cs`), `SummaryNetwork/NetworkSelection.cs`, `ViewModels/HintRequest.cs`, `ViewModels/Conversations/MessageListReconciler.cs`.

In part, where a trail led: `Core/Branches/BranchSource.cs`, `Core/Conversations/ContentBlock.cs` (the quoted passage), the suggestions part of `SummaryNetworkHomeView.axaml`'s neighbours, `docs/reviews/perf-20261207/README.md`, `docs/changes.md`, `STATUS.md`, the earlier batch `docs/reviews/health-0.7/c3-hotspots-desktop.md` and its `README.md`, `facts/types.csv`, and the tests that build a `MessageItemViewModel`.

Not read: the code-behind `SummaryNetworkHomeView.axaml.cs` beyond its size, `LinkSuggestionsPanel.cs` beyond its public members, and the layout code under `SummaryNetwork/` (not in the twelve rows).

## The earlier findings in this lens

| Earlier finding | Verdict | Evidence |
| --- | --- | --- |
| C3-1 a message row builds every part | **Done, in a smaller shape than settled.** The gain is measured: opening 200 stored turns fell from 6.0 s to 1.8 s (`docs/changes.md` 0.8.16, commit `232680e`). What was built is a lazy host written inline for each part, not "two row templates and one host". The rest is C3-2 below. | `ConversationView.axaml:252-649` |
| C3-2 the sidebar's tree | **Done; the cut was right.** `ConversationTree`, visible rows, folds and a virtualized list (`6727a48`, `79c2f1a`). | `ConversationListViewModel.cs` |
| C3-3 the settings page in one file | **Done; the cut was right.** The file fell from 681 to 358 lines; each section has its own view, `SettingRow` and `SettingChoice` carry the row pattern (`42dbeb9`). One section added later, quoting, has its panel view model but keeps its markup inline (`SettingsHomeView.axaml:280-313`). Below the bar. | `Views/Pages/Settings/*` |
| C3-4 what is drawn is keyed twice | **Done.** One map `_dotOf` keyed by conversation (`1730c9a`). | `SummaryNetworkHomeViewModel.cs:289` |
| C3-5 the canvas paints and hit-tests in parallel code | **Done; the cut was right.** One `Pass` per paint, one `Hit(point)` used by press and by move (`a24d926`, `a536559`). | `SummaryNetworkCanvas.cs:198-254` |
| C3-6 selection and request lines on the network page | **Done for selection and for the request line; not done for the panel.** `Choose(NetworkSelection)` is the one setter and `HintRequest` serves four places (`c4d4833`). The settled "`RecommendedNodesPanel` comes with Extend" did not happen: Extend merged as a third partial file (`04fa579`), and no such type exists. Carried into C3-1 below. | `SummaryNetworkHomeViewModel.cs:322-350`, `.Extend.cs` |
| C3-7 the model form's dirty check | **Done; the cut was right.** `ModelFormDraft` with `Snapshot()` and `Apply()` (`8aa2ca7`). | `ModelSettingsViewModel.cs:194-225` |
| C3-8 optional services on pages | **Done for pages; not for the message row.** Pages take required services (`9f33a9b`). `MessageItemViewModel` still has seven optional constructor parameters and five init callbacks. That part was settled "with C3-1" and is in C3-2 below. | `MessageItemViewModel.cs:87-97` |

**The "ranked code findings" entry of `STATUS.md` "Next steps"** (lines 44-48) still lists C3-1 as open, "after the measuring of M-1". So does the status table of `docs/reviews/health-0.7/README.md`. Both are out of date: the measuring was done and the change merged in 0.8.16. The entry is no longer the right cut. What is left of the ranked list in this lens is the two smaller shapes below, and they are ordinary work, not a ranked debt.

## What is sound

- **The network page's selection.** One `Choose` sets what is selected and what follows from it; a newcomer has one place to read.
- **The canvas.** One geometry pass feeds painting and hit-testing, so what is drawn and what is clicked cannot drift. The five fix commits in its history are all before that change.
- **The sidebar.** The tree is a type of its own, the list is virtualized, and folds are stored state with one reader.
- **The model form.** One record says what "changed" means; reload and leave-page checks compare it.
- **The settings page.** A section is a view plus a panel view model; adding one is local.
- **Pages name what they need.** `ConversationViewModel` takes 17 required services and `SummaryNetworkHomeViewModel` 16. The number is high, but nothing is optional and a missing one fails at compile time.
- **`HintRequest`, `SerialRefresh`, `UiThrottle`.** Small shared pieces that the hot files do use.
- **`MessageListReconciler`.** Rows are updated in place by one class, and it is the only writer of a row's page-level state.
- **`ConversationView.axaml.cs`.** Long, but one subject: where the reader is and what is rendered around it. Its history has one fix.

## Findings

Three findings, ordered by cost. None is a defect a user can see today.

### C3-1: What the network's details show of the selected dot is state of the whole page

**Problem.** The details panel of the summary network shows one selected dot: its node, its recap, its questions, the requests the user can make for it. All of that is held as members of the page's view model, next to the canvas, the legend, the list view, search and linking. The view model is 1,910 lines in four partial files with 84 public members and 16 constructor parameters; at health-0.7 it was 1,412 lines and 64 members. The growth is the return-and-review work, and each feature added a member group in the same shape.

**Evidence.**

- Two request groups written in parallel. Recap: `_recapAsked`, `RecapHints`, `ShowsRecapRequest`, `CanWriteRecap`, `ShowsRecapHints`, `RecapRequestStatus`, three commands, `RefreshRecapRequest` (`SummaryNetworkHomeViewModel.Recaps.cs:99`, `:138-183`, `:211-229`). Extend: `_extendAsked`, `ExtendHints`, `ShowsExtend`, `CanExtend`, `ShowsExtendHints`, `ExtendStatus`, three commands, `RefreshExtend` (`.Extend.cs:17`, `:57-106`, `:111-137`). A third copy of "which dot was asked" is `_selectedWhenAsked` and `_asked` (`.Suggestions.cs:15-16`).
- Because the state outlives the selection, each awaited call checks afterwards whether the dot is still the selected one (`.Recaps.cs:172-175`, `:299-302`; `.Extend.cs:71`).
- `ExtendHints { get; private set; } = null!` with `if (ExtendHints is null) return;` in `RefreshExtend`: an order-of-construction dependency between partial files.
- 42 hand-written `OnPropertyChanged(nameof(...))` calls and 16 `ViewChanged?.Invoke` across the parts; `ShowsDetails` and `ShowsDetailsButton` are raised from seven places.
- The view: the details panel is 325 lines (`SummaryNetworkHomeView.axaml:132-457`), five panels stacked and hidden, 16 bindings of the form `Selected.X, FallbackValue=...` because the panel exists while nothing is selected, and five reaches to `$parent[v:SummaryNetworkHomeView].DataContext`.
- `LinkSuggestionsPanel` shows the shape already exists: it is a view model of its own. It still carries its own running, note and retry members while four other places use `HintRequest`.
- The recommended nodes are in the main file (`:247-279`, `:588-676`, `:966-1104`). Health-0.7 settled that they become a panel "with Extend"; Extend merged without it.

**Cost.** Two of the file's three fix commits are in this state: a recap replaced under the pointer on reload (`4629cd2`) and request failures that did not show (`5b31264`). The next feature on a dot adds a fourth group and another "still selected" check. A newcomer who wants to change what a dot's details show has to read the page to find which of 84 members belong to it.

**Better shape.**

- `DotDetailsPanel`: a view model made in `Choose` for the selected dot and dropped when the selection changes. It owns the node detail, the recap, the questions and the recap request. Its lifetime is the selection, so the "still selected" checks go, and its view (`DotDetailsView.axaml`, typed, no `FallbackValue`) exists only while a dot is selected.
- `DotRequest`: the dot that was asked plus a `HintRequest`. Recap and extend each hold one.
- `RecommendedNodesPanel`: the offer, its node views, refresh, hide, ignore and extend, as `LinkSuggestionsPanel` is. `LinkSuggestionsPanel` takes a `HintRequest` in place of its own lines.
- The page keeps the canvas data, the selection, the legend, the list view and navigation.

**Size.** M, in three steps that each merge alone (request type; recommended nodes; dot details). Protected by `SummaryNetworkDetailsTests`, `RecommendedNodesUiTests`, the recap and extend UI tests and `SummaryNetworkPageTests`. Control names in the view stay, so the UI tests need no change.

### C3-2: A message row is one template with a lazy-host idiom written eleven times, and its actions arrive as twelve callbacks

**Problem.** The row of a conversation has parts (question bubble, quotes, attachments, answer, reasoning, activity, approval, citations, error notice, and so on), but the code has no such unit. There is one view model type for question and answer, one `DataTemplate` of about 400 lines nested about eight levels deep, and the rule that keeps opening fast ("a part is built only when it first shows") is an idiom repeated inline.

**Evidence.**

- `ConversationView.axaml:252-649` is the one template. Eleven parts are each written as `<ContentControl Content="{Binding}" ClipToBounds="False" IsVisible="{Binding HasX}">` with a `ContentTemplate` whose inner element repeats the same `IsVisible`. The file has 81 `IsVisible=` attributes.
- Parts outside the idiom are built for every row whatever its role: the question bubble and the question's copy and take-back buttons (`:333-348`). `<v:AnswerView IsVisible="{Binding IsAnswer}" />` (`:447`) is a leftover test of role inside an answer-only part, and `AnswerView.axaml.cs:255` still says the template hosts the view for questions too.
- `MessageItemViewModel` has 96 public members (86 at health-0.7). Its constructor takes seven optional parameters, six of them callbacks (`:87-97`); five more callbacks are init members. `ConversationViewModel.NewItem` passes them by position (`:928-950`). `Decide` calls `_decide?.Invoke` and then clears the pending approval (`:252-259`), so a row built without the callback drops a decision silently.
- `AnswerView` finds its page by `FindAncestorOfType<ConversationView>()` in five places (`:294`, `:371`, `:465`, `:580`, `:595`).
- Nothing in the default test run pins the lazy rule. Only the budget "conversation: open 200 turns" in the separate performance workflow would show a part added without the wrapper.

**Cost.** This is the file most answer features edit: 46 commits from 33 tasks, 15 commits in the last five days (quoting, take back, hover actions). Each new part means copying eight lines correctly, and a part added the plain way is paid for by every row. The gain of 0.8.16 rests on a convention a newcomer cannot see.

**Better shape.**

- A small `Part` control: a `ContentControl` with one `When` property that sets visibility and builds its content on first show. The eleven hosts become one line each, and the rule has a name and one place.
- Two row templates chosen by role, question and answer, on the same view model. The question row stops building answer parts and the answer row stops building the bubble.
- One required `MessageActions` parameter (with a `None` for tests) in place of the twelve callbacks; `AnswerView` asks the same object in place of walking up the tree.
- Remove the stale comment.

Splitting the view model itself is not proposed: health-0.7 settled that one type is right, and the reconciler depends on it.

**Size.** S for `Part` and the two templates; M with `MessageActions`. Protected by the conversation, branch, run and quote UI tests, which find parts by name; `GalleryTests`; and the 60-turn and 200-turn opening budgets, which should be run once before and once after.

### C3-3: A place in an answer has three records and three reveal paths

**Problem.** "This passage of this answer" is one concept: a message, a block, an anchor, the anchor's format version and the render profile. It is declared three times and revealed by three paths that grew one after another.

**Evidence.**

- `BranchSelection` and `BranchSource` (`src/Mindweave.Core/Branches/BranchSource.cs:9`, `:16`) and `QuotedPassage` (`src/Mindweave.Core/Conversations/ContentBlock.cs:142`) carry the same five fields.
- `ConversationViewModel.Quote` copies them by hand from a selection into a quoted passage (`ConversationViewModel.cs:394-401`).
- To reveal a quoted passage, the view builds a branch source that is not one, with the page's own id twice and an empty quote: `new BranchSource(page.Id, page.Id, passage.Message, passage.Block, string.Empty, passage.AnchorJson, passage.AnchorFormatVersion, passage.RenderProfile, default)` (`ConversationView.axaml.cs:709`).
- Three entry points: `TakeSourceFocus` (`ConversationViewModel.cs:328`) to `RevealSource` (`ConversationView.axaml.cs:385`); `TakePassageFocus` (`:334`) to `RevealPassage` (`:421`); and the `RevealRequested` event to `OnRevealRequested` (`:683-721`). Each has its own fallback when the place is not found: a notice, the top of the row without a word, or a different notice.

**Cost.** Smaller than the two above, and no defect was found. Quoting (0.8.x, commits `0154025`, `269cd9d`, `413dd78`) added the third record and the third path by copying. The next feature that points at a passage (a recap or a search result that opens at its place) will copy a fourth time or dress its data as a branch source again. A change to the anchor (a new format version) has three records and two hand copies to follow.

**Better shape.** One `PassageAnchor` record in Core (message, block, anchor, format version, render profile). `BranchSelection`, `BranchSource` and `QuotedPassage` each hold one; stored columns and JSON stay as they are. `AnswerView` reveals an anchor, not a branch source. `ConversationView` has one `Reveal(place, whenMissing)`, and the three entry points call it with their own notice.

**Size.** S to M: a mechanical change across Core, Application and Desktop with no stored name touched. Protected by the branch source tests, `QuoteFlowTests`, the passage focus tests of search by meaning, and the anchor round-trip tests in Core.

## Seen, and not reported as findings

- **The canvas on a pointer move.** Every move runs a hit test over all dots and starts the 16 ms motion timer; a paint builds text for every label with no culling. The performance batch measured opening the page of 1,000 conversations, not a frame or a pointer move. This is a question for a measurement, not a design finding, and it was not measured here.
- **Reloading a conversation** still makes about a dozen awaited reads, one of which lists the whole workspace for continuation titles (`ConversationViewModel.cs:809-891`, `:919-926`). No measured cost.
- **`NewConversationViewModel`** counts its own loads (`:413-431`) where `SerialRefresh` would do. Same as at health-0.7; below the bar.
- **The sidebar's row menu** repeats the page's actions (`ConversationListViewModel.cs:383-570`). It belongs to the duplication lens.
- **The quoting section's markup** is inline in the settings page while every other section has a view.
