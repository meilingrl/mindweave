# Decision log

Handover §4 lets the implementer decide certain choices, which must stay adjustable. Each entry states the choice, the reason, and when to reconsider it.

## D-001 Runtime and dependency versions (2026-10-25)

.NET 10 (LTS), Avalonia 12.1.4, LiveMarkdown.Avalonia 2.5.1 (introduced in S2), CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.DependencyInjection/Logging 10.0.13, Microsoft.Data.Sqlite 10.0.13, xunit.v3 3.2.2 + Avalonia.Headless.XUnit 12.1.4. LiveMarkdown 2.5.1 requires Avalonia 12; the sample app has been verified on this combination, and the test combination is the same as the sample's. All versions are kept in one place, `Directory.Packages.props`.

## D-002 Primary keys and time (2026-10-25)

UUIDv7 text primary keys; time as UTC Unix milliseconds. See [data relationships](data-model.md).

## D-003 Synchronous level (2026-10-25)

WAL + `synchronous=FULL`. With NORMAL, a process crash also loses no committed transaction; only a power loss may lose the last few. This app writes sparsely, so the cost of FULL is negligible, and in return we get the simple promise "saved means on disk". Re-evaluate if the S1 checkpoint frequency causes noticeable stalls.

## D-004 All migrations in a single transaction (2026-10-25)

All pending migrations commit in one transaction, so the database never stops at an intermediate version. The cost is that migration steps may only use statements that can run inside a transaction (architecture §12.2 already restricts them this way).

## D-005 Keep 5 migration backups (2026-10-25)

This applies only to backups made before a migration; routine backups are not in the scope of the first release.

## D-006 Reads run inside a single snapshot (2026-10-27)

`SqliteDatabase.ReadAsync` does all its work in one read transaction. Once message content is split into two tables, message rows and content blocks, multi-statement reads must be consistent. Putting this in the database layer instead of in each query means that later multi-table reads (branches, summaries) get the guarantee automatically. Under WAL a read transaction does not block writes; the only cost is that a snapshot is kept for the duration of the read.

## D-007 Trace writes are best-effort (2026-10-27)

A failed `ai_request` write is only logged. It does not affect the answer's final state and does not enter the storage health state. Losing a diagnostic record is acceptable; failing to save an answer because of diagnostics is not. Re-evaluate if the D2 diagnostics UI needs "the record always exists".

## D-008 Finished answers are parsed whole; answers being generated are built incrementally (2026-10-27)

LiveMarkdown takes two kinds of input: the whole text, `MarkdownDocumentUpdate.Full`, and the incremental `ObservableStringBuilder` (parsed in the background, then the control is updated incrementally). Finished answers are always parsed whole: the layout depends only on the text and the rendering configuration, so after a restart anchors are restored against the same layout. An answer being generated only grows by appending, so it is built incrementally, which avoids rebuilding the whole control each time. When an answer is written in its final state, the page swaps in a new message item, and the view switches from incremental to whole with it.

## D-009 Questions in child conversations put the quotation first in what is sent (2026-10-27)

For the first question of each branch conversation on the chain, the material sent starts with “关于上文中的这段内容：” ("About this passage above:") followed by the selected text, quoted line by line. The stored question stays in the user's own words. Only the first question gets the prefix: later questions are already in the same context, and repeating the quotation wastes budget. The title request carries the quotation too, so the branch title points at the passage being explored.

## D-010 The reading position is recorded at the character on the "reading line", with an in-line offset (2026-10-27)

The reading line is 8 px below the top of the viewport. The record holds the message ID at that point, the source text block (the block range, as for anchors, plus an index), the character position, and the distance from the reading line to the top of that character. For a question, or a place without text, only the offset from the top of the message is recorded. Recording only the character makes a restore snap to the start of the line, off by up to one line (10 px measured); with the offset, a restore under the same layout is exact. When the layout changes, the position returns to the character if it still exists, to the top of the message if the block does not, and to the end if the message does not.

## D-011 Token estimates: counted by character, deliberately high, calibrated by measurement (2026-10-27)

We do not bring in each model's tokenizer (large, and it changes with the model). Each CJK or other non-ASCII character counts as 1 token, every 3 ASCII characters as 1 token, plus 4 per message and 16 per request. Calibration uses the `prompt_tokens` returned by DeepSeek's official service: across 12 real requests, the estimate for the larger requests was about 1.4–1.5 times the actual count. When each request first added only 3, the smallest request was underestimated (estimate 56, actual 62); after changing it to 16, no estimate was below the actual count. Estimating high costs a slightly earlier compression; estimating low gets the request rejected by the service. The real-service tests keep checking that "the estimate is not below the billed count".

## D-012 Compression runs in the answer task's own execution slot (2026-10-27)

The context summary request is not queued as a separate task. It is a preliminary step of the answer task: in the same execution slot, first the context summary, then the answer. This way there is no deadlock where "the answer holds the slot while waiting for its own context summary task", the global limit of two concurrent tasks is unchanged, and stopping the answer also stops the context summary. The context summary request is recorded in `ai_request` under the answer task, so `generation_task.kind` needs no new type (it has a CHECK constraint; adding a type means rebuilding the table).

## D-013 Only parse usage the service returns on its own; do not request it (2026-10-27)

Not every compatible service accepts the Chat Completions `stream_options.include_usage`, and sending an unknown field may get the whole request rejected. `usage` is recorded in `ai_request` only when the service returns it on its own, to check the estimates and for diagnostics.

(Changed to requesting it on 2026-11-13, health check gap-unprompted-1.) The statistics page (item 6) and the per-model token calibration both depend on usage, and services that follow OpenAI's semantics return it only when `stream_options.include_usage` is requested. It is now requested by default. When a service rejects it with a 400 because it does not recognize the field (the error message mentions `stream_options`), the same request is sent again without it. The official OpenAI API has still not been tested directly.

## D-014 Formulas use LiveMarkdown.Avalonia.Math 2.5.1 (RaTeX) (2026-10-27)

During the S3 trial the user pointed out that LaTeX was not rendered. LiveMarkdown itself has no formula support; the companion package by the same author, `LiveMarkdown.Avalonia.Math`, uses RaTeX to render inline `$…$` and block `$$…$$`. RaTeX ships a native library covering macOS arm64/x64, Windows x64 and Linux (CI); the licenses are Apache-2.0, MIT, and SIL OFL for the KaTeX fonts. In the layout a formula is a single object placeholder character, so anchors work as usual. When quoted text is captured, the placeholder characters are restored in order to that block's LaTeX source, so quotations sent to the model do not lose formulas. The rendering configuration identity changes to `livemarkdown-2.5.1/math-1`. Anchors with the old identity are still restored where possible: validation is based on the content and layout hashes, so answers without formulas keep the same layout, and answers with formulas that fail validation degrade according to MW-C13.

## D-015 Output limit for context summaries and one internal retry (2026-10-27)

One compression failed during a trial. The same request from the trial database was replayed 8 times (`deepseek-flash`, limit 4,096): reasoning used 718–4,096 tokens, and 2 runs hit the limit, one with no text at all and one with only a truncated context summary of 179 characters (the old code would have used it as a success). The fix: the limit becomes 16,384 (3 measured runs of the same request used 533–2,677 for reasoning); a context summary is used only when the service finished normally (not `length`) and it is not empty; when it is truncated or empty, it is requested once more inside the same answer task. What is retried is a preliminary step inside the task, not a resend of the user's question, so it does not conflict with "no automatic resend after a restart".

## D-016 Formulas also recognize backslash delimiters (2026-10-27)

When S3 was retested, the model wrote a block formula as `\[ … \]`, and the UI showed "[" followed by the LaTeX source: Markdown reads `\[` as an escaped square bracket. Many models use `\(…\)` and `\[…\]` by default, so the shared parsing pipeline enables the formula package's own `UseExtendedMathematics`, and all four kinds of delimiters render as formulas (streaming and finished answers use the same pipeline). The answer text is not rewritten, so anchor offsets are not affected; when quotations restore LaTeX, they recognize these two delimiters too. The cost is that a literal `\[` square bracket in the text will be taken as a formula, which is very rare in chat answers. The rendering configuration identity changes to `livemarkdown-2.5.1/math-2`; anchors with `math-1` are still restored where possible, and answers containing backslash formulas degrade according to MW-C13.

**Note (2026-12-07):** the identity has changed since; `SourceAnchors.RenderProfile` names the current one (`livemarkdown-2.5.1/cjk-emphasis-1` from 2026-11-22), and the comment beside it says which older profiles still restore (low triage docs-5).

## D-017 Read status, reading position and input for summaries (2026-10-28)

- **Read:** the largest share of the text that has entered the viewport reaches 90%, and the version has been shown for a full 8 seconds during this opening (the "threshold, and dwell time for short text" that handover §4 delegated). Both are required, so a short text that fits on one screen is not "read as soon as it opens", while reading a long text normally takes well over 8 seconds. The manual toggle can be changed at any time; a version saved after a manual edit is marked as read.
- **Reading position:** summaries store a scroll position per version, not an anchor locator as conversations do. Summaries have no "branch from selection" (MW-C04 does not offer it in the first release), so they need no verifiable anchor; version text is never rewritten, so a scroll position is enough.
- **Input:** only this conversation's covered range is sent. The branch's source quotation and source answer are sent as one separate system note, labelled “只用于理解背景，不要总结” ("only for understanding the background; do not summarize"), not as conversation turns, so that the model does not write ancestor content into the summary. When the budget is exceeded, the S3 planning and context summary are reused, inside the summary task's own execution slot.
- **Output:** limit 16,384 (for the reasons in D-015); the first line is “标题：…” ("Title: …"), and the rest is the body. Only a result that finished normally with a non-empty title and body is accepted; otherwise the task fails and leaves no version.
- **Same-name normalization:** NFKC, trim leading and trailing whitespace and punctuation, collapse whitespace, case-insensitive; synonyms are not merged. The naming request gets each node's current title, the first 600 characters of its body and the existing names, and the result is written as "base name－distinguishing word".

## D-018 The summary network canvas is custom-drawn; keyboard and screen-reader access go through the list view (2026-10-28)

Architecture §11.1 says "background and edges custom-drawn, nodes as lightweight ordinary controls". The first release draws the nodes too: with few nodes the difference is small, but one shared coordinate transform, hit testing and drawing are simpler, and text and edges do not drift apart when zooming. The cost is that nodes on the canvas have no per-node accessibility semantics. For this reason the S4 list view stays (toggled with “列表” ("List") in the toolbar): each summary is an ordinary button that can be used from the keyboard and read aloud, with its markers written as text. On the canvas, too, state does not rely on color alone: unread nodes have a small solid dot, candidate updates add "↻" after the short name, selection adds a dark outline, and the details panel spells everything out in full. If dragging is delivered later, or keyboard navigation inside the canvas is needed, nodes will be replaced with controls.

## D-019 Short names for summary network nodes, and the reference layout for new nodes (2026-10-28)

- **Short names** (the user's feedback after trying S4): each version also stores a short name of 2–8 characters, generated together with the summary (a line “短名：…” ("Short name: …")). Nodes show the current version's short name; the full name is in the details. For older versions, or when this line is missing, the first 8 characters of the title plus "…" are used. Short names take no part in same-name naming. Migration v7.
- **New nodes use the in-memory layout as reference** (MW-C12 requires this to be written down): when the summary network is open and has an unsaved arrangement, a new node is placed next to the source node the user sees, and that row is saved directly. If the user later chooses “不保存” ("Don't save") for that arrangement, the new node's saved position is near the parent's arranged position, so after reopening it may be a little farther from its parent; the position is still valid and can be arranged again. When there are no unsaved changes, the in-memory layout is the saved layout, and there is no difference between the two.
- **Layout parameters:** layer spacing 170, group padding 160, 40 rounds of collision correction, zoom 0.25–2.5 (no more than 1.5 when fitting), fit margin 48. Label widths are estimated by character (CJK characters 14, ASCII 8) rather than measured from the font, so the same input gives the same coordinates on different machines.

- **Note (2026-11-24):** replaced in part by D-035: places are kept per exploration, nothing is arranged by hand, and the layout parameters above are no longer used.

## D-020 UI polish is a separate stage after S6 (2026-10-28)

After trying S5, the user pointed out that the summary network page is clumsier than the sample confirmed before development (`prototypes/network-layout`); that read and unread are not visually clear; and that the layout and details of pages such as starting a branch conversation and summaries are not good enough. There were no functional problems. The user decided: after S6 is finished, do one focused UI polish stage (recorded as S7); during S6, do no UI rework, and implement new pages in the existing style, aiming only for usable.

Scope of S7 (each page first gets before and after screenshots; work continues only after the user confirms the look):

- **Redo the summary network page in the sample's visual language:** dark canvas and edge colors, enlarging on hover and brightening adjacent edges, highlighting the source path back to the root on selection, labels beside the dots, hiding secondary labels when zoomed out, rings around search matches. Only the display changes; the tested behavior of layout, saving, viewport and the leave prompt stays the same. Dragging nodes (including neighbor springs) comes only after separate "manual position" rules are set.
- **Read/unread:** unread is a solid bright dot + bold label + accent-color badge; read is a hollow circle with a gray label. The page gets a one-line legend; the summary list and the details panel use the same convention.
- **Branch conversations, the summary page, the conversation page and other S1–S6 pages:** unify spacing, hierarchy and button positions, adjusting page by page against screenshots.

From now on, every stage report states which screens are only a usable first version, and whether they are scheduled for polish.

## D-021 Deep restore restores the whole path; E5 is not in the first release (2026-10-28)

The user confirmed during the S6 design (the interaction review MW-C18 requires):

- **An archived conversation cannot generate a summary directly**; instead it offers “恢复并总结” ("Restore and summarize"). Existing summaries can still be read, edited, adopted, and have versions deleted as usual. Asking, branching and retrying likewise go through “恢复并继续” ("Restore and continue").
- **Restoring a conversation that is hidden because an ancestor was archived restores the whole path**: it also clears the mark on the archived ancestors along the path, and the confirmation dialog first lists those ancestors and the number of other branches that reappear as a result. Separate archives outside the path are not affected. The option "restore only the conversation itself, with ancestors grayed out" was not adopted (its visibility and re-archiving semantics are more complex).
- **The E5 exchange package is not implemented in S6**; it is left until after the first release. Export uses a separate formatter and does not serialize stored records directly, so adding E5 later needs no rework. Requirements §8.3 and architecture §8.1 state that the first release has no project package.

## D-022 Both light and dark, switchable (2026-10-29)

At the start of S7 the user was given three options: make only the summary network page dark like the sample, make the whole app dark, or make everything light. The user chose "both, switchable". Implementation: on the settings page, “外观：跟随系统／浅色／深色” ("Appearance: system / light / dark"), defaulting to following the system and taking effect immediately. In dark mode the whole app uses the sample's colors, and the summary network page matches the sample. In light mode the summary network page keeps the sample's behavior (hover, selected path, search rings, labels on the right, labels hidden when zoomed out), with light colors. All colors are referenced only through light/dark theme resources of the same name; the custom-drawn canvas does not hard-code colors either. Read and unread are distinguished by the same shapes in both themes (solid = unread, hollow = read), not by color alone.

## D-023 Round 2 acceptance feedback: manual node dragging delivered early; less explanatory text in the UI (2026-11-02)

After the round 2 acceptance of S7, the user gave 8 points of feedback and agreed to do them together with round 3 of S7:

1. The left sidebar can be resized and collapsed (its width and collapsed state are remembered).
2. Remove the explanatory text in the appearance settings (“立即生效……” ("Takes effect immediately…"), “跟随系统……” ("Follows the system…")); the three radio buttons become a compact segmented control.
3. Model services offer preset URLs, so not everything has to be typed by hand.
4. After the model list is fetched, the candidates should show directly, without first typing a correct prefix.
5. The stop button after sending shows only an icon, without the text “停止” ("Stop").
6. The button for creating a branch from selected text is fixed at the bottom of the page; it should appear next to the selection instead.
7. Nodes in the summary network can be dragged.
8. Both questions and answers show their time and can be copied with one click.

Two things were settled from this:

- **Manual node dragging is delivered in S7** (requirements §3 originally listed it as after the first release; the user has now scheduled it). The behavior follows the rules already written in the architecture's "Layout" section: the end of a drag produces a layout waiting to be saved, using the same coordinates and save path as “整理布局” ("Arrange layout"), with the same leave prompt; panning, zooming and showing everything produce no pending-save state. No physics effects such as neighbor springs.
- **Less explanatory text in the UI; let the controls guide the user**: remove hint sentences that restate what a control does. Keep only information the user would misunderstand without seeing it (errors, the consequences of irreversible operations, explanations the requirements explicitly demand). Common interactions (stop, copy, collapse) use icons with hover tooltips. Every page is checked against this rule from now on.

**Note (2026-11-24):** dragging nodes was removed with D-035.

## D-024 Round 4 acceptance feedback: deleting a whole workspace, answer timing, sidebar state, branch markers (2026-11-03)

After the S7 acceptance on Windows by the checklist, the user gave 5 points of feedback (2026-11-02) and made choices on three of them:

1. **A workspace (主题) can be deleted, as a whole**: together with all its conversations (including branches and archived ones), summaries and layouts. A backup is made automatically first, and if the backup fails, nothing is deleted; the user must type the workspace name to confirm; the deletion is refused while an answer or summary is being generated or is queued. **This is inconsistent with requirements §6.1 item 1 (see also §8.2, §9.5)** (the first release does not offer deleting a whole workspace); the user must decide whether to correct the requirements on `main`, see "Pending decisions" in TRACK. The backup before deletion takes no part in the rotation of upgrade backups and is kept indefinitely; when the app opens, there is no way to restore from such a backup (a new feature, not done).
2. **Answer timing**: while generating, a live seconds count is shown; when finished, the total time stays next to the timestamp (“用时 14 秒” ("took 14 s")); failed or stopped answers do not show a time. The data comes from the existing `created_at`/`completed_at`, so no migration is needed.
3. **Sidebar conversation state**: a spinner while generating; an answer that finished while another conversation was open shows a “有新回答” ("new answer") dot (kept after a restart, cleared when the conversation is opened); needing attention (failed, interrupted) takes priority over a new answer. When the sidebar is collapsed, the expand button gives the same indication.
4. **In dark mode, the highlight when returning to the source is hard to see**: a defect. The highlight color is taken from the theme the control is actually in, and is reset when the theme changes; in both themes the contrast between text and highlight is at least 4.5:1.
5. **In long conversations, branch entry points get buried**: next to the scroll bar, answers that have branches are marked by position; clicking a mark scrolls to that answer's branch list. Pages without branches do not take up this strip.

**Note (2026-12-07):** item 1 is no longer inconsistent: requirements §6.1 item 1 and §8.2 now allow deleting a whole workspace. A backup made before a delete is listed under Settings › Data and storage, marked "删除工作区前" (before deleting a workspace), and can be restored there like any other backup (low triage docs-5).

## D-025 Personal information: clean up existing files, do not rewrite git history (2026-11-20)

Health check repo-scripts-9 pointed out that the repository contains personal paths, a course directory and an API relay URL, and that the author email on every commit is a personal email. The user decided (2026-11-20): **do not rewrite history**; future commits use a GitHub noreply email instead (set up by the user).

- In existing files, home directory paths become `~`, prototype commands become paths relative to the repository, the course .docx link in architecture §2.1 becomes a text description, and the relay URL in the responses-compat prototype becomes the placeholder `relay.example.com`.
- Reason: the worst case of the author email leaking is that, once public, it is collected by crawlers and receives spam or phishing email, and the GitHub identity can be linked to the accounts tied to that email; the risk is low. Rewriting history would change every commit ID, invalidating the commit IDs cited in the four tags, the documents and the Windows test records; the cost is higher than the benefit.
- When to reconsider: if the repository is to be made public without exposing the old email, create a new public repository from the current files instead of rewriting this repository's history.

- **Note (2026-11-24):** the repository is public, because of the CI quota of private repositories. The owner chose Apache-2.0 for that case on 2026-11-13, and it applies now. History stays as it is, so the author email is public in it; the noreply address for new commits is still to be set up by the user.

## D-026 Bold opens and closes beside CJK punctuation (2026-11-22)

Answers such as `的**“火箭号”**在` showed their asterisks. Under CommonMark's flanking rules, `**` between a letter and punctuation cannot open emphasis, and `**` between punctuation and a letter cannot close it. Models write this often in Chinese. The shared parsing pipeline therefore enables Markdig's own `UseCjkFriendlyEmphasis` (the markdown-cjk-friendly rule), so finished answers, streaming answers and summaries all get it. Text without CJK characters still parses as plain CommonMark; a test compares the two. The answer text is not rewritten. The rendering configuration identity changes to `livemarkdown-2.5.1/cjk-emphasis-1`; `math-3` anchors still restore, except in a block that used to show those asterisks, which fails the layout check and degrades according to MW-C13.

## D-027 Answer typography: looser body text, lighter coloured bold, bold colour as a setting (2026-11-22)

The user found answer text heavy and not clean enough, and compared fonts, spacing and bold side by side in `prototypes/text-spacing` (its README has the screenshots and measurements). Decided (2026-11-21 and 2026-11-22):

- **Fonts stay as they are**: Inter for the interface, PingFang SC first for answers. Other font sets either lost Chinese bold (any list with a Latin font first) or looked no better.
  Note (2026-12-07, low finding cross-platform-9, the owner's decision): the interface keeps Inter, and the Chinese it draws now comes from the answers' Simplified-Chinese list, which the font manager tries before the system's own fallback (`InterfaceFonts`). Before, a system in another display language could draw the interface's Chinese in a Japanese or Traditional-Chinese face. The owner approved the before/after comparison sheets the same day ("Looks good").
- **Answer body text** (paragraphs, list items, quotes, table cells) has a 24 px line height, 1.7 times its 14 px size; the font's own spacing was 1.4. List numbers and bullets share it. Headings and code keep their own spacing. The gap between answer blocks is 10 px instead of 8.
- **Bold** is lighter and coloured: Medium weight instead of Semibold, in a muted colour, so it stands out by colour and not by weight. In the light theme Semibold black was too heavy; in the dark theme weight alone did not stand out. Saturated colours were tried and rejected as too vivid.
- **The bold colour is a setting**: Settings › Appearance › “加粗颜色” (Bold colour), with Brown (the default), Slate, Sage, Plum and “与正文相同” (Same as text). Each colour has a light and a dark value in the theme resources. The choice applies at once, like the theme, and is stored under the preference key `bold-colour`; a missing or unknown value means Brown. No migration.

This does not change the requirements or the first-release scope.

## D-028 Usage goes with deleted content; no special case for one over-long message (you, 2026-11-16)

When a conversation or workspace is deleted, its usage disappears with it. During compression, a single message longer than the window is not handled separately; long text and files go through the long text / file import design (requirements v0.16 §10.4). Local models with a window of about 8k are not supported. Reconsider if small local models become a target.

## D-029 Inline reasoning stays in the answer; the output limit is a setting (you, 2026-11-21)

Reasoning that a model writes inline as `<think>…</think>` stays in the answer and does not move into “思考过程” (thinking process). The answer output limit is a setting under 高级设置 (Advanced settings), with an icon, a short explanation and a tooltip (requirements v0.23 §9.6). Since the copy audit of 2026-12-06 the short explanation is gone: the icon's tooltip says it all, including that a reasoning model's thinking usually counts toward the limit (question 55, 2026-12-11; requirements v0.73 §9.6).

## D-030 The backup taken before a deletion is not cleaned up automatically (you, 2026-11-21)

Health check storage-7. You can delete backups yourself in 设置 › 数据与存储 › 备份 (Settings › Data and storage › Backups), so automatic clean-up is not needed.

## D-031 English prompts are checked in daily use, not with a paid run (you, 2026-11-22)

Bilingual merge 3 sends English prompts when the interface is English. They are tried in daily use instead of a paid evaluation run. Reconsider if daily use shows worse answers in English.

## D-032 Progress, history and screenshots each have one place (you, 2026-11-22)

- `STATUS.md` holds only what is true now. Each merge adds a dated entry to [docs/changes.md](../changes.md). Decisions go into this log, and facts about the machines go into [workstation.md](workstation.md). STATUS.md had grown to about 2,700 words because finished work never left it.
- Requirements and architecture state no progress (AGENTS.md, "Changing requirements or architecture").
- Prototype screenshots are not kept in git (`prototypes/*/screenshots/` is ignored). Each prototype can redraw them, and the images earlier rounds were judged on stay in history. They had pushed the source package over its 10 MB limit. History is not rewritten (D-025).

## D-033 The version is raised at each finished plan step; non-release builds name their commit (you, 2026-11-22)

- Every build said "Mindweave 0.1.0", and daily builds carried no commit, so you could not tell which build was running. The version is now 0.2.0 and is raised (minor number) at each finished plan step.
- Outside a release, the line under the settings names the build: version, short commit and the commit's date, then the data channel, e.g. "Mindweave 0.2.0 · 5f50734 · 2026-11-22 · 数据通道 claude-auto". A release still shows only "Mindweave 0.2.0".
- Dev builds take the commit and date from git; `scripts/daily.sh` passes them, because it builds from a `git archive` export. A build from the source package has no git and shows only the version.

## D-034 The free trial is adopted, with no schedule (you, 2026-11-22)

- After a technical discussion, you judged the plan feasible and adopted it as evolution D9. The design is [free-trial.md](free-trial.md).
- The work comes later. No schedule is written down.
- The defaults in the design's open decisions stand until you change them: $3 a day global cap, about $0.30 per install with no renewal, tools and web search off at first, the relay address only in Release builds.
- Requirements §9.4 and architecture §7.4 change when the work starts, in a separate commit you confirm.

## D-035 Finishing the session network: positions, the old view, stability, names (you, 2026-11-23)

You chose "Finish the network" as the next line. For lifting `MINDWEAVE_SESSION_NETWORK=1`:

- **Positions: option C.** Each exploration's place and turn in the spatial view is saved; the molecule inside it is always laid out again. A new conversation changes only its own exploration, which redraws in place; other explorations stay where they were. Only an exploration that has outgrown its place moves, to the nearest free place (as built on 2026-11-23: the other order, neighbours stepping aside, moved more of what you had seen). Option A (save every dot) would let the molecules lose their shape over time; option B (save nothing) lets the picture move when anything changes. The new storage is a migration, tried on a copy of your data first.
- **The summary-only network view is not kept.** It goes when the switch is lifted. Summaries themselves are always kept; only that way of drawing them goes.
- **"Stable layout" means no large sudden shifts.** It is not a rigid picture that only grows: small local changes are allowed, and large movements of things you have seen are avoided. The requirements text (§7.3, §7.4) says this explicitly in the proposal of [session-network.md](session-network.md) §11.
- **One word: conversation.** Code and documents say "conversation" where they said "session" (`SessionNetworkGate`, `SessionWeights`, …), as the glossary already does.

## D-036 Every merge raises the version; the change log is by version (you, 2026-11-23)

- The version is `first.second.third`. Every merge into `main` raises the third number, documents-only merges included. You call a rise of the second number, when a capability you would name to someone else is finished and on by default; work behind a switch raises only the third. 1.0.0 is the first build given to other people. Each merge is tagged `v<version>`, and the change log has one section per version ([versioning.md](versioning.md)).
- Five phases are finished and tagged on their historic commits: 0.1.0 the core product S0–S6 (`0887946`), 0.2.0 the S7 interface polish (`648aac8`), 0.3.0 the original requirements completed (`05b4252`), 0.4.0 the agent platform (`6e5eb98`), 0.5.0 the bilingual product (`fbfddbd`). The builds that said "0.2.0" from 2026-11-22 are not that 0.2.0.
- This replaces the rule in D-033 that the version is raised at each finished plan step. What Settings shows stays as D-033 set it.

## D-037 Seven UI points after trying the app (you, 2026-11-23)

- **The page never follows an answer.** Sending puts the question at the top once; after that only the reader scrolls. This replaces following the newest text until its start reaches the top (direction 1, item 1). Requirements v0.26 says it (§6.3).
- **Citations and the legend are folded.** The citations list is one line with its count; the summary network's legend is an icon. The network's details fold away and can be resized, and both are remembered.
- **The network's lines are a step stronger** in both themes, quiet summary links included (D-035 made them quiet; they stay thin and dashed).
- **The context ring has three levels:** the ring, the figures on hover, the parts on a press.
- **The text width is yours to choose:** medium (800 px) by default, in Settings or by dragging the text's edge. Summaries are to follow it.
- **Settings is to lose its boxes:** plain rows with thin dividers, a category list with the find box on top, long explanations behind an icon, cost and privacy notes in sight. You judge a first version.

- **Outcome (0.5.12):** summaries follow the text width, left-aligned, and Settings lost its boxes; on/off choices stay check boxes.

## D-038 Answers to the check of the documents (you, 2026-11-24)

- **No mobile development.** Linux may be next; that is not decided.
- **The interface calls the network page Mindweave, everywhere.** It is not a network of summaries. "Summary network" stays the term of documents and code.
- **`node_layout` goes later**, in a migration after a daily build of 0.6.0 or later has been used and you are satisfied.
- **A conversation started from a recommendation** is not placed beside its basis summary; the summary link shows the relation.
- **A stopped call with side effects is recorded as unknown**, because it may have taken effect.
- **Read-only calls:** at most 4 at once in each run, with no limit across runs. Cited passages do not go into branches. The default run limits stay.
- **Later content** is a mark in the network's details.
- **The repository is public** for its CI quota, under Apache-2.0 (D-025, note).
- **Note (2026-12-06):** you approved dropping `node_layout`; migration v29 drops it.

## D-039 Sharing a thinking path is adopted (you, 2026-11-24 and 11-25)

- **One file.** A share is a set of conversations from one workspace, saved as one self-contained HTML file that loads nothing from the network.
- **Structure only unless chosen.** Without a choice a share carries titles, branch lines and dates, and no message text. With the choice it carries questions and folded answers.
- **Wider than D8's first form.** A recipient who uses Mindweave can import a shared file and keep asking, and the same mechanism carries copies between your own devices. One exchange format (seam E5) is under all three.
- **Incremental.** Importing and exporting only keep or add. Nothing is deleted automatically, and what is already there is never copied.
- **A snapshot.** The app keeps no record of shares.
- All three steps (export, import, device copies) are in the 0.6.x cycle. The design is [sharing.md](sharing.md); the page's look is the prototype in `prototypes/share-page`.

## D-040 macOS file panels block the app; trials stay bare executables (you, 2026-11-25)

- **The fault.** On macOS 27.2.1 a file panel can stop taking clicks for good. A click while its location menu is open can make macOS bring a hidden window of its own panel service to the front, over the panel, and that window takes the clicks; the app itself keeps running. You found the trigger: the window behind the panel is not constrained. It is not Mindweave's or Avalonia's fault: a program with only Apple's framework froze the same way.
- **What was chosen.** The panels of export, share and attachments are app-modal (0.6.13). In a probe with Apple's framework only, a sheet froze, a sheet over a window that takes no clicks never reacted, a separate window froze, and only the app-modal window kept working; your trial of the real app then had no freeze. Both were short: one session each.
- **What was tried and dropped.** `scripts/daily.sh trial` starting its build as an `.app` with an identifier of its own, because the first three freezes were all in bare executables and the same Avalonia probe as an `.app` kept working. That conclusion was wrong: in seven trials as an `.app` the hidden window came up every time. The change is not merged; its commit is kept, read-only, at the tag `archive/trial-as-app` (c9c2936: the script, its checks and a line in daily-build.md).
- **Reconsider** when macOS fixes the fault, or when Avalonia's picker offers an app-modal panel: `MacFilePanel` can then go.

## D-041 Import of a shared file: read-only, and only adding (you, 2026-11-25)

- **A structure-only share arrives as real, empty conversations**, which a later share with content fills. There is no separate outline.
- **A shared file only adds.** It never changes a title, the current summary version or the archived state of what is already here. "The newer one wins" holds only for copies between your own devices.
- **A conversation that arrives by import is read-only.** In your words: conflicts over the same conversation are resolved by attaching new nodes. Your question at its end starts a conversation of your own that continues from it.
- **Two continuations of one conversation** (D-039) can then arise only between your own devices, and are worked out with device copies.
- **A URL in received text needs your approval** before the model reads it.
- The note is [sharing-import.md](sharing-import.md). It corrects [sharing.md](sharing.md) where the two differed.

## D-042 Security and diagnostics are adopted; the upkeep rows are decided (you, 2026-11-25 and 11-27)

- **Evolution D2 is adopted as designed.** A failed request shows the same block everywhere, with details that can be copied. Settings gets a diagnostics page with the list of requests and the export of a diagnostic package.
- **The package is built from a list of what may enter it.** It never carries content, titles, keys, or the arguments, environment or headers of an MCP server. The dialog lists what leaves before anything is written.
- **Keys.** A key can be removed. Old keys are cleaned when settings are saved, when a task ends and at start-up. Items of this channel that nothing refers to are deleted at start-up. One command removes every key of Mindweave from the computer.
- **Erasing is one mechanism.** It makes every copy match the current data: the database is rewritten, one fresh backup is made, and the backups that held deleted content are deleted. `secure_delete` stays off, and no migration is needed.
- **Two rules for what is left for later.** A performance problem with an easy fix is fixed early, without waiting until users feel it. An architectural problem is never left. Four rows of the health check are therefore fixed now: performance-5, performance-9, architecture-4, architecture-5.
- **The 15 upkeep rows are decided.** Among them: the schema version is the only gate for stored formats; "Quit without saving" after a failed retry; a broken relationship from before a migration does not stop it; no lock files before 1.0.0; performance budgets run in CI without blocking; no coverage figure.
- The note is [diagnostics-and-upkeep.md](diagnostics-and-upkeep.md); the text is requirements v0.31 (§10.8) and architecture §17. All six increments and the upkeep are built (0.6.34 to 0.6.50).

## D-043 Reply quality is adopted: how answers and summaries are written (you, 2026-11-25 to 11-27)

- **Every answer gets answer instructions**, with or without tools: core idea first, terms defined at first use, length scaled to the question. They are defaults; the user's question wins. A branch answer gets its own part and does not answer the parent question again.
- **What the model is told about the user**: a personal note the user writes in Settings, and the titles of at most three matching summaries of the workspace. The app extracts no facts about the user.
- **Nothing new under an answer.** No suggested next questions, no clarification card, no quiz cards and no guided mode. Recommended questions for a workspace (§10.3.1) are unchanged. On a question with two readings the model names the reading it takes and the other one.
- **Runs**: stop and refine rules and the line on naming an attachment join the run instructions (version 4). Follow-up questions keep the L9 rule, with no model request to rewrite them; the summary search uses the same rule. A long page reaches the model as its opening and best-matching passages.
- **Summaries** start with a gist, are organized by concept and list key terms. No styles.
- **Evaluation**: new scenarios for explanations, a side-by-side report of two prompt versions, cost and time per scenario, size limits checked without a paid run, and an optional judge whose verdict is only a hint. The owner's reading and daily use decide what is good.
- **Three increments**: prompts and the evaluation; the note and the summary titles; long-page passages.
- The note is [reply-quality.md](reply-quality.md); the text is requirements v0.32 (§10.9) and architecture §2.3, §15.4 and §15.5. All three increments are built (0.6.37 to 0.6.39).

## D-044 Return and review is adopted (you, 2026-11-25 and 11-26)

- **One new thing is kept: the recap.** A conversation that has rested and carries weight gets a short text written by the model: one or two key points, and at most two questions left open. Every place of return shows the same recap.
- **When it is written is your rule.** Not each time a conversation is left: only after 36 hours of rest, for a conversation above the average weight of its workspace, and never a second time without new messages. The check is local; at most 3 recaps per check and 10 per day.
- **Where it shows.** At the branch entry in the parent, once the branch has a recap; as up to 3 questions left open above the recommended questions in new exploration; in the network's details. Nothing opens at start.
- **The mark is a dashed ring on the dot itself** (your choice; a line leaving the dot would look ugly).
- **The search for what you already know also covers recaps** (with D-043).
- **Extend** works on any dot with a summary or a recap and returns ordinary recommended nodes.
- **A summary may cover a conversation with all its branches.** It stays that conversation's own summary node.
- **Nothing across workspaces and no automatic categorization** (you: it is useless).
- The note is [return-and-review.md](return-and-review.md); the text is requirements v0.33 (§10.10) and the architecture's glossary, entity rows and §11. Nothing is built; three migrations come with the increments.

## D-045 Quoting, several connections, search by meaning and prompt caching are adopted (you, 2026-11-25 to 11-27)

- **Asking from anywhere means quoting, not a second place to read answers.** A shortcut in any application takes the selected text, or a rectangle of the screen when there is none, as a quote with a note. Several quotes and one question are sent together, and the answer is read in the main window. No answer in a small window (your decision).
- **One quote list, also inside a conversation.** The same list takes passages selected in an answer (the third use of evolution D7). Where a set of quotes lands is chosen when sending; the default is a new exploration.
- **Closing the main window keeps Mindweave running**, so the shortcut stays reachable. Quitting is explicit. macOS first.
- **Several connections, one current model for everything.** A picker beside the input box switches it. One setting gives background work its own model. Nothing switches on its own.
- **Local models through a local server**, not inside the app. **Messages**, then **Responses**, beside Chat Completions; Responses is checked against a local server and your relay until there is an official key.
- **Search by meaning for you and for the tools**, from one index inside a workspace. The vectors come from an embedding model on a saved connection; the setting is empty by default, and then search is as before. This answers Q13.
- **Prompt caching in three steps:** record cached tokens; keep the start of a request unchanged; mark cache points on Messages connections, kept for one hour by default.
- **Set aside:** the browser extension, Mindweave as an MCP server, a command line, a model inside the app.
- The note is [ask-anywhere.md](ask-anywhere.md); the text is requirements v0.34 (§10.11) and architecture §2.3, §7.5, §15.5 and §18. Nothing is built; two migrations come with the increments.

## D-046 Device copies are a backup, not a sync (you, 2026-11-26)

- **Your question** settled it: why solve consistency at all, when this is a backup and not a sync? The note had been written for two devices that both change and must end up alike.
- **Importing a device copy only adds.** A title, a current summary or an archived state that differs keeps this device's value. "The newer one wins" (D-039, D-041) is dropped.
- **Deletions are not recorded and do not travel.** What you deleted here and the copy still has comes back, as restoring a backup should. The deletion offer of the sharing design is dropped.
- **Questions asked on both sides in one conversation join into one line by time.** You first chose a branch attached after the last shared question, on my recommendation; an independent read showed that the same questions would then sit under different conversations on different devices. This also replaces the "separate conversation, marked" of D-039.
- **A copy holds all workspaces by default**, and every copy is complete.
- **No migration.** Two increments: save a copy, import a copy. The note is [sharing-backup.md](sharing-backup.md).

## D-047 Sharing and the manual backup are one operation; sync is a vision (you, 2026-11-27)

- **One operation.** Sharing and backup are both export to a file and import from a file. Only the scope and what import may do differ.
- **Two kinds of backup.** The backups the app makes by itself are versions of its own data inside its data folder: if that data is lost, they are lost with it. The manual backup is a file you keep, largely independent of the app.
- **Not sync.** Practical sync is networked. A file-based backup can be made to act like sync by a careful user who accepts the conflicts, but the product does not ask that of the user and does not call it sync. It is called the manual backup.
- **Sync is a vision, not ruled out.** It needs a shared cloud, server or repository, with a server side and a client side: another architecture. The manual backup is not declared to have achieved it, and Mindweave does not commit to never offering a server and real sync (evolution D10).
- **Names.** "Device copy" (D-039, D-041, D-046) becomes manual backup (手动备份) in the documents; the stored kind word `device` stays.


## D-048 Two upkeep rules settled while building them (you, 2026-11-28)

- **Interfaces with one implementation (architecture-8).** The new test found 18 that no other project uses in a signature. Six that only forwarded were removed; their callers take the one class. Twelve stay on the test's list of exceptions, each with its written reason: four places where tests put stand-ins (`ISystemShell`, `IThemeApplier`, `IUiDispatcher`, `IPageFactory`), five navigation interfaces (architecture §2 names navigation as a boundary), two narrow views of the generation coordinator (`IGenerationEvents`, `IRunSlots`) and `IToolSource` (the tool registry takes a list of sources). This narrows D-042's "removed".
- **Stored names (gap-schema-3).** A new preference key or a new JSON field only needs recording in `stored-names.txt`, since an older build passes over it. Every other change, and every removal, needs a new schema version. This narrows D-042's "the schema version is the only gate for stored formats".

## D-049 Run order, long lines, and the last two safety increments (you, 2026-11-28)

- **R8 stays.** The last request of a run offers no tools, because it is the one that writes the reply. On the Messages protocol, where tools stand first, that request misses the cache. How to keep most of the cache within R8 is settled with prompt caching step 3. (Closed in D-052, 2026-12-11: the messages miss the cache, and the miss is accepted.)
- **No guard on very long lines.** A line of 200,000 characters without spaces takes many seconds to lay out. It is too rare, and it normally comes from a bug upstream, so nothing is added for it.
- **The parts that change per request are the app's notes in a user turn, on every service** (architecture §15.5).
- **D2 increments 4 and 5 are accepted with what they need:** increment 4 (keys nothing refers to, removing every key) a run on the Windows hardware; increment 5 (erasing for good) a trial on a copy of your data first.

## D-050 Two rules from the health check before 0.7.0 (you, 2026-12-02)

- **A delete that fails with a storage error keeps its backup after an I/O error or corruption, and drops it only when the disk is full** (health check C4-6). Deleting conversations and deleting a workspace follow the same rule. After an I/O error or corruption the backup just made may be the only sound copy; after a full disk it only takes room the user needs.
- **A backup that cannot be read back after it is written is still kept, and the user is told why** (health check C4-3). The app never refuses to save a backup. The same holds for a share. The read-back runs the app's own reader on the written file before it is moved into place.

## D-051 Performance limits and the text a failed answer kept (you, 2026-12-02)

- **A performance limit means something a person would notice, or a slowdown against a measured baseline** (health check M-1). The limits chosen when the tests were written are replaced by two checks. First, CI compares each case with a baseline recorded on its own machine and flags a clear slowdown (about 25%); a slower time accepted on purpose updates the baseline in the same commit, with the reason. Second, each measured moment is placed in one of three classes: about 0.1 s for a direct reaction (a click, typing, a streamed chunk), about 1 s for opening a page, a conversation or the network, and beyond that a visible progress state. The sizes measured come from real use with a stated margin. The two present misses are profiled first; a cheap gain is taken, otherwise the measured time is recorded as accepted. The rule change in `testing.md` is made with batch 5 of the fixes.
- **2026-12-10, agreed by the owner on 2026-12-10 (question 34 of 2026-12-09, recommendation (a)):** the hosted CI runners change hardware from run to run (health check P6-3), so no baseline is recorded for them. CI checks the classes only, and the 25% comparison runs on the development Mac ([testing.md](testing.md) "Performance").
- **The model gets the text the user sees** (health check P5-3). A failed or interrupted answer that kept text is sent with the next question, marked as cut off, as a stopped answer already is. After a regenerate that failed with no text, the complete answer before it is sent, as a share already shows it.

## D-052 On Messages the last request of a run keeps its tools, with none to call (you, 2026-12-02)

- **R8 changes on the Messages protocol only** (health check P4-1; [runs-and-tools.md](runs-and-tools.md) R8). The last request of a run sends the same tools with `tool_choice: {"type": "none"}` instead of leaving them out. Anthropic refuses a request whose history holds `tool_use` or `tool_result` blocks when it defines no tools, so every Claude run that reached a limit after using tools failed. The model still cannot call a tool, which is what R8 asks. Because the tools stay at the start of the request, the tools and system text the run's earlier requests cached are read from the cache when they are the tools the request before offered and that start is long enough to cache (a provider's least cacheable start; the instructions alone are shorter). The conversation and the run's results are not: the service drops the messages cache when `tool_choice` changes (corrected 2026-12-11, below). Chat Completions and Responses keep R8 as it was, since `"none"` is not accepted by every service there (model-capabilities §5). Reconsider when a service on those protocols refuses tool history without tools.
- **2026-12-11, agreed by the owner (V15 of the fix rounds of 2026-12-09): the last request's messages miss the cache, and the miss is accepted.** Anthropic's prompt caching documentation (read 2026-12-11) says a change of `tool_choice` drops the messages cache and keeps the tools and system caches. The last request of a Claude run turns `auto` into `none`, so it sends the conversation and the run's results uncached; this entry first said the run's cache held. Such a request marks only the instructions for the cache, not the messages: a mark there would write them again at the writing price (about twice the input price for the default hour, 1.25 times for five minutes), and only a further request with `none`, after a reply with no answer, would read them. Keeping `tool_choice: auto` on that request, with the instruction alone, would keep the cache but offer tools, against requirements §10.4.4, how a run proceeds, item 3. So R8 stays and the miss is accepted: one uncached request in a run that reaches a limit, or after every tool was withdrawn. This closes the cache point D-049 left to prompt caching step 3. Not checked on a real call.

## D-053 How much of the window a summary leaves for its output (you, 2026-12-03, with the wording of fix batch 4)

- **A summary plans its input beside an output allowance of 8,192 tokens, not 16,384** (health check P5-1; requirements §6.4 item 2). D-017 reserved 16,384 for the output, taken from the input space, so on default settings a conversation past about 12,000 characters was summarized from context summaries, and on a model of about 18,000 tokens or less every 总结 was refused. The input is planned beside 8,192 (less on a small model, so that at least half the window is left for input); the request then asks for whatever output the input leaves, up to D-017's 16,384. 8,192 comes from the measurements behind D-015. Context summaries and attachment digests on a small window leave at least half of it for their reply; a part too big for one request is summarized in pieces and merged with the `compression-merge` prompt. Reconsider if a reasoning model is seen to run out of output on a summary.

## D-054 How quotes are numbered and kept (you, 2026-12-03)

- **Quotes first, citations after** ([ask-anywhere.md](ask-anywhere.md) §5, requirements §10.11.1 and §10.4.5). A question's quotes are [1]…[k], in the question and in the answer. When the same answer cites material (web sources, attachment parts, summaries: the one sequence of §10.4.5), its citations start at k+1, so the two never clash. A quote's [n] in the answer leads back to the quote, also in an answer that did not search; a citation's [n] opens the viewer as before.
- **Quotes in a conversation's input box survive quitting**, like the draft's text and attachments. They are kept in one new table, which the quotes from outside of quoting step 2 use as well, so quoting brings one migration. A trial on a copy of your data (`scripts/daily.sh trial`) comes before your real data, as with every migration.
- **The requirement wording is confirmed** (you, 2026-12-03): requirements v0.44 changes §10.11.1 and §10.4.5 points 1 and 3 as above; you answered "Confirm" to the three sentences through the decisions desk.

## D-055 A recap is written in its conversation's language (you, 2026-12-04)

- **The language of a recap follows the conversation, not the interface** (requirements v0.45 §10.10; [return-and-review.md](return-and-review.md)). The model reads the conversation, and a recap is text about it: in the interface language a Chinese conversation would get an English recap after a switch of language, and the prompt rule that output follows what the model reads would be broken for this one prompt. A recap already written stays as it is.
- **No language is stored with a recap.** Nothing reads it, so the column is dropped from the recaps migration (v25 since quoting took v24) before it reaches any data.

## D-056 The user chooses the mark of questions left open (you, 2026-12-04)

- **Three marks, the user's choice** (requirements v0.46 §10.10.4; [return-and-review.md](return-and-review.md) R5). The dashed ring did not pass on its own: with a summary ring and a selection ring a dot wore too many rings. Selection became a glow everywhere on the network (you: "Passes"; a search hit keeps its ring), and a small open circle beside the dot was offered instead. Since neither is easy to get right for everyone, you chose to let the user pick: a dashed ring, a small open circle, or no mark. The questions are listed in the selected dot's details whatever is chosen.
- **The dashed ring is the default.** Your choice, against the desk's suggestion of the small circle.
- **Chosen on the network.** The choice sits with the network's display controls: in the legend, on the line that explains the mark, as three small buttons. It is kept across restarts (preference `recap.open-mark`: `dashed-ring`, `small-circle` or `none`; anything else reads as the dashed ring).

## D-057 Settings say what a feature does and what it may cost, not how it works (you, 2026-12-04)

- **What the user reads in Settings** (requirements v0.47 §9.4). The lines under a switch and its ⓘ text say what the feature does for the user and that it may cost a little. They do not say which content is sent, how much, or what triggers the feature. You: such notes "reveal the mechanism behind the software to the user"; there is no need to say what a feature is derived from.
- **The whole class changes at once.** Workspace name suggestions, recommendations and recaps in Settings; the model connection's privacy line, the personal note and the tools switch; and the same sentence in the rename dialog.
- **What stays.** Where content leaves for a connection other than the one that answers questions (a search provider, the model for background work), Settings still say so before anything is sent (§10.11): that is where data goes, not how a feature works. The cost of the connection test and of longer caching stays.
- **Confirmed.** You confirmed requirements v0.47 on 2026-12-04.

## D-058 Quoting from outside: storage, shortcut, signing and the Dock (you, 2026-12-04)

- **A text quote from outside is kept in the quote** ([ask-anywhere.md](ask-anywhere.md) §5, architecture §18.2). Its text and where it came from (application, window title) stay in the quote block, marked external, both while it waits and once sent. It does not become a resource, so it needs no migration beyond the quotes table of D-054. A picture taken from the screen (quoting step 3) becomes a resource with origin `capture` when it is kept, and waits as one; its recognized text is also the quote's text, so it is not cut into chunks for the attachment search. Reconsider if quotes from outside should be searched by meaning like attachments.
- **The shortcut is ⌃⌥Q.** It can be changed once Settings has its quoting section. When another application holds it, the menu-bar item says so.
- **The daily build is signed with one local certificate.** macOS ties the Accessibility permission to the signature. A build that is not signed with a stable certificate counts as a new application after each publish, and the permission would be asked again. `scripts/daily.sh signing` creates a self-signed code-signing certificate "Mindweave Local Signing" in your login keychain once; `publish`, `app`, `rollback` and `trial` then sign with it. Nothing is notarized and nothing leaves the machine. Reconsider if Mindweave is distributed to others: that needs an Apple Developer ID.
- **The rectangle is macOS's own screenshot selection** (you: "A: macOS's own", quoting step 3). The crosshair and dimming of ⇧⌘4, Space for a whole window, Esc to cancel; then Mindweave's usual box with the picture, its recognized text and the note. Reconsider on Windows, which has its own tool.
- **Mindweave stays in the Dock while its window is closed**, against my suggestion to leave the Dock. Clicking the Dock icon opens the window again.
- **The architecture wording is confirmed** (you, 2026-12-04): you answered "Confirm" through the decisions desk to architecture §18.2 (its first two points) and the glossary row for quote, as changed for the first point above. For quoting step 3 you answered "Confirm" again (2026-12-04) to the change of when a picture becomes a resource and to not chunking its recognized text a second time.

## D-059 Collapsing branches in the sidebar (you, 2026-12-05)

- **The chevron sits right after the title** (requirements v0.49 §6.1, points 6 and 7). This is candidate D, the pattern of the Claude desktop app's own sidebar, which you sent as the reference. You chose it over three others: A, a chevron column that moves every title right; B, a chevron hanging where a branch's corner line is; and C, as B but shown on hover. A folded row always shows ›; an unfolded one shows ⌄ only on hover. Its cost, chevrons that do not line up in a column, was accepted. You: "D passes".
- **The count is in the tooltip, not on the row.** The › already says the row is folded. The tooltip counts what it hides and what they hold (「展开 3 个分支，1 个回答未完成」); on an unfolded row it says 「收起分支」.
- **A folded row carries the most urgent mark from below**, in the order of any row's mark, so nothing running, failed or newly answered disappears behind a fold.
- **Opening a conversation from elsewhere unfolds its parents**, and they stay unfolded. A restart or a switch of workspace unfolds nothing, so the folds are as you left them; a fold you make over the open conversation gives the folded row its look (added while building, 2026-12-05; part of point 3). → unfolds and ← folds the focused row. A Shift click selects only visible rows, a selected folded row stands for everything below it, and folding unticks the rows it hides. Nothing folds by itself. You: "Accept all three".
- **The folds are kept per workspace across restarts**, as the preference `sidebar.folded`, so no migration is needed. You consented to the stored name. You: "Yes, key sidebar.folded".
- **Confirmed.** You confirmed requirements v0.49 points 1–5, then points 6 and 7 (the chevron and the folded row), on 2026-12-05 through the decisions desk. You confirmed the sentences added to point 3 while building the same day, and the look ("Passes").

## D-060 A recap is chosen by what the user did (you, 2026-12-05)

- **By actions** (you: "By actions, with reasons", after your trial of 2026-12-04 found a recap on a conversation that did not matter). A conversation is due for a recap when the user summarized it, branched from it, came back to it after a rest or quoted it, counted as in [return-and-review.md](return-and-review.md) R2. The number of questions only breaks ties. The rest of 36 hours, the limits, and no new recap without new messages stay.
- **No reason line** (you, 2026-12-05, after the pictures of it: "Not good. Just leave this note out entirely."). This reverses "with reasons": a recap neither keeps nor shows why it was written, and the actions are counted only to choose and order conversations at each check. Nothing new is stored, so the migration for the reason is dropped (requirements v0.53).
- **A filter and an action.** The summary network has a filter for the dots with a recap, and any conversation can be given a recap on request, outside the limits.
- Requirements v0.52 (§10.10.1, §10.10.4, §10.10.8) and the architecture's recap rows follow; you confirmed them. You confirmed requirements v0.53, which drops the reason line, on 2026-12-05 ("Confirm"). The numbers were checked on a copy of your data: 12 hours for coming back and due at a count of 2, with a summary counting 2 (you: "12 h, due at 2", 2026-12-05). Reconsider if daily use chooses too many or too few conversations.

## D-061 A question whose answer did not complete can be taken back and sent again (you, 2026-12-05)

- **Taking back** (requirements v0.50, §6.2). On the last question whose answer did not complete (stopped, failed, interrupted, or canceled while queued), “撤回并编辑” (Take back and edit) returns its text, attachments and quotes to the input box, to be edited and sent as a new question. The question taken back and its attempts are not rewritten or deleted (MW-C01 stands): they fold into one line “已撤回的提问”, stay readable with their branch entries, and are no longer sent as history or summarized.
- **Only when the answer did not complete** (you: "Only if not completed"). A completed answer keeps “重新生成” (Regenerate); it does not get taking back.
- **Confirmed.** You answered "Confirm" to the wording through the decisions desk on 2026-12-05, and "Confirm" to the architecture: the glossary row for take back, the Message row and the attempts rule of §5.
- **Icon only, after copy.** The first look did not pass: you asked for no words, just the icon, and the order copy then edit. The question's row reads time · copy · ✎, and the pencil's tooltip gives the name and what it does. You passed this look on 2026-12-05 ("This is ok").
- **A copy elsewhere keeps the question.** Taking back after the conversation was shared or copied by a manual backup does not reach that copy; you accepted this "for now" (sharing-backup.md §10).
- **Migration 27 may reach the real data** once `scripts/daily.sh trial` opens a copy of your data after the upgrade with nothing wrong (you: "Yes, if the trial opens"), as for migrations 24 and 26. The number goes by merge order.
- **Hand test and trial passed.** You passed the hand test, all steps ("pass"), on the trial of 4f3a4ee on 2026-12-05; the trial upgraded a copy of your data to migration 27 and opened it with no storage or upgrade errors.

## D-062 What holds for every later question is said in the context details (you, 2026-12-05)

- **Moved off the answers** (requirements v0.51, §9.6, §10.4.3, §10.11.2). That earlier conversation goes as a context summary, and how earlier attachments go out, hold for every later question, so they are said once, in the context details behind the context ring, not under each answer. An answer's note covers only its own question's attachments and quoted pictures.
- **Folded into the rows.** The first design, a separate block in the card, did not pass. You chose "Fold into the rows": the context summaries' row says how large the earlier conversation is in full (「· 完整约 96K」, "· 96K in full"), and the attachments' row how many earlier attachments do not go whole (「· 2 个未发原件」), each short and muted, with the whole in the row's tooltip.
- **A clear gap before the amount.** "Passes, fix the gap": the amount keeps 16 px before it, and the Chinese detail was shortened. At large sizes, such as a million-token model, the English details do not fit the 260 px card; you chose "Keep the …": they end in an ellipsis and the tooltip has them whole.
- **Confirmed.** You confirmed requirements v0.51 and the look on 2026-12-05 through the decisions desk.

## D-063 The details of a dot read in order of use (you, 2026-12-05)

- **Why.** You found the details on the right of the summary network cluttered, with no point to grab and the type not done well. The picture of the old panel showed why: every heading and footnote in the same small grey type, the two buttons last and below the fold, each open question taking two rows, flat spacing, and a 232 px column that wrapped a title into four lines. The pictures of the three directions are drawn by [prototypes/details-panel](../../prototypes/details-panel/README.md).
- **Direction A, actions first.** You chose it over B (the recap on a block of its own, the rest folded behind 详情) and C (the same order on separate cards). The title is the panel's one bold line; under it the marks and 开始于 … · 来自「…」 (开始于 was added while building so the date does not read as the summary's; you passed it); the first question is a two-line quote with 展开; then 打开总结 beside 回到会话. The sections follow, split by a hairline: 回顾, 未解决的问题, 来源, 关联.
- **A question left open is one row**, with a faint × at the right for 不感兴趣. This replaces your choice of 2026-12-04 to put 不感兴趣 on its own line under each question.
- **写回顾 sits at the right of the 回顾 heading**, or 回顾已是最新 in its place; the lines while it runs and why none was written go under the heading.
- **The default width is 280 px** (you: "Default 280"). A stored width stays, so no migration is needed. On a page under 640 px wide the details stay at most 232 px, so the canvas and its link-picking line keep their room (added while building, from the cut-off check).
- **Confirmed.** You passed the built panel on screenshots on 2026-12-05 ("Approved").

## D-064 A message's actions and time show on hover (you, 2026-12-05)

- **Why.** You wanted a calmer page, as in the Claude app: the copy, take-back, retry and regenerate buttons, the time, the duration and the model under every message made a long conversation busy.
- **Shown while the pointer is over the message, or focus is within it.** At rest they are out of sight but keep their place, so nothing moves when they fade in; they stay in the tab order, and a key press that reaches one shows it and its row.
- **The newest answer keeps them in view** (you: "shown always"), so the last answer can be copied or regenerated at once.
- **A failure stays shown** (you: "keep it always shown"): the failure block and its 重试 are not part of the row.
- **An earlier answer's state hides with them** (you: "(b) Hide it"): a stopped or incomplete earlier attempt shows only its badge and text at rest, and 已停止 with its actions on hover.
- **Confirmed.** You passed the look on screenshots on 2026-12-05 ("pass").

## D-065 Quoting from outside on Windows (you, 2026-12-06)

- **Built as the estimate suggested** ([ask-anywhere-windows.md](ask-anywhere-windows.md)). The shortcut, reading the selection, the tray, running without a window, the rectangle, text recognition and starting at sign-in work on Windows as on macOS. No permission is asked. An application running as administrator goes to the rectangle.
- **The three choices the estimate left to you**, taken by the trial and accepted by you:
  1. The default shortcut stays Ctrl+Alt+Q, though on an AltGr layout it takes AltGr+Q from typing. It can be changed in Settings.
  2. The rectangle is Mindweave's own overlay, not the Snipping Tool link. Text recognition is called from the cross-platform build, with no Windows-only target or project.
  3. No Ctrl+C fallback when an application does not give its selection: the rectangle takes over, as on macOS. Reconsider if daily use finds too many applications that do not answer.
- **Hand test passed.** You passed all 12 hand tests on the Windows machine at 2781f16 on 2026-12-06 ("ALL PASS"); the Windows-only tests passed there too. Two screens with different scales and an AltGr layout were not available, so those stay unchecked.
- **Confirmed.** You accepted requirements v0.54 (§10.11.1) and architecture §18.1 and §18.3 with "Yes, merge it" on 2026-12-06.

## D-066 No notarized macOS build for 1.0.0 (you, 2026-12-07)

- **Why.** You judged the macOS build not ready to give to other people ("not good enough yet").
- **What it means.** 1.0.0 has no Apple Developer ID and is not notarized. Other people install and use Mindweave through GitHub. Your own daily build stays as it is: a locally signed `Mindweave.app`.
- **Reconsider** when the macOS build is meant for other people; that needs a paid Developer ID and notarization.

## D-067 A manual backup makes a received copy of the user's own conversations theirs (you, 2026-12-11)

- **Why.** The Windows test of 0.9.13 imported a share of a workspace's exploration, then that workspace's manual backup. The conversations stayed received and read-only under the share's name, and the backup's workspace was created empty, with a dialog that did not say so ([windows-20261211](../reviews/windows-20261211/README.md), finding 1).
- **Decided** ("Yes, 1b + 2b"). A conversation held here only as received, which the backup holds as the user's own, becomes the user's own where it is. The dialog counts a conversation that stays in another workspace once, names that workspace, and says when a new workspace will be empty, before and after the import.
- **Where.** Requirements v0.82 (§10.7, manual backup 2), architecture §16.4, [sharing-backup.md](sharing-backup.md) V6.
